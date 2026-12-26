using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>Os números da camada profunda (H4-1, Parte A): grade, chance, fundura e tamanho dos
    /// salões profundos, a fenda que os liga aos de cima e o que nasce neles.</summary>
    public static class DeepRules
    {
        public const int Grid = 216;
        public const float HallChance = 0.5f;
        /// <summary>O teto do salão fica tanto abaixo do chão mais baixo sobre ele.</summary>
        public const int RoofDepthMin = 48, RoofDepthMax = 72;
        public const float RadiusMin = 24f, RadiusMax = 44f;
        /// <summary>Altura da cúpula: 12 + 0,5 × raio.</summary>
        public const float DomeBase = 12f, DomePerRadius = 0.5f;
        public const float LakeChance = 0.75f;
        /// <summary>Rocha mínima entre o chão do salão e a rocha-mãe.</summary>
        public const int MinRockBelow = 12;
        /// <summary>A fenda procura um salão de cima até esta distância (centro a centro).</summary>
        public const float FissureReach = 300f;
        /// <summary>Salões profundos vizinhos até esta distância se ligam por túnel.</summary>
        public const float DeepLinkReach = 350f;
        public const float FissureRadiusMin = 2.5f, FissureRadiusMax = 3f;
        /// <summary>Altura do túnel no meio: subir um degrau de 2 pede 5 de ar sobre o chão (corpo
        /// de 3 e a subida), e isso tem de valer numa faixa larga, não só no eixo.</summary>
        public const int TunnelHeightMin = 6, TunnelHeightMax = 8;
        /// <summary>A fenda nunca sobe mais que isto por bloco andado (degraus de 2 a cada 2 blocos ou mais).</summary>
        public const float FissureSlope = 0.85f;

        public const int CrystalClustersMin = 3, CrystalClustersMax = 6;
        public const int CrystalBlocksMin = 3, CrystalBlocksMax = 7;
        public const int GlowMushroomsMin = 6, GlowMushroomsMax = 14;
        /// <summary>Cogumelo luminoso só a até tantos blocos da água do lago profundo.</summary>
        public const float GlowMushroomWater = 4f;
        public const float NestChance = 0.7f;

        /// <summary>Ruínas por mundo (BASE-4): 6, 8 e 10; o mundo de teste fica com as que couberem.</summary>
        public static int Ruins(WorldSize size) => size switch
        {
            WorldSize.Small => 6,
            WorldSize.Large => 10,
            _ => 8,
        };
        /// <summary>Uma ruína fica a mais disto de outra.</summary>
        public const float RuinSpacing = 250f;
        /// <summary>Garantias (25/12): faltando salão para as ruínas, salões a mais nascem a esta distância de um
        /// salão de cima que possa ser aberto, com esta folga dos outros, em até tantas tentativas.</summary>
        public const float ExtraNear = 30f, ExtraFar = 220f, ExtraGap = 10f;
        public const int ExtraTries = 600;
        /// <summary>A sala da ruína: 9 × 9 de base e 5 de altura (paredes de 4 e o teto).</summary>
        public const int RuinSide = 9, RuinWalls = 4;
    }

    /// <summary>Um salão da camada profunda (H4-1): como o salão de cima, mais fundo e mais largo,
    /// nunca aberto ao céu; o ninho dos rastejantes e a ruína, se tiver.</summary>
    public struct DeepHall
    {
        public float2 Centre;
        public float2 Radii;
        public float Angle;
        /// <summary>O bloco do chão no ponto mais baixo e a altura livre no meio.</summary>
        public int Floor;
        public int Height;
        public bool Wet;
        public int WaterTop;
        /// <summary>Onde a fenda entra no salão (o pé dela).</summary>
        public int3 Entry;
        /// <summary>O salão de cima a que a fenda leva (-1: só ligado a outro profundo).</summary>
        public int Upper;
        /// <summary>O canto do ninho 2 × 2 (os pés de quem fica sobre ele), se tiver.</summary>
        public bool HasNest;
        public int3 Nest;
        /// <summary>A ruína: o canto da sala (x, z), o lado da porta (0 -x, 1 +x, 2 -z, 3 +z).</summary>
        public bool HasRuin;
        public int2 RuinCorner;
        public byte RuinDoorSide;

        public float Reach => math.cmax(Radii);

        /// <summary>O chão da sala da ruína (o bloco pisado).</summary>
        public int RuinFloor => Floor + 1;
        /// <summary>Os blocos da porta (o de baixo; o de cima é +1 em y).</summary>
        public int3 RuinDoor
        {
            get
            {
                int mid = DeepRules.RuinSide / 2, last = DeepRules.RuinSide - 1;
                int2 c = RuinCorner;
                int y = RuinFloor + 1;
                return RuinDoorSide switch
                {
                    0 => new int3(c.x, y, c.y + mid),
                    1 => new int3(c.x + last, y, c.y + mid),
                    2 => new int3(c.x + mid, y, c.y),
                    _ => new int3(c.x + mid, y, c.y + last),
                };
            }
        }
        /// <summary>A arca antiga, junto à parede do fundo.</summary>
        public int3 RuinChest
        {
            get
            {
                int mid = DeepRules.RuinSide / 2, last = DeepRules.RuinSide - 2;
                int2 c = RuinCorner;
                int y = RuinFloor + 1;
                return RuinDoorSide switch
                {
                    0 => new int3(c.x + last, y, c.y + mid),
                    1 => new int3(c.x + 1, y, c.y + mid),
                    2 => new int3(c.x + mid, y, c.y + last),
                    _ => new int3(c.x + mid, y, c.y + 1),
                };
            }
        }
        /// <summary>Onde a sentinela dorme: diante da arca.</summary>
        public int3 RuinSentinel
        {
            get
            {
                int3 chest = RuinChest;
                return RuinDoorSide switch
                {
                    0 => chest + new int3(-2, 0, 0),
                    1 => chest + new int3(2, 0, 0),
                    2 => chest + new int3(0, 0, -2),
                    _ => chest + new int3(0, 0, 2),
                };
            }
        }
    }

    /// <summary>Um túnel da camada profunda: a fenda (de um salão profundo a um de cima, em degraus
    /// de 2) ou a ligação entre dois salões profundos.</summary>
    public struct DeepTunnel
    {
        public float2 A, B;
        public int FloorA, FloorB;
        public float Radius;
        public int Height;
        /// <summary>O salão profundo de cada ponta (-1: a ponta de cima de uma fenda, ou o meio dela).</summary>
        public int HallA, HallB;
        public bool Fissure;
    }

    /// <summary>
    /// A camada profunda do relevo natural (H4-1, Parte A): salões numa grade de 216, 48 a 72
    /// blocos sob o chão mais baixo, cada um com caminho a pé até um salão de cima (a fenda) ou a
    /// outro profundo que tenha; cristal, cogumelo luminoso, ninho e ruína como blocos fixos.
    /// <see cref="Carve"/> corta o vão profundo de uma coluna (um segundo vão, além do de cima).
    /// </summary>
    public static class DeepKarst
    {
        public static void Build(ref WorldMap map, float2 seedOffset, NativeArray<bool> canOpen, Allocator allocator)
        {
            var halls = new NativeList<DeepHall>(16, Allocator.TempJob);
            var tunnels = new NativeList<DeepTunnel>(32, Allocator.TempJob);
            var props = new NativeHashMap<int3, ushort>(1024, allocator);
            var propColumns = new NativeHashSet<int2>(1024, allocator);
            if (TerrainStyles.UsesNaturalLevels(map.Style))
            {
                new PlaceJob
                {
                    Height = map.Height, Flow = map.Flow, Downstream = map.Downstream, RiverNear = map.RiverNear,
                    RiverIn = map.RiverIn, RiverOut = map.RiverOut, RiverDrop = map.RiverDrop,
                    Size = map.Size, CoastSide = map.CoastSide, SeedOffset = seedOffset, Version = map.Version, Style = map.Style,
                    MinRiverFlow = map.MinRiverFlow, Blocks = map.Blocks, CaveDraw = map.CaveDraw, Caverns = map.Caverns,
                    CanOpen = canOpen, Needed = Hearth.Village.CaveRules.Tablets,
                    Halls = halls, Tunnels = tunnels, Props = props, PropColumns = propColumns,
                }.Schedule().Complete();
            }
            map.DeepHalls = new NativeArray<DeepHall>(halls.AsArray(), allocator);
            map.DeepTunnels = new NativeArray<DeepTunnel>(tunnels.AsArray(), allocator);
            map.DeepProps = props;
            map.DeepPropColumns = propColumns;
            halls.Dispose();
            tunnels.Dispose();

            map.DeepAt = new NativeParallelMultiHashMap<int, int>(64, allocator);
            int id = 0;
            foreach (DeepHall h in map.DeepHalls) Mark(ref map, h.Centre - h.Reach * 1.25f, h.Centre + h.Reach * 1.25f, id++);
            foreach (DeepTunnel t in map.DeepTunnels)
            {
                float reach = t.Radius * 1.4f + Meander + 2f;
                Mark(ref map, math.min(t.A, t.B) - reach, math.max(t.A, t.B) + reach, id++);
            }
        }

        static void Mark(ref WorldMap map, float2 lo, float2 hi, int id)
        {
            int2 a = math.max(WorldMap.CellOf(lo), 0), b = math.min(WorldMap.CellOf(hi), map.Size - 1);
            for (int z = a.y; z <= b.y; z++)
            for (int x = a.x; x <= b.x; x++)
                map.DeepAt.Add(map.Index(new int2(x, z)), id);
        }

        const float Meander = 5f;

        // ------------------------------------------------------------------ forma

        /// <summary>O vão de um salão profundo sobre o centro de uma coluna: o chão (bloco pisado),
        /// o teto, e quão longe do meio (0 no meio, 1 na parede).</summary>
        public static bool HallSpan(float2 c, in DeepHall h, out int floor, out int top, out float rr)
        {
            floor = top = 0;
            rr = 1f;
            float2 d = c - h.Centre;
            float cs = math.cos(-h.Angle), sn = math.sin(-h.Angle);
            float2 q = new float2(d.x * cs - d.y * sn, d.x * sn + d.y * cs) / h.Radii;
            float r = math.length(q);
            float wobble = 1f + noise.snoise(c * 0.05f + h.Centre * 0.011f) * 0.12f;
            if (r >= wobble) return false;
            rr = r / wobble;
            float dome = math.sqrt(math.max(0f, 1f - rr * rr));
            floor = h.Floor + (int)math.floor(math.max(0f, noise.snoise(c * 0.11f + 5.1f) * 1.8f + rr * rr * 3.2f));
            if (h.HasRuin && InRuinPad(c, h)) floor = h.RuinFloor;
            top = h.Floor + 2 + (int)((h.Height - 2) * math.pow(dome, 0.55f) + noise.snoise(c * 0.15f + 9.7f) * 1.6f);
            return top > floor + 1;
        }

        /// <summary>A coluna está sob a ruína ou na volta dela (um bloco), onde o chão é plano.</summary>
        public static bool InRuinPad(float2 c, in DeepHall h)
        {
            int2 col = (int2)math.floor(c);
            return math.all(col >= h.RuinCorner - 1) && math.all(col <= h.RuinCorner + DeepRules.RuinSide);
        }

        /// <summary>Lago: só nas colunas cujo chão não passa do chão mais baixo.</summary>
        public static bool LakeColumn(in DeepHall h, int floor) => h.Wet && floor <= h.Floor;

        static bool TunnelSpan(float2 c, in DeepTunnel t, out int floor, out int top)
        {
            floor = top = 0;
            float2 ab = t.B - t.A;
            float len = math.max(math.length(ab), 1f);
            float2 dir = ab / len, side = new float2(-dir.y, dir.x);
            float along = math.dot(c - t.A, dir);
            if (along < -t.Radius || along > len + t.Radius) return false;
            float tt = math.saturate(along / len);
            float wiggle = noise.snoise(new float2(along * 0.025f, t.A.x * 0.013f + t.B.y * 0.019f)) * Meander
                         * math.saturate(math.min(along, len - along) / 20f);
            float across = math.dot(c - t.A, side) - wiggle;
            float radius = t.Radius * (1f + noise.snoise(c * 0.13f + 6.3f) * 0.2f);
            if (math.abs(across) >= radius) return false;
            // Degraus de 2, a subida de um aldeão.
            floor = t.FloorA + 2 * (int)math.round((t.FloorB - t.FloorA) * tt / 2f);
            float arch = math.sqrt(math.max(0f, 1f - (across / radius) * (across / radius)));
            top = floor + 1 + (int)(t.Height * arch);
            return top > floor + 1;
        }

        /// <summary>
        /// O vão profundo de uma coluna (só no relevo natural): salões e túneis profundos juntos
        /// num vão. deepKind: 1 salão, 2 túnel; deepHall: o salão (-1 num túnel).
        /// </summary>
        public static void Carve(float2 p, in TerrainContext ctx, int surface, ref int deepFloor, ref int deepHeight,
            ref int deepWater, ref byte deepKind, ref int deepHall)
        {
            ref readonly WorldMap map = ref ctx.Map;
            if (!map.DeepAt.IsCreated || map.DeepAt.Count() == 0) return;
            float2 c = p + 0.5f;
            int2 cell = WorldMap.CellOf(c);
            if (!map.InBounds(cell)) return;
            int key = map.Index(cell);
            int halls = map.DeepHalls.Length;
            if (!map.DeepAt.TryGetFirstValue(key, out int id, out NativeParallelMultiHashMapIterator<int> it)) return;
            do
            {
                int floor, top;
                bool hall = id < halls;
                if (hall)
                {
                    DeepHall h = map.DeepHalls[id];
                    if (!HallSpan(c, h, out floor, out top, out _)) continue;
                    if (LakeColumn(h, floor)) deepWater = math.max(deepWater, h.WaterTop);
                    deepKind = 1;
                    deepHall = id;
                }
                else
                {
                    if (!TunnelSpan(c, map.DeepTunnels[id - halls], out floor, out top)) continue;
                    if (deepKind != 1) deepKind = 2;
                }
                top = math.min(top, surface - TerrainGenerator.MinCaveRoof);
                if (top <= floor + 1) continue;
                if (deepHeight > 0)
                {
                    int lo = math.min(floor, deepFloor), hi = math.max(top, deepFloor + deepHeight);
                    floor = lo;
                    top = hi;
                }
                deepFloor = floor;
                deepHeight = top - floor;
            } while (map.DeepAt.TryGetNextValue(out id, ref it));
        }

        /// <summary>O salão profundo sob uma coluna, pelo vão dela (-1: nenhum).</summary>
        public static int HallAt(int2 column, in TerrainContext ctx, out DeepHall hall)
        {
            hall = default;
            ref readonly WorldMap map = ref ctx.Map;
            if (!map.DeepAt.IsCreated || !map.DeepHalls.IsCreated) return -1;
            float2 c = (float2)column + 0.5f;
            int2 cell = WorldMap.CellOf(c);
            if (!map.InBounds(cell)) return -1;
            if (!map.DeepAt.TryGetFirstValue(map.Index(cell), out int id, out var it)) return -1;
            int best = -1;
            float nearest = float.MaxValue;
            do
            {
                if (id >= map.DeepHalls.Length) continue;
                DeepHall h = map.DeepHalls[id];
                float d = math.distancesq(c, h.Centre) / (h.Reach * h.Reach);
                if (d < 1.6f && d < nearest) { nearest = d; best = id; }
            } while (map.DeepAt.TryGetNextValue(out id, ref it));
            if (best >= 0) hall = map.DeepHalls[best];
            return best;
        }

        // ------------------------------------------------------------------ colocação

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
            [ReadOnly] public NativeArray<Cavern> Caverns;
            /// <summary>Garantias (25/12): o salão de cima tem ou pode ganhar entrada a pé; e quantas ruínas assim o mundo pede.</summary>
            [ReadOnly] public NativeArray<bool> CanOpen;
            public int Needed;
            public int2 Size;
            public int CoastSide;
            public float2 SeedOffset;
            public int Version;
            public byte Style;
            public float MinRiverFlow;
            [ReadOnly] public Geo.GeoBlocks Blocks;
            public uint CaveDraw;
            public NativeList<DeepHall> Halls;
            public NativeList<DeepTunnel> Tunnels;
            public NativeHashMap<int3, ushort> Props;
            public NativeHashSet<int2> PropColumns;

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
                uint salt = math.hash(math.asuint(SeedOffset)) ^ 0x44454550u ^ (CaveDraw * 0x9E3779B9u);
                int2 squares = Size * WorldMap.CellSize / DeepRules.Grid;
                int bottom = VoxelWorldBootstrap.DefaultMinY + 1 + DeepRules.MinRockBelow;

                // Os salões.
                var raw = new NativeList<DeepHall>(16, Allocator.Temp);
                for (int sz = 0; sz < squares.y; sz++)
                for (int sx = 0; sx < squares.x; sx++)
                {
                    var random = Random.CreateFromIndex(math.hash(new uint3((uint)sx, (uint)sz, salt)));
                    if (random.NextFloat() >= DeepRules.HallChance) continue;
                    float2 centre = (new float2(sx, sz) + random.NextFloat2(new float2(0.3f), new float2(0.7f))) * DeepRules.Grid;
                    if (TryHall(centre, ref random, ctx, bottom, out DeepHall h)) raw.Add(h);
                }

                // A fenda de cada um até o salão de cima mais próximo que der.
                var tunnels = new NativeList<DeepTunnel>(32, Allocator.Temp);
                for (int i = 0; i < raw.Length; i++)
                {
                    DeepHall h = raw[i];
                    var random = Random.CreateFromIndex(math.hash(new uint2((uint)i, salt ^ 0x46454E44u)));
                    // Os de cima pela distância, até 300.
                    for (int tries = 0; tries < 4; tries++)
                    {
                        int best = -1;
                        float bestD = DeepRules.FissureReach;
                        for (int j = 0; j < Caverns.Length; j++)
                        {
                            float d = math.distance(h.Centre, Caverns[j].Centre);
                            if (d >= bestD) continue;
                            bool tried = false;
                            for (int k = 0; k < tries; k++) if (Tried(k) == j) tried = true;
                            if (!tried) { bestD = d; best = j; }
                        }
                        if (best < 0) break;
                        Remember(tries, best);
                        if (TryFissure(i, h, Caverns[best], ctx, ref random, tunnels, out int3 entry))
                        {
                            h.Upper = best;
                            h.Entry = entry;
                            raw[i] = h;
                            break;
                        }
                    }
                }

                // Vizinhos profundos até 350, cada um ao mais próximo (uma vez por par).
                for (int i = 0; i < raw.Length; i++)
                {
                    int nearest = NearestDeep(raw, i);
                    if (nearest < 0) continue;
                    bool mine = nearest > i || NearestDeep(raw, nearest) != i;
                    if (!mine) continue;
                    var random = Random.CreateFromIndex(math.hash(new uint2((uint)i, salt ^ 0x4C494E4Bu)));
                    DeepHall a = raw[i], b = raw[nearest];
                    var t = new DeepTunnel
                    {
                        A = a.Centre, B = b.Centre, FloorA = a.Floor + 1, FloorB = b.Floor + 1,
                        Radius = random.NextFloat(2.5f, 3.2f), Height = random.NextInt(DeepRules.TunnelHeightMin, DeepRules.TunnelHeightMax + 1),
                        HallA = i, HallB = nearest,
                    };
                    float len = math.distance(t.A, t.B);
                    if (math.abs(t.FloorB - t.FloorA) > len * DeepRules.FissureSlope) continue;
                    if (Covered(t, ctx)) tunnels.Add(t);
                }
                // Sem fenda própria: também ao profundo mais próximo que tenha uma.
                for (int i = 0; i < raw.Length; i++)
                {
                    if (raw[i].Upper >= 0) continue;
                    int nearest = -1;
                    float best = DeepRules.DeepLinkReach;
                    for (int j = 0; j < raw.Length; j++)
                    {
                        if (j == i || raw[j].Upper < 0) continue;
                        float d = math.distance(raw[i].Centre, raw[j].Centre);
                        if (d < best) { best = d; nearest = j; }
                    }
                    if (nearest < 0 || nearest == NearestDeep(raw, i)) continue;
                    var random = Random.CreateFromIndex(math.hash(new uint2((uint)i, salt ^ 0x4C494E32u)));
                    DeepHall a = raw[i], b = raw[nearest];
                    var t = new DeepTunnel
                    {
                        A = a.Centre, B = b.Centre, FloorA = a.Floor + 1, FloorB = b.Floor + 1,
                        Radius = random.NextFloat(2.5f, 3.2f), Height = random.NextInt(DeepRules.TunnelHeightMin, DeepRules.TunnelHeightMax + 1),
                        HallA = i, HallB = nearest,
                    };
                    if (math.abs(t.FloorB - t.FloorA) > math.distance(t.A, t.B) * DeepRules.FissureSlope) continue;
                    if (Covered(t, ctx)) tunnels.Add(t);
                }

                // Só fica quem tem caminho a pé até uma fenda.
                var group = new NativeArray<int>(raw.Length, Allocator.Temp);
                for (int i = 0; i < raw.Length; i++) group[i] = i;
                for (int pass = 0; pass < raw.Length; pass++)
                {
                    bool changed = false;
                    foreach (DeepTunnel t in tunnels)
                    {
                        if (t.HallA < 0 || t.HallB < 0) continue;
                        int g = math.min(group[t.HallA], group[t.HallB]);
                        if (group[t.HallA] != g || group[t.HallB] != g) { group[t.HallA] = g; group[t.HallB] = g; changed = true; }
                    }
                    if (!changed) break;
                }
                var linked = new NativeArray<bool>(raw.Length, Allocator.Temp);
                for (int i = 0; i < raw.Length; i++) if (raw[i].Upper >= 0) linked[group[i]] = true;
                var remap = new NativeArray<int>(raw.Length, Allocator.Temp);
                for (int i = 0; i < raw.Length; i++)
                {
                    if (!linked[group[i]]) { remap[i] = -1; continue; }
                    remap[i] = Halls.Length;
                    DeepHall kept = raw[i];
                    // Sem fenda própria, a entrada é o túnel do vizinho: conta-se do meio.
                    if (kept.Upper < 0) kept.Entry = new int3((int)kept.Centre.x, kept.Floor + 1, (int)kept.Centre.y);
                    Halls.Add(kept);
                }
                foreach (DeepTunnel t0 in tunnels)
                {
                    DeepTunnel t = t0;
                    int keep = t.HallA >= 0 ? t.HallA : t.HallB;
                    if (keep < 0 || remap[keep] < 0) continue;
                    t.HallA = t.HallA >= 0 ? remap[t.HallA] : -1;
                    t.HallB = t.HallB >= 0 ? remap[t.HallB] : -1;
                    Tunnels.Add(t);
                }

                // Ninho, ruína, cristal e cogumelo luminoso.
                int ruins = DeepRules.Ruins(WorldSizes.OfVoxels(Size * WorldMap.CellSize));
                bool strict = WorldSizes.OfVoxels(Size * WorldMap.CellSize) == WorldSize.Test;
                PickRuins(ruins, strict, salt);
                if (!strict) AddRuinHalls(ruins, salt, ctx, bottom);
                for (int i = 0; i < Halls.Length; i++)
                {
                    var random = Random.CreateFromIndex(math.hash(new uint2((uint)i, salt ^ 0x50524F50u)));
                    DeepHall h = Halls[i];
                    if (random.NextFloat() < DeepRules.NestChance) PlaceNest(ref h, ref random);
                    Halls[i] = h;
                    if (h.HasRuin) StampRuin(h, ref random);
                    PlaceCrystals(h, ref random);
                    if (h.Wet) PlaceGlowMushrooms(h, ref random);
                }
                raw.Dispose();
                tunnels.Dispose();
                group.Dispose();
                linked.Dispose();
                remap.Dispose();
            }

            /// <summary>Um salão profundo com o meio aqui: a fundura, a cúpula e o lago dele; falso se não cabe na rocha.</summary>
            bool TryHall(float2 centre, ref Random random, in TerrainContext ctx, int bottom, out DeepHall h)
            {
                float2 world = Size * WorldMap.CellSize;
                h = new DeepHall
                {
                    Centre = centre,
                    Radii = random.NextFloat2(new float2(DeepRules.RadiusMin), new float2(DeepRules.RadiusMax)),
                    Angle = random.NextFloat(0f, math.PI),
                    Upper = -1,
                };
                float reach = h.Reach * 1.2f;
                if (math.any(h.Centre - reach < 24f) || math.any(h.Centre + reach > world - 24f)) return false;
                int lowest = int.MaxValue;
                for (int j = -2; j <= 2; j++)
                for (int i = -2; i <= 2; i++)
                {
                    float2 off = new float2(i, j) * 0.5f * h.Radii;
                    float cs = math.cos(h.Angle), sn = math.sin(h.Angle);
                    float2 at = h.Centre + new float2(off.x * cs - off.y * sn, off.x * sn + off.y * cs);
                    lowest = math.min(lowest, TerrainGenerator.NaturalLevel(at, ctx));
                }
                h.Height = (int)(DeepRules.DomeBase + DeepRules.DomePerRadius * h.Reach + random.NextFloat(0f, 3f));
                int depth = random.NextInt(DeepRules.RoofDepthMin, DeepRules.RoofDepthMax + 1);
                h.Floor = lowest - depth - h.Height;
                // Nunca encosta num salão de cima: mais fundo, até o limite de 72; senão, nada.
                for (int j = 0; j < Caverns.Length; j++)
                {
                    Cavern cv = Caverns[j];
                    if (math.distance(cv.Centre, h.Centre) > h.Reach * 1.25f + math.cmax(cv.Radii) * 1.25f) continue;
                    h.Floor = math.min(h.Floor, cv.Floor - 8 - h.Height);
                }
                if (lowest - (h.Floor + h.Height) > DeepRules.RoofDepthMax) return false;
                // Rocha de 12 até a rocha-mãe, senão a célula fica sem salão.
                if (h.Floor - 4 < bottom) return false;
                h.Wet = random.NextFloat() < DeepRules.LakeChance;
                h.WaterTop = h.Floor + 1;
                return true;
            }

            /// <summary>
            /// Garantias (25/12): a grade de 216 dá quatro ou cinco salões num mundo pequeno, e são seis tábuas, uma por
            /// ruína. Enquanto faltar ruína (ou ruína cujo salão de cima possa ser aberto), nasce um salão a mais perto
            /// de um salão de cima que abre, com fenda própria e a ruína já dentro.
            /// </summary>
            void AddRuinHalls(int count, uint salt, in TerrainContext ctx, int bottom)
            {
                int placed = 0, ready = 0;
                foreach (DeepHall h in Halls)
                {
                    if (!h.HasRuin) continue;
                    placed++;
                    if (h.Upper >= 0 && CanOpen[h.Upper]) ready++;
                }
                var ways = new NativeList<int>(Caverns.Length, Allocator.Temp);
                for (int j = 0; j < Caverns.Length; j++) if (CanOpen[j]) ways.Add(j);
                var random = Random.CreateFromIndex(salt ^ 0x45585452u);
                var fissure = new NativeList<DeepTunnel>(2, Allocator.Temp);
                for (int k = 0; k < DeepRules.ExtraTries && ways.Length > 0 && (placed < count || ready < Needed); k++)
                {
                    int upper = ways[random.NextInt(ways.Length)];
                    float turn = random.NextFloat(0f, 2f * math.PI);
                    float2 centre = Caverns[upper].Centre + new float2(math.cos(turn), math.sin(turn)) * random.NextFloat(DeepRules.ExtraNear, DeepRules.ExtraFar);
                    if (!TryHall(centre, ref random, ctx, bottom, out DeepHall h) || !Apart(h)) continue;
                    fissure.Clear();
                    if (!TryFissure(Halls.Length, h, Caverns[upper], ctx, ref random, fissure, out int3 entry)) continue;
                    h.Upper = upper;
                    h.Entry = entry;
                    if (!TryRuinSpot(ref h, ref random)) continue;
                    Halls.Add(h);
                    foreach (DeepTunnel t in fissure) Tunnels.Add(t);
                    placed++;
                    // As ruínas do mundo são sempre as da tabela: a que não abre cede o lugar.
                    for (int i = 0; i < Halls.Length && placed > count; i++)
                    {
                        DeepHall o = Halls[i];
                        if (!o.HasRuin || (o.Upper >= 0 && CanOpen[o.Upper])) continue;
                        o.HasRuin = false;
                        Halls[i] = o;
                        placed--;
                    }
                    ready++;
                }
                fissure.Dispose();
                ways.Dispose();
            }

            /// <summary>Longe dos outros salões profundos e dos túneis deles.</summary>
            bool Apart(in DeepHall h)
            {
                float reach = h.Reach * 1.25f + DeepRules.ExtraGap;
                foreach (DeepHall o in Halls)
                    if (math.distance(o.Centre, h.Centre) < reach + o.Reach * 1.25f) return false;
                foreach (DeepTunnel t in Tunnels)
                {
                    float2 ab = t.B - t.A;
                    float s = math.saturate(math.dot(h.Centre - t.A, ab) / math.max(math.lengthsq(ab), 1f));
                    if (math.distance(t.A + ab * s, h.Centre) < reach + t.Radius + Meander) return false;
                }
                return true;
            }

            FixedList64Bytes<int> _tried;
            int Tried(int k) => _tried[k];
            void Remember(int k, int j)
            {
                if (k == 0) _tried.Clear();
                _tried.Add(j);
            }

            int NearestDeep(NativeList<DeepHall> raw, int i)
            {
                int nearest = -1;
                float best = DeepRules.DeepLinkReach;
                for (int j = 0; j < raw.Length; j++)
                {
                    if (j == i) continue;
                    float d = math.distance(raw[i].Centre, raw[j].Centre);
                    if (d < best) { best = d; nearest = j; }
                }
                return nearest;
            }

            /// <summary>A fenda: da borda do salão de cima (do lado do profundo) até a borda do
            /// profundo, em dois trechos que dão a volta quando a distância não basta para os degraus.</summary>
            bool TryFissure(int hall, in DeepHall h, in Cavern cv, in TerrainContext ctx, ref Random random, NativeList<DeepTunnel> tunnels, out int3 entry)
            {
                entry = default;
                float2 dir = cv.Centre - h.Centre;
                float turn = random.NextFloat(0f, 6.283f);
                dir = math.lengthsq(dir) < 1f ? new float2(math.cos(turn), math.sin(turn)) : math.normalize(dir);
                float2 down = h.Centre + dir * math.cmin(h.Radii) * 0.75f;
                // A boca de cima em chão seco do salão de cima, longe do lago dele (a água desceria).
                float2 up = default;
                int upFloor = 0;
                bool dry = false;
                for (float k = 0.6f; k <= 0.9f && !dry; k += 0.1f)
                {
                    up = cv.Centre - dir * math.cmin(cv.Radii) * k;
                    if (!Karst.CavernColumn(up + 0.5f, cv, out upFloor)) continue;
                    dry = true;
                    for (int dz = -5; dz <= 5 && dry; dz++)
                    for (int dx = -5; dx <= 5 && dry; dx++)
                        if (Karst.CavernColumn(up + new float2(dx, dz) + 0.5f, cv, out int f) && cv.Wet && f <= cv.Floor) dry = false;
                }
                if (!dry) return false;
                if (!HallSpan(down + 0.5f, h, out int downFloor, out _, out _)) return false;
                int drop = upFloor - downFloor;
                if (drop < 8) return false;
                float need = drop / DeepRules.FissureSlope + 6f;
                float chord = math.distance(up, down);
                float half = chord * 0.5f;
                float2 across = chord < 1f ? new float2(-dir.y, dir.x) : new float2(-(down - up).y, (down - up).x) / chord;
                float bend = math.sqrt(math.max(0f, need * need * 0.25f - half * half));
                float radius = random.NextFloat(DeepRules.FissureRadiusMin, DeepRules.FissureRadiusMax);
                int height = random.NextInt(DeepRules.TunnelHeightMin, DeepRules.TunnelHeightMax + 1);
                for (int side = 0; side < 2; side++)
                {
                    float2 mid = (up + down) * 0.5f + across * bend * (side == 0 ? 1f : -1f);
                    float2 world = Size * WorldMap.CellSize;
                    if (math.any(mid < 24f) || math.any(mid > world - 24f)) continue;
                    float l1 = math.distance(up, mid), l2 = math.distance(mid, down);
                    int midFloor = upFloor - 2 * (int)math.round(drop * (l1 / math.max(l1 + l2, 1f)) / 2f);
                    var a = new DeepTunnel { A = up, B = mid, FloorA = upFloor, FloorB = midFloor, Radius = radius, Height = height, HallA = -1, HallB = -1, Fissure = true };
                    var b = new DeepTunnel { A = mid, B = down, FloorA = midFloor, FloorB = downFloor, Radius = radius, Height = height, HallA = -1, HallB = hall, Fissure = true };
                    if (math.abs(a.FloorB - a.FloorA) > math.max(l1, 1f) * DeepRules.FissureSlope + 2) continue;
                    if (math.abs(b.FloorB - b.FloorA) > math.max(l2, 1f) * DeepRules.FissureSlope + 2) continue;
                    if (!Covered(a, ctx) || !Covered(b, ctx)) continue;
                    // A ponta de cima é a do trecho a (HallA -1), a de baixo pertence ao salão.
                    a.HallB = hall;
                    tunnels.Add(a);
                    tunnels.Add(b);
                    entry = new int3((int)math.floor(down.x), downFloor + 1, (int)math.floor(down.y));
                    return true;
                }
                return false;
            }

            /// <summary>O túnel fica sempre sob um teto de três, de ponta a ponta.</summary>
            bool Covered(in DeepTunnel t, in TerrainContext ctx)
            {
                float len = math.distance(t.A, t.B);
                for (float s = 0f; s <= len; s += 4f)
                {
                    float tt = s / math.max(len, 1f);
                    int floor = t.FloorA + (int)math.round((t.FloorB - t.FloorA) * tt);
                    if (TerrainGenerator.NaturalLevel(math.lerp(t.A, t.B, tt), ctx) - (floor + 1 + t.Height) < 4) return false;
                }
                return true;
            }

            void PickRuins(int count, bool strict, uint salt)
            {
                // Pela ordem de um sorteio, espalhadas; sem espaço que baste, mais perto (só nos tamanhos de jogo).
                var order = new NativeArray<ulong>(Halls.Length, Allocator.Temp);
                for (int i = 0; i < Halls.Length; i++) order[i] = ((ulong)math.hash(new uint2((uint)i, salt ^ 0x5255494Eu)) << 32) | (uint)i;
                order.Sort();
                int placed = 0;
                for (int pass = 0; pass < (strict ? 1 : 3) && placed < count; pass++)
                {
                    float spacing = pass == 0 ? DeepRules.RuinSpacing : pass == 1 ? DeepRules.RuinSpacing * 0.5f : 0f;
                    for (int k = 0; k < order.Length && placed < count; k++)
                    {
                        int i = (int)(order[k] & 0xFFFFFFFFUL);
                        DeepHall h = Halls[i];
                        if (h.HasRuin) continue;
                        bool far = true;
                        for (int j = 0; j < Halls.Length && far; j++)
                            if (Halls[j].HasRuin && math.distance(Halls[j].Centre, h.Centre) < spacing) far = false;
                        if (!far) continue;
                        var random = Random.CreateFromIndex(math.hash(new uint2((uint)i, salt ^ 0x524F4F4Du)));
                        if (!TryRuinSpot(ref h, ref random)) continue;
                        Halls[i] = h;
                        placed++;
                    }
                }
                order.Dispose();
            }

            /// <summary>Um lugar para a sala: do lado da parede para o meio, até o teto dar 8 sobre o chão
            /// em toda a base, longe do pé da fenda; a porta de frente para o meio do salão.</summary>
            bool TryRuinSpot(ref DeepHall h, ref Random random)
            {
                float spin = random.NextFloat(0f, 6.283f);
                for (int k = 0; k < 8; k++)
                {
                    float a = spin + k * (math.PI / 4f);
                    float2 dir = new float2(math.cos(a), math.sin(a));
                    for (float rr = 0.8f; rr >= 0.25f; rr -= 0.05f)
                    {
                        float2 centre = h.Centre + dir * h.Reach * rr * 0.8f;
                        int2 corner = (int2)math.floor(centre) - DeepRules.RuinSide / 2;
                        var trial = h;
                        trial.HasRuin = true;
                        trial.RuinCorner = corner;
                        if (math.distance(centre, (float2)h.Entry.xz) < DeepRules.RuinSide + 4f) continue;
                        bool fits = true;
                        for (int z = -1; z <= DeepRules.RuinSide && fits; z++)
                        for (int x = -1; x <= DeepRules.RuinSide && fits; x++)
                        {
                            float2 c = (float2)(corner + new int2(x, z)) + 0.5f;
                            if (!HallSpan(c, trial, out _, out int top, out _) || top < trial.RuinFloor + DeepRules.RuinWalls + 3) fits = false;
                        }
                        if (!fits) continue;
                        float2 toMiddle = h.Centre - centre;
                        trial.RuinDoorSide = math.abs(toMiddle.x) > math.abs(toMiddle.y) ? (byte)(toMiddle.x < 0 ? 0 : 1) : (byte)(toMiddle.y < 0 ? 2 : 3);
                        h = trial;
                        return true;
                    }
                }
                return false;
            }

            void StampRuin(in DeepHall h, ref Random random)
            {
                int side = DeepRules.RuinSide, walls = DeepRules.RuinWalls;
                int y0 = h.RuinFloor + 1;
                int3 door = h.RuinDoor, chest = h.RuinChest;
                for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                {
                    int2 col = h.RuinCorner + new int2(x, z);
                    bool edge = x == 0 || z == 0 || x == side - 1 || z == side - 1;
                    for (int y = y0; y <= y0 + walls; y++)
                    {
                        var v = new int3(col.x, y, col.y);
                        ushort block;
                        if (y == y0 + walls || edge)
                            block = random.NextFloat() < 0.3f ? BlockIds.MossyBrick : BlockIds.StoneBrickDark;
                        else block = BlockIds.Air;
                        if (v.Equals(door) || v.Equals(door + new int3(0, 1, 0))) block = BlockIds.RuinDoor;
                        if (v.Equals(chest)) block = BlockIds.AncientChest;
                        Put(v, block);
                    }
                }
                // Nada nasce colado à porta por fora (fica livre para quem chega).
                int3 outside = door + DoorStep(h.RuinDoorSide);
                Put(outside, BlockIds.Air);
                Put(outside + new int3(0, 1, 0), BlockIds.Air);
            }

            static int3 DoorStep(byte side) => side switch
            {
                0 => new int3(-1, 0, 0),
                1 => new int3(1, 0, 0),
                2 => new int3(0, 0, -1),
                _ => new int3(0, 0, 1),
            };

            void Put(int3 v, ushort block)
            {
                Props[v] = block;
                PropColumns.Add(v.xz);
            }

            bool Taken(int3 v) => Props.ContainsKey(v) || Props.ContainsKey(v - new int3(0, 1, 0));

            /// <summary>O ninho 2 × 2: no ponto do salão mais longe da fenda, em chão seco e plano.</summary>
            void PlaceNest(ref DeepHall h, ref Random random)
            {
                float best = -1f;
                int3 at = default;
                for (int s = 0; s < 96; s++)
                {
                    float a = random.NextFloat(0f, 6.283f), r = math.sqrt(random.NextFloat()) * 0.8f;
                    float2 off = new float2(math.cos(a), math.sin(a)) * r * h.Radii;
                    float cs = math.cos(h.Angle), sn = math.sin(h.Angle);
                    float2 p = math.floor(h.Centre + new float2(off.x * cs - off.y * sn, off.x * sn + off.y * cs));
                    if (!HallSpan(p + 0.5f, h, out int floor, out int top, out _) || LakeColumn(h, floor) || top < floor + 5) continue;
                    if (h.HasRuin && InRuinPad(p + 0.5f, h)) continue;
                    bool flat = true;
                    for (int dz = 0; dz <= 1 && flat; dz++)
                    for (int dx = 0; dx <= 1 && flat; dx++)
                    {
                        float2 q = p + new float2(dx, dz) + 0.5f;
                        if (!HallSpan(q, h, out int f2, out int t2, out _) || f2 != floor || t2 < floor + 5 || (h.HasRuin && InRuinPad(q, h))) flat = false;
                    }
                    if (!flat) continue;
                    float d = math.distance(p, (float2)h.Entry.xz);
                    if (d > best) { best = d; at = new int3((int)p.x, floor + 1, (int)p.y); }
                }
                if (best < 0f) return;
                h.HasNest = true;
                h.Nest = at;
                for (int dz = 0; dz <= 1; dz++)
                for (int dx = 0; dx <= 1; dx++)
                    Put(at + new int3(dx, 0, dz), BlockIds.Nest);
            }

            /// <summary>3 a 6 aglomerados de 3 a 7 blocos, no chão junto à parede, subindo por ela.</summary>
            void PlaceCrystals(in DeepHall h, ref Random random)
            {
                int want = random.NextInt(DeepRules.CrystalClustersMin, DeepRules.CrystalClustersMax + 1);
                int made = 0;
                var cluster = new FixedList512Bytes<int3>();
                var roots = new FixedList128Bytes<int3>();
                for (int tries = 0; tries < 60 && made < want; tries++)
                {
                    float a = random.NextFloat(0f, 6.283f), r = random.NextFloat(0.7f, 0.92f);
                    float2 off = new float2(math.cos(a), math.sin(a)) * r * h.Radii;
                    float cs = math.cos(h.Angle), sn = math.sin(h.Angle);
                    float2 p = math.floor(h.Centre + new float2(off.x * cs - off.y * sn, off.x * sn + off.y * cs));
                    if (!HallSpan(p + 0.5f, h, out int floor, out int top, out _) || LakeColumn(h, floor) || top < floor + 3) continue;
                    if (h.HasRuin && InRuinPad(p + 0.5f, h)) continue;
                    var root = new int3((int)p.x, floor + 1, (int)p.y);
                    if (Taken(root) || math.distance((float2)root.xz, (float2)h.Entry.xz) < 4f) continue;
                    // Aglomerados separados (para serem contados um a um).
                    bool apart = true;
                    for (int k = 0; k < roots.Length; k++) if (math.distance((float3)roots[k], (float3)root) < 12f) apart = false;
                    if (!apart) continue;
                    cluster.Clear();
                    cluster.Add(root);
                    int size = random.NextInt(DeepRules.CrystalBlocksMin, DeepRules.CrystalBlocksMax + 1);
                    for (int g = 0; g < 40 && cluster.Length < size; g++)
                    {
                        int3 from = cluster[random.NextInt(cluster.Length)];
                        int3 step = random.NextInt(6) switch
                        {
                            0 => new int3(1, 0, 0), 1 => new int3(-1, 0, 0), 2 => new int3(0, 0, 1),
                            3 => new int3(0, 0, -1), _ => new int3(0, 1, 0),
                        };
                        int3 v = from + step;
                        bool dup = false;
                        for (int k = 0; k < cluster.Length; k++) if (cluster[k].Equals(v)) dup = true;
                        if (dup || Taken(v)) continue;
                        // No vão (de pé no chão, ou sobre outro cristal) ou na rocha da parede ao lado.
                        bool open = HallSpan((float2)v.xz + 0.5f, h, out int f, out int t, out _);
                        if (open && (LakeColumn(h, f) || v.y <= f || v.y > t - 1)) continue;
                        if (h.HasRuin && InRuinPad((float2)v.xz + 0.5f, h)) continue;
                        cluster.Add(v);
                    }
                    if (cluster.Length < DeepRules.CrystalBlocksMin) continue;
                    for (int k = 0; k < cluster.Length; k++) Put(cluster[k], BlockIds.Crystal);
                    roots.Add(root);
                    made++;
                }
            }

            /// <summary>6 a 14 no chão seco a até 4 blocos da água do lago.</summary>
            void PlaceGlowMushrooms(in DeepHall h, ref Random random)
            {
                int want = random.NextInt(DeepRules.GlowMushroomsMin, DeepRules.GlowMushroomsMax + 1);
                int made = 0;
                for (int tries = 0; tries < 240 && made < want; tries++)
                {
                    float a = random.NextFloat(0f, 6.283f), r = math.sqrt(random.NextFloat()) * 0.6f;
                    float2 off = new float2(math.cos(a), math.sin(a)) * r * h.Radii;
                    float cs = math.cos(h.Angle), sn = math.sin(h.Angle);
                    float2 p = math.floor(h.Centre + new float2(off.x * cs - off.y * sn, off.x * sn + off.y * cs));
                    if (!HallSpan(p + 0.5f, h, out int floor, out int top, out _) || LakeColumn(h, floor) || top < floor + 3) continue;
                    if (h.HasRuin && InRuinPad(p + 0.5f, h)) continue;
                    var at = new int3((int)p.x, floor + 1, (int)p.y);
                    if (Taken(at)) continue;
                    bool water = false;
                    int reach = (int)DeepRules.GlowMushroomWater;
                    for (int dz = -reach; dz <= reach && !water; dz++)
                    for (int dx = -reach; dx <= reach && !water; dx++)
                    {
                        if (dx * dx + dz * dz > reach * reach) continue;
                        if (HallSpan(p + new float2(dx, dz) + 0.5f, h, out int f, out _, out _) && LakeColumn(h, f)) water = true;
                    }
                    if (!water) continue;
                    Put(at, BlockIds.GlowMushroom);
                    made++;
                }
            }
        }
    }
}
