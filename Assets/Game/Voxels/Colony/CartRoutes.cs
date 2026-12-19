using System.Runtime.InteropServices;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    public struct TradeRoadEdit : IBufferElementData
    {
        public int3 Cell;
    }

    struct CartRouteRequest
    {
        public int3 Start, End;
        /// <summary>A long haul (a neighbour a third of the world away): when the search or the
        /// route's length runs out before End, the way to the cell found nearest to it is given
        /// instead, and the cart asks again from there. Never a leg that gets no nearer.</summary>
        public bool Legs;
        /// <summary>On foot (BASE-2): up and down MaxClimb, wading at most one block deep, no
        /// hoist and no ferry. With Legs too: the way to the cell reached nearest End when End
        /// cannot be reached.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Walk;
        /// <summary>With Walk: an orc band's way (H1-1, PROVISIONAL), up and down walls of any
        /// height where a step will not do, each block climbed costing CampRules.ClimbWalkPerBlock
        /// blocks of walking.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Climb;
        /// <summary>On foot, and a wall too high to climb may be crossed by a new ladder (the
        /// group builds it, BASE-2): each new ladder block weighs as TravelRules.LadderBlockWeight
        /// steps, within MostSteps. Ladders already standing are always walked.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Ladders;
        /// <summary>The longest route allowed, in steps (0: no limit).</summary>
        public int MostSteps;
        /// <summary>Cells the search may expand (0: the usual budget).</summary>
        public int Budget;
        /// <summary>Measures (BASE-2): on failure, why, in the last two cells of the request's
        /// path slot (CartRouteJob.Diagnosis).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Diagnose;
    }

    struct CartSurface
    {
        public const int Blocked = int.MinValue;
        public VoxelWorldConfig Config;
        public WorldMap Map;
        public BlobAssetReference<BlockDefinitionsBlob> Blocks;
        public NativeHashMap<VoxelDeltaKey, ushort> Edits;
        public NativeHashMap<int3, Entity> Loaded;
        public NativeHashMap<VoxelDeltaKey, byte> WaterKept;

        // Read only where Loaded has the subchunk. A walk planned over several frames (BASE-2) gets an
        // empty Loaded and copies of the edits, so these are never read while other systems write.
        [NativeDisableContainerSafetyRestriction] public BufferLookup<VoxelCell> Cells;
        [NativeDisableContainerSafetyRestriction] public BufferLookup<WaterCell> Water;

        public int Height(int2 xz, int near, bool trade = false)
        {
            if (math.any(xz < 0) || math.any(xz >= Config.WorldSizeInColumns * Config.SubchunkSize.xz)) return Blocked;
            return Height(xz, near, trade, TerrainGenerator.Column(xz.x, xz.y, TerrainContext.For(Config.Seed, Map)),out _);
        }

        public int Height(int2 xz, int near, bool trade, in TerrainColumn column, out bool ferry)
        {
            ferry = false;
            int floor = near == Blocked ? column.TopHeight - 2 : near - 2;
            int top = near == Blocked ? column.TopHeight + 5 : near;
            for (int y = floor; y <= top; y++)
            {
                int3 support = new int3(xz.x, y, xz.y);
                if (y < Config.MinY || y + 2 >= Config.MaxY || !Solid(support, column)) continue;
                if (Clear(support + new int3(0, 1, 0), column) && Clear(support + new int3(0, 2, 0), column)) return y + 1;
            }
            // Trade crews rig a hoist between adjacent natural terraces.
            // Only consider the natural surface, never a roof, a wall or deep water.
            if (trade && near != Blocked && math.abs(column.Surface + 1 - near) <= 13 &&
                !column.HasWater && Standable(new int3(xz.x, column.Surface + 1, xz.y)))
                return column.Surface + 1;
            if (trade && River(column))
            {
                int3 deck = new int3(xz.x,column.WaterTop+1,xz.y);
                if ((near == Blocked || math.abs(near-deck.y) <= 2) && Afloat(deck,column)) { ferry = true; return deck.y; }
            }
            return Blocked;
        }

        static bool River(in TerrainColumn c) => c.HasWater && c.WaterTop > WorldMap.SeaWaterTop;

        bool Afloat(int3 feet, in TerrainColumn column)
        {
            int3 below = feet - new int3(0,1,0);
            return River(column) && feet.y == column.WaterTop + 1 && !Solid(below,column) && !Clear(below,column)
                && Clear(feet,column) && Clear(feet + new int3(0,1,0),column);
        }

        public bool Ferry(int3 feet) => Afloat(feet,TerrainGenerator.Column(feet.x,feet.z,TerrainContext.For(Config.Seed,Map)));

        bool Natural(int3 feet)
        {
            var support = feet - new int3(0,1,0);
            return !Edits.ContainsKey(Key(support)) &&
                TerrainGenerator.SurfaceHeight(feet.x,feet.z,TerrainContext.For(Config.Seed,Map)) == support.y;
        }

        public bool TradeStep(int3 from, int3 to)
        {
            if (Outposts.CanCartStep(from,to)) return true;
            int h = math.abs(from.y-to.y);
            if (math.csum(math.abs(from.xz-to.xz)) != 1 || h > 13) return false;
            if (h == 2 && ((Ferry(from) && Natural(to)) || (Natural(from) && Ferry(to)))) return true;
            if (!Natural(from) || !Natural(to)) return false;
            int3 low = from.y < to.y ? from : to;
            var column = TerrainGenerator.Column(low.x,low.z,TerrainContext.For(Config.Seed,Map));
            for (int y=2; y<=h+1; y++)
                if (!Clear(low + new int3(0,y,0), column)) return false;
            return true;
        }

        public bool Standable(int3 feet)
        {
            if (!VoxelMath.IsVoxelInWorld(feet, Config) || feet.y <= Config.MinY || feet.y + 1 >= Config.MaxY) return false;
            TerrainColumn column = TerrainGenerator.Column(feet.x, feet.z, TerrainContext.For(Config.Seed, Map));
            return Solid(feet - new int3(0, 1, 0), column) && Clear(feet, column) && Clear(feet + new int3(0, 1, 0), column);
        }

        // ------------------------------------------------------------------ on foot (BASE-2)

        /// <summary>Can someone stand here on foot: solid ground under, the body's cells free of
        /// blocks, and water at most up to the ankles (the feet's cell only).</summary>
        public bool StandableOnFoot(int3 feet) =>
            StandableOnFoot(feet, TerrainGenerator.Column(feet.x, feet.z, TerrainContext.For(Config.Seed, Map)));

        public bool StandableOnFoot(int3 feet, in TerrainColumn column)
        {
            if (!VoxelMath.IsVoxelInWorld(feet, Config) || feet.y <= Config.MinY || feet.y + CharacterScale.BodyCells >= Config.MaxY) return false;
            if (!Solid(feet - new int3(0, 1, 0), column) || Solid(feet, column)) return false;
            for (int h = 1; h < CharacterScale.BodyCells; h++)
                if (!Clear(feet + new int3(0, h, 0), column)) return false;
            return true;
        }

        /// <summary>The feet's height on foot in a column: the standable one nearest a neighbour's
        /// (within MaxClimb), or near the generated top when there is no neighbour (Blocked).</summary>
        public int FootHeight(int2 xz, int near, in TerrainColumn column)
        {
            if (math.any(xz < 0) || math.any(xz >= Config.WorldSizeInColumns * Config.SubchunkSize.xz)) return Blocked;
            if (near == Blocked)
            {
                for (int y = column.TopHeight - 2; y <= column.TopHeight + 6; y++)
                    if (StandableOnFoot(new int3(xz.x, y, xz.y), column)) return y;
                return Blocked;
            }
            for (int d = 0; d <= CharacterScale.MaxClimb; d++)
            {
                if (StandableOnFoot(new int3(xz.x, near - d, xz.y), column)) return near - d;
                if (d > 0 && StandableOnFoot(new int3(xz.x, near + d, xz.y), column)) return near + d;
            }
            return Blocked;
        }

        public int FootHeight(int2 xz, int near)
        {
            if (math.any(xz < 0) || math.any(xz >= Config.WorldSizeInColumns * Config.SubchunkSize.xz)) return Blocked;
            return FootHeight(xz, near, TerrainGenerator.Column(xz.x, xz.y, TerrainContext.For(Config.Seed, Map)));
        }

        /// <summary>A step on foot between neighbouring cells: up or down at most MaxClimb, with
        /// headroom over the lower one for the climb.</summary>
        public bool FootStep(int3 from, int3 to, bool climb = false)
        {
            int3 low = from.y < to.y ? from : to;
            TerrainColumn column = TerrainGenerator.Column(low.x, low.z, TerrainContext.For(Config.Seed, Map));
            return FootStep(from, to, climb, column, column);
        }

        /// <summary>The same, with the two cells' generated columns at hand (the search keeps them:
        /// working a column out again for every step was most of a long search's time).</summary>
        public bool FootStep(int3 from, int3 to, bool climb, in TerrainColumn fromColumn, in TerrainColumn toColumn)
        {
            int h = math.abs(from.y - to.y);
            if (math.csum(math.abs(from.xz - to.xz)) != 1 || (h > CharacterScale.MaxClimb && !climb)) return false;
            int3 low = from.y < to.y ? from : to;
            TerrainColumn column = from.y < to.y ? fromColumn : toColumn;
            for (int k = 0; k < h; k++)
                if (Solid(low + new int3(0, CharacterScale.BodyCells + k, 0), column)) return false;
            return true;
        }

        /// <summary>The block at a voxel: loaded, else edited, else generated.</summary>
        public ushort BlockOf(int3 at) => BlockOf(at, TerrainGenerator.Column(at.x, at.z, TerrainContext.For(Config.Seed, Map)));

        public ushort BlockOf(int3 at, in TerrainColumn column)
        {
            var key = Key(at);
            if (Loaded.TryGetValue(key.Subchunk, out Entity e) && Cells.HasBuffer(e)) return Cells[e][key.LocalIndex].Block;
            if (Edits.TryGetValue(key, out ushort block)) return block;
            return TerrainGenerator.BlockAt(at.y, column, Config.MinY);
        }

        /// <summary>A feet height past a climb (more than MaxClimb up or down, at most
        /// TravelRules.MostLadder), the nearest first: where a ladder would lead.</summary>
        public int LadderHeight(int2 xz, int near, in TerrainColumn column)
        {
            if (column.HasWater) return Blocked; // deep water has no ladder
            // Ground not loaded: the generated top (with its edits) is the one to reach; loaded
            // ground may have been built on, so every height is looked at.
            if (!Loaded.ContainsKey(VoxelMath.WorldToSubchunk(new int3(xz.x, near, xz.y), Config.SubchunkSize)))
            {
                int top = column.Surface + 1, rise = math.abs(top - near);
                return rise > CharacterScale.MaxClimb && rise <= TravelRules.MostLadder && StandableOnFoot(new int3(xz.x, top, xz.y), column) ? top : Blocked;
            }
            for (int d = CharacterScale.MaxClimb + 1; d <= TravelRules.MostLadder; d++)
            {
                if (StandableOnFoot(new int3(xz.x, near + d, xz.y), column)) return near + d;
                if (StandableOnFoot(new int3(xz.x, near - d, xz.y), column)) return near - d;
            }
            return Blocked;
        }

        /// <summary>
        /// A ladder between neighbouring cells too far apart in height to climb: it stands in the
        /// lower cell's column from its feet up to the upper cell's feet (as a ladder the player
        /// puts up), with room for a body at the top. The blocks still to put there (0 when it is
        /// already standing), or -1 when there is no room for it.
        /// </summary>
        public int LadderBlocks(int3 from, int3 to)
        {
            int3 low = from.y < to.y ? from : to;
            TerrainColumn column = TerrainGenerator.Column(low.x, low.z, TerrainContext.For(Config.Seed, Map));
            return LadderBlocks(from, to, column, column);
        }

        public int LadderBlocks(int3 from, int3 to, in TerrainColumn fromColumn, in TerrainColumn toColumn)
        {
            if (math.csum(math.abs(from.xz - to.xz)) != 1 || math.abs(from.y - to.y) <= CharacterScale.MaxClimb) return -1;
            int3 low = from.y < to.y ? from : to, high = from.y < to.y ? to : from;
            TerrainColumn column = from.y < to.y ? fromColumn : toColumn;
            int missing = 0;
            for (int y = low.y; y < high.y + CharacterScale.BodyCells; y++)
            {
                int3 at = new int3(low.x, y, low.z);
                if (Solid(at, column)) return -1;
                if (y <= high.y && BlockOf(at, column) != BlockIds.Ladder) missing++;
            }
            return missing;
        }

        bool Clear(int3 at, in TerrainColumn column)
        {
            if (Solid(at, column)) return false;
            var key = Key(at);
            if (Loaded.TryGetValue(key.Subchunk, out Entity e) && Water.HasBuffer(e))
            {
                DynamicBuffer<WaterCell> water = Water[e];
                return key.LocalIndex >= water.Length || water[key.LocalIndex].Amount == 0;
            }
            if (WaterKept.TryGetValue(key, out byte amount)) return amount == 0;
            return TerrainGenerator.WaterAt(at.y, column) == 0;
        }

        bool Solid(int3 at, in TerrainColumn column)
        {
            var key = Key(at);
            ushort block;
            if (Loaded.TryGetValue(key.Subchunk, out Entity e) && Cells.HasBuffer(e))
                block = Cells[e][key.LocalIndex].Block;
            else if (!Edits.TryGetValue(key, out block))
                block = TerrainGenerator.BlockAt(at.y, column, Config.MinY);
            return block < Blocks.Value.Blocks.Length && Blocks.Value.Blocks[block].IsSolid && block != BlockIds.Scaffold;
        }

        VoxelDeltaKey Key(int3 at)
        {
            int3 sub = VoxelMath.WorldToSubchunk(at, Config.SubchunkSize);
            return new VoxelDeltaKey(sub, VoxelMath.LocalIndex(at - sub * Config.SubchunkSize, Config.SubchunkSize));
        }
    }

    public static class TradeTravel
    {
        public const float Speed = 2.4f;
        public static float Cost(int3 a, int3 b)
        {
            int h = math.abs(a.y-b.y);
            return h > 1 ? h + 1 : 1;
        }

        public static double Seconds(DynamicBuffer<OutpostRoad> road, int from = 0)
        {
            float distance = 0;
            for (int i=from+1; i<road.Length; i++) distance += Cost(road[i-1].Cell,road[i].Cell);
            return math.max(0.01f,distance / Speed);
        }

        public static float Advance(DynamicBuffer<OutpostRoad> road, float progress, double seconds)
        {
            float budget = (float)math.max(0.0,seconds) * Speed;
            while (budget > 0 && progress < road.Length-1)
            {
                int i = (int)progress;
                float cost = Cost(road[i].Cell,road[i+1].Cell);
                float left = (i+1-progress)*cost;
                if (budget < left) return progress + budget/cost;
                budget -= left;
                progress = i+1;
            }
            return progress;
        }
    }

    // Compiled before its first use: a route planned on the main thread must not wait on the managed fallback.
    [BurstCompile(CompileSynchronously = true)]
    struct CartRouteJob : IJobParallelFor
    {
        public const int MaxRoute = 1024;
        const int SearchBudget = 10000;
        const int LegBudget = 60000;
        [ReadOnly] public CartSurface Surface;
        [ReadOnly] public NativeArray<CartRouteRequest> Requests;
        [NativeDisableParallelForRestriction] public NativeArray<int3> Paths;
        public NativeArray<int> Lengths;

        struct Node
        {
            public int3 Previous;
            public int Cost, Steps;
        }

        struct Candidate
        {
            public int3 At;
            public int Cost, Score;
        }

        public void Execute(int index)
        {
            CartRouteRequest req = Requests[index];
            CartSurface surface = Surface;
            using var path = new NativeList<int3>(256, Allocator.Temp);
            if (!Search(ref surface, req, path, out int expanded, out int reason, out int3 nearest))
            {
                Diagnosis(index, req, expanded, reason, nearest, 0);
                return;
            }
            int length = path.Length;
            if (length > MaxRoute)
            {
                // Too long for one route: a leg keeps its first MaxRoute cells.
                if (!req.Legs)
                {
                    Diagnosis(index, req, expanded, TooLong, path[length - 1], length);
                    return;
                }
                length = MaxRoute;
            }
            Lengths[index] = length;
            int offset = index * MaxRoute;
            for (int i = 0; i < length; i++) Paths[offset + i] = path[i];
        }

        /// <summary>
        /// The search itself (any length of route): into path, start to end; for a Legs request
        /// that cannot reach End, the way to the cell found nearest it. False with why (the
        /// Diagnosis reasons), how many cells were expanded and the cell reached nearest End.
        /// </summary>
        public static bool Search(ref CartSurface Surface, in CartRouteRequest req, NativeList<int3> path, out int expanded, out int reason, out int3 nearestCell)
        {
            path.Clear();
            expanded = 0;
            reason = 0;
            nearestCell = req.Start;
            if (req.Walk)
            {
                bool startStands = Surface.StandableOnFoot(req.Start), endStands = Surface.StandableOnFoot(req.End);
                if (!startStands || !endStands)
                {
                    reason = (startStands ? 0 : StartFails) | (endStands ? 0 : EndFails);
                    return false;
                }
            }
            else if ((!Surface.Standable(req.Start) && !(req.Legs && Surface.Ferry(req.Start))) || !Surface.Standable(req.End))
            {
                reason = StartFails;
                return false;
            }
            int budget = req.Budget > 0 ? req.Budget : req.Legs || req.Walk ? LegBudget : SearchBudget;
            // Room for the usual search up front; a long one (a walk's larger budget) grows it.
            using var allocatedNodes = new NativeHashMap<int3, Node>(math.min(budget, LegBudget) * 2, Allocator.Temp);
            var nodes = allocatedNodes;
            using var open = new NativeList<Candidate>(512, Allocator.Temp);
            using var columns = new NativeHashMap<int2,TerrainColumn>(1024,Allocator.Temp);
            var terrain = TerrainContext.For(Surface.Config.Seed,Surface.Map);
            int2 extent = Surface.Config.WorldSizeInColumns * Surface.Config.SubchunkSize.xz;
            nodes.Add(req.Start, new Node { Previous = req.Start });
            Push(open, new Candidate { At = req.Start, Score = Estimate(req.Start, req.End) });
            int found = 0;
            int3 nearest = req.Start;
            int nearestLeft = Estimate(req.Start, req.End);
            while (open.Length > 0 && found++ < budget)
            {
                Candidate current = Pop(open);
                if (nodes[current.At].Cost != current.Cost) continue;
                if (current.At.Equals(req.End))
                {
                    expanded = found;
                    BuildPath(current.At, req.Start, nodes, path);
                    return true;
                }
                int left = current.Score - current.Cost;
                if (left < nearestLeft)
                {
                    nearestLeft = left;
                    nearest = current.At;
                }
                if (!columns.TryGetValue(current.At.xz, out TerrainColumn here))
                {
                    here = TerrainGenerator.Column(current.At.x, current.At.z, terrain);
                    columns.TryAdd(current.At.xz, here);
                }
                for (int direction = 0; direction < 4; direction++)
                {
                    int sign = direction >= 2 ? -1 : 1;
                    int3 next = current.At + (direction % 2 == 0 ? new int3(sign, 0, 0) : new int3(0, 0, sign));
                    if (math.any(next.xz < 0) || math.any(next.xz >= extent)) continue;
                    if (!columns.TryGetValue(next.xz, out var column))
                    {
                        column = TerrainGenerator.Column(next.x,next.z,terrain);
                        columns.TryAdd(next.xz,column);
                    }
                    bool ferry = false;
                    int newLadder = 0;
                    if (req.Walk)
                    {
                        next.y = Surface.FootHeight(next.xz, current.At.y, column);
                        // Climbing (orcs, H1-1): no step up or down will do, so up or down the face to the column's top.
                        if (next.y == CartSurface.Blocked && req.Climb) next.y = Surface.FootHeight(next.xz, CartSurface.Blocked, column);
                        if (req.Climb)
                        {
                            if (next.y == CartSurface.Blocked || !Surface.FootStep(current.At, next, true, here, column)) continue;
                        }
                        else if (next.y == CartSurface.Blocked || !Surface.FootStep(current.At, next, false, here, column))
                        {
                            // Too high to climb (on foot, BASE-2): a ladder standing there, or (when allowed) one to build.
                            next.y = Surface.LadderHeight(next.xz, current.At.y, column);
                            if (next.y == CartSurface.Blocked) continue;
                            newLadder = Surface.LadderBlocks(current.At, next, here, column);
                            if (newLadder < 0 || (newLadder > 0 && !req.Ladders)) continue;
                        }
                        int steps = nodes[current.At].Steps + 1;
                        if (req.MostSteps > 0 && steps + math.csum(math.abs(next.xz - req.End.xz)) > req.MostSteps) continue;
                    }
                    else
                    {
                        next.y = Surface.Height(next.xz, current.At.y, req.Legs,column,out ferry);
                        if (next.y == CartSurface.Blocked || !(req.Legs ? Surface.TradeStep(current.At,next) : Outposts.CanCartStep(current.At,next))) continue;
                    }
                    int climb = math.abs(next.y - current.At.y);
                    int cost = current.Cost + 10 + (req.Walk ? 3 * climb : climb > 1 ? 15 + 6 * climb : 3 * climb);
                    int up = next.y - current.At.y;
                    if (req.Climb && up > CharacterScale.MaxClimb) cost += (int)(10 * CampRules.ClimbWalkPerBlock) * up;
                    if (newLadder > 0) cost += newLadder * 10 * TravelRules.LadderBlockWeight;
                    if (ferry) cost += 20;
                    if (nodes.TryGetValue(next, out Node prior) && prior.Cost <= cost) continue;
                    nodes[next] = new Node { Previous = current.At, Cost = cost, Steps = nodes[current.At].Steps + 1 };
                    Push(open, new Candidate { At = next, Cost = cost, Score = cost + Estimate(next, req.End) });
                }
            }
            expanded = found;
            nearestCell = nearest;
            if (req.Legs && !nearest.Equals(req.Start))
            {
                BuildPath(nearest, req.Start, nodes, path);
                return true;
            }
            reason = open.Length == 0 ? Exhausted : OutOfBudget;
            return false;
        }

        static void BuildPath(int3 end, int3 start, NativeHashMap<int3, Node> nodes, NativeList<int3> path)
        {
            path.Clear();
            for (int3 at = end; !at.Equals(start); at = nodes[at].Previous) path.Add(at);
            path.Add(start);
            for (int i = 0, j = path.Length - 1; i < j; i++, j--)
            {
                int3 swap = path[i];
                path[i] = path[j];
                path[j] = swap;
            }
        }

        /// <summary>Why a search failed (Diagnose): the start or end not standable, every reachable
        /// cell expanded, the budget spent, or the end reached by a route over MaxRoute cells.</summary>
        public const int StartFails = 1, EndFails = 2, Exhausted = 4, OutOfBudget = 8, TooLong = 16;

        /// <summary>Written in the request's path slot: (expanded, reason, cells of a route too long)
        /// in the last cell, and the cell reached nearest the end in the one before it.</summary>
        void Diagnosis(int index, in CartRouteRequest req, int expanded, int reason, int3 nearest, int length)
        {
            if (!req.Diagnose) return;
            int last = index * MaxRoute + MaxRoute - 1;
            Paths[last] = new int3(expanded, reason, length);
            Paths[last - 1] = nearest;
        }

        static int Estimate(int3 a, int3 b) => 15 * math.csum(math.abs(a.xz - b.xz)) + 3 * math.abs(a.y - b.y);

        static void Push(NativeList<Candidate> heap, Candidate item)
        {
            int i = heap.Length;
            heap.Add(item);
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (heap[parent].Score <= item.Score) break;
                heap[i] = heap[parent];
                i = parent;
            }
            heap[i] = item;
        }

        static Candidate Pop(NativeList<Candidate> heap)
        {
            Candidate best = heap[0];
            Candidate item = heap[heap.Length - 1];
            heap.RemoveAt(heap.Length - 1);
            int i = 0;
            while (i * 2 + 1 < heap.Length)
            {
                int child = i * 2 + 1;
                if (child + 1 < heap.Length && heap[child + 1].Score < heap[child].Score) child++;
                if (heap[child].Score >= item.Score) break;
                heap[i] = heap[child];
                i = child;
            }
            if (heap.Length > 0) heap[i] = item;
            return best;
        }
    }
}

