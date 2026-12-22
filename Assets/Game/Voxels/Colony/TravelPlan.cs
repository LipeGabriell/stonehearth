using System.Runtime.InteropServices;
using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A route on foot in two levels (BASE-2), run as a job so no frame waits on it. Up to
    /// TravelRules.DirectBlocks away it is one search, as before. Farther, a coarse route over
    /// the world map's cells (8 blocks: the ground's height sampled at each cell, deep water
    /// barred, a rise between cells weighed as a wall to climb or put a ladder up) is walked in
    /// legs of about TravelRules.SegmentBlocks, each its own search from where the last ended,
    /// so a route has no limit of length. Each leg looks first for a way with no new ladder,
    /// then (when the walkers build) for one with ladders, both within LadderDetour times the
    /// leg. A leg that fails tries the coarse cells either side of its end. Nobody climbs a wall
    /// (F-001, 22/12: the orcs climb MaxClimb like anyone). With NearWithin, a route that cannot
    /// reach To ends instead as near it as the walk gets, when that is within NearWithin of it
    /// (an orc band at a village walled all round: it breaks in from there, in the world).
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    struct WalkPlanJob : IJob
    {
        public CartSurface Surface;
        public int3 From, To;
        /// <summary>Sem caminho até To: a rota até onde a caminhada chega mais perto, se for a até
        /// tantos blocos de To (0: não). O bando orc diante da muralha (F-001).</summary>
        public float NearWithin;
        /// <summary>Those who put up ladders (the village, neighbours).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Ladders;
        /// <summary>Uma carroça (H2-2): o perfil de carroça, custo em tempo, paredão sem passagem.</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Cart;
        /// <summary>De carroça: milissegundos do passo mais rápido do mundo (a estimativa da busca).</summary>
        public int CartStepMs;
        public NativeList<int3> Route;
        /// <summary>Found (1/0), reason, cells expanded, the nearest cell reached (x, y, z), legs, coarse
        /// cells, and whether the route stops short of To (NearWithin).</summary>
        public NativeArray<int> Result;

        public const int Found = 0, Reason = 1, Expanded = 2, NearestX = 3, NearestY = 4, NearestZ = 5, Legs = 6, Coarse = 7, Short = 8, Size = 9;

        public void Execute()
        {
            for (int i = 0; i < Size; i++) Result[i] = 0;
            Route.Clear();
            CartSurface surface = Surface;
            using var leg = new NativeList<int3>(512, Allocator.Temp);
            float straight = math.distance((float2)From.xz, (float2)To.xz);
            if (straight <= TravelRules.DirectBlocks)
            {
                bool direct = Leg(ref surface, From, To, leg) || Closest(ref surface, From, leg);
                if (direct) Route.AddRange(leg.AsArray());
                Result[Found] = direct ? 1 : 0;
                Result[Legs] = 1;
                return;
            }
            using var cells = new NativeList<int2>(256, Allocator.Temp);
            using var heights = new NativeHashMap<int2, int>(4096, Allocator.Temp);
            if (!CoarseRoute(ref surface, heights, cells))
            {
                // No coarse way (no usable map, or none at all): one search, as before.
                bool direct = Leg(ref surface, From, To, leg) || Closest(ref surface, From, leg);
                if (direct) Route.AddRange(leg.AsArray());
                Result[Found] = direct ? 1 : 0;
                Result[Legs] = 1;
                return;
            }
            Result[Coarse] = cells.Length;
            int step = math.max(2, TravelRules.SegmentBlocks / WorldMap.CellSize);
            int3 here = From;
            Route.Add(From);
            int at = 0, legs = 0;
            while (!here.Equals(To))
            {
                int aim = math.min(at + step, cells.Length - 1);
                bool done = false;
                // The aimed cell first, then the ones either side of it along the coarse route.
                for (int k = 0; k <= 2 * step && !done; k++)
                {
                    int off = (k + 1) / 2 * ((k & 1) == 0 ? 1 : -1);
                    int c = aim + off;
                    if (c <= at || c >= cells.Length) continue;
                    int3 target = c == cells.Length - 1 ? To : Spot(ref surface, heights, cells[c]);
                    if (target.y == CartSurface.Blocked) continue;
                    if (!Leg(ref surface, here, target, leg)) continue;
                    for (int i = 1; i < leg.Length; i++) Route.Add(leg[i]);
                    here = target;
                    at = c;
                    legs++;
                    done = true;
                }
                if (!done && Closest(ref surface, here, leg))
                {
                    // Sem caminho até o fim: a rota para onde a caminhada chega mais perto dele.
                    for (int i = 1; i < leg.Length; i++) Route.Add(leg[i]);
                    Result[Legs] = legs + 1;
                    Result[Found] = 1;
                    return;
                }
                if (!done)
                {
                    Result[Legs] = legs;
                    Result[Found] = 0;
                    Route.Clear();
                    return;
                }
            }
            Result[Legs] = legs;
            Result[Found] = 1;
        }

        /// <summary>One search between two spots: no new ladder first; then ladders, if they build.</summary>
        bool Leg(ref CartSurface surface, int3 from, int3 to, NativeList<int3> path)
        {
            int most = (int)math.ceil(TravelRules.LadderDetour * math.distance((float2)from.xz, (float2)to.xz)) + TravelRules.LegSlack;
            var req = new CartRouteRequest { Start = from, End = to, Walk = !Cart, Cart = Cart, CartStepMs = math.max(1, CartStepMs),
                MostSteps = most, Budget = TravelRules.WalkSearchBudget };
            if (CartRouteJob.Search(ref surface, req, path, out int expanded, out int reason, out int3 nearest)) { Count(expanded, 0, nearest); return true; }
            Count(expanded, reason, nearest);
            if (!Ladders || Cart) return false;
            req.Ladders = true;
            if (CartRouteJob.Search(ref surface, req, path, out expanded, out reason, out nearest)) { Count(expanded, 0, nearest); return true; }
            Count(expanded, reason, nearest);
            return false;
        }

        /// <summary>
        /// No way to To from a spot: the way (on foot, no new ladder) to the cell nearest To that the
        /// walk reaches, when that cell is within NearWithin of To. The spot itself, when it is
        /// already that near and nothing nearer is reached.
        /// </summary>
        bool Closest(ref CartSurface surface, int3 from, NativeList<int3> path)
        {
            if (NearWithin <= 0f || Cart) return false;
            int most = (int)math.ceil(TravelRules.LadderDetour * math.distance((float2)from.xz, (float2)To.xz)) + TravelRules.LegSlack;
            var req = new CartRouteRequest { Start = from, End = To, Walk = true, Nearest = true, MostSteps = most, Budget = TravelRules.WalkSearchBudget };
            if (!CartRouteJob.Search(ref surface, req, path, out int expanded, out _, out _) || path.Length == 0)
            {
                path.Clear();
                path.Add(from);
            }
            Result[Expanded] += expanded;
            if (math.distance((float3)path[path.Length - 1], (float3)To) > NearWithin) { path.Clear(); return false; }
            Result[Short] = 1;
            return true;
        }

        void Count(int expanded, int reason, int3 nearest)
        {
            Result[Expanded] += expanded;
            Result[Reason] = reason;
            Result[NearestX] = nearest.x;
            Result[NearestY] = nearest.y;
            Result[NearestZ] = nearest.z;
        }

        /// <summary>The ground's height at a map cell (its middle, or a corner), Blocked when there is none on foot (deep water).</summary>
        static int Height(ref CartSurface surface, NativeHashMap<int2, int> heights, int2 cell)
        {
            if (heights.TryGetValue(cell, out int y)) return y;
            int2 middle = (int2)math.floor(WorldMap.CellCentre(cell));
            y = surface.FootHeight(middle, CartSurface.Blocked);
            for (int k = 0; k < 4 && y == CartSurface.Blocked; k++)
                y = surface.FootHeight(middle + new int2((k & 1) == 0 ? -2 : 2, k < 2 ? -2 : 2), CartSurface.Blocked);
            heights.TryAdd(cell, y);
            return y;
        }

        /// <summary>Where to stand in a map cell: its middle at its height, or the nearest spot that stands.</summary>
        static int3 Spot(ref CartSurface surface, NativeHashMap<int2, int> heights, int2 cell)
        {
            int y = Height(ref surface, heights, cell);
            int2 middle = (int2)math.floor(WorldMap.CellCentre(cell));
            if (y != CartSurface.Blocked && surface.StandableOnFoot(new int3(middle.x, y, middle.y))) return new int3(middle.x, y, middle.y);
            for (int r = 1; r <= WorldMap.CellSize / 2; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 xz = middle + new int2(dx, dz);
                int h = surface.FootHeight(xz, CartSurface.Blocked);
                if (h != CartSurface.Blocked) return new int3(xz.x, h, xz.y);
            }
            return new int3(middle.x, CartSurface.Blocked, middle.y);
        }

        /// <summary>Is there deep water (more than a wade) on the way between two cells' middles?</summary>
        static bool Wet(ref CartSurface surface, int2 a, int2 b)
        {
            float2 pa = WorldMap.CellCentre(a), pb = WorldMap.CellCentre(b);
            TerrainContext context = TerrainContext.For(surface.Config.Seed, surface.Map);
            for (int k = 1; k <= 3; k++)
            {
                int2 xz = (int2)math.floor(math.lerp(pa, pb, k / 4f));
                TerrainColumn column = TerrainGenerator.Column(xz.x, xz.y, context);
                if (column.HasWater && column.WaterTop - column.Surface > 1) return true;
            }
            return false;
        }

        struct Open
        {
            public int2 Cell;
            public int Cost, Score;
        }

        /// <summary>The coarse route: map cells from From's to To's, 4 ways, cheapest by walking,
        /// climbing and walls (a rise between neighbouring cells past CoarseWall).</summary>
        bool CoarseRoute(ref CartSurface surface, NativeHashMap<int2, int> heights, NativeList<int2> cells)
        {
            int2 size = surface.Map.Size;
            if (math.any(size <= 0)) return false;
            int2 start = math.clamp(WorldMap.CellOf(From.xz), 0, size - 1), end = math.clamp(WorldMap.CellOf(To.xz), 0, size - 1);
            heights.TryAdd(start, From.y);
            heights.TryAdd(end, To.y);
            var cost = new NativeHashMap<int2, int>(4096, Allocator.Temp);
            var previous = new NativeHashMap<int2, int2>(4096, Allocator.Temp);
            bool found = Search(ref surface, heights, cells, start, end, size, cost, previous);
            cost.Dispose();
            previous.Dispose();
            return found;
        }

        bool Search(ref CartSurface surface, NativeHashMap<int2, int> heights, NativeList<int2> cells, int2 start, int2 end, int2 size,
            NativeHashMap<int2, int> cost, NativeHashMap<int2, int2> previous)
        {
            using var open = new NativeList<Open>(1024, Allocator.Temp);
            cost.Add(start, 0);
            previous.Add(start, start);
            Push(open, new Open { Cell = start, Score = Estimate(start, end) });
            // A carroça não sobe paredão: ele pesa muito, e o trecho que cai nele não acha rota (falta rampa).
            int wall = Cart ? 1000 : 10 * TravelRules.LadderBlockWeight;
            while (open.Length > 0)
            {
                Open current = Pop(open);
                if (cost[current.Cell] != current.Cost) continue;
                if (current.Cell.Equals(end))
                {
                    for (int2 c = end; ; c = previous[c])
                    {
                        cells.Add(c);
                        if (c.Equals(start)) break;
                    }
                    for (int i = 0, j = cells.Length - 1; i < j; i++, j--)
                    {
                        int2 swap = cells[i];
                        cells[i] = cells[j];
                        cells[j] = swap;
                    }
                    return true;
                }
                int y = Height(ref surface, heights, current.Cell);
                for (int d = 0; d < 4; d++)
                {
                    int2 next = current.Cell + (d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1));
                    if (math.any(next < 0) || math.any(next >= size)) continue;
                    int h = Height(ref surface, heights, next);
                    if (h == CartSurface.Blocked || Wet(ref surface, current.Cell, next)) continue;
                    int rise = math.abs(h - y);
                    int step = current.Cost + 10 * WorldMap.CellSize + 3 * rise + (rise > TravelRules.CoarseWall ? rise * wall : 0);
                    if (cost.TryGetValue(next, out int known) && known <= step) continue;
                    cost[next] = step;
                    previous[next] = current.Cell;
                    Push(open, new Open { Cell = next, Cost = step, Score = step + Estimate(next, end) });
                }
            }
            return false;
        }

        static int Estimate(int2 a, int2 b) => 10 * WorldMap.CellSize * math.csum(math.abs(a - b));

        static void Push(NativeList<Open> heap, Open item)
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

        static Open Pop(NativeList<Open> heap)
        {
            Open best = heap[0];
            Open item = heap[heap.Length - 1];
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
