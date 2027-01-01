using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Low-resolution map of the whole finite world, computed once per world from its seed and
    /// size, before any subchunk is generated. It holds the macro height after hydraulic and
    /// hillslope erosion, where every cell drains and how much water flows through it. Rivers,
    /// the sea and the terraces are all read from it, so they agree everywhere.
    ///
    /// Pipeline (BuildWorldMapJob):
    /// 1. Macro height from noise, lowered toward the coast the seed picks (one world edge), so
    ///    that edge becomes sea and the land tilts gently toward it.
    /// 2. Repeated: priority-flood from the sea (fills pits, so all land drains to the sea, and
    ///    gives each cell a downstream neighbour); flow accumulation; stream-power erosion (cuts
    ///    more where more water flows, carving valleys); hillslope diffusion (softens crests and
    ///    peaks, the "wind" part).
    /// 3. A last flood and accumulation, so heights strictly fall downstream and every river runs
    ///    downhill to the sea.
    /// </summary>
    public struct WorldMap : IDisposable
    {
        /// <summary>Voxels per map cell, on each horizontal axis.</summary>
        public const int CellSize = 8;

        /// <summary>Height of the shore: terrace level -1. Sea water stops one voxel below it.</summary>
        public const int SeaLevel = -13;
        public const int SeaWaterTop = SeaLevel - 1;

        /// <summary>Drainage area, in map cells, from which a stream becomes a river: generator 15
        /// (only the big rivers of the lowlands) and from 16 on (streams born up in the hills).</summary>
        public const float RiverMinFlow = 48f;

        [ReadOnly] public NativeArray<float> Height;
        [ReadOnly] public NativeArray<float> Flow;
        [ReadOnly] public NativeArray<int> Downstream;
        /// <summary>From generator 16: the terrace level index a river runs at where it enters each
        /// cell's segment (In), where it leaves it (Out, lower after a waterfall), and how far along
        /// the segment (0..1) the ground drops from one to the other (above 1: no drop). Rivers
        /// follow the terraces they cross: never uphill, and stepping down exactly at the cliffs.</summary>
        [ReadOnly] public NativeArray<int> RiverIn;
        [ReadOnly] public NativeArray<int> RiverOut;
        [ReadOnly] public NativeArray<float> RiverDrop;
        /// <summary>Generator 17: how far each cell's centre is from the nearest river channel's
        /// edge, in voxels (255 and beyond: far). Coarse, for what is rolled without looking at the
        /// ground (how thick the riverside woods grow).</summary>
        [ReadOnly] public NativeArray<byte> RiverNear;
        /// <summary>The lakes (TerrainGenerator.LakeShape cuts them), and for each cell the lake
        /// whose water or shore may reach it (-1: none).</summary>
        [ReadOnly] public NativeArray<Lake> Lakes;
        [ReadOnly] public NativeArray<short> LakeAt;
        /// <summary>The natural relief's underground (Karst): its caverns, the tunnels between
        /// them and out to the hillsides, the river arms that fall into the skylit ones; and for
        /// each map cell the features that may reach it (id: caverns, then tunnels, then sinks).</summary>
        [ReadOnly] public NativeArray<Cavern> Caverns;
        [ReadOnly] public NativeArray<CaveTunnel> Tunnels;
        [ReadOnly] public NativeArray<Sinkhole> Sinks;
        [ReadOnly] public NativeParallelMultiHashMap<int, int> KarstAt;
        /// <summary>H4-1: a camada profunda (DeepKarst): salões, fendas e túneis entre eles; para cada
        /// célula do mapa o que pode alcançá-la (salões, depois túneis); os blocos fixos dela
        /// (cristal, cogumelo luminoso, ninho, ruína) e as colunas que têm algum.</summary>
        [ReadOnly] public NativeArray<DeepHall> DeepHalls;
        [ReadOnly] public NativeArray<DeepTunnel> DeepTunnels;
        [ReadOnly] public NativeParallelMultiHashMap<int, int> DeepAt;
        [ReadOnly] public NativeHashMap<int3, ushort> DeepProps;
        [ReadOnly] public NativeHashSet<int2> DeepPropColumns;
        /// <summary>H4-3: o maciço gelado (veios de cristal glacial, toca, mesa do troll, flores-da-neve).</summary>
        public MassifSite Massif;
        /// <summary>H4-6: o vulcão (cone, cratera, túneis, ninho, cristais, fumarolas).</summary>
        public VolcanoSite Volcano;
        public int2 Size;
        /// <summary>Which world edge is the coast: 0 = -x, 1 = +x, 2 = -z, 3 = +z.</summary>
        public int CoastSide;
        /// <summary>The terrain generator version this map was made for.</summary>
        public int Version;
        /// <summary>How the land is shaped (<see cref="TerrainStyles"/>).</summary>
        public byte Style;
        /// <summary>Drainage area from which a stream is a river, for this map's version.</summary>
        public float MinRiverFlow;
        /// <summary>The world plan's places (BASE-4); empty in a test world, which has none.</summary>
        [ReadOnly] public NativeArray<PlanPlace> Plan;
        /// <summary>How many times the plan was laid (1 when the first passed its check), the
        /// checks the kept one failed (WorldPlan.Fail*; 0 when it passed) and where its first
        /// sector starts (radians).</summary>
        public int PlanAttempts, PlanFailures;
        /// <summary>Every try failed, and the best one was mended (WorldPlanRules.MaxAttempts).</summary>
        public bool PlanMended;
        public float PlanSectorAngle;
        /// <summary>H4-5: a floresta ancestral (AncientGrove): o lugar, o círculo de pedras e as árvores
        /// ancestrais, a árvore-mãe primeiro. Vazia num mundo sem floresta.</summary>
        public ForestSite Forest;
        [ReadOnly] public NativeArray<AncientTree> AncientTrees;
        /// <summary>H4-4: o pântano (coração, raízes, palafitas) e o estado da mancha que o gerador lê
        /// (SwampSystem o atualiza no jogo). Vazio num mundo sem pântano.</summary>
        public SwampSite Swamp;
        /// <summary>A geração nova: o mundo pronto bloco a bloco (vazio nos outros relevos).</summary>
        [ReadOnly] public Geo.GeoBlocks Blocks;
        /// <summary>Por onde o rio passa em cada célula de rio dela (vazio nos outros relevos: o ponto é sorteado).</summary>
        [ReadOnly] public NativeArray<float2> RiverAt;
        /// <summary>O sorteio das cavernas (0: o primeiro): quando falta alguma, só elas são sorteadas de novo, no mesmo relevo.</summary>
        public uint CaveDraw;
        /// <summary>A planta de causas dela (o vento, as cadeias, o berço).</summary>
        public Geo.GeoPlan GeoPlan;

        public bool HasPlan => Plan.IsCreated && Plan.Length > 0;

        /// <summary>Width of the coastal strip that sinks into the sea, for the world's side along the coast.</summary>
        public static float CoastBand(float span) => math.max(160f, span * 0.22f);
        /// <summary>How far the shoreline wanders in and out of a straight line.</summary>
        public const float ShoreWobble = 60f;

        public bool IsCreated => Height.IsCreated;

        public int Index(int2 cell) => cell.x + cell.y * Size.x;
        public int2 CellOfIndex(int i) => new int2(i % Size.x, i / Size.x);
        public bool InBounds(int2 cell) => math.all(cell >= 0) && math.all(cell < Size);
        public static int2 CellOf(float2 p) => (int2)math.floor(p / CellSize);
        public static float2 CellCentre(int2 cell) => ((float2)cell + 0.5f) * CellSize;

        float HeightOfCell(int2 cell) => Height[Index(math.clamp(cell, 0, Size - 1))];

        /// <summary>Eroded macro height at a point, interpolated between cell centres; clamped at the world edge.</summary>
        public float HeightAt(float2 p)
        {
            float2 g = p / CellSize - 0.5f;
            var c = (int2)math.floor(g);
            float2 f = g - c;
            float a = math.lerp(HeightOfCell(c), HeightOfCell(c + new int2(1, 0)), f.x);
            float b = math.lerp(HeightOfCell(c + new int2(0, 1)), HeightOfCell(c + new int2(1, 1)), f.x);
            return math.lerp(a, b, f.y);
        }

        public bool IsSea(int i) => Height[i] < SeaLevel;

        /// <summary>A coluna é de mar: a célula dela é, ou (na geração nova) a própria coluna.</summary>
        public bool IsSeaAt(int2 column)
        {
            if (Blocks.Made)
            {
                if (math.any(column < 0) || math.any(column >= Blocks.Side)) return false;
                int i = Blocks.Index(column);
                return Blocks.Water[i] == SeaWaterTop && Blocks.Ground[i] < SeaLevel - 1;
            }
            int2 cell = CellOf(column);
            return InBounds(cell) && IsSea(Index(cell));
        }

        public bool IsRiver(int i) => Flow[i] >= MinRiverFlow && !IsSea(i) && Downstream[i] >= 0;

        /// <summary>River half width in voxels, growing with the water it carries.</summary>
        public float RiverHalfWidth(int i) => math.clamp(1f + 0.09f * math.sqrt(Flow[i]), 1.5f, 7f);

        public static WorldMap Create(ulong seed, int2 worldSizeInVoxels, Allocator allocator) =>
            Create(seed, worldSizeInVoxels, allocator, TerrainGenerator.CurrentVersion);

        public static WorldMap Create(ulong seed, int2 worldSizeInVoxels, Allocator allocator, int version, byte style = TerrainStyles.Terraces) =>
            Create(seed, worldSizeInVoxels, allocator, version, style, false);

        /// <summary>Only the plan and the eroded relief and drainage, checked (no river levels,
        /// lakes or caves: those arrays stay empty): for testing many plans quickly.</summary>
        public static WorldMap CreateRelief(ulong seed, int2 worldSizeInVoxels, Allocator allocator) =>
            Create(seed, worldSizeInVoxels, allocator, TerrainGenerator.CurrentVersion, TerrainStyles.Natural, true);

        static WorldMap Create(ulong seed, int2 worldSizeInVoxels, Allocator allocator, int version, byte style, bool reliefOnly)
        {
            var made = new WorldMap[1];
            IEnumerator<string> steps = Steps(seed, worldSizeInVoxels, allocator, version, style, reliefOnly, made);
            while (steps.MoveNext()) { }
            return made[0];
        }

        const uint MostCaveDraws = 12;

        /// <summary>The stages of making a world map, in order (BASE-4: for the creation's progress).</summary>
        public static readonly string[] Stages = { "planta", "relevo", "rios", "cavernas" };

        /// <summary>
        /// Make a world map a stage at a time: each step yields the index into <see cref="Stages"/>
        /// of the stage about to run (the caller may show it and wait a frame); the finished map
        /// is put in into[0] at the end. The same map as <see cref="Create(ulong, int2, Allocator, int, byte)"/>.
        /// </summary>
        public static IEnumerator<int> CreateInSteps(ulong seed, int2 worldSizeInVoxels, Allocator allocator, int version, byte style, WorldMap[] into)
        {
            IEnumerator<string> steps = Steps(seed, worldSizeInVoxels, allocator, version, style, false, into);
            while (steps.MoveNext()) yield return System.Array.IndexOf(Stages, steps.Current);
        }

        static IEnumerator<string> Steps(ulong seed, int2 worldSizeInVoxels, Allocator allocator, int version, byte style, bool reliefOnly, WorldMap[] into)
        {
            var times = new WorldMapTimes();
            int2 size = math.max(new int2(4), worldSizeInVoxels / CellSize);
            int n = size.x * size.y;
            var map = new WorldMap
            {
                Height = new NativeArray<float>(n, allocator),
                Flow = new NativeArray<float>(n, allocator),
                Downstream = new NativeArray<int>(n, allocator),
                RiverIn = new NativeArray<int>(n, allocator),
                RiverOut = new NativeArray<int>(n, allocator),
                RiverDrop = new NativeArray<float>(n, allocator),
                RiverNear = new NativeArray<byte>(n, allocator),
                Size = size,
                CoastSide = PickCoastSide(seed),
                Version = version,
                Style = style,
                MinRiverFlow = RiverMinFlow,
            };
            float2 seedOffset = TerrainGenerator.SeedOffset(seed);
            map.Blocks = new Geo.GeoBlocks(0, allocator);
            map.RiverAt = new NativeArray<float2>(style == TerrainStyles.Geo ? n : 0, allocator);
            if (style == TerrainStyles.Geo && WorldSizes.OfVoxels(worldSizeInVoxels) != WorldSize.Test)
            {
                // Sorteia de novo, a partir de onde parou, enquanto a tabela de garantias não fecha; se nenhum serve, o melhor.
                WorldSize whole = WorldSizes.OfVoxels(worldSizeInVoxels);
                int draft = 1, kept = 1, fewest = int.MaxValue;
                for (bool last = false; ;)
                {
                    yield return Stages[1];
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    map.Blocks.Dispose();
                    int made = Geo.GeoBridge.Fill(ref map, seed, draft, allocator, out int lacks);
                    times.Erosion += clock.Elapsed.TotalMilliseconds;
                    yield return Stages[3];
                    int caves = 0, rest = 0;
                    for (map.CaveDraw = 0; ; map.CaveDraw++)
                    {
                        Contents(ref map, seedOffset, allocator, ref times);
                        if (map.CaveDraw == 0) Geo.GeoBridge.Trails(ref map);
                        clock.Restart();
                        caves = rest = 0;
                        foreach (WorldGuarantees.Line line in WorldGuarantees.Missing(WorldGuarantees.Measure(map, seedOffset), whole))
                            if (line.Goal == WorldGoal.Caves || line.Need == WorldNeed.Caverns) caves++;
                            else rest++;
                        times.Guarantees += clock.Elapsed.TotalMilliseconds;
                        if (caves == 0 || rest + lacks > 0 || map.CaveDraw == MostCaveDraws) break;
                        map.DisposeContents(keepLakes: true);
                    }
                    clock.Restart();
                    lacks += caves + rest + Geo.GeoBridge.Unreached(map) + (Geo.GeoBridge.Stranded(map) > 0 ? 1 : 0) + (Geo.GeoBridge.CampSpots(map, out _) < Geo.GeoBridge.CampLeast ? 1 : 0);
                    times.Guarantees += clock.Elapsed.TotalMilliseconds;
                    map.PlanFailures = lacks > 0 ? WorldPlan.FailGuarantee : 0;
                    if (lacks == 0 || last) break;
                    if (lacks < fewest) { fewest = lacks; kept = made; }
                    last = made >= Geo.GeoDraft.Most;
                    if (last && kept == made) break;
                    draft = last ? kept : made + 1;
                    map.DisposeContents();
                }
                Finish(ref map, ref times, into);
                yield break;
            }

            // The plan (the three world sizes only), laid again with a sub-seed while its check fails.
            // The finished world is then counted against the table of guarantees (WorldGuarantees):
            // anything missing is a failed try too. When every try fails, the best one is made once
            // more and mended (Mend): a world is never handed over with a place or a goal missing.
            WorldSize planned = WorldSizes.OfVoxels(worldSizeInVoxels);
            bool counted = planned != WorldSize.Test && !reliefOnly && TerrainStyles.UsesNaturalLevels(style);
            int tries = planned == WorldSize.Test ? 1 : WorldPlanRules.MaxAttempts;
            int best = 0, bestScore = int.MaxValue;
            yield return Stages[0];
            for (int attempt = 0; ; attempt++)
            {
                bool mend = attempt == tries;
                yield return Stages[1];
                int failures = Relief(ref map, seed, seedOffset, planned, mend ? best : attempt, mend, allocator, ref times);
                map.PlanAttempts = attempt + 1;
                map.PlanMended = mend;
                int missing = 0;
                bool made = !reliefOnly && (failures == 0 || mend || planned == WorldSize.Test);
                if (made)
                {
                    yield return Stages[2];
                    Rivers(ref map, seedOffset, allocator, ref times);
                    yield return Stages[3];
                    Contents(ref map, seedOffset, allocator, ref times);
                    if (counted)
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        missing = WorldGuarantees.Missing(WorldGuarantees.Measure(map, seedOffset), planned).Count;
                        times.Guarantees += clock.Elapsed.TotalMilliseconds;
                        if (missing > 0) failures |= WorldPlan.FailGuarantee;
                    }
                }
                if (planned != WorldSize.Test && !mend && attempt < WorldPlanTest.FailTries) failures |= WorldPlan.FailLayout;
                map.PlanFailures = planned == WorldSize.Test ? 0 : failures;
                if (map.PlanFailures == 0 || mend || planned == WorldSize.Test) break;
                // The best try: first one that got as far as being counted, then the fewest failures.
                int score = (made ? 0 : 1000) + math.countbits(failures) * 100 + missing;
                if (score < bestScore) { bestScore = score; best = attempt; }
                if (made) map.DisposeContents();
            }
            Finish(ref map, ref times, into);
        }

        /// <summary>The levels the rivers run at and the lakes, on the finished relief.</summary>
        static void Rivers(ref WorldMap map, float2 seedOffset, Allocator allocator, ref WorldMapTimes times)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            new BuildRiverLevelsJob
            {
                Height = map.Height,
                Flow = map.Flow,
                Downstream = map.Downstream,
                Size = map.Size,
                CoastSide = map.CoastSide,
                SeedOffset = seedOffset,
                Version = map.Version,
                Style = map.Style,
                MinRiverFlow = map.MinRiverFlow,
                In = map.RiverIn,
                Out = map.RiverOut,
                Drop = map.RiverDrop,
                Near = map.RiverNear,
            }.Schedule().Complete();
            times.Rivers += clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            // The lakes, on the finished map (they keep away from its rivers).
            var lakes = new NativeList<Lake>(16, Allocator.TempJob);
            map.LakeAt = new NativeArray<short>(map.Height.Length, allocator);
            new PlaceLakesJob
            {
                Height = map.Height, Flow = map.Flow, Downstream = map.Downstream, RiverNear = map.RiverNear,
                RiverIn = map.RiverIn, RiverOut = map.RiverOut, RiverDrop = map.RiverDrop,
                Size = map.Size, CoastSide = map.CoastSide, SeedOffset = seedOffset, Version = map.Version, Style = map.Style, MinRiverFlow = map.MinRiverFlow,
                Lakes = lakes, LakeAt = map.LakeAt,
            }.Schedule().Complete();
            map.Lakes = new NativeArray<Lake>(lakes.AsArray(), allocator);
            lakes.Dispose();
            times.Lakes += clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>The caves and what the special places hold, on the finished ground.</summary>
        static void Contents(ref WorldMap map, float2 seedOffset, Allocator allocator, ref WorldMapTimes times)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Karst.Build(ref map, seedOffset, allocator);
            times.Caves += clock.Elapsed.TotalMilliseconds;
            // H4-5: a floresta ancestral, no chão já feito.
            clock.Restart();
            AncientGrove.Build(ref map, seedOffset, allocator);
            // H4-4: o pântano (o coração, as raízes e as palafitas), também no chão já feito.
            SwampGen.Build(ref map, seedOffset);
            times.Forest += clock.Elapsed.TotalMilliseconds;
        }

        static void Finish(ref WorldMap map, ref WorldMapTimes times, WorldMap[] into)
        {
            times.Total = times.Plan + times.Erosion + times.Check + times.Rivers + times.Lakes + times.Caves + times.Forest + times.Guarantees;
            times.Attempts = map.PlanAttempts;
            WorldMapTimes.Last = times;
            into[0] = map;
        }

        /// <summary>One try of the relief: the plan of this attempt (none in a test world), the
        /// eroded height and drainage pushed by it, and the plan's check. With `mend`, whatever the
        /// erosion left out of place is put right after it. Returns the checks that failed (0: it
        /// passed, or there is no plan).</summary>
        static int Relief(ref WorldMap map, ulong seed, float2 seedOffset, WorldSize planned, int attempt, bool mend, Allocator allocator, ref WorldMapTimes times)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (map.Plan.IsCreated) map.Plan.Dispose();
            int failures = 0;
            if (planned == WorldSize.Test)
                map.Plan = new NativeArray<PlanPlace>(0, allocator);
            else
            {
                // Só a planta, que é barata: outra subsemente enquanto algum lugar não couber.
                WorldPlan.Layout layout = null;
                for (int sub = 0; sub < WorldPlanRules.LayTries && (layout == null || !layout.Fitted); sub++)
                    layout = WorldPlan.Lay(seed, planned, attempt + sub * (WorldPlanRules.MaxAttempts + 1), map.CoastSide, map.Size * CellSize);
                map.Plan = new NativeArray<PlanPlace>(layout.Places, allocator);
                map.PlanSectorAngle = layout.SectorAngle;
                if (!layout.Fitted) failures |= WorldPlan.FailLayout;
            }
            times.Plan += clock.Elapsed.TotalMilliseconds;
            double mark = clock.Elapsed.TotalMilliseconds;

            JobHandle built = new BuildWorldMapJob
            {
                Size = map.Size,
                SeedOffset = seedOffset,
                CoastSide = map.CoastSide,
                Plan = map.Plan,
                Mend = mend,
                NoPush = planned != WorldSize.Test && WorldPlanTest.NoPush,
                Height = map.Height,
                Flow = map.Flow,
                Downstream = map.Downstream,
            }.Schedule();
            if (map.Version >= 20)
            {
                // Generator 20: rivers are born up in the hills; streams that would rise on the
                // flats (and look like a river splitting) stay dry.
                built = new PruneLowlandSourcesJob
                {
                    Height = map.Height,
                    Flow = map.Flow,
                    Downstream = map.Downstream,
                    MinRiverFlow = map.MinRiverFlow,
                }.Schedule(built);
            }
            if (mend) built = new MendRiverJob { Height = map.Height, Flow = map.Flow, Downstream = map.Downstream, Plan = map.Plan, Size = map.Size, MinRiverFlow = map.MinRiverFlow }.Schedule(built);
            built.Complete();
            times.Erosion += clock.Elapsed.TotalMilliseconds - mark;
            if (planned == WorldSize.Test) return 0;

            mark = clock.Elapsed.TotalMilliseconds;
            using var result = new NativeArray<int>(1, Allocator.TempJob);
            new CheckPlanJob
            {
                Height = map.Height, Flow = map.Flow, Downstream = map.Downstream, Plan = map.Plan,
                Size = map.Size, MinRiverFlow = map.MinRiverFlow, Result = result,
            }.Schedule().Complete();
            failures |= result[0];
            times.Check += clock.Elapsed.TotalMilliseconds - mark;
            return failures;
        }

        /// <summary>Generator 17: how close a point is to a river, 1 at a channel's edge down to 0
        /// RiparianWidth away (from RiverNear, interpolated between cell centres); 0 on older maps.</summary>
        public float RiparianAt(float2 p)
        {
            if (RiverNear.Length == 0) return 0f;
            float2 g = p / CellSize - 0.5f;
            var c = (int2)math.floor(g);
            float2 f = g - c;
            int2 hi = Size - 1;
            float n00 = RiverNear[Index(math.clamp(c, 0, hi))], n10 = RiverNear[Index(math.clamp(c + new int2(1, 0), 0, hi))];
            float n01 = RiverNear[Index(math.clamp(c + new int2(0, 1), 0, hi))], n11 = RiverNear[Index(math.clamp(c + new int2(1, 1), 0, hi))];
            float d = math.lerp(math.lerp(n00, n10, f.x), math.lerp(n01, n11, f.x), f.y);
            return math.saturate(1f - d / TerrainGenerator.RiparianWidth);
        }

        /// <summary>The terrace level index a river runs at, at a point along cell i's segment
        /// (t = 0 at its RiverPoint, 1 at its downstream cell's), given the terrace index of the
        /// ground there: the entry level, then right at the drop the ground's own level (so the
        /// waterfall's edge is the cliff's edge, even where the river crosses it at a slant),
        /// then the exit level.</summary>
        public int RiverLevelIndex(int i, float t, float lengthInVoxels, int groundIndex)
        {
            float drop = RiverDrop[i];
            if (drop > 1f) return RiverIn[i];
            // One clean line across the river where it drops; past it everything is at the lower
            // level, cut back into the upper ground (the notch the waterfall sits in).
            return t < drop ? RiverIn[i] : RiverOut[i];
        }

        /// <summary>One of the four world edges, from the seed (SplitMix64, so every seed bit matters).</summary>
        static int PickCoastSide(ulong seed)
        {
            ulong x = seed + 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            x ^= x >> 31;
            return (int)(x >> 62);
        }

        public void Dispose()
        {
            DisposeContents();
            if (Height.IsCreated) Height.Dispose();
            if (Flow.IsCreated) Flow.Dispose();
            if (Downstream.IsCreated) Downstream.Dispose();
            if (RiverIn.IsCreated) RiverIn.Dispose();
            if (RiverOut.IsCreated) RiverOut.Dispose();
            if (RiverDrop.IsCreated) RiverDrop.Dispose();
            if (RiverNear.IsCreated) RiverNear.Dispose();
            if (Plan.IsCreated) Plan.Dispose();
            Blocks.Dispose();
            if (RiverAt.IsCreated) RiverAt.Dispose();
        }

        /// <summary>Throw away what Rivers and Contents made (a try that failed its count), so
        /// another can be made on the same map.</summary>
        void DisposeContents(bool keepLakes = false)
        {
            if (!keepLakes)
            {
                if (Lakes.IsCreated) Lakes.Dispose();
                if (LakeAt.IsCreated) LakeAt.Dispose();
                Lakes = default;
                LakeAt = default;
            }
            if (Caverns.IsCreated) Caverns.Dispose();
            if (Tunnels.IsCreated) Tunnels.Dispose();
            if (Sinks.IsCreated) Sinks.Dispose();
            if (KarstAt.IsCreated) KarstAt.Dispose();
            if (DeepHalls.IsCreated) DeepHalls.Dispose();
            if (DeepTunnels.IsCreated) DeepTunnels.Dispose();
            if (DeepAt.IsCreated) DeepAt.Dispose();
            if (DeepProps.IsCreated) DeepProps.Dispose();
            if (DeepPropColumns.IsCreated) DeepPropColumns.Dispose();
            if (AncientTrees.IsCreated) AncientTrees.Dispose();
            Caverns = default;
            Tunnels = default;
            Sinks = default;
            KarstAt = default;
            DeepHalls = default;
            DeepTunnels = default;
            DeepAt = default;
            DeepProps = default;
            DeepPropColumns = default;
            AncientTrees = default;
            Massif = default;
            Volcano = default;
            Forest = default;
            Swamp = default;
        }
    }

    /// <summary>How long the last world map took to make, by stage (milliseconds), and how many
    /// times its plan was laid: what the creation's progress and the timing tests read.</summary>
    public struct WorldMapTimes
    {
        public double Plan, Erosion, Check, Rivers, Lakes, Caves, Forest, Guarantees, Total;
        public int Attempts;

        public static WorldMapTimes Last;

        public override string ToString() =>
            $"total {Total:F0} ms: plan {Plan:F0}, relief and erosion {Erosion:F0}, check {Check:F0}, rivers {Rivers:F0}, lakes {Lakes:F0}, caves {Caves:F0}, forest {Forest:F0}, guarantees {Guarantees:F0}; {Attempts} attempt(s)";
    }

    /// <summary>
    /// A lake: still water standing a voxel below the ground of one terrace level, its shore a
    /// wobbly circle (TerrainGenerator.LakeEdge), wading-shallow at the edge, deeper in the middle.
    /// </summary>
    public struct Lake
    {
        public float2 Centre;
        public float Radius;
        /// <summary>Height of the ground round it (a terrace level).</summary>
        public int Level;
    }

    /// <summary>
    /// Where the lakes are: one perhaps in each LakeGrid square, at a random spot and size, kept
    /// only where it fits (TerrainGenerator.LakeFits: flat ground of one level all round, no
    /// lower ground it could spill onto, no river or sea near), and marked on the cells its water
    /// and shore reach.
    /// </summary>
    [BurstCompile]
    struct PlaceLakesJob : IJob
    {
        [ReadOnly] public NativeArray<float> Height;
        [ReadOnly] public NativeArray<float> Flow;
        [ReadOnly] public NativeArray<int> Downstream;
        [ReadOnly] public NativeArray<byte> RiverNear;
        [ReadOnly] public NativeArray<int> RiverIn;
        [ReadOnly] public NativeArray<int> RiverOut;
        [ReadOnly] public NativeArray<float> RiverDrop;
        public int2 Size;
        public int CoastSide;
        public float2 SeedOffset;
        public int Version;
        public byte Style;
        public float MinRiverFlow;
        public NativeList<Lake> Lakes;
        public NativeArray<short> LakeAt;

        public void Execute()
        {
            var map = new WorldMap
            {
                Height = Height, Flow = Flow, Downstream = Downstream, RiverNear = RiverNear, Size = Size,
                RiverIn = RiverIn, RiverOut = RiverOut, RiverDrop = RiverDrop,
                CoastSide = CoastSide, Version = Version, Style = Style, MinRiverFlow = MinRiverFlow,
            };
            var ctx = new TerrainContext { SeedOffset = SeedOffset, Map = map };
            for (int i = 0; i < LakeAt.Length; i++) LakeAt[i] = -1;

            // Generator 20: a spring pool where a river is born, if the ground there is flat enough
            // for one (the river flows out of it).
            if (Version >= 20)
            {
                var fed = new NativeArray<bool>(Height.Length, Allocator.Temp);
                for (int i = 0; i < Height.Length; i++)
                    if (map.IsRiver(i)) fed[Downstream[i]] = true;
                for (int i = 0; i < Height.Length; i++)
                {
                    if (!map.IsRiver(i) || fed[i]) continue;
                    TerrainGenerator.RiverSegment(map, i, SeedOffset, out float2 source, out _);
                    for (float radius = TerrainGenerator.LakeMinRadius + 1f; radius >= TerrainGenerator.LakeMinRadius; radius -= 0.5f)
                    {
                        if (!TerrainGenerator.RiverLakeFits(source, radius, RiverIn[i], ctx, out int level)) continue;
                        TryAdd(map, source, radius, level);
                        break;
                    }
                }
                fed.Dispose();
            }

            // Lakes on the rivers first: where a river runs level across a wide flat it opens into
            // a lake, flowing in at one end and out at the other (at the lake's own level, so the
            // water is one). Bigger rivers make bigger lakes; down a stair of levels they string out.
            uint riverSalt = math.hash(math.asuint(SeedOffset)) ^ 0x52495645u;
            for (int i = 0; i < Height.Length; i++)
            {
                if (!map.IsRiver(i) || RiverDrop[i] <= 1f || RiverIn[i] != RiverOut[i]) continue; // not on a fall
                int down = Downstream[i];
                if (down < 0 || map.IsSea(down)) continue;
                uint h = math.hash(new uint2((uint)i, riverSalt));
                if ((h & 0xFFFF) / 65536f >= TerrainGenerator.RiverLakeChance) continue;
                TerrainGenerator.RiverSegment(map, i, SeedOffset, out float2 a, out float2 b);
                float2 centre = (a + b) * 0.5f;
                float size = math.clamp(7f + math.sqrt(Flow[i]) * 0.3f, 7f, 15f) * (0.85f + 0.3f * ((h >> 16) & 0xFF) / 255f);
                for (float radius = size; radius >= TerrainGenerator.LakeMinRadius + 1f; radius *= 0.8f)
                {
                    if (!TerrainGenerator.RiverLakeFits(centre, radius, RiverIn[i], ctx, out int level)) continue;
                    TryAdd(map, centre, radius, level);
                    break;
                }
            }
            int2 squares = Size * WorldMap.CellSize / TerrainGenerator.LakeGrid;
            uint salt = math.hash(math.asuint(SeedOffset)) ^ 0x4C414B45u;
            for (int sz = 0; sz < squares.y; sz++)
            for (int sx = 0; sx < squares.x; sx++)
            {
                var random = Unity.Mathematics.Random.CreateFromIndex(math.hash(new uint3((uint)sx, (uint)sz, salt)));
                if (random.NextFloat() >= TerrainGenerator.LakeChance) continue;
                // A few spots and sizes in the square, smaller each time, until one fits.
                float radius = 0f;
                float2 centre = default;
                int level = 0;
                bool fits = false;
                for (int t = 0; t < TerrainGenerator.LakeTries && !fits; t++)
                {
                    radius = math.max(TerrainGenerator.LakeMinRadius,
                        random.NextFloat(TerrainGenerator.LakeMinRadius, TerrainGenerator.LakeMaxRadius) * (1f - t * 0.07f));
                    centre = (new float2(sx, sz) + random.NextFloat2(new float2(0.15f), new float2(0.85f))) * TerrainGenerator.LakeGrid;
                    fits = TerrainGenerator.LakeFits(centre, radius, ctx, out level);
                }
                if (!fits) continue;
                TryAdd(map, centre, radius, level);
            }
        }

        /// <summary>A lake, if none is near enough to share a cell with it; marked on the cells
        /// its water and shore reach.</summary>
        bool TryAdd(in WorldMap map, float2 centre, float radius, int level)
        {
            float reach = TerrainGenerator.LakeReach(radius);
            int2 lo = math.max(WorldMap.CellOf(centre - reach), 0), hi = math.min(WorldMap.CellOf(centre + reach), Size - 1);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
                if (LakeAt[map.Index(new int2(x, z))] >= 0) return false; // too close to another
            short id = (short)Lakes.Length;
            Lakes.Add(new Lake { Centre = centre, Radius = radius, Level = level });
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
                LakeAt[map.Index(new int2(x, z))] = id;
            return true;
        }
    }

    /// <summary>
    /// Generator 20: a river must be born up in the hills. River cells are walked from the highest
    /// down (heights strictly fall downstream); each carries the height of the highest source that
    /// feeds it. A stream whose sources all rise below the hills (the lower of MountainBase and
    /// the land's 70th height percentile) is not a river: its flow is set just under the river
    /// threshold, so it never starts out of a flat and joins another as if the river split.
    /// </summary>
    [BurstCompile]
    struct PruneLowlandSourcesJob : IJob
    {
        [ReadOnly] public NativeArray<float> Height;
        [ReadOnly] public NativeArray<int> Downstream;
        public NativeArray<float> Flow;
        public float MinRiverFlow;

        struct HighestFirst : IComparer<int>
        {
            public NativeArray<float> Height;
            public int Compare(int a, int b) => Height[b].CompareTo(Height[a]);
        }

        bool River(int i) => Flow[i] >= MinRiverFlow && Height[i] >= WorldMap.SeaLevel && Downstream[i] >= 0;

        public void Execute()
        {
            int n = Height.Length;
            var land = new NativeList<float>(n, Allocator.Temp);
            for (int i = 0; i < n; i++)
                if (Height[i] >= WorldMap.SeaLevel) land.Add(Height[i]);
            if (land.Length == 0) { land.Dispose(); return; }
            land.Sort();
            float hills = math.min(TerrainGenerator.MountainBase, land[(int)(land.Length * 0.7f)]);
            land.Dispose();

            var order = new NativeArray<int>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) order[i] = i;
            order.Sort(new HighestFirst { Height = Height });
            var source = new NativeArray<float>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) source[i] = float.NegativeInfinity;
            for (int k = 0; k < n; k++)
            {
                int i = order[k];
                if (!River(i)) continue;
                if (float.IsNegativeInfinity(source[i])) source[i] = Height[i]; // a source: nothing upstream fed it
                if (source[i] < hills)
                {
                    Flow[i] = math.min(Flow[i], MinRiverFlow * 0.99f);
                    continue;
                }
                int d = Downstream[i];
                source[d] = math.max(source[d], source[i]);
            }
            order.Dispose();
            source.Dispose();
        }
    }

    /// <summary>
    /// Garantias (22/12), só no conserto: sem rio a RiverReach do meio do berço, o maior caminho de água
    /// ali por perto (cada célula escorre até o mar) passa a ser um riacho, da nascente até o rio ou o
    /// mar em que deságua.
    /// </summary>
    [BurstCompile]
    struct MendRiverJob : IJob
    {
        [ReadOnly] public NativeArray<float> Height;
        [ReadOnly] public NativeArray<int> Downstream;
        [ReadOnly] public NativeArray<PlanPlace> Plan;
        public NativeArray<float> Flow;
        public int2 Size;
        public float MinRiverFlow;

        bool Land(int i) => Height[i] >= WorldMap.SeaLevel;

        public void Execute()
        {
            int cradle = -1;
            for (int k = 0; k < Plan.Length; k++) if (Plan[k].Kind == PlaceKind.Cradle) cradle = k;
            if (cradle < 0) return;
            float2 middle = Plan[cradle].Centre;
            int2 lo = math.max(WorldMap.CellOf(middle - WorldPlanRules.RiverReach), 0), hi = math.min(WorldMap.CellOf(middle + WorldPlanRules.RiverReach), Size - 1);
            int start = -1, longest = 0;
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int i = x + z * Size.x;
                if (!Near(i, middle) || !Land(i) || Downstream[i] < 0) continue;
                if (Flow[i] >= MinRiverFlow) return; // já há rio
                int steps = 0;
                for (int j = i; j >= 0 && Land(j) && Near(j, middle) && Flow[j] < MinRiverFlow; j = Downstream[j]) steps++;
                if (steps > longest) { longest = steps; start = i; }
            }
            float flow = MinRiverFlow;
            for (int j = start; j >= 0 && Land(j) && Flow[j] < MinRiverFlow; j = Downstream[j])
            {
                Flow[j] = flow;
                flow += WorldPlanRules.MendRiverGrowth;
            }
        }

        bool Near(int i, float2 middle) => math.distance(WorldMap.CellCentre(new int2(i % Size.x, i / Size.x)), middle) <= WorldPlanRules.RiverReach;
    }

    [BurstCompile]
    struct BuildWorldMapJob : IJob
    {
        public int2 Size;
        public float2 SeedOffset;
        public int CoastSide;
        /// <summary>BASE-4: the plan whose places push the relief (empty: none).</summary>
        [ReadOnly] public NativeArray<PlanPlace> Plan;
        /// <summary>Garantias (22/12): depois da erosão, conserta o que a planta pede e não saiu.</summary>
        public bool Mend;
        /// <summary>Testes: sem o empurrão da planta antes da erosão (só o conserto pode salvar o mundo).</summary>
        public bool NoPush;
        public NativeArray<float> Height;
        public NativeArray<float> Flow;
        public NativeArray<int> Downstream;

        const int Iterations = 20;
        /// <summary>Stream-power erodibility per iteration: the cut is this times sqrt(flow).</summary>
        const float Erodibility = 0.004f;
        /// <summary>Hillslope diffusion per iteration.</summary>
        const float Diffusion = 0.06f;
        /// <summary>Least drop per cell downstream, so rivers always run downhill (a planned
        /// world's is WorldPlanRules.LeastDrop: the swamp's way out must reach the sea from 3
        /// blocks up).</summary>
        const float MinDrop = 0.01f;
        float LeastDrop => Plan.Length > 0 ? WorldPlanRules.LeastDrop : MinDrop;
        /// <summary>Raises the noise so most of the interior starts above sea level.</summary>
        const float BaseLift = 12f;

        struct Node
        {
            public float Height;
            public int Index;
            public bool Before(in Node other) => Height < other.Height || (Height == other.Height && Index < other.Index);
        }

        public void Execute()
        {
            int n = Size.x * Size.y;
            float2 extent = (float2)Size * WorldMap.CellSize;

            // 1. Macro height, lowered toward the coast; then the plan's pushes (BASE-4), which
            // erosion then shapes like the rest.
            float cradleAnchor = 0f, forestAnchor = 0f, massifCrest = 1f;
            for (int k = 0; k < Plan.Length; k++)
            {
                if (Plan[k].Kind == PlaceKind.Cradle)
                    cradleAnchor = math.clamp(RawHeight(Plan[k].Centre, extent), WorldPlanRules.CradleLowest, WorldPlanRules.CradleHighest);
                if (Plan[k].Kind == PlaceKind.AncientForest)
                    forestAnchor = math.clamp(RawHeight(Plan[k].Centre, extent), WorldPlanRules.ForestLowest, WorldPlanRules.ForestHighest);
                if (Plan[k].Kind == PlaceKind.FrozenMassif) massifCrest = PlanPush.MassifCrest(Plan[k], SeedOffset);
            }
            for (int i = 0; i < n; i++)
            {
                int2 cell = new int2(i % Size.x, i / Size.x);
                float2 p = WorldMap.CellCentre(cell);
                float h = RawHeight(p, extent);
                if (Plan.Length > 0 && !NoPush) h = PlanPush.PushRelief(p, h, Plan, SeedOffset, cradleAnchor, forestAnchor, massifCrest);
                Height[i] = h;
            }

            var heap = new NativeList<Node>(n, Allocator.Temp);
            var order = new NativeList<int>(n, Allocator.Temp);
            var closed = new NativeArray<bool>(n, Allocator.Temp);
            var scratch = new NativeArray<float>(n, Allocator.Temp);

            KeepSeaOnTheCoast(order, closed);

            // BASE-4: the swamp lies just above the sea; the fill below would raise it to the rim
            // of its basin, so each flood first opens its way out (DrainSwamp).
            int swamp = -1;
            for (int k = 0; k < Plan.Length; k++)
                if (Plan[k].Kind == PlaceKind.Swamp) swamp = Index(math.clamp(WorldMap.CellOf(Plan[k].Centre), 0, Size - 1));
            var unfilled = new NativeArray<float>(swamp >= 0 ? n : 0, Allocator.Temp);
            var path = new NativeList<int>(64, Allocator.Temp);

            for (int iteration = 0; ; iteration++)
            {
                if (swamp >= 0) DrainSwamp(swamp, unfilled, path, heap, order, closed);
                PriorityFlood(heap, order, closed);
                Accumulate(order);
                if (iteration == Iterations)
                    break;
                StreamPowerErosion(order);
                HillslopeDiffusion(scratch);
            }

            // As garantias: o relevo consertado, e a água de novo por cima dele (o enchimento das bacias
            // pode subir o que se baixou: umas poucas vezes, até assentar).
            for (int pass = 0; Mend && pass < WorldPlanRules.MendPasses; pass++)
            {
                MendRelief(cradleAnchor, forestAnchor, massifCrest);
                KeepSeaOnTheCoast(order, closed);
                if (swamp >= 0) DrainSwamp(swamp, unfilled, path, heap, order, closed);
                PriorityFlood(heap, order, closed);
                Accumulate(order);
            }
        }

        /// <summary>
        /// O conserto do relevo, sem sorteio: o empurrão de cada lugar outra vez, agora sobre o chão já
        /// erodido; a terra que falta no disco de um lugar sobe acima do mar; o maciço ganha um pico; e
        /// quem ficou separado do berço pelo mar ganha uma língua de terra até ele.
        /// </summary>
        void MendRelief(float cradleAnchor, float forestAnchor, float massifCrest)
        {
            for (int i = 0; i < Height.Length; i++)
            {
                float2 p = WorldMap.CellCentre(new int2(i % Size.x, i / Size.x));
                float h = PlanPush.PushRelief(p, Height[i], Plan, SeedOffset, cradleAnchor, forestAnchor, massifCrest);
                for (int k = 0; k < Plan.Length; k++)
                {
                    float d = Plan[k].Shape.Far(p);
                    if (d > Plan[k].Radius) continue;
                    if (h < WorldMap.SeaLevel + WorldPlanRules.MendLand && Plan[k].Kind != PlaceKind.Swamp) h = WorldMap.SeaLevel + WorldPlanRules.MendLand;
                    else if (h < WorldMap.SeaLevel) h = WorldMap.SeaLevel + 0.5f;
                    if (Plan[k].Kind == PlaceKind.FrozenMassif)
                        h = math.max(h, WorldPlanRules.MendPeak - d * WorldPlanRules.MendPeakSlope
                                        + noise.snoise(p * 0.02f + SeedOffset * 1.1f + 17.3f) * WorldPlanRules.MendPeakRough);
                }
                Height[i] = h;
            }
            int cradle = -1;
            for (int k = 0; k < Plan.Length; k++) if (Plan[k].Kind == PlaceKind.Cradle) cradle = k;
            if (cradle < 0) return;
            var reached = new NativeArray<byte>(Height.Length, Allocator.Temp);
            ReachJob.Flood(Height, Size, Plan[cradle].Centre, reached);
            for (int k = 0; k < Plan.Length; k++)
            {
                if (reached[Index(math.clamp(WorldMap.CellOf(Plan[k].Centre), 0, Size - 1))] != 0) continue;
                float2 from = Plan[k].Centre, to = Plan[cradle].Centre;
                int steps = (int)(math.distance(from, to) / (WorldMap.CellSize * 0.5f)) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    int2 c = WorldMap.CellOf(math.lerp(from, to, s / (float)steps));
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int i = Index(math.clamp(c + new int2(dx, dz), 0, Size - 1));
                        Height[i] = math.max(Height[i], WorldMap.SeaLevel + WorldPlanRules.MendLand);
                    }
                }
            }
            reached.Dispose();
        }

        int Index(int2 cell) => cell.x + cell.y * Size.x;

        /// <summary>
        /// BASE-4: keep the swamp just above the sea. A trial fill finds the way its water would
        /// spill to the sea (over the lowest rim); the heights are put back and that way is cut
        /// down from just under the swamp's top, falling by the fill's least drop each cell, until
        /// it meets ground the fill already leaves below the cut. The fill that follows then no
        /// longer raises the swamp; erosion widens the cut into a valley.
        /// </summary>
        void DrainSwamp(int swamp, NativeArray<float> unfilled, NativeList<int> path, NativeList<Node> heap, NativeList<int> order, NativeArray<bool> closed)
        {
            unfilled.CopyFrom(Height);
            PriorityFlood(heap, order, closed);
            float level = WorldMap.SeaLevel + WorldPlanRules.SwampHigh - WorldPlanRules.SwampOutletBelow;
            path.Clear();
            for (int i = swamp, steps = 0; i >= 0 && steps < Height.Length; steps++)
            {
                if (unfilled[i] < WorldMap.SeaLevel || Height[i] < level) break; // the sea, or a way down already
                path.Add(i);
                int next = Downstream[i];
                if (next < 0) break;
                bool diagonal = next % Size.x != i % Size.x && next / Size.x != i / Size.x;
                level = math.max(level - LeastDrop * (diagonal ? 1.4143f : 1.0001f), WorldMap.SeaLevel + 0.5f);
                i = next;
            }
            Height.CopyFrom(unfilled);
            level = WorldMap.SeaLevel + WorldPlanRules.SwampHigh - WorldPlanRules.SwampOutletBelow;
            for (int k = 0; k < path.Length; k++)
            {
                int i = path[k];
                Height[i] = math.min(Height[i], level);
                if (k + 1 >= path.Length) break;
                int next = path[k + 1];
                bool diagonal = next % Size.x != i % Size.x && next / Size.x != i / Size.x;
                level = math.max(level - LeastDrop * (diagonal ? 1.4143f : 1.0001f), WorldMap.SeaLevel + 0.5f);
            }
        }

        /// <summary>The macro height at a point before erosion: noise, mountain ranges, lowered
        /// toward the coast.</summary>
        float RawHeight(float2 p, float2 extent) => MacroHeight(p, extent, CoastSide, SeedOffset);

        public static float MacroHeight(float2 p, float2 extent, int coastSide, float2 seedOffset)
        {
            float h = TerrainGenerator.SmoothHeight(p, seedOffset) + BaseLift;
            float along = coastSide < 2 ? p.y : p.x;
            float across = coastSide switch
            {
                0 => p.x,
                1 => extent.x - p.x,
                2 => p.y,
                _ => extent.y - p.y,
            };
            float span = coastSide < 2 ? extent.x : extent.y;
            // A wobbly shoreline instead of a straight one.
            float distance = across + noise.snoise(new float2(along * 0.004f, 7.7f) + seedOffset * 0.9f) * WorldMap.ShoreWobble;
            float band = WorldMap.CoastBand(span);
            // Generator 17: mountain ranges, rising inland, away from the coast.
            h += TerrainGenerator.MountainHeight(p, seedOffset, math.saturate(distance / span));
            float toSea = math.saturate(1f - distance / band);
            h -= toSea * toSea * 90f;                              // the coastal strip sinks into the sea
            h -= (1f - math.saturate(distance / span)) * 20f;      // the land tilts gently toward the coast
            return h;
        }

        /// <summary>
        /// Only water connected to the coastal edge is sea. Low ground elsewhere in the interior
        /// is lifted just above sea level, becoming lowland plains that drain like the rest.
        /// </summary>
        void KeepSeaOnTheCoast(NativeList<int> queue, NativeArray<bool> isSea)
        {
            int n = Size.x * Size.y;
            queue.Clear();
            for (int i = 0; i < n; i++)
            {
                isSea[i] = false;
                int2 c = new int2(i % Size.x, i / Size.x);
                bool onCoast = CoastSide switch
                {
                    0 => c.x == 0,
                    1 => c.x == Size.x - 1,
                    2 => c.y == 0,
                    _ => c.y == Size.y - 1,
                };
                if (onCoast && Height[i] < WorldMap.SeaLevel)
                {
                    isSea[i] = true;
                    queue.Add(i);
                }
            }
            for (int head = 0; head < queue.Length; head++)
            {
                int i = queue[head];
                int2 c = new int2(i % Size.x, i / Size.x);
                for (int k = 0; k < 4; k++)
                {
                    int2 nc = c + (k == 0 ? new int2(1, 0) : k == 1 ? new int2(-1, 0) : k == 2 ? new int2(0, 1) : new int2(0, -1));
                    if (math.any(nc < 0) || math.any(nc >= Size)) continue;
                    int j = nc.x + nc.y * Size.x;
                    if (isSea[j] || Height[j] >= WorldMap.SeaLevel) continue;
                    isSea[j] = true;
                    queue.Add(j);
                }
            }
            for (int i = 0; i < n; i++)
                if (!isSea[i] && Height[i] < WorldMap.SeaLevel)
                    Height[i] = WorldMap.SeaLevel + 0.5f;
        }

        /// <summary>
        /// Fills pits and gives every cell a downstream neighbour, flooding outward from the sea
        /// (or, without sea, from the lowest border cell). Cells come out in order of filled
        /// height, so a cell's downstream neighbour always precedes it in <paramref name="order"/>.
        /// </summary>
        void PriorityFlood(NativeList<Node> heap, NativeList<int> order, NativeArray<bool> closed)
        {
            int n = Size.x * Size.y;
            heap.Clear();
            order.Clear();
            for (int i = 0; i < n; i++)
            {
                closed[i] = false;
                Downstream[i] = -1;
            }

            for (int i = 0; i < n; i++)
            {
                if (Height[i] < WorldMap.SeaLevel)
                {
                    closed[i] = true;
                    Push(heap, new Node { Height = Height[i], Index = i });
                }
            }
            if (heap.Length == 0)
            {
                int lowest = 0;
                for (int i = 1; i < n; i++)
                {
                    int2 c = new int2(i % Size.x, i / Size.x);
                    bool border = c.x == 0 || c.y == 0 || c.x == Size.x - 1 || c.y == Size.y - 1;
                    if (border && Height[i] < Height[lowest]) lowest = i;
                }
                closed[lowest] = true;
                Push(heap, new Node { Height = Height[lowest], Index = lowest });
            }

            while (heap.Length > 0)
            {
                Node node = Pop(heap);
                order.Add(node.Index);
                int2 c = new int2(node.Index % Size.x, node.Index / Size.x);
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int2 nc = c + new int2(dx, dz);
                    if (math.any(nc < 0) || math.any(nc >= Size)) continue;
                    int j = nc.x + nc.y * Size.x;
                    if (closed[j]) continue;
                    closed[j] = true;
                    float drop = (dx != 0 && dz != 0) ? LeastDrop * 1.4142f : LeastDrop;
                    Height[j] = math.max(Height[j], node.Height + drop);
                    Downstream[j] = node.Index;
                    Push(heap, new Node { Height = Height[j], Index = j });
                }
            }
        }

        void Accumulate(NativeList<int> order)
        {
            for (int i = 0; i < Flow.Length; i++)
                Flow[i] = 1f;
            for (int k = order.Length - 1; k >= 0; k--)
            {
                int i = order[k];
                int r = Downstream[i];
                if (r >= 0) Flow[r] += Flow[i];
            }
        }

        /// <summary>Implicit stream-power step, downstream first: each cell moves toward its
        /// downstream neighbour by a fraction that grows with the water flowing through it.</summary>
        void StreamPowerErosion(NativeList<int> order)
        {
            for (int k = 0; k < order.Length; k++)
            {
                int i = order[k];
                int r = Downstream[i];
                if (r < 0 || Height[i] < WorldMap.SeaLevel) continue;
                float target = math.max(Height[r], WorldMap.SeaLevel); // rivers end at the shore, not on the sea floor
                float f = Erodibility * math.sqrt(Flow[i]);
                Height[i] = math.max((Height[i] + f * target) / (1f + f), WorldMap.SeaLevel + 0.5f);
            }
        }

        /// <summary>Softens crests and peaks: each land cell moves a little toward the mean of its
        /// four neighbours.</summary>
        void HillslopeDiffusion(NativeArray<float> scratch)
        {
            scratch.CopyFrom(Height);
            for (int z = 1; z < Size.y - 1; z++)
            for (int x = 1; x < Size.x - 1; x++)
            {
                int i = x + z * Size.x;
                if (scratch[i] < WorldMap.SeaLevel) continue;
                float lap = scratch[i - 1] + scratch[i + 1] + scratch[i - Size.x] + scratch[i + Size.x] - 4f * scratch[i];
                Height[i] = math.max(scratch[i] + Diffusion * lap, WorldMap.SeaLevel + 0.5f);
            }
        }

        static void Push(NativeList<Node> heap, Node node)
        {
            heap.Add(node);
            int i = heap.Length - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (!heap[i].Before(heap[parent])) break;
                Node swap = heap[i];
                heap[i] = heap[parent];
                heap[parent] = swap;
                i = parent;
            }
        }

        static Node Pop(NativeList<Node> heap)
        {
            Node top = heap[0];
            int last = heap.Length - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, smallest = i;
                if (l < heap.Length && heap[l].Before(heap[smallest])) smallest = l;
                if (r < heap.Length && heap[r].Before(heap[smallest])) smallest = r;
                if (smallest == i) break;
                Node swap = heap[i];
                heap[i] = heap[smallest];
                heap[smallest] = swap;
                i = smallest;
            }
            return top;
        }
    }

    /// <summary>
    /// Generator 16: the level each river runs at along its way, from the terraces it crosses.
    /// River cells upstream first (heights strictly fall downstream): a river enters a segment at
    /// the lower of the ground's terrace there and the level it came down at (rivers joining take
    /// the lower), then walks the segment: where the ground steps down, so does the river, at that
    /// very place (found to a fraction of a voxel). It never goes back up, and never below the shore.
    /// </summary>
    [BurstCompile]
    struct BuildRiverLevelsJob : IJob
    {
        [ReadOnly] public NativeArray<float> Height;
        [ReadOnly] public NativeArray<float> Flow;
        [ReadOnly] public NativeArray<int> Downstream;
        public int2 Size;
        public int CoastSide;
        public float2 SeedOffset;
        public int Version;
        public byte Style;
        public float MinRiverFlow;
        public NativeArray<int> In;
        public NativeArray<int> Out;
        public NativeArray<float> Drop;
        /// <summary>Generator 17 (empty before): each cell's distance to the nearest channel edge.</summary>
        public NativeArray<byte> Near;

        /// <summary>Terrace index of the shore: TerraceLevel(-1) is the sea level (in the natural
        /// relief the levels are heights: the sea level itself).</summary>
        int Shore => TerrainStyles.UsesNaturalLevels(Style) ? WorldMap.SeaLevel : -1;

        /// <summary>The terrace the river meets at a point: the ground there, or with `across` the
        /// lowest of it and the ground that far to either side (generator 17's whole bed).</summary>
        static int Ground(float2 p, float2 across, in TerrainContext ctx)
        {
            int g = TerrainGenerator.TerraceIndexAt(p, ctx);
            if (across.x == 0f && across.y == 0f) return g;
            return math.min(g, math.min(TerrainGenerator.TerraceIndexAt(p + across, ctx), TerrainGenerator.TerraceIndexAt(p - across, ctx)));
        }

        struct HighestFirst : System.Collections.Generic.IComparer<int>
        {
            [ReadOnly] public NativeArray<float> Height;
            public int Compare(int a, int b) => Height[b].CompareTo(Height[a]);
        }

        public void Execute()
        {
            var map = new WorldMap
            {
                Height = Height, Flow = Flow, Downstream = Downstream, Size = Size,
                CoastSide = CoastSide, Version = Version, Style = Style, MinRiverFlow = MinRiverFlow,
            };
            var ctx = new TerrainContext { SeedOffset = SeedOffset, Map = map };
            int n = Height.Length;
            var arriving = new NativeArray<int>(n, Allocator.Temp);
            var order = new NativeList<int>(256, Allocator.Temp);
            for (int i = 0; i < n; i++)
            {
                arriving[i] = int.MaxValue;
                In[i] = int.MaxValue;
                Out[i] = int.MaxValue;
                Drop[i] = 2f;
                if (map.IsRiver(i)) order.Add(i);
            }
            order.Sort(new HighestFirst { Height = Height });

            for (int k = 0; k < order.Length; k++)
            {
                int i = order[k];
                int r = Downstream[i];
                TerrainGenerator.RiverSegment(map, i, SeedOffset, out float2 a, out float2 b);
                // The ground is read across the whole bed, banks included (the lowest
                // of the middle and both banks), so the river steps down as soon as any of it would
                // hang over lower ground: it cuts back into the cliff, its waterfall in a notch,
                // instead of running out over the edge.
                float2 across = math.normalizesafe(new float2(a.y - b.y, b.x - a.x)) * (map.RiverHalfWidth(i) + TerrainGenerator.RiverBanks + 1f);
                int level = math.max(math.min(Ground(a, across, ctx), arriving[i]), Shore);
                int now = level;
                float drop = 2f;
                int steps = math.max(2, (int)math.ceil(math.distance(a, b) / 2f));
                float before = 0f;
                for (int s = 1; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    int ground = Ground(math.lerp(a, b, t), across, ctx);
                    if (ground < now)
                    {
                        if (drop > 1f)
                        {
                            // Narrow down where between the two samples the ground steps down.
                            float lo = before, hi = t;
                            for (int it = 0; it < 5; it++)
                            {
                                float mid = (lo + hi) * 0.5f;
                                if (Ground(math.lerp(a, b, mid), across, ctx) < now) hi = mid;
                                else lo = mid;
                            }
                            drop = hi;
                        }
                        now = math.max(ground, Shore);
                    }
                    before = t;
                }
                In[i] = level;
                Out[i] = now;
                Drop[i] = now < level ? drop : 2f;
                if (!map.IsSea(r)) arriving[r] = math.min(arriving[r], now);
            }

            // Generator 17: how near each cell is to a river (to its channel's edge).
            if (Near.Length == n)
            {
                for (int i = 0; i < n; i++)
                {
                    int2 c = map.CellOfIndex(i);
                    float2 centre = WorldMap.CellCentre(c);
                    float best = 255f;
                    for (int dz = -3; dz <= 3; dz++)
                    for (int dx = -3; dx <= 3; dx++)
                    {
                        int2 o = c + new int2(dx, dz);
                        if (!map.InBounds(o)) continue;
                        int j = map.Index(o);
                        if (!map.IsRiver(j)) continue;
                        TerrainGenerator.RiverSegment(map, j, SeedOffset, out float2 a, out float2 b);
                        float2 ab = b - a;
                        float t = math.saturate(math.dot(centre - a, ab) / math.max(math.lengthsq(ab), 1e-4f));
                        best = math.min(best, math.max(0f, math.distance(centre, a + ab * t) - map.RiverHalfWidth(j)));
                    }
                    Near[i] = (byte)math.min(255f, best);
                }
            }
        }
    }
}
