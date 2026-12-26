using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// O mundo pronto, bloco a bloco: a altura do chão, o alto da água e o que há em cada coluna. Feito uma vez, na
    /// criação; o gerador só lê. Os pedaços carregados emendam porque todos leem o mesmo mapa.
    /// </summary>
    public struct GeoBlocks : IDisposable
    {
        public int Side;
        /// <summary>O bloco mais alto do chão (o leito, debaixo d'água) e o mais alto da água (Dry: seco).</summary>
        [ReadOnly] public NativeArray<short> Ground, Water;
        [ReadOnly] public NativeArray<ushort> Cover;

        public const short Dry = short.MinValue;

        // Cover: bioma (0-1), lugar (2-4), praia (5), barro da margem (6), pedra à mostra (7), mata de 0 a 7 (8-10),
        // beira de rio de 0 a 7 (11-13), pedra solta em cima do chão (14), cascalho de vau (15).
        public const int PlaceAt = 2, WoodsAt = 8, BankAt = 11;
        public const ushort Beach = 1 << 5, Clay = 1 << 6, Rock = 1 << 7, Stone = 1 << 14, Ford = 1 << 15;

        /// <summary>O mundo é da geração nova.</summary>
        public bool Made => Ground.IsCreated && Ground.Length > 0;

        public GeoBlocks(int side, Allocator allocator)
        {
            Side = side;
            Ground = new NativeArray<short>(side * side, allocator, NativeArrayOptions.UninitializedMemory);
            Water = new NativeArray<short>(side * side, allocator, NativeArrayOptions.UninitializedMemory);
            Cover = new NativeArray<ushort>(side * side, allocator, NativeArrayOptions.UninitializedMemory);
        }

        /// <summary>O índice de uma coluna (as de fora do mundo leem a da borda).</summary>
        public int Index(int2 column)
        {
            column = math.clamp(column, 0, Side - 1);
            return column.x + column.y * Side;
        }

        public static GeoPlace PlaceOf(ushort cover) => (GeoPlace)((cover >> PlaceAt) & 7);
        public static Biome BiomeOf(ushort cover) => (Biome)(cover & 3);
        public static int WoodsOf(ushort cover) => (cover >> WoodsAt) & 7;

        public void Dispose()
        {
            if (Ground.IsCreated) Ground.Dispose();
            if (Water.IsCreated) Water.Dispose();
            if (Cover.IsCreated) Cover.Dispose();
        }

        /// <summary>Grava um mundo bloco a bloco.</summary>
        public static GeoBlocks Bake(GeoWorld w, Allocator allocator)
        {
            int side = (int)w.Plan.Side, n = w.Height.Length;
            var blocks = new GeoBlocks(side, allocator);
            var salt = new NativeArray<float>(n, Allocator.TempJob);
            var level = new NativeArray<short>(n, Allocator.TempJob);
            var edge = new NativeArray<sbyte>(side * side, Allocator.TempJob);
            var river = new NativeArray<short>(side * side, Allocator.TempJob);
            JobHandle h = new LevelJob { Size = w.Size, Cell = w.Cell, Height = w.Height, Water = w.Water, River = w.River, Flow = w.Flow, Down = w.Down, Line = w.Line, Level = level, Salt = salt }.Schedule();
            h = new StampJob { Size = w.Size, Side = side, Cell = w.Cell, Seed = w.Plan.Seed, Height = w.Height, River = w.River, Down = w.Down, Line = w.Line, Level = level, Edge = edge, Surface = river, Plan = w.Plan }.Schedule(h);
            h = new BlockJob
            {
                Plan = w.Plan, Size = w.Size, Side = side, Cell = w.Cell, Height = w.Height, WaterOf = w.Water, River = w.River, Humidity = w.Humidity,
                BiomeAt = w.Biome, PlaceAt = w.Place, Woods = w.Woods, Rock = w.Rock, Level = level, Salt = salt, Edge = edge, Surface = river,
                Ground = blocks.Ground, Water = blocks.Water, Cover = blocks.Cover,
            }.Schedule(side * side, side, h);
            new HoldJob { Side = side, Ground = blocks.Ground, Water = blocks.Water, Cover = blocks.Cover }.Schedule(h).Complete();
            salt.Dispose(); level.Dispose(); edge.Dispose(); river.Dispose();
            return blocks;
        }
    }

    /// <summary>
    /// Os patamares: faixas de altura baixas na planície (3 a 6 blocos, que uma rampa de degraus de 2 vence) e altas na
    /// serra (até 20, um paredão). Cada faixa é quase toda plana e sobe no fim dela.
    /// </summary>
    public static class GeoTerraces
    {
        /// <summary>A parte plana de uma faixa; onde o rio começa a descer; o fundo de um degrau que dá para subir.</summary>
        const float Flat = 0.72f, RiverFrom = 0.86f, Tread = 2f;

        /// <summary>O começo da faixa k, em blocos acima do mar.</summary>
        public static int Band(int k) => k <= 0 ? 0 : k == 1 ? 3 : k == 2 ? 6 : k == 3 ? 10 : k == 4 ? 14 : k == 5 ? 19 : k == 6 ? 25 : k == 7 ? 33 : k == 8 ? 43 : k == 9 ? 55 : k == 10 ? 70 : k == 11 ? 87 : 87 + (k - 11) * 19;

        static int Find(float h)
        {
            int k = 0;
            while (h >= Band(k + 1)) k++;
            return k;
        }

        /// <summary>O chão para uma altura lisa e a inclinação dela ali (blocos por bloco).</summary>
        public static int Ground(float h, float slope)
        {
            if (h <= 0f) return 0;
            int k = Find(h), lo = Band(k), hi = Band(k + 1);
            float f = (h - lo) / (hi - lo);
            if (f < Flat) return lo;
            float g = (f - Flat) / (1f - Flat);
            int steps = math.max(1, (hi - lo + 1) / 2);
            float riser = (1f - Flat) * (hi - lo) / math.max(slope, 1e-4f);
            // Sem espaço para degraus onde se pisa, é uma parede só.
            if (riser < steps * Tread) return g < 0.5f ? lo : hi;
            return math.min(hi, lo + 2 * (int)math.floor(g * steps));
        }

        /// <summary>O nível de um rio: corre no plano da faixa; na baixa, desce um bloco de cada vez (corredeira); na alta,
        /// de uma vez (cachoeira). Nunca acima do chão da mesma altura.</summary>
        public static int River(float h)
        {
            if (h <= 0f) return 0;
            int k = Find(h), lo = Band(k), hi = Band(k + 1);
            float f = (h - lo) / (hi - lo);
            if (hi - lo > 3) return f < 0.93f ? lo : hi;
            return f < RiverFrom ? lo : lo + (int)math.floor((f - RiverFrom) / (1f - RiverFrom) * (hi - lo));
        }
    }

    /// <summary>O nível inteiro de cada trecho de rio e de cada lago (só desce rio abaixo), e a distância até o mar.</summary>
    [BurstCompile]
    struct LevelJob : IJob
    {
        public int Size;
        public float Cell;
        [ReadOnly] public NativeArray<float> Height, Water, River, Flow;
        [ReadOnly] public NativeArray<int> Down;
        [ReadOnly] public NativeArray<byte> Line;
        public NativeArray<short> Level;
        public NativeArray<float> Salt;

        struct MostFirst : System.Collections.Generic.IComparer<int>
        {
            [ReadOnly] public NativeArray<float> Flow;
            public int Compare(int a, int b) { int c = Flow[a].CompareTo(Flow[b]); return c != 0 ? c : a.CompareTo(b); }
        }

        public void Execute()
        {
            int n = Size * Size;
            var order = new NativeList<int>(4096, Allocator.Temp);
            for (int i = 0; i < n; i++)
            {
                Level[i] = 0;
                Salt[i] = Height[i] < 0f ? 0f : 1e6f;
                if (Height[i] >= 0f && Water[i] > Height[i]) Level[i] = (short)GeoTerraces.River(Water[i]);
                if (Line[i] != 0) order.Add(i);
            }
            // A vazão só cresce rio abaixo: da menor para a maior é da nascente para a foz.
            order.Sort(new MostFirst { Flow = Flow });
            for (int k = 0; k < order.Length; k++)
            {
                int i = order[k], d = Down[i];
                if (d >= 0 && Line[d] != 0 && Level[d] > Level[i]) Level[d] = Level[i];
            }
            order.Dispose();
            ClimateJob.Spread(Salt, Size, Cell);
        }
    }

    /// <summary>
    /// Os rios desenhados em blocos: cada trecho, alisado, marca as colunas perto dele com a distância até a beira do canal
    /// (negativa dentro dele) e o nível da água ali.
    /// </summary>
    [BurstCompile]
    struct StampJob : IJob
    {
        public GeoPlan Plan;
        public int Size, Side;
        public float Cell;
        public uint Seed;
        [ReadOnly] public NativeArray<float> Height, River;
        [ReadOnly] public NativeArray<int> Down;
        [ReadOnly] public NativeArray<byte> Line;
        [ReadOnly] public NativeArray<short> Level;
        public NativeArray<sbyte> Edge;
        public NativeArray<short> Surface;

        public const int Reach = 18;
        public const sbyte Far = 100;

        public void Execute()
        {
            for (int i = 0; i < Edge.Length; i++) { Edge[i] = Far; Surface[i] = 0; }
            int n = Size * Size;
            var up = new NativeArray<int>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) up[i] = -1;
            for (int i = 0; i < n; i++)
                if (Line[i] != 0 && Down[i] >= 0 && (up[Down[i]] < 0 || River[i] > River[up[Down[i]]])) up[Down[i]] = i;
            for (int i = 0; i < n; i++)
            {
                if (Line[i] == 0 || Height[i] < 0f) continue;
                int d = Down[i];
                bool lake = River[i] <= 0f;
                if (d < 0 || (lake && River[d] <= 0f && Height[d] >= 0f)) continue;
                float2 a = Soft(i, up), b = Soft(d, up);
                float ha = lake ? River[d] : River[i], hb = Height[d] < 0f || River[d] <= 0f ? ha : River[d];
                if (Height[d] < 0f) b += math.normalizesafe(b - a) * 14f; // entra no mar
                Draw(a, b, ha, hb, Level[i], Height[d] < 0f ? (short)0 : Level[d]);
            }
            up.Dispose();
        }

        float2 At(int i) => (new float2(i % Size, i / Size) + 0.5f) * Cell;

        /// <summary>O ponto do rio alisado pelos vizinhos dele rio acima e rio abaixo.</summary>
        float2 Soft(int i, NativeArray<int> up)
        {
            float2 sum = At(i) * 3f;
            float all = 3f;
            int d = i, u = i;
            for (int k = 0; k < 3; k++)
            {
                float w = 2f - k * 0.6f;
                if (d >= 0 && Down[d] >= 0) { d = Down[d]; sum += At(d) * w; all += w; }
                if (u >= 0 && up[u] >= 0) { u = up[u]; sum += At(u) * w; all += w; }
            }
            return sum / all;
        }

        void Draw(float2 a, float2 b, float ha, float hb, short from, short to)
        {
            float reach = math.max(ha, hb) + Reach;
            int2 lo = math.max((int2)math.floor(math.min(a, b) - reach), 0), hi = math.min((int2)math.ceil(math.max(a, b) + reach), Side - 1);
            float2 ab = b - a;
            float len = math.max(math.lengthsq(ab), 1e-3f);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                float2 p = new float2(x, z) + 0.5f;
                float t = math.saturate(math.dot(p - a, ab) / len);
                // A largura varia um pouco ao longo do rio.
                float half = math.lerp(ha, hb, t) * (1f + 0.22f * Plan.Noise(p, 34f, 1, 81f));
                float d = math.distance(p, a + ab * t) - math.max(1f, half);
                if (d > Reach) continue;
                int i = x + z * Side;
                sbyte e = (sbyte)math.clamp((int)math.floor(d), -20, Reach);
                short level = t < 0.5f ? from : to;
                bool inside = e < 0, was = Edge[i] < 0;
                // Numa junção vale a água mais baixa; na margem, o rio mais perto.
                if (inside && was) { Surface[i] = (short)math.min(Surface[i], level); Edge[i] = (sbyte)math.min(Edge[i], e); }
                else if (e < Edge[i]) { Edge[i] = e; Surface[i] = level; }
                else if (e == Edge[i]) Surface[i] = (short)math.min(Surface[i], level);
            }
        }
    }

    /// <summary>O acabamento: nenhum chão seco fica mais baixo que a água encostada nele, e coluna sozinha em pé some.</summary>
    [BurstCompile]
    struct HoldJob : IJob
    {
        public int Side;
        public NativeArray<short> Ground;
        [ReadOnly] public NativeArray<short> Water;
        public NativeArray<ushort> Cover;

        public void Execute()
        {
            for (int pass = 0; pass < 2; pass++) // a segunda depois que as colunas soltas baixaram
            for (int z = 0; z < Side; z++)
            for (int x = 0; x < Side; x++)
            {
                int i = x + z * Side;
                if (Water[i] > Ground[i]) continue;
                int4 to = new int4(x < Side - 1 ? i + 1 : i - 1, x > 0 ? i - 1 : i + 1, z < Side - 1 ? i + Side : i - Side, z > 0 ? i - Side : i + Side);
                int most = int.MinValue, wet = int.MinValue;
                for (int k = 0; k < 4; k++)
                {
                    int g = Ground[to[k]], w = Water[to[k]];
                    most = math.max(most, math.max(g, w));
                    if (w > g) wet = math.max(wet, w);
                }
                if (Ground[i] < wet) Ground[i] = (short)wet;
                else if (Ground[i] - most > 2 && (Cover[i] & GeoBlocks.Stone) == 0) Ground[i] = (short)math.max(most, wet);
            }
        }
    }

    /// <summary>Uma coluna do mundo, do mapa liso ao bloco.</summary>
    [BurstCompile]
    struct BlockJob : IJobParallelFor
    {
        public GeoPlan Plan;
        public int Size, Side;
        public float Cell;
        [ReadOnly] public NativeArray<float> Height, WaterOf, River, Humidity, Salt;
        [ReadOnly] public NativeArray<byte> BiomeAt, PlaceAt, Woods, Rock;
        [ReadOnly] public NativeArray<short> Level, Surface;
        [ReadOnly] public NativeArray<sbyte> Edge;
        [WriteOnly] public NativeArray<short> Ground, Water;
        [WriteOnly] public NativeArray<ushort> Cover;

        /// <summary>De altura acima do mar para a altura do mundo.</summary>
        const int Sea = WorldMap.SeaLevel;
        /// <summary>De que altura para cima a serra tem lascas, e até quantos blocos.</summary>
        const float CragFrom = 12f, CragMost = 11f;

        int Id(int2 c) { c = math.clamp(c, 0, Size - 1); return c.x + c.y * Size; }

        /// <summary>A altura do mapa num ponto, lisa (B-spline quadrática: sem as quinas da grade).</summary>
        float Smooth(float2 p)
        {
            float2 g = p / Cell - 0.5f;
            var c = (int2)math.floor(g + 0.5f);
            float2 f = g - c;
            float3 wx = new float3(0.5f * (0.5f - f.x) * (0.5f - f.x), 0.75f - f.x * f.x, 0.5f * (0.5f + f.x) * (0.5f + f.x));
            float3 wz = new float3(0.5f * (0.5f - f.y) * (0.5f - f.y), 0.75f - f.y * f.y, 0.5f * (0.5f + f.y) * (0.5f + f.y));
            float sum = 0f;
            for (int dz = 0; dz < 3; dz++)
            for (int dx = 0; dx < 3; dx++) sum += Height[Id(c + new int2(dx - 1, dz - 1))] * wx[dx] * wz[dz];
            return sum;
        }

        public void Execute(int i)
        {
            var column = new int2(i % Side, i / Side);
            float2 p = (float2)column + 0.5f;
            // A borda dos patamares anda em baías e pontas, não na linha da grade.
            float2 q = p + Plan.Warp(p, 52f, 5f, 2, 82f);
            float h = Smooth(q);
            float2 grad = new float2(Smooth(q + new float2(3f, 0f)) - Smooth(q - new float2(3f, 0f)), Smooth(q + new float2(0f, 3f)) - Smooth(q - new float2(0f, 3f))) / 6f;
            float slope = math.length(grad);
            int cell = Id((int2)(p / Cell));
            // Biomas e lugares se misturam numa faixa: a célula lida é sorteada em volta, por manchinhas de poucos blocos.
            uint speck = math.hash(new int3(column / 2, (int)Plan.Seed));
            float2 stray = Plan.Warp(p, 26f, 10f, 3, 83f);
            int bare = Id((int2)((p + stray) / Cell)); // a pedra tem contorno limpo
            stray += new float2((speck & 255u) / 255f - 0.5f, ((speck >> 8) & 255u) / 255f - 0.5f) * 4f;
            int mixed = Id((int2)((p + stray) / Cell));
            var place = (GeoPlace)PlaceAt[mixed];
            var biome = (GeoBiome)BiomeAt[mixed];
            if (biome == GeoBiome.Sea) biome = (GeoBiome)BiomeAt[cell];

            int ground, water = GeoBlocks.Dry;
            ushort flags = 0;
            float salt = Salt[cell];
            sbyte edge = Edge[i];
            // Lascas e contrafortes na serra: sem eles um pico liso vira uma pilha de discos.
            if (h > CragFrom && edge > 3) h += Plan.Noise(q, 30f, 3, 93f) * math.min(CragMost, (h - CragFrom) * 0.35f) * math.saturate((edge - 3) / 8f) * math.saturate(slope * 2.5f);
            bool cone = (GeoPlace)PlaceAt[cell] == GeoPlace.Volcano || (GeoPlace)PlaceAt[cell] == GeoPlace.Crater;

            if (h < 0f)
            {
                ground = Sea + math.min(-1, (int)math.floor(h));
                water = WorldMap.SeaWaterTop;
                if (biome == GeoBiome.Sea) biome = GeoBiome.Temperate;
            }
            else
            {
                float rough = h;
                bool sand = biome == GeoBiome.Desert && place == GeoPlace.None;
                ground = Sea + (cone ? (int)math.floor(h) : GeoTerraces.Ground(rough, slope));

                // Dunas: ondas de areia atravessadas no vento, de um bloco em um bloco, no deserto aberto e plano.
                if (sand && slope < 0.12f && edge > 10)
                {
                    float along = math.dot(p + Plan.Warp(p, 90f, 16f, 2, 84f), Plan.Wind);
                    float ridge = math.abs(math.frac(along / 34f) - 0.28f);
                    float crest = along / 34f - math.floor(along / 34f) < 0.28f ? 1f - ridge / 0.28f : 1f - ridge / 0.72f; // barlavento longo, sotavento curto
                    float much = math.saturate(Plan.Noise(p, 150f, 2, 85f) * 1.6f + 0.35f) * math.saturate((edge - 10) / 6f) * math.saturate(1f - slope / 0.12f);
                    ground += (int)math.floor(math.max(0f, crest) * 4.4f * much);
                }

                // Lago: a margem segue as células cheias, alisadas.
                float lake = Lake(p, out int lakeLevel);
                if (lake > 0f)
                {
                    int depth = 1 + (int)math.floor(math.saturate((lake - 0.3f) / 0.7f) * 2.2f);
                    water = Sea + lakeLevel - 1;
                    ground = water - depth;
                }
                else if (lake > -0.8f)
                {
                    int shore = Sea + lakeLevel;
                    if (ground < shore || ground - shore <= 2) ground = shore;
                    if (ground == shore && lake > -0.45f && Plan.Noise(p, 11f, 1, 86f) > -0.1f) flags |= GeoBlocks.Beach;
                }

                if (edge < 0 && water == GeoBlocks.Dry)
                {
                    // O canal. O meio dos rios largos tem dois blocos de fundo; no vau, um, com cascalho e pedras.
                    int level = Sea + Surface[i];
                    bool ford = Plan.Noise(p, 74f, 1, 87f) > 0.5f;
                    int depth = edge <= -3 && !ford ? 2 : 1;
                    water = level - 1;
                    ground = water - depth;
                    if (ford) flags |= GeoBlocks.Ford;
                    float rock = math.hash(new int3(column / 2, (int)Plan.Seed ^ 0x57A)) % 1000u / 1000f;
                    if (rock < (ford ? 0.09f : 0.02f)) { ground = water + 1; flags |= GeoBlocks.Stone; }
                }
                else if (edge < 2 && water == GeoBlocks.Dry)
                {
                    // A margem, no nível do rio: a água nunca fica acima do chão ao lado.
                    ground = Sea + Surface[i];
                    flags |= GeoBlocks.Clay;
                    if (Plan.Noise(p, 9f, 1, 88f) > 0.1f) flags |= GeoBlocks.Beach;
                }
                else if (water == GeoBlocks.Dry)
                {
                    if (edge < 4 && ground < Sea + Surface[i]) ground = Sea + Surface[i];
                    if (edge < 6) flags |= GeoBlocks.Clay;
                    // Praia: chão baixo e manso junto do mar. Onde a terra chega alta é falésia, sem areia.
                    if (salt < 15f + 9f * Plan.Noise(p, 40f, 2, 89f) && ground <= Sea + 2 && slope < 0.25f) flags |= GeoBlocks.Beach;
                    // Pedra: afloramento na encosta e pedregulhos no campo.
                    if (!cone && Rock[bare] > 110)
                    {
                        flags |= GeoBlocks.Rock;
                        if (slope < 0.35f && !sand && Plan.Noise(p, 9f, 1, 90f) > 0.3f) { ground += Plan.Noise(p, 9f, 1, 91f) > 0.25f ? 2 : 1; flags |= GeoBlocks.Stone; }
                    }
                }
            }
            int bank = edge >= 16 ? 0 : (int)math.round(7f * (1f - math.max(0, (int)edge) / 16f));
            int woods = water != GeoBlocks.Dry ? 0 : (Woods[mixed] * 7 + 127) / 255;
            Biome kind = biome == GeoBiome.Desert ? Biome.Desert : biome == GeoBiome.Cold ? Biome.Cold : Biome.Temperate;
            Ground[i] = (short)ground;
            Water[i] = (short)water;
            Cover[i] = (ushort)((int)kind | ((int)place << GeoBlocks.PlaceAt) | flags | (woods << GeoBlocks.WoodsAt) | (bank << GeoBlocks.BankAt));
        }

        /// <summary>Quanto o ponto está dentro de um lago (positivo dentro, 0 na margem, até -1 longe), e o nível dele.</summary>
        float Lake(float2 p, out int level)
        {
            float2 g = (p + Plan.Warp(p, 17f, 2.2f, 1, 92f)) / Cell - 0.5f;
            var c = (int2)math.floor(g);
            float2 f = g - c;
            level = int.MaxValue;
            float sum = 0f;
            for (int dz = -1; dz <= 2; dz++)
            for (int dx = -1; dx <= 2; dx++)
            {
                int i = Id(c + new int2(dx, dz));
                bool wet = Height[i] >= 0f && River[i] <= 0f && WaterOf[i] > Height[i];
                if (wet) level = math.min(level, Level[i]);
                if (dx < 0 || dx > 1 || dz < 0 || dz > 1) continue;
                sum += (wet ? 1f : 0f) * (dx == 0 ? 1f - f.x : f.x) * (dz == 0 ? 1f - f.y : f.y);
            }
            if (level == int.MaxValue) { level = 0; return -1f; }
            return sum > 0f ? sum * 2f - 1f : -1f + 0.3f; // vizinha de lago, mas fora da borda lida
        }
    }
}
