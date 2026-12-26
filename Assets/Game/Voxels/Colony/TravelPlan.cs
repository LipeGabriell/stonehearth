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
        /// <summary>Found (1/0), reason, cells expanded, the nearest cell reached (x, y, z), legs, coarse cells,
        /// and (EXTRA-2) the stretch that failed (its number + 1; 0: none) and the logs the route's new
        /// ladders take (counted here, off the main thread: read there it held the frame for long routes),
        /// and whether the route stops short of To (NearWithin).</summary>
        public NativeArray<int> Result;
        /// <summary>EXTRA-2: os pontos de passagem, em ordem (vazio: a rota livre, como sempre). O job procura
        /// chão de pé perto de cada um (RouteRules.SnapReach) e escreve de volta a célula achada.</summary>
        public NativeArray<int3> Via;
        /// <summary>EXTRA-2: um por trecho (Via.Length + 1, ou vazio): onde ele acaba na rota e, com
        /// <see cref="Stats"/>, o que tem (comprimento, tempo, chão, escada, o que falta).</summary>
        public NativeArray<RouteStretch> Stretches;
        /// <summary>EXTRA-2: a ficha do caminho pede os números de cada trecho e todos os trechos, mesmo
        /// depois de um que falha (o grupo que parte não pede: para no primeiro que falha).</summary>
        [MarshalAs(UnmanagedType.U1)] public bool Stats;

        public const int Found = 0, Reason = 1, Expanded = 2, NearestX = 3, NearestY = 4, NearestZ = 5, Legs = 6, Coarse = 7, FailedStretch = 8, Logs = 9, Short = 10, Size = 11;
        /// <summary>EXTRA-2: o motivo de um ponto sem chão de pé a até RouteRules.SnapReach.</summary>
        public const int NoGround = 1 << 12;

        public void Execute()
        {
            Run();
            if (Result[Found] == 0 || !Ladders || Cart) return;
            // As toras das escadas novas da rota inteira (TravelRules.LogsFor por escada, como TravelSystem.LadderBlocks).
            CartSurface surface = Surface;
            int logs = 0;
            for (int i = 0; i + 1 < Route.Length; i++)
            {
                int n = surface.LadderBlocks(Route[i], Route[i + 1]);
                if (n > 0) logs += TravelRules.LogsFor(n);
            }
            Result[Logs] = logs;
        }

        void Run()
        {
            for (int i = 0; i < Size; i++) Result[i] = 0;
            Route.Clear();
            CartSurface surface = Surface;
            using var leg = new NativeList<int3>(512, Allocator.Temp);
            if (Via.Length == 0)
            {
                // A rota livre, como sempre (o mesmo resultado, célula por célula).
                bool found = Plan(ref surface, From, To, leg, Route, out int legs, out int coarse);
                Result[Found] = found ? 1 : 0;
                Result[Legs] = legs;
                if (coarse > 0) Result[Coarse] = coarse;
                if (Stretches.Length > 0)
                {
                    RouteStretch s = Stretch(ref surface, Route, 0, found, From, To);
                    s.End = found ? Route.Length - 1 : -1;
                    Stretches[0] = s;
                }
                return;
            }
            // EXTRA-2: trecho por trecho, da saída ao ponto 1, do 1 ao 2, até o destino, emendados numa rota só.
            using var part = new NativeList<int3>(1024, Allocator.Temp);
            int3 here = From;
            int failed = 0, allLegs = 0;
            for (int k = 0; k <= Via.Length; k++)
            {
                int3 target = To;
                if (k < Via.Length)
                {
                    target = Snap(ref surface, Via[k]);
                    if (target.y != CartSurface.Blocked) Via[k] = target;
                }
                bool ok;
                int legs = 0;
                if (target.y == CartSurface.Blocked)
                {
                    ok = false;
                    Result[Reason] = NoGround;
                    Result[NearestX] = here.x;
                    Result[NearestY] = here.y;
                    Result[NearestZ] = here.z;
                    target = Via[k];
                    part.Clear();
                }
                else ok = Plan(ref surface, here, target, leg, part, out legs, out _);
                allLegs += legs;
                int start = math.max(0, Route.Length - 1);
                if (ok)
                {
                    for (int i = Route.Length == 0 ? 0 : 1; i < part.Length; i++) Route.Add(part[i]);
                }
                else if (failed == 0) failed = k + 1;
                if (k < Stretches.Length)
                {
                    RouteStretch s = Stats ? Stretch(ref surface, Route, start, ok, here, target) : default;
                    s.Found = (byte)(ok ? 1 : 0);
                    s.End = ok ? Route.Length - 1 : -1;
                    if (!ok)
                    {
                        s.Reason = Result[Reason];
                        s.Nearest = new int3(Result[NearestX], Result[NearestY], Result[NearestZ]);
                        if (Cart && s.Reason != NoGround) s.Gap = Gap(ref surface, s.Nearest, target);
                    }
                    Stretches[k] = s;
                }
                if (!ok && !Stats) break;
                if (!ok)
                {
                    // Para a ficha: os trechos seguintes ainda são medidos, do ponto em diante (a rota não vale).
                    if (Route.Length == 0 || !Route[Route.Length - 1].Equals(target)) { Route.Clear(); Route.Add(target); }
                }
                here = target;
            }
            if (failed > 0)
            {
                if (!Stats) Route.Clear();
                Result[Found] = 0;
                Result[FailedStretch] = failed;
                // A razão e o ponto mais perto ficam os do trecho que falhou (a CartBarrier fica nele).
                if (failed - 1 < Stretches.Length && Stats)
                {
                    RouteStretch f = Stretches[failed - 1];
                    Result[Reason] = f.Reason;
                    Result[NearestX] = f.Nearest.x;
                    Result[NearestY] = f.Nearest.y;
                    Result[NearestZ] = f.Nearest.z;
                }
                if (Stats) Route.Clear();
            }
            else Result[Found] = 1;
            Result[Legs] = allLegs;
        }

        /// <summary>Alvos do mapa grosso que uma carroça tenta antes da busca de ponta a ponta.</summary>
        const int CoarseMisses = 3;

        /// <summary>
        /// A rota de um ponto a outro, como sempre: até DirectBlocks uma busca só; mais longe, em dois
        /// níveis. Em <paramref name="into"/> (apagada antes). Falso quando não há.
        /// </summary>
        bool Plan(ref CartSurface surface, int3 from, int3 to, NativeList<int3> leg, NativeList<int3> into, out int legs, out int coarse)
        {
            into.Clear();
            legs = 0;
            coarse = 0;
            float straight = math.distance((float2)from.xz, (float2)to.xz);
            if (straight <= TravelRules.DirectBlocks)
            {
                bool direct = Leg(ref surface, from, to, leg) || Closest(ref surface, from, to, leg);
                if (direct) into.AddRange(leg.AsArray());
                legs = 1;
                Result[Legs] = legs;
                return direct;
            }
            using var cells = new NativeList<int2>(256, Allocator.Temp);
            using var heights = new NativeHashMap<int2, int>(4096, Allocator.Temp);
            if (!CoarseRoute(ref surface, from, to, heights, cells))
            {
                // No coarse way (no usable map, or none at all): one search, as before.
                bool direct = Leg(ref surface, from, to, leg) || Closest(ref surface, from, to, leg);
                if (direct) into.AddRange(leg.AsArray());
                legs = 1;
                Result[Legs] = legs;
                return direct;
            }
            coarse = cells.Length;
            int step = math.max(2, TravelRules.SegmentBlocks / WorldMap.CellSize);
            int3 here = from;
            into.Add(from);
            int at = 0;
            bool whole = !Cart; // de carroça: a busca de ponta a ponta, uma vez só
            while (!here.Equals(to))
            {
                int misses = 0;
                int aim = math.min(at + step, cells.Length - 1);
                bool done = false;
                // The aimed cell first, then the ones either side of it along the coarse route.
                // (Quem vale ir até perto não insiste: a busca inteira, abaixo, resolve de uma vez.)
                int tries = NearWithin > 0f && Via.Length == 0 ? math.min(TravelRules.NearLegTries, 2 * step) : 2 * step;
                for (int k = 0; k <= tries && !done; k++)
                {
                    int off = (k + 1) / 2 * ((k & 1) == 0 ? 1 : -1);
                    int c = aim + off;
                    if (c <= at || c >= cells.Length) continue;
                    int3 target = c == cells.Length - 1 ? to : Spot(ref surface, heights, cells[c]);
                    if (target.y == CartSurface.Blocked) continue;
                    if (!Leg(ref surface, here, target, leg))
                    {
                        // De carroça, o mapa grosso não vê a rampa nem a estrada de 3 de largura: ele mira pontos a que ela
                        // não chega, e cada um custa varrer tudo o que ela alcança (até 2 × step vezes: 25 s ou mais). Depois
                        // de uns poucos, uma busca só, de ponta a ponta: achou, é a rota; esgotou o que há, não há rota.
                        if (whole || ++misses < CoarseMisses) continue;
                        whole = true;
                        int before = Result[Expanded];
                        if (Leg(ref surface, from, to, leg))
                        {
                            into.Clear();
                            into.AddRange(leg.AsArray());
                            Result[Legs] = legs + 1;
                            return true;
                        }
                        if (Result[Expanded] - before >= TravelRules.WalkSearchBudget) continue;
                        Result[Legs] = legs;
                        into.Clear();
                        return false;
                    }
                    for (int i = 1; i < leg.Length; i++) into.Add(leg[i]);
                    here = target;
                    at = c;
                    legs++;
                    done = true;
                }
                if (!done && Closest(ref surface, from, to, leg))
                {
                    // Os trechos não fecham: a busca inteira, até o fim ou até onde a caminhada chega mais perto dele.
                    into.Clear();
                    into.AddRange(leg.AsArray());
                    legs = 1;
                    Result[Legs] = legs;
                    return true;
                }
                if (!done)
                {
                    if (!whole && Leg(ref surface, from, to, leg)) // poucos alvos: a de ponta a ponta ainda não foi feita
                    {
                        into.Clear();
                        into.AddRange(leg.AsArray());
                        Result[Legs] = legs + 1;
                        return true;
                    }
                    Result[Legs] = legs;
                    into.Clear();
                    return false;
                }
            }
            Result[Legs] = legs;
            return true;
        }

        /// <summary>EXTRA-2: chão de pé num ponto, ou o mais perto dele a até RouteRules.SnapReach (anel a
        /// anel; em cada coluna, a altura mais perto da do ponto, até RouteRules.SnapHeight acima ou abaixo).
        /// Blocked quando não há (água funda, penhasco, rocha).</summary>
        static int3 Snap(ref CartSurface surface, int3 at)
        {
            if (surface.StandableOnFoot(at)) return at;
            for (int r = 0; r <= RouteRules.SnapReach; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                for (int d = 0; d <= RouteRules.SnapHeight; d++)
                for (int s = 0; s < 2; s++)
                {
                    if (d == 0 && s == 1) continue;
                    int3 c = new int3(at.x + dx, at.y + (s == 0 ? -d : d), at.z + dz);
                    if (surface.StandableOnFoot(c)) return c;
                }
            }
            return new int3(at.x, CartSurface.Blocked, at.z);
        }

        /// <summary>EXTRA-2: os números de um trecho da rota (de start ao fim dela): blocos, segundos de
        /// carroça, passos em estrada, trilha e campo, vaus, degraus a abrir e a escada (blocos e toras).</summary>
        RouteStretch Stretch(ref CartSurface surface, NativeList<int3> route, int start, bool found, int3 from, int3 to)
        {
            var s = new RouteStretch { Found = (byte)(found ? 1 : 0), From = from, To = to };
            if (!found) return s;
            int last = route.Length - 1;
            for (int i = math.max(0, start); i < last; i++)
            {
                int3 a = route[i], b = route[i + 1];
                float length = Travel.StepLength(route[math.max(i - 1, 0)], a, b, route[math.min(i + 2, last)]);
                s.Blocks += length;
                ushort floor = surface.BlockOf(b - new int3(0, 1, 0));
                if (CartRules.IsRoad(floor)) s.Road++;
                else if (floor == BlockIds.Trail) s.Trail++;
                else s.Field++;
                if (Cart)
                {
                    int kind = surface.CartStep(a, b);
                    if (kind == CartSurface.CartOpen) s.Opens++;
                    if (kind == CartSurface.CartFord) s.Fords++;
                    if (kind == CartSurface.CartNone) kind = CartSurface.CartLevel;
                    s.Seconds += length * surface.CartSeconds(a, b, kind);
                }
                else
                {
                    if (surface.Wet(b)) s.Fords++;
                    int n = surface.LadderBlocks(a, b);
                    if (n > 0)
                    {
                        s.Ladder += n;
                        s.Logs += TravelRules.LogsFor(n);
                    }
                }
            }
            if (!Cart) s.Seconds = s.Blocks / VillagerRules.WalkSpeed;
            return s;
        }

        /// <summary>EXTRA-2: um trecho de carroça barrado por água funda: o vão de água a cruzar a partir
        /// do ponto mais perto, para o lado do fim do trecho (0: não é água, falta rampa).</summary>
        static int Gap(ref CartSurface surface, int3 nearest, int3 to)
        {
            int best = 0;
            for (int d = 0; d < 4; d++)
            {
                int2 dir = d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1);
                if (math.dot((float2)dir, (float2)(to.xz - nearest.xz)) < 0f) continue;
                int n = 0;
                for (int k = 1; k <= CartRules.BridgeSpan + 8; k++)
                {
                    int3 at = new int3(nearest.x + dir.x * k, nearest.y, nearest.z + dir.y * k);
                    bool deep = false;
                    for (int dy = -2; dy <= 1 && !deep; dy++)
                    {
                        int3 feet = at + new int3(0, dy, 0);
                        deep = surface.Wet(feet) && surface.Wet(feet + new int3(0, 1, 0));
                    }
                    if (!deep) break;
                    n++;
                }
                best = math.max(best, n);
            }
            return best;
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
        /// A busca que não deixa caminho para trás, para quem vai até onde der: a mancha a pé (degraus de
        /// MaxClimb, sem escada nova) cresce da saída por todas as colunas até o fim ou, sem caminho, até
        /// acabar, e vale a célula mais perto dele. Duas tabelas do tamanho do mundo no lugar de um mapa de
        /// células: a volta grande num mundo Grande cabe na memória e no tempo de um job.
        /// </summary>
        bool Closest(ref CartSurface surface, int3 from, int3 to, NativeList<int3> path)
        {
            if (NearWithin <= 0f || Cart || Via.Length > 0) return false;
            path.Clear();
            int2 size = surface.Config.WorldSizeInColumns * surface.Config.SubchunkSize.xz;
            int3 end = from;
            if (math.all(from.xz >= 0) && math.all(from.xz < size))
            {
                TerrainContext terrain = TerrainContext.For(surface.Config.Seed, surface.Map);
                using var ways = new NativeArray<byte>(size.x * size.y, Allocator.Temp); // de onde veio (1 a 4; 5: a saída)
                using var heights = new NativeArray<short>(size.x * size.y, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                using var queue = new NativeQueue<int2>(Allocator.Temp);
                var way = ways;
                var height = heights;
                var open = queue;
                way[from.x + from.z * size.x] = 5;
                height[from.x + from.z * size.x] = (short)from.y;
                open.Enqueue(from.xz);
                float best = math.distancesq((float3)from, (float3)to);
                int expanded = 0;
                while (!end.Equals(to) && open.TryDequeue(out int2 xz))
                {
                    expanded++;
                    int3 at = new int3(xz.x, height[xz.x + xz.y * size.x], xz.y);
                    TerrainColumn here = TerrainGenerator.Column(xz.x, xz.y, terrain);
                    for (int d = 0; d < 4; d++)
                    {
                        int2 side = xz + Side(d);
                        if (math.any(side < 0) || math.any(side >= size) || way[side.x + side.y * size.x] != 0) continue;
                        TerrainColumn there = TerrainGenerator.Column(side.x, side.y, terrain);
                        int y = surface.FootHeight(side, at.y, there);
                        int3 next = new int3(side.x, y, side.y);
                        if (y == CartSurface.Blocked || !surface.FootStep(at, next, here, there)) continue;
                        way[side.x + side.y * size.x] = (byte)(d + 1);
                        height[side.x + side.y * size.x] = (short)y;
                        open.Enqueue(side);
                        float left = math.distancesq((float3)next, (float3)to);
                        if (left >= best) continue;
                        best = left;
                        end = next;
                    }
                }
                Result[Expanded] += expanded;
                for (int3 c = end; !c.xz.Equals(from.xz);)
                {
                    path.Add(c);
                    int2 back = c.xz - Side(way[c.x + c.z * size.x] - 1);
                    c = new int3(back.x, height[back.x + back.y * size.x], back.y);
                }
            }
            path.Add(from);
            for (int i = 0, j = path.Length - 1; i < j; i++, j--) (path[i], path[j]) = (path[j], path[i]);
            if (math.distance((float3)end, (float3)to) > NearWithin) { path.Clear(); return false; }
            Result[Short] = end.Equals(to) ? 0 : 1;
            return true;
        }

        static int2 Side(int d) => d == 0 ? new int2(1, 0) : d == 1 ? new int2(-1, 0) : d == 2 ? new int2(0, 1) : new int2(0, -1);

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
        bool CoarseRoute(ref CartSurface surface, int3 from, int3 to, NativeHashMap<int2, int> heights, NativeList<int2> cells)
        {
            int2 size = surface.Map.Size;
            if (math.any(size <= 0)) return false;
            int2 start = math.clamp(WorldMap.CellOf(from.xz), 0, size - 1), end = math.clamp(WorldMap.CellOf(to.xz), 0, size - 1);
            heights.TryAdd(start, from.y);
            heights.TryAdd(end, to.y);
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
