using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>A cavern: a great hall under the ground, a rough dome over a floor of mounds; its
    /// roof may have fallen in (a skylight: open to the sky, the floor under it green), and a lake
    /// may lie on its floor.</summary>
    public struct Cavern
    {
        public float2 Centre;
        /// <summary>Half its length and width, along its own axes, and their turn.</summary>
        public float2 Radii;
        public float Angle;
        /// <summary>The voxel its floor is (stood on) at its lowest, and the open height at its middle.</summary>
        public int Floor;
        public int Height;
        /// <summary>Where the roof fell in and how wide the hole is (0: it did not).</summary>
        public float2 Skylight;
        public float SkyRadius;
        /// <summary>A lake on its floor, standing to WaterTop.</summary>
        public bool Wet;
        public int WaterTop;
    }

    /// <summary>A tunnel from one place to another under the ground (cavern to cavern, or out to a
    /// hillside, where it opens as a cave mouth), winding a little; a stream may run along it.</summary>
    public struct CaveTunnel
    {
        public float2 A, B;
        public int FloorA, FloorB;
        public float Radius;
        public int Height;
        public bool Wet;
    }

    /// <summary>A river's arm: a channel from the river, at its level, to the rim of a skylight,
    /// where its water falls into the cavern.</summary>
    public struct Sinkhole
    {
        public float2 From, To;
        public int Level;
    }

    /// <summary>
    /// The underground of the natural relief, made once per world on the map: caverns on a grid
    /// (some with fallen roofs, many with a lake), tunnels joining each to its nearest neighbour and
    /// some out to a hillside lower than their roof (a cave mouth), and where a river runs near a
    /// skylight, an arm of it that pours into the hole. <see cref="Carve"/> cuts them into a column.
    /// </summary>
    public static class Karst
    {
        public const int Grid = 144;
        public const float CavernChance = 0.72f, SkylightChance = 0.45f;

        public static void Build(ref WorldMap map, float2 seedOffset, Allocator allocator)
        {
            var caverns = new NativeList<Cavern>(16, Allocator.TempJob);
            var tunnels = new NativeList<CaveTunnel>(32, Allocator.TempJob);
            var sinks = new NativeList<Sinkhole>(8, Allocator.TempJob);
            if (TerrainStyles.UsesNaturalLevels(map.Style))
            {
                new PlaceJob
                {
                    Height = map.Height, Flow = map.Flow, Downstream = map.Downstream, RiverNear = map.RiverNear,
                    RiverIn = map.RiverIn, RiverOut = map.RiverOut, RiverDrop = map.RiverDrop, LakeAt = map.LakeAt, Lakes = map.Lakes,
                    Size = map.Size, CoastSide = map.CoastSide, SeedOffset = seedOffset, Version = map.Version, Style = map.Style,
                    MinRiverFlow = map.MinRiverFlow, Blocks = map.Blocks, CaveDraw = map.CaveDraw,
                    Caverns = caverns, Tunnels = tunnels, Sinks = sinks,
                }.Schedule().Complete();
            }
            map.Caverns = new NativeArray<Cavern>(caverns.AsArray(), allocator);
            map.Tunnels = new NativeArray<CaveTunnel>(tunnels.AsArray(), allocator);
            map.Sinks = new NativeArray<Sinkhole>(sinks.AsArray(), allocator);
            caverns.Dispose();
            tunnels.Dispose();
            sinks.Dispose();

            map.KarstAt = new NativeParallelMultiHashMap<int, int>(64, allocator);
            int id = 0;
            foreach (Cavern c in map.Caverns) Mark(ref map, c.Centre - math.cmax(c.Radii) * 1.25f, c.Centre + math.cmax(c.Radii) * 1.25f, id++);
            foreach (CaveTunnel t in map.Tunnels)
            {
                float reach = t.Radius * 1.4f + Meander + 2f;
                Mark(ref map, math.min(t.A, t.B) - reach, math.max(t.A, t.B) + reach, id++);
            }
            foreach (Sinkhole s in map.Sinks) Mark(ref map, math.min(s.From, s.To) - 3f, math.max(s.From, s.To) + 3f, id++);

            // H4-1: a camada profunda, ligada a estes salões pelas fendas.
            // Garantias (22/12): a pé, da superfície até ruínas para todas as tábuas.
            var reached = new NativeArray<byte>(map.Height.Length, Allocator.TempJob);
            if (map.HasPlan) new ReachJob { Height = map.Height, Plan = map.Plan, Size = map.Size, Reached = reached }.Schedule().Complete();
            NativeArray<bool> canOpen = CanOpen(map, reached, Allocator.TempJob);
            DeepKarst.Build(ref map, seedOffset, canOpen, allocator);
            if (map.HasPlan) OpenTheWay(ref map, reached);
            canOpen.Dispose();
            reached.Dispose();
            // H4-3: os lugares do maciço gelado, como blocos fixos.
            FrozenMassif.Build(ref map, seedOffset);
            // H4-6: o vulcão (o cone na coluna; cristais, veios e enxofre como blocos fixos).
            VolcanoGen.Build(ref map, seedOffset);
        }

        /// <summary>A claraboia aberta por garantia: o raio, a folga até água, e as outras tentativas dentro do salão.</summary>
        const float WayRadius = 5.5f, WayClear = 12f;
        const int WaySpots = 9;

        /// <summary>
        /// Garantias (22/12): enquanto menos ruínas que tábuas têm descida a pé desde a superfície (claraboia ou
        /// boca, túneis, fenda), o teto de um salão de cima fechado que leva a uma delas cai: vira claraboia,
        /// longe de rio e lago, fora do vulcão, do pântano, do círculo da floresta e das vilas.
        /// </summary>
        static void OpenTheWay(ref WorldMap map, NativeArray<byte> reached)
        {
            var skip = new System.Collections.Generic.HashSet<int>();
            while (true)
            {
                var open = new NativeArray<bool>(map.Caverns.Length, Allocator.Temp);
                var way = new NativeArray<bool>(map.DeepHalls.Length, Allocator.Temp);
                CaveWays.OpenCaverns(map, reached, open);
                CaveWays.OpenHalls(map, open, way);
                int ready = 0, pick = -1;
                for (int i = 0; i < way.Length; i++)
                    if (map.DeepHalls[i].HasRuin && way[i]) ready++;
                // O salão de cima de uma ruína fechada; sem um que sirva, o de um profundo ligado a ela por túnel.
                for (int pass = 0; pass < 2 && pick < 0; pass++)
                for (int i = 0; i < way.Length && pick < 0; i++)
                {
                    DeepHall h = map.DeepHalls[i];
                    if (way[i] || h.Upper < 0 || skip.Contains(h.Upper) || (pass == 0 && !h.HasRuin)) continue;
                    pick = h.Upper;
                }
                open.Dispose();
                way.Dispose();
                if (ready >= Hearth.Village.CaveRules.Tablets || pick < 0) return;
                skip.Add(pick);
                Cavern cv = map.Caverns[pick];
                if (!SkylightSpot(map, reached, cv, out float2 at)) continue;
                cv.Skylight = at;
                cv.SkyRadius = WayRadius;
                map.Caverns[pick] = cv;
            }
        }

        /// <summary>
        /// Garantias (25/12): os salões de cima com entrada a pé, ou onde uma claraboia ainda pode ser aberta
        /// (nenhum num mundo sem planta). É para baixo deles que nascem os salões profundos que faltarem.
        /// </summary>
        static NativeArray<bool> CanOpen(in WorldMap map, NativeArray<byte> reached, Allocator allocator)
        {
            var can = new NativeArray<bool>(map.Caverns.Length, allocator);
            if (!map.HasPlan) return can;
            CaveWays.OpenCaverns(map, reached, can);
            for (int i = 0; i < can.Length; i++)
                if (!can[i] && SkylightSpot(map, reached, map.Caverns[i], out _)) can[i] = true;
            return can;
        }

        static bool SkylightSpot(in WorldMap map, NativeArray<byte> reached, in Cavern cv, out float2 at)
        {
            at = cv.Centre;
            for (int i = 0; i < map.Plan.Length; i++)
            {
                PlanPlace q = map.Plan[i];
                if (q.Kind != PlaceKind.Cradle && q.Kind != PlaceKind.Desert && q.Kind != PlaceKind.FrozenMassif
                    && math.distance(q.Centre, cv.Centre) < q.Radius + math.cmax(cv.Radii)) return false;
            }
            for (int k = 0; k < WaySpots; k++)
            {
                float a = k * 2f * math.PI / (WaySpots - 1);
                at = k == 0 ? cv.Centre : cv.Centre + new float2(math.cos(a), math.sin(a)) * math.cmin(cv.Radii) * 0.45f;
                int2 lo = math.max(WorldMap.CellOf(at - WayClear), 0), hi = math.min(WorldMap.CellOf(at + WayClear), map.Size - 1);
                bool dry = ReachJob.At(map, reached, at);
                for (int z = lo.y; z <= hi.y && dry; z++)
                for (int x = lo.x; x <= hi.x && dry; x++)
                {
                    int c = map.Index(new int2(x, z));
                    dry = map.LakeAt[c] < 0 && !map.IsRiver(c) && !map.IsSea(c);
                }
                if (dry && !(map.Blocks.Made && map.Blocks.Wet(at, WayClear))) return true;
            }
            return false;
        }

        static void Mark(ref WorldMap map, float2 lo, float2 hi, int id)
        {
            int2 a = math.max(WorldMap.CellOf(lo), 0), b = math.min(WorldMap.CellOf(hi), map.Size - 1);
            for (int z = a.y; z <= b.y; z++)
            for (int x = a.x; x <= b.x; x++)
                map.KarstAt.Add(map.Index(new int2(x, z)), id);
        }

        /// <summary>How far a tunnel winds from its straight line.</summary>
        const float Meander = 7f;

        /// <summary>
        /// Cut the underground into a column (natural relief only): a cavern's dome or a tunnel's
        /// arch as the column's cave span (spans that meet are joined), a skylight as open ground at
        /// the cavern's floor, a tunnel near the surface as a cut open to the sky (the cave mouth), and
        /// a river's arm as a channel of water. Water standing in a cave goes to caveWater.
        /// caveKind: 1 a cavern, 2 a tunnel, 3 a skylight's floor.
        /// </summary>
        public static void Carve(float2 p, in TerrainContext ctx, ref int surface, ref int caveFloor, ref int caveHeight,
            ref int waterTop, ref int caveWater, ref byte caveKind)
        {
            ref readonly WorldMap map = ref ctx.Map;
            if (!map.KarstAt.IsCreated || map.KarstAt.Count() == 0) return;
            float2 c = p + 0.5f;
            int2 cell = WorldMap.CellOf(c);
            if (!map.InBounds(cell)) return;
            int key = map.Index(cell);
            int caverns = map.Caverns.Length, tunnels = map.Tunnels.Length;
            bool open = false;
            // By a lake nothing opens to the sky (its water would hang over the opening).
            bool shut = map.LakeAt.IsCreated && map.LakeAt.Length > key && map.LakeAt[key] >= 0
                        && TerrainGenerator.LakeEdge(c, map.Lakes[map.LakeAt[key]], ctx.SeedOffset) < 6f;
            if (map.Blocks.Made) shut = waterTop > surface || map.Blocks.Wet(c, 5f);
            if (map.KarstAt.TryGetFirstValue(key, out int id, out NativeParallelMultiHashMapIterator<int> it))
            {
                do
                {
                    if (id < caverns) CavernAt(c, map.Caverns[id], shut, ref surface, ref caveFloor, ref caveHeight, ref waterTop, ref caveWater, ref caveKind, ref open);
                    else if (id < caverns + tunnels) TunnelAt(c, map.Tunnels[id - caverns], shut, ref surface, ref caveFloor, ref caveHeight, ref caveWater, ref caveKind, ref open);
                } while (map.KarstAt.TryGetNextValue(out id, ref it));
            }
            if (map.KarstAt.TryGetFirstValue(key, out id, out it))
            {
                do
                {
                    if (id >= caverns + tunnels) SinkAt(c, map.Sinks[id - caverns - tunnels], ref surface, ref caveHeight, ref waterTop, open);
                } while (map.KarstAt.TryGetNextValue(out id, ref it));
            }
        }

        /// <summary>H4-1: a coluna cai dentro do salão de cima (sem contar claraboia), e o chão dela.</summary>
        public static bool CavernColumn(float2 c, in Cavern cv, out int floor)
        {
            floor = 0;
            float2 d = c - cv.Centre;
            float cs = math.cos(-cv.Angle), sn = math.sin(-cv.Angle);
            float2 q = new float2(d.x * cs - d.y * sn, d.x * sn + d.y * cs) / cv.Radii;
            float r = math.length(q);
            float wobble = 1f + noise.snoise(c * 0.07f + cv.Centre * 0.013f) * 0.16f;
            if (r >= wobble) return false;
            float rr = r / wobble;
            floor = cv.Floor + (int)math.floor(math.max(0f, noise.snoise(c * 0.11f + 3.3f) * 1.8f + rr * rr * 3.2f));
            return true;
        }

        static void Span(int floor, int top, ref int caveFloor, ref int caveHeight)
        {
            if (caveHeight > 0)
            {
                // Two spans meeting (a tunnel into a cavern): one open space from the lower floor up.
                int lo = math.min(floor, caveFloor), hi = math.max(top, caveFloor + caveHeight);
                floor = lo;
                top = hi;
            }
            caveFloor = floor;
            caveHeight = top - floor;
        }

        static void CavernAt(float2 c, in Cavern cv, bool shut, ref int surface, ref int caveFloor, ref int caveHeight,
            ref int waterTop, ref int caveWater, ref byte caveKind, ref bool open)
        {
            float2 d = c - cv.Centre;
            float cs = math.cos(-cv.Angle), sn = math.sin(-cv.Angle);
            float2 q = new float2(d.x * cs - d.y * sn, d.x * sn + d.y * cs) / cv.Radii;
            float r = math.length(q);
            float wobble = 1f + noise.snoise(c * 0.07f + cv.Centre * 0.013f) * 0.16f;
            if (r >= wobble) return;
            float rr = r / wobble;
            float dome = math.sqrt(math.max(0f, 1f - rr * rr));
            // The floor: low in the middle, rising to the walls, with mounds of fallen rock.
            int floor = cv.Floor + (int)math.floor(math.max(0f, noise.snoise(c * 0.11f + 3.3f) * 1.8f + rr * rr * 3.2f));
            int top = cv.Floor + 2 + (int)((cv.Height - 2) * math.pow(dome, 0.55f) + noise.snoise(c * 0.15f + 7.7f) * 1.6f);
            if (!shut && cv.SkyRadius > 0f && math.distance(c, cv.Skylight) < cv.SkyRadius * (1f + noise.snoise(c * 0.2f + 1.9f) * 0.18f))
            {
                // The roof fell in here: the floor lies open to the sky (grass and trees grow on it),
                // with the lake if there is one.
                surface = math.min(surface, floor);
                caveHeight = 0;
                caveKind = 3;
                open = true;
                if (cv.Wet && floor <= cv.Floor + 1) waterTop = math.max(waterTop, cv.WaterTop);
                return;
            }
            if (open) return;
            top = math.min(top, surface - 3); // a roof always, at least three thick
            if (top <= floor + 1) return;
            Span(floor, top, ref caveFloor, ref caveHeight);
            caveKind = 1;
            if (cv.Wet && floor <= cv.Floor) caveWater = math.max(caveWater, cv.WaterTop);
        }

        static void TunnelAt(float2 c, in CaveTunnel t, bool shut, ref int surface, ref int caveFloor, ref int caveHeight,
            ref int caveWater, ref byte caveKind, ref bool open)
        {
            float2 ab = t.B - t.A;
            float len = math.max(math.length(ab), 1f);
            float2 dir = ab / len, side = new float2(-dir.y, dir.x);
            float along = math.dot(c - t.A, dir);
            if (along < -t.Radius || along > len + t.Radius) return;
            float tt = math.saturate(along / len);
            // It winds a little, keeping to its ends.
            float wiggle = noise.snoise(new float2(along * 0.025f, t.A.x * 0.011f + t.B.y * 0.017f)) * Meander
                         * math.saturate(math.min(along, len - along) / 20f);
            float across = math.dot(c - t.A, side) - wiggle;
            float radius = t.Radius * (1f + noise.snoise(c * 0.13f + 4.1f) * 0.25f);
            if (math.abs(across) >= radius) return;
            // Its floor climbs in steps of two, a villager's climb.
            int floor = t.FloorA + 2 * (int)math.round((t.FloorB - t.FloorA) * tt / 2f);
            float arch = math.sqrt(math.max(0f, 1f - (across / radius) * (across / radius)));
            int top = floor + 1 + (int)(t.Height * arch);
            if (top >= surface - 2)
            {
                // Too near the surface to keep a roof: open to the sky, cut down to its floor (the
                // way in at a cave mouth).
                if (floor < surface && !open && !shut)
                {
                    surface = floor;
                    caveHeight = 0;
                    caveKind = 0;
                }
                return;
            }
            if (open) return;
            Span(floor, top, ref caveFloor, ref caveHeight);
            if (caveKind != 1) caveKind = 2;
            if (t.Wet && math.abs(across) < radius * 0.55f) caveWater = math.max(caveWater, floor + 1);
        }

        static void SinkAt(float2 c, in Sinkhole s, ref int surface, ref int caveHeight, ref int waterTop, bool open)
        {
            if (open) return;
            float2 ab = s.To - s.From;
            float t = math.saturate(math.dot(c - s.From, ab) / math.max(math.lengthsq(ab), 1f));
            if (math.distance(c, s.From + ab * t) >= 1.7f) return;
            if (surface < s.Level - 2) return;
            // A channel like the river's: its bed two under the river's level, its water one under.
            surface = s.Level - TerrainGenerator.FordBedDepth;
            waterTop = math.max(waterTop, s.Level - TerrainGenerator.RiverWaterDepth);
            caveHeight = 0;
        }

        [BurstCompile]
        struct PlaceJob : IJob
        {
            [ReadOnly] public NativeArray<float> Height;
            [ReadOnly] public NativeArray<float> Flow;
            [ReadOnly] public NativeArray<int> Downstream;
            [ReadOnly] public NativeArray<byte> RiverNear;
            [ReadOnly] public NativeArray<int> RiverIn;
            [ReadOnly] public NativeArray<int> RiverOut;
            [ReadOnly] public NativeArray<float> RiverDrop;
            [ReadOnly] public NativeArray<short> LakeAt;
            [ReadOnly] public NativeArray<Lake> Lakes;
            public int2 Size;
            public int CoastSide;
            public float2 SeedOffset;
            public int Version;
            public byte Style;
            public float MinRiverFlow;
            [ReadOnly] public Geo.GeoBlocks Blocks;
            public uint CaveDraw;
            public NativeList<Cavern> Caverns;
            public NativeList<CaveTunnel> Tunnels;
            public NativeList<Sinkhole> Sinks;

            public void Execute()
            {
                var map = new WorldMap
                {
                    Height = Height, Flow = Flow, Downstream = Downstream, RiverNear = RiverNear,
                    RiverIn = RiverIn, RiverOut = RiverOut, RiverDrop = RiverDrop, Size = Size,
                    CoastSide = CoastSide, Version = Version, Style = Style, MinRiverFlow = MinRiverFlow, Blocks = Blocks,
                };
                var ctx = new TerrainContext { SeedOffset = SeedOffset, Map = map };
                float2 world = Size * WorldMap.CellSize;
                uint salt = math.hash(math.asuint(SeedOffset)) ^ 0x4B415253u ^ (CaveDraw * 0x9E3779B9u);
                int2 squares = Size * WorldMap.CellSize / Grid;

                // The caverns.
                for (int sz = 0; sz < squares.y; sz++)
                for (int sx = 0; sx < squares.x; sx++)
                {
                    var random = Random.CreateFromIndex(math.hash(new uint3((uint)sx, (uint)sz, salt)));
                    if (random.NextFloat() >= CavernChance) continue;
                    var cv = new Cavern
                    {
                        Centre = (new float2(sx, sz) + random.NextFloat2(new float2(0.25f), new float2(0.75f))) * Grid,
                        Radii = random.NextFloat2(new float2(14f), new float2(30f)),
                        Angle = random.NextFloat(0f, math.PI),
                    };
                    float reach = math.cmax(cv.Radii) * 1.2f;
                    if (math.any(cv.Centre - reach < 16f) || math.any(cv.Centre + reach > world - 16f)) continue;
                    int lowest = int.MaxValue;
                    bool wet = false;
                    for (int j = -2; j <= 2; j++)
                    for (int i = -2; i <= 2; i++)
                    {
                        float2 off = new float2(i, j) * 0.45f * cv.Radii;
                        float cs = math.cos(cv.Angle), sn = math.sin(cv.Angle);
                        float2 at = cv.Centre + new float2(off.x * cs - off.y * sn, off.x * sn + off.y * cs);
                        int ground = TerrainGenerator.NaturalLevel(at, ctx);
                        lowest = math.min(lowest, ground);
                        int2 cell = WorldMap.CellOf(at);
                        if (map.InBounds(cell) && (map.IsRiver(map.Index(cell)) || map.IsSea(map.Index(cell)))) wet = true;
                    }
                    if (lowest < WorldMap.SeaLevel + 6) continue; // not under the sea's edge
                    bool sky = random.NextFloat() < SkylightChance;
                    cv.Height = (int)(8f + 0.4f * math.cmax(cv.Radii) + random.NextFloat(0f, 4f));
                    int depth = sky ? random.NextInt(5, 11) : random.NextInt(10, 29);
                    if (wet) depth += 4; // thicker under a river
                    cv.Floor = lowest - depth - cv.Height;
                    if (sky)
                    {
                        float2 off = random.NextFloat2(new float2(-0.3f), new float2(0.3f)) * cv.Radii;
                        cv.Skylight = cv.Centre + off;
                        cv.SkyRadius = random.NextFloat(5f, math.min(9f, math.cmin(cv.Radii) * 0.45f) + 0.01f);
                        // No fallen roof by a lake's water or against a river's bed (the water would
                        // hang over the hole); a river's arm into it is made on purpose further on.
                        float clear = cv.SkyRadius + 6f;
                        if (Blocks.Made && Blocks.Wet(cv.Skylight, clear + 4f)) cv.SkyRadius = 0f;
                        int2 a0 = math.max(WorldMap.CellOf(cv.Skylight - clear), 0), a1 = math.min(WorldMap.CellOf(cv.Skylight + clear), Size - 1);
                        for (int z = a0.y; z <= a1.y && cv.SkyRadius > 0f; z++)
                        for (int x = a0.x; x <= a1.x; x++)
                        {
                            int k = map.Index(new int2(x, z));
                            float2 middle = (new float2(x, z) + 0.5f) * WorldMap.CellSize;
                            bool lake = LakeAt[k] >= 0 && TerrainGenerator.LakeEdge(middle, Lakes[LakeAt[k]], SeedOffset) < clear;
                            bool riverBed = map.IsRiver(k) && math.distance(middle, cv.Skylight) < cv.SkyRadius + 3f;
                            if (lake || riverBed) { cv.SkyRadius = 0f; break; }
                        }
                    }
                    cv.Wet = sky || random.NextFloat() < 0.55f;
                    cv.WaterTop = cv.Floor + 1;
                    Caverns.Add(cv);
                }

                // Tunnels: each cavern to its nearest (once a pair), and some out to a hillside.
                for (int i = 0; i < Caverns.Length; i++)
                {
                    Cavern a = Caverns[i];
                    int nearest = -1;
                    float best = 300f;
                    for (int j = 0; j < Caverns.Length; j++)
                    {
                        if (j == i) continue;
                        float d = math.distance(a.Centre, Caverns[j].Centre);
                        if (d < best) { best = d; nearest = j; }
                    }
                    var random = Random.CreateFromIndex(math.hash(new uint2((uint)i, salt ^ 0x54554E4Eu)));
                    if (nearest >= 0)
                    {
                        // Once a pair: the lower index makes it, unless the other's nearest is elsewhere.
                        bool mine = nearest > i || NearestOf(nearest) != i;
                        Cavern b = Caverns[nearest];
                        var tunnel = new CaveTunnel
                        {
                            A = a.Centre, B = b.Centre, FloorA = a.Floor, FloorB = b.Floor,
                            Radius = random.NextFloat(2.2f, 3.2f), Height = random.NextInt(4, 7),
                            Wet = (a.Wet || b.Wet) && random.NextFloat() < 0.5f,
                        };
                        if (mine && Underground(tunnel, ctx)) Tunnels.Add(tunnel);
                    }
                    // Generator 20: every cavern opens to a hillside where one is near, so caves show
                    // as mouths in the slopes and not only as holes from above.
                    if (random.NextFloat() < (Version >= 20 ? 1f : 0.65f) && TryMouth(a, ctx, ref random, out CaveTunnel mouth)) Tunnels.Add(mouth);
                }

                // A river's arm into a skylight: the nearest level stretch of river within reach,
                // its way to the rim never lower than the river (the channel keeps its water).
                for (int i = 0; i < Caverns.Length; i++)
                {
                    Cavern cv = Caverns[i];
                    if (cv.SkyRadius <= 0f || Blocks.Made) continue; // no mundo novo a água toda já está desenhada
                    float best = 80f;
                    bool found = false;
                    Sinkhole sink = default;
                    int2 lo = math.max(WorldMap.CellOf(cv.Skylight - 80f), 0), hi = math.min(WorldMap.CellOf(cv.Skylight + 80f), Size - 1);
                    for (int z = lo.y; z <= hi.y; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        int k = map.Index(new int2(x, z));
                        if (!map.IsRiver(k) || RiverDrop[k] <= 1f || RiverIn[k] != RiverOut[k]) continue;
                        TerrainGenerator.RiverSegment(map, k, SeedOffset, out float2 ra, out float2 rb);
                        float2 from = (ra + rb) * 0.5f;
                        float d = math.distance(from, cv.Skylight);
                        if (d >= best || d < cv.SkyRadius + 6f) continue;
                        int level = TerrainGenerator.LevelHeight(RiverIn[k], map);
                        if (level < cv.Floor + 8) continue; // it must fall into the hole
                        float2 dir = (cv.Skylight - from) / d;
                        float2 to = cv.Skylight - dir * (cv.SkyRadius - 1f);
                        bool holds = true;
                        for (float s = 4f; s < d - cv.SkyRadius && holds; s += 2f)
                            if (TerrainGenerator.NaturalLevel(from + dir * s, ctx) < level) holds = false;
                        if (!holds) continue;
                        best = d;
                        found = true;
                        sink = new Sinkhole { From = from, To = to, Level = level };
                    }
                    if (found) Sinks.Add(sink);
                }
            }

            int NearestOf(int i)
            {
                int nearest = -1;
                float best = 300f;
                for (int j = 0; j < Caverns.Length; j++)
                {
                    if (j == i) continue;
                    float d = math.distance(Caverns[i].Centre, Caverns[j].Centre);
                    if (d < best) { best = d; nearest = j; }
                }
                return nearest;
            }

            /// <summary>Does a tunnel stay under the ground (a roof of three) nearly all the way? A
            /// short break into a valley's side is a window; a long one, no tunnel.</summary>
            bool Underground(in CaveTunnel t, in TerrainContext ctx)
            {
                float len = math.distance(t.A, t.B);
                int breaks = 0;
                for (float s = 0f; s <= len; s += 6f)
                {
                    float tt = s / math.max(len, 1f);
                    int floor = t.FloorA + (int)math.round((t.FloorB - t.FloorA) * tt);
                    if (TerrainGenerator.NaturalLevel(math.lerp(t.A, t.B, tt), ctx) - (floor + 1 + t.Height) < 3) breaks++;
                }
                return breaks <= 2;
            }

            /// <summary>A way out of a cavern to a hillside lower than its roof (but not below its
            /// floor): the nearest such ground in twelve directions; the tunnel climbs to it and runs
            /// a little past, so it opens in the slope as a cave mouth.</summary>
            bool TryMouth(in Cavern cv, in TerrainContext ctx, ref Random random, out CaveTunnel mouth)
            {
                mouth = default;
                float2 world = Size * WorldMap.CellSize;
                float bestDist = float.MaxValue;
                float2 bestAt = default, bestDir = default;
                int bestGround = 0;
                float spin = random.NextFloat(0f, math.PI / 6f);
                for (int k = 0; k < 12; k++)
                {
                    float a = spin + k * math.PI / 6f;
                    var dir = new float2(math.cos(a), math.sin(a));
                    for (float dist = math.cmax(cv.Radii) + 18f; dist <= math.cmax(cv.Radii) + 90f; dist += 12f)
                    {
                        float2 at = cv.Centre + dir * dist;
                        if (math.any(at < 20f) || math.any(at > world - 20f)) break;
                        int ground = TerrainGenerator.NaturalLevel(at, ctx);
                        if (ground < WorldMap.SeaLevel + 2) break;
                        if (ground <= cv.Floor + cv.Height - 3 && ground >= cv.Floor - 2)
                        {
                            if (dist < bestDist) { bestDist = dist; bestAt = at; bestDir = dir; bestGround = ground; }
                            break;
                        }
                    }
                }
                if (bestDist == float.MaxValue) return false;
                mouth = new CaveTunnel
                {
                    A = cv.Centre, B = bestAt + bestDir * 6f, FloorA = cv.Floor, FloorB = bestGround,
                    Radius = random.NextFloat(2.6f, 3.6f), Height = random.NextInt(5, 8), Wet = false,
                };
                return true;
            }
        }
    }
}
