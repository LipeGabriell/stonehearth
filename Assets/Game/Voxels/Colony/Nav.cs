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

        static readonly int2[] Steps =
        {
            new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1),
            new int2(1, 1), new int2(1, -1), new int2(-1, 1), new int2(-1, -1),
        };

        static bool Solid(ref VoxelReader w, int3 v) => w.IsSolid(v);

        /// <summary>Room for the body in a column of voxels: no solid block and no placed object.</summary>
        static bool Clear(ref VoxelReader w, int3 feet, int cells)
        {
            for (int h = 0; h < cells; h++)
            {
                int3 v = feet + new int3(0, h, 0);
                if (Solid(ref w, v) || w.HasObject(v)) return false;
            }
            return true;
        }

        static bool ClearOfBlocks(ref VoxelReader w, int3 feet, int cells)
        {
            for (int h = 0; h < cells; h++)
                if (Solid(ref w, feet + new int3(0, h, 0))) return false;
            return true;
        }

        public static bool IsLadder(ref VoxelReader w, int3 v) => w.Block(v) == BlockIds.Ladder;

        /// <summary>Can a villager stand with its feet in this voxel, its body clear of blocks and objects?</summary>
        public static bool IsWalkable(ref VoxelReader w, int3 feet) => IsStandable(ref w, feet) && !InObject(ref w, feet);

        /// <summary>The terrain alone lets a villager stand here (blocks only, placed objects ignored):
        /// true on a chair or bed it is using.</summary>
        public static bool IsStandable(ref VoxelReader w, int3 feet)
        {
            if (!w.IsLoaded(feet)) return false;
            if (!ClearOfBlocks(ref w, feet, CharacterScale.BodyCells)) return false;
            int3 below = feet - new int3(0, 1, 0);
            return Solid(ref w, below) || IsLadder(ref w, feet) || IsLadder(ref w, below);
        }

        /// <summary>Would a villager's body standing here be inside a placed object?</summary>
        public static bool InObject(ref VoxelReader w, int3 feet)
        {
            for (int h = 0; h < CharacterScale.BodyCells; h++)
                if (w.HasObject(feet + new int3(0, h, 0))) return true;
            return false;
        }

        /// <summary>Can a villager standing here take a step out (somewhere walkable next to it)?</summary>
        public static bool HasWayOut(ref VoxelReader w, int3 feet)
        {
            Neighbours(ref w, feet, s_neighbours, null);
            return s_neighbours.Count > 0;
        }

        static bool IsGoal(int3 cell, IReadOnlyList<int3> goals)
        {
            if (goals == null) return false;
            for (int g = 0; g < goals.Count; g++)
                if (goals[g].Equals(cell)) return true;
            return false;
        }

        /// <summary>Walkable, or a goal the villager steps onto although an object is there (a chair,
        /// a bed): the one place a path enters an object.</summary>
        static bool CanEnter(ref VoxelReader w, int3 cell, IReadOnlyList<int3> goals)
        {
            if (!IsStandable(ref w, cell)) return false;
            return !InObject(ref w, cell) || IsGoal(cell, goals);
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

        struct Neighbour
        {
            public int3 Cell;
            public float Cost;
        }

        static void Neighbours(ref VoxelReader w, int3 p, List<Neighbour> result, IReadOnlyList<int3> goals)
        {
            result.Clear();
            for (int s = 0; s < 8; s++)
            {
                int2 d = Steps[s];
                bool diagonal = d.x != 0 && d.y != 0;
                for (int k = 0; k <= 2 * MaxClimb; k++)
                {
                    // Try level first, then +1, -1, +2, -2.
                    int dy = k == 0 ? 0 : (k & 1) == 1 ? (k + 1) / 2 : -(k / 2);
                    if (diagonal && dy != 0) continue;
                    var q = new int3(p.x + d.x, p.y + dy, p.z + d.y);
                    if (!CanEnter(ref w, q, goals)) continue;
                    // Room for the head while stepping up or down.
                    if (dy > 0 && !Clear(ref w, p + new int3(0, CharacterScale.BodyCells, 0), dy)) continue;
                    if (dy < 0 && !Clear(ref w, q + new int3(0, CharacterScale.BodyCells, 0), -dy)) continue;
                    if (diagonal)
                    {
                        if (!Clear(ref w, new int3(p.x + d.x, p.y, p.z), CharacterScale.BodyCells)) continue;
                        if (!Clear(ref w, new int3(p.x, p.y, p.z + d.y), CharacterScale.BodyCells)) continue;
                    }
                    result.Add(new Neighbour { Cell = q, Cost = (diagonal ? 1.414f : 1f) * FloorFactor(w.Block(q - new int3(0, 1, 0))) + math.abs(dy) * 0.6f });
                    break;
                }
            }

            // Ladders: straight up and down.
            if (IsLadder(ref w, p) || IsLadder(ref w, p + new int3(0, 1, 0)))
            {
                var up = p + new int3(0, 1, 0);
                if (IsWalkable(ref w, up) || (IsLadder(ref w, up) && Clear(ref w, up, CharacterScale.BodyCells)))
                    result.Add(new Neighbour { Cell = up, Cost = 1.5f });
            }
            if (IsLadder(ref w, p - new int3(0, 1, 0)))
            {
                var down = p - new int3(0, 1, 0);
                if (Clear(ref w, down, CharacterScale.BodyCells))
                    result.Add(new Neighbour { Cell = down, Cost = 1.5f });
            }

            // Scaffolding: from beside a scaffold column at its foot, climb to its top; from its top, climb down.
            for (int s = 0; s < 4; s++)
            {
                int2 d = Steps[s];
                var side = new int3(p.x + d.x, p.y, p.z + d.y);
                if (w.Block(side) == BlockIds.Scaffold && Solid(ref w, side - new int3(0, 1, 0)))
                {
                    int top = side.y;
                    while (w.Block(new int3(side.x, top + 1, side.z)) == BlockIds.Scaffold) top++;
                    var onTop = new int3(side.x, top + 1, side.z);
                    if (top - side.y >= MaxClimb && IsWalkable(ref w, onTop))
                        result.Add(new Neighbour { Cell = onTop, Cost = 1f + (top - side.y) * 1.2f });
                }
            }
            if (w.Block(p - new int3(0, 1, 0)) == BlockIds.Scaffold)
            {
                int foot = p.y - 1;
                while (w.Block(new int3(p.x, foot - 1, p.z)) == BlockIds.Scaffold) foot--;
                if (p.y - foot > MaxClimb)
                {
                    for (int s = 0; s < 4; s++)
                    {
                        int2 d = Steps[s];
                        var beside = new int3(p.x + d.x, foot, p.z + d.y);
                        if (IsWalkable(ref w, beside))
                            result.Add(new Neighbour { Cell = beside, Cost = 1f + (p.y - foot) * 1.2f });
                    }
                }
            }
        }

        sealed class Heap
        {
            readonly List<(float Key, int3 Cell)> _items = new List<(float, int3)>();
            public int Count => _items.Count;
            public void Clear() => _items.Clear();

            public void Push(float key, int3 cell)
            {
                _items.Add((key, cell));
                int i = _items.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_items[parent].Key <= key) break;
                    _items[i] = _items[parent];
                    i = parent;
                }
                _items[i] = (key, cell);
            }

            public int3 Pop()
            {
                int3 top = _items[0].Cell;
                var last = _items[_items.Count - 1];
                _items.RemoveAt(_items.Count - 1);
                if (_items.Count == 0) return top;
                int i = 0;
                while (true)
                {
                    int child = 2 * i + 1;
                    if (child >= _items.Count) break;
                    if (child + 1 < _items.Count && _items[child + 1].Key < _items[child].Key) child++;
                    if (_items[child].Key >= last.Key) break;
                    _items[i] = _items[child];
                    i = child;
                }
                _items[i] = last;
                return top;
            }
        }

        /// <summary>A* nodes expanded since the last reset: callers spread path searches over frames with it.</summary>
        public static int Expansions;

        static readonly Heap s_open = new Heap();
        static readonly Dictionary<int3, int3> s_came = new Dictionary<int3, int3>();
        static readonly Dictionary<int3, float> s_cost = new Dictionary<int3, float>();
        static readonly List<Neighbour> s_neighbours = new List<Neighbour>();

        /// <summary>
        /// A* from a feet voxel to the nearest of several goal feet voxels. The path excludes the
        /// start and ends on a goal. False if none can be reached within MaxExpansions. Only the
        /// goals may be inside a placed object; the start may be too (getting up from a chair).
        /// </summary>
        /// <summary>Benchmarks: searches run, how many failed, and their total time (Stopwatch ticks).</summary>
        public static long SearchTicks;
        public static int Searches, Failures, FailedExpansions;

        public static bool FindPath(ref VoxelReader w, int3 start, IReadOnlyList<int3> goals, List<int3> path)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            int before = Expansions;
            bool found = Search(ref w, start, goals, path);
            SearchTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            Searches++;
            if (!found) { Failures++; FailedExpansions += Expansions - before; }
            return found;
        }

        static bool Search(ref VoxelReader w, int3 start, IReadOnlyList<int3> goals, List<int3> path)
        {
            path.Clear();
            if (goals.Count == 0) return false;
            for (int g = 0; g < goals.Count; g++)
                if (goals[g].Equals(start)) return true;

            s_open.Clear();
            s_came.Clear();
            s_cost.Clear();
            s_cost[start] = 0f;
            float weight = w.Roads ? FastestFloor : 1f;
            s_open.Push(Heuristic(start, goals) * weight, start);
            int expansions = 0;
            while (s_open.Count > 0 && expansions++ < MaxExpansions)
            {
                Expansions++;
                int3 current = s_open.Pop();
                for (int g = 0; g < goals.Count; g++)
                {
                    if (!goals[g].Equals(current)) continue;
                    while (!current.Equals(start))
                    {
                        path.Add(current);
                        current = s_came[current];
                    }
                    path.Reverse();
                    return true;
                }
                float baseCost = s_cost[current];
                Neighbours(ref w, current, s_neighbours, goals);
                foreach (Neighbour n in s_neighbours)
                {
                    float cost = baseCost + n.Cost;
                    if (s_cost.TryGetValue(n.Cell, out float known) && known <= cost) continue;
                    s_cost[n.Cell] = cost;
                    s_came[n.Cell] = current;
                    s_open.Push(cost + Heuristic(n.Cell, goals) * weight, n.Cell);
                }
            }
            return false;
        }

        static float Heuristic(int3 p, IReadOnlyList<int3> goals)
        {
            float best = float.MaxValue;
            int count = math.min(goals.Count, 8);
            for (int g = 0; g < count; g++)
            {
                int3 d = math.abs(goals[g] - p);
                float flat = math.max(d.x, d.z) + 0.414f * math.min(d.x, d.z);
                best = math.min(best, flat + d.y * 0.6f);
            }
            return goals.Count > 8 ? best * 0.5f : best; // stay admissible-ish with many goals
        }

        /// <summary>How much a step costs on this floor, against plain ground: roads, bricks and planks are
        /// quicker, sand and tilled earth slower.</summary>
        public static float FloorFactor(ushort floor) => floor switch
        {
            BlockIds.Road or BlockIds.StoneBrick or BlockIds.StoneBrickDark or BlockIds.SandstoneBrick or BlockIds.Planks => FastestFloor,
            BlockIds.Sand or BlockIds.SandDark or BlockIds.Farmland => 1.2f,
            _ => 1f,
        };

        /// <summary>The quickest floor's factor: the heuristic is scaled by it to stay admissible.</summary>
        public const float FastestFloor = 0.7f;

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
            var neighbours = new List<Neighbour>();
            while (queue.Count > 0 && region.Count < max)
            {
                int3 p = queue.Dequeue();
                region.Add(p);
                Neighbours(ref w, p, neighbours, null);
                foreach (Neighbour n in neighbours)
                    if (seen.Add(n.Cell)) queue.Enqueue(n.Cell);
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
