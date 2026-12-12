using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// Walking on the voxel grid. A villager stands in a "feet" voxel: something solid (or a
    /// ladder) underneath, and CharacterScale.BodyCells free voxels for the body. It steps to any of
    /// the eight neighbouring columns, up or down at most MaxClimb, never squeezing diagonally
    /// past a corner. Ladders and scaffold columns are climbed straight up and down.
    /// Placed objects (machines, workshops, furniture, axles) are not blocks, but the body never
    /// goes through one: a path only enters an object's voxels when that voxel is its goal (the
    /// chair a villager sits on, the bed it lies in).
    /// </summary>
    public static class Nav
    {
        public const int MaxClimb = CharacterScale.MaxClimb;
        public const int MaxDrop = CharacterScale.MaxClimb;
        public const int MaxExpansions = 9000;

        public static bool IsLadder(ref VoxelReader w, int3 v) => NavCore.IsLadder(ref w, v);

        /// <summary>Can a villager stand with its feet in this voxel, its body clear of blocks and objects?</summary>
        public static bool IsWalkable(ref VoxelReader w, int3 feet) => NavCore.IsWalkable(ref w, feet);

        /// <summary>The terrain alone lets a villager stand here (blocks only, placed objects ignored):
        /// true on a chair or bed it is using.</summary>
        public static bool IsStandable(ref VoxelReader w, int3 feet) => NavCore.IsStandable(ref w, feet);

        /// <summary>Would a villager's body standing here be inside a placed object?</summary>
        public static bool InObject(ref VoxelReader w, int3 feet) => NavCore.InObject(ref w, feet);

        /// <summary>Can a villager standing here take a step out (somewhere walkable next to it)?</summary>
        public static bool HasWayOut(ref VoxelReader w, int3 feet)
        {
            Scratch.Ensure();
            s_goals.Clear();
            NavCore.Neighbours(ref w, feet, ref s_steps, s_goals.AsArray());
            return s_steps.Length > 0;
        }

        /// <summary>The walkable feet voxel in a column nearest to a height, within a range.</summary>
        public static bool TryStandNear(ref VoxelReader w, int2 column, int y, int range, out int3 feet)
        {
            for (int d = 0; d <= range; d++)
            {
                feet = new int3(column.x, y + d, column.y);
                if (IsWalkable(ref w, feet)) return true;
                feet = new int3(column.x, y - d, column.y);
                if (d > 0 && IsWalkable(ref w, feet)) return true;
            }
            feet = default;
            return false;
        }

        /// <summary>A walkable spot near a voxel for a villager who ended up inside something:
        /// the same column or nearby ones, at its level or lower first, then a little higher.</summary>
        public static bool TryRescue(ref VoxelReader w, int3 feet, out int3 spot)
        {
            for (int r = 0; r <= 4; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                for (int dy = 0; dy >= -6; dy--)
                {
                    spot = feet + new int3(dx, dy, dz);
                    if (IsWalkable(ref w, spot)) return true;
                }
                for (int dy = 1; dy <= 2; dy++)
                {
                    spot = feet + new int3(dx, dy, dz);
                    if (IsWalkable(ref w, spot)) return true;
                }
            }
            spot = feet;
            return false;
        }

        /// <summary>Native scratch for the search, made once and reused (freed when the code reloads).</summary>
        static class Scratch
        {
            static bool s_made;

            public static void Ensure()
            {
                if (s_made) return;
                s_made = true;
                s_goals = new NativeList<int3>(16, Allocator.Persistent);
                s_path = new NativeList<int3>(256, Allocator.Persistent);
                s_nodes = new NativeHashMap<int3, NavCore.Node>(16384, Allocator.Persistent);
                s_heap = new NativeList<NavCore.Open>(4096, Allocator.Persistent);
                s_steps = new NativeList<NavStep>(32, Allocator.Persistent);
                s_seen = new NativeHashSet<int3>(1024, Allocator.Persistent);
                s_queue = new NativeList<int3>(1024, Allocator.Persistent);
                s_memo = new NativeHashMap<int3, byte>(65536, Allocator.Persistent);
                System.AppDomain.CurrentDomain.DomainUnload += (_, _) => Free();
                UnityEngine.Application.quitting += Free;
            }

            static void Free()
            {
                if (!s_made) return;
                s_made = false;
                s_goals.Dispose();
                s_path.Dispose();
                s_nodes.Dispose();
                s_heap.Dispose();
                s_steps.Dispose();
                s_seen.Dispose();
                s_queue.Dispose();
                s_memo.Dispose();
            }
        }

        static NativeList<int3> s_goals, s_path, s_queue;
        static NativeHashMap<int3, NavCore.Node> s_nodes;
        static NativeList<NavCore.Open> s_heap;
        static NativeList<NavStep> s_steps;
        static NativeHashSet<int3> s_seen;
        static NativeHashMap<int3, byte> s_memo;

        /// <summary>A* nodes expanded since the last reset: callers spread path searches over frames with it.</summary>
        public static int Expansions;

        /// <summary>How far back from the goals to look for a closed pocket before searching.</summary>
        public const int PocketProbe = 256;

        /// <summary>Benchmarks: searches run, how many failed, and their total time (Stopwatch ticks).</summary>
        public static long SearchTicks;
        public static int Searches, Failures, FailedExpansions;
        /// <summary>The last search gave up at MaxExpansions (instead of finding there is no way).</summary>
        public static bool LastCapped;

        /// <summary>
        /// A* from a feet voxel to the nearest of several goal feet voxels. The path excludes the
        /// start and ends on a goal. False if none can be reached within MaxExpansions. Only the
        /// goals may be inside a placed object; the start may be too (getting up from a chair).
        /// Runs in Burst (NavCore.Search).
        /// </summary>
        public static bool FindPath(ref VoxelReader w, int3 start, IReadOnlyList<int3> goals, List<int3> path)
            => FindPath(ref w, start, goals, path, MaxExpansions);

        /// <summary>Benchmarks: when set, every failed search is noted here (start, first goal, goals).</summary>
        public static List<(int3 Start, int3 Goal, int Goals, bool Capped)> FailureLog;

        /// <summary>The search with another budget (benchmarks: how far away the far goals really are).</summary>
        public static bool FindPath(ref VoxelReader w, int3 start, IReadOnlyList<int3> goals, List<int3> path, int maxExpansions)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Scratch.Ensure();
            path.Clear();
            s_goals.Clear();
            for (int g = 0; g < goals.Count; g++) s_goals.Add(goals[g]);
            bool found = NavCore.Search(ref w, start, ref s_goals, ref s_path, ref s_nodes, ref s_heap, ref s_steps,
                ref s_seen, ref s_queue, ref s_memo, maxExpansions, PocketProbe, out int used, out int capped) != 0;
            if (found)
                for (int i = 0; i < s_path.Length; i++) path.Add(s_path[i]);
            Expansions += used;
            LastCapped = capped != 0;
            SearchTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            Searches++;
            if (!found)
            {
                Failures++;
                FailedExpansions += used;
                FailureLog?.Add((start, goals.Count > 0 ? goals[0] : start, goals.Count, LastCapped));
            }
            return found;
        }

        /// <summary>How much a step costs on this floor, against plain ground: roads, bricks and planks are
        /// quicker, sand and tilled earth slower.</summary>
        public static float FloorFactor(ushort floor) => NavCore.FloorFactor(floor);

        /// <summary>The quickest floor's factor: the heuristic is scaled by it to stay admissible.</summary>
        public const float FastestFloor = NavCore.FastestFloor;

        /// <summary>Is there something solid over a villager standing here (a roof, a cave ceiling)?</summary>
        public static bool IsSheltered(ref VoxelReader w, int3 feet, int up = 12)
        {
            for (int dy = 3; dy <= up; dy++)
                if (w.IsSolid(feet + new int3(0, dy, 0))) return true;
            return false;
        }

        /// <summary>Feet voxels a villager can walk to from some starting spots, nearest first, at most max.</summary>
        public static void Flood(ref VoxelReader w, List<int3> starts, int max, List<int3> region)
        {
            region.Clear();
            var seen = new HashSet<int3>();
            var queue = new Queue<int3>();
            foreach (int3 s in starts)
                if (seen.Add(s)) queue.Enqueue(s);
            Scratch.Ensure();
            s_goals.Clear();
            while (queue.Count > 0 && region.Count < max)
            {
                int3 p = queue.Dequeue();
                region.Add(p);
                NavCore.Neighbours(ref w, p, ref s_steps, s_goals.AsArray());
                for (int i = 0; i < s_steps.Length; i++)
                    if (seen.Add(s_steps[i].Cell)) queue.Enqueue(s_steps[i].Cell);
            }
        }

        /// <summary>Feet voxels next to a target voxel from which a villager can work on it:
        /// beside it (8 columns) at its level or a little below/above, or on top of it.</summary>
        public static void WorkSpots(ref VoxelReader w, int3 target, List<int3> spots, int reachUp = 2)
        {
            spots.Clear();
            // Next to it first; one more step out if nothing next to it is free (a low canopy, a crowd).
            for (int ring = 1; ring <= 2 && spots.Count == 0; ring++)
            for (int dz = -ring; dz <= ring; dz++)
            for (int dx = -ring; dx <= ring; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != ring) continue;
                for (int dy = -reachUp; dy <= 1; dy++)
                {
                    var feet = new int3(target.x + dx, target.y + dy, target.z + dz);
                    if (IsWalkable(ref w, feet)) spots.Add(feet);
                }
            }
        }
    }
}
