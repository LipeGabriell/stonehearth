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
        // beira de rio de 0 a 7 (11-13), pedra solta em cima do chão (14), cascalho de vau ou, no seco, estrada (15).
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

        /// <summary>Há água, ou uma estrada, a menos de tantos blocos do ponto (nada se abre para o céu ali).</summary>
        public bool Wet(float2 p, float reach)
        {
            var c = (int2)math.floor(p);
            for (int k = 0; k < 17; k++)
            {
                float2 o = k == 0 ? 0f : new float2(math.cos(k * math.PI / 4f), math.sin(k * math.PI / 4f)) * reach * (k > 8 ? 0.5f : 1f);
                int i = Index(c + (int2)math.round(o));
                if (Water[i] > Ground[i] || (Cover[i] & Ford) != 0) return true;
            }
            return false;
        }

        /// <summary>Uma coluna de estrada ou trilha.</summary>
        public bool IsRoad(int i) => (Cover[i] & (Ford | Stone)) == Ford && Water[i] <= Ground[i]; // a pedra no vau não é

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
            JobHandle h = new LevelJob { Size = w.Size, Cell = w.Cell, Height = w.Height, Water = w.Water, River = w.River, Flow = w.Flow, Down = w.Down, Line = w.Line, Level = level, Salt = salt, Tables = w.Tables, Table = w.Table, Plan = w.Plan }.Schedule();
            h = new StampJob { Size = w.Size, Side = side, Cell = w.Cell, Seed = w.Plan.Seed, Height = w.Height, River = w.River, Down = w.Down, Line = w.Line, Level = level, Edge = edge, Surface = river, Plan = w.Plan, Tables = w.Tables }.Schedule(h);
            h = new BlockJob
            {
                Plan = w.Plan, Size = w.Size, Side = side, Cell = w.Cell, Height = w.Height, Bare = w.Bare, Tables = w.Tables, Table = w.Table, WaterOf = w.Water, River = w.River, Humidity = w.Humidity,
                BiomeAt = w.Biome, PlaceAt = w.Place, Woods = w.Woods, Rock = w.Rock, Level = level, Salt = salt, Edge = edge, Surface = river,
                Ground = blocks.Ground, Water = blocks.Water, Cover = blocks.Cover,
            }.Schedule(side * side, side, h);
            h = new SpeckJob { Side = side, Ground = blocks.Ground, Water = blocks.Water, Cover = blocks.Cover }.Schedule(h);
            new HoldJob { Side = side, Ground = blocks.Ground, Water = blocks.Water, Cover = blocks.Cover }.Schedule(h).Complete();
            salt.Dispose(); level.Dispose(); edge.Dispose(); river.Dispose();
            return blocks;
        }
    }

    /// <summary>
    /// Os patamares: faixas de 5 a 9 blocos na planície e até 19 na serra. Cada faixa é plana, e sobe no fim dela de uma
    /// vez: uma parede, com trechos de escada (degraus de dois) por onde se sobe a pé. Nada de degraus soltos no campo.
    /// </summary>
    public static class GeoTerraces
    {
        /// <summary>Onde a parede fica na faixa; o fundo de um degrau de escada; a parte da faixa que a escada pode tomar.</summary>
        const float Wall = 0.9f, Tread = 2.6f, StairMost = 0.8f;

        /// <summary>O começo da faixa k, em blocos acima do mar.</summary>
        public static int Band(int k) => k <= 0 ? 0 : k == 1 ? 5 : k == 2 ? 11 : k == 3 ? 18 : k == 4 ? 26 : k == 5 ? 35 : k == 6 ? 46 : k == 7 ? 59 : k == 8 ? 74 : k == 9 ? 91 : 91 + (k - 9) * 14;

        static int Find(float h)
        {
            int k = 0;
            while (h >= Band(k + 1)) k++;
            return k;
        }

        /// <summary>O chão para uma altura lisa e a inclinação dela ali (blocos por bloco); com escada ou parede.</summary>
        public static int Ground(float h, float slope, bool stairs)
        {
            if (h <= 0f) return 0;
            int k = Find(h), lo = Band(k), hi = Band(k + 1);
            float f = (h - lo) / (hi - lo);
            int steps = math.max(1, (hi - lo + 1) / 2);
            float share = steps * Tread * slope / (hi - lo);
            if (!stairs || share > StairMost) return f < Wall ? lo : hi;
            float from = Wall - share * 0.5f;
            if (from + share > 1f) from = 1f - share;
            return f < from ? lo : math.min(hi, lo + 2 * (1 + (int)math.floor((f - from) / math.max(share, 1e-4f) * steps)));
        }

        /// <summary>O nível de um rio: corre no plano da faixa e desce de uma vez, na parede dela. Na foz, de um em um.</summary>
        public static int River(float h)
        {
            if (h <= 0f) return 0;
            int k = Find(h), lo = Band(k), hi = Band(k + 1);
            float f = (h - lo) / (hi - lo);
            if (k == 0) return (int)math.floor(math.saturate((f - 0.5f) / 0.45f) * hi);
            return f < Wall ? lo : hi;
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
        /// <summary>Os platôs (o pé das quedas é acertado aqui) e o de cada célula.</summary>
        public NativeArray<GeoTable> Tables;
        [ReadOnly] public NativeArray<byte> Table;
        public GeoPlan Plan;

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
            // O rio corre no nível do pé da queda desde a parede.
            const int Run = 5;
            for (int t = 0; t < Tables.Length; t++)
            {
                GeoTable table = Tables[t];
                if (table.Kind != GeoTable.Falls) continue;
                int foot = table.Mouth;
                for (int k = 0; k < Run && Down[foot] >= 0 && Height[Down[foot]] >= 0f; k++) foot = Down[foot];
                table.Foot = Level[foot];
                for (int i = Down[table.Mouth]; i >= 0 && i != foot; i = Down[i]) Level[i] = (short)math.min(Level[i], table.Foot);
                Tables[t] = table;
            }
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

        [ReadOnly] public NativeArray<GeoTable> Tables;
        /// <summary>Metade da largura da água em cima de uma grande queda e no pé dela; o raio do poço.</summary>
        const float FallHalf = 3.6f, FootHalf = 5f, PoolRadius = 9f;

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
            for (int t = 0; t < Tables.Length; t++) if (Tables[t].Kind == GeoTable.Falls) Pool(Tables[t]);
        }

        /// <summary>O poço que a água cavou no pé da queda.</summary>
        void Pool(in GeoTable t)
        {
            float2 at = t.Fall + t.FallWay * (PoolRadius * 0.75f);
            int2 lo = math.max((int2)(at - 32f), 0), hi = math.min((int2)(at + 32f), Side - 1);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                float2 p = new float2(x, z) + 0.5f;
                if (t.Depth(Plan, p) > 0f) continue;
                float d = math.distance(p, at) - PoolRadius * (1f + 0.3f * Plan.Noise(p, 13f, 2, 96f));
                int i = x + z * Side;
                if (d >= Reach || d >= Edge[i]) continue;
                Edge[i] = (sbyte)math.floor(d);
                Surface[i] = (short)t.Foot;
            }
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
                for (int k = 0; k < Tables.Length; k++)
                {
                    if (Tables[k].Kind != GeoTable.Falls) continue;
                    float near = 1f - math.smoothstep(16f, 40f, math.distance(p, Tables[k].Fall));
                    if (near > 0f) half = math.max(half, near * (Tables[k].Depth(Plan, p) > 0f ? FallHalf : FootHalf));
                }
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

    /// <summary>
    /// Os tocos: uma mancha pequena de chão toda mais alta (ou toda mais baixa) que o que a cerca é um morrinho que mal tocou a
    /// faixa seguinte. Ela desce (ou sobe) ao nível da volta, e o campo fica limpo. As dunas e as pedras ficam.
    /// </summary>
    [BurstCompile]
    struct SpeckJob : IJob
    {
        public int Side;
        public NativeArray<short> Ground;
        [ReadOnly] public NativeArray<short> Water;
        [ReadOnly] public NativeArray<ushort> Cover;

        /// <summary>Colunas de uma mancha pequena.</summary>
        const int Least = 170;

        bool Mine(int i) => Water[i] <= Ground[i] && (Cover[i] & GeoBlocks.Stone) == 0 && GeoBlocks.BiomeOf(Cover[i]) != Biome.Desert;

        public void Execute()
        {
            var seen = new NativeArray<bool>(Ground.Length, Allocator.Temp);
            var queue = new NativeList<int>(1024, Allocator.Temp);
            for (int s = 0; s < Ground.Length; s++)
            {
                if (seen[s] || !Mine(s)) continue;
                queue.Clear();
                queue.Add(s);
                seen[s] = true;
                int level = Ground[s], over = int.MaxValue, under = int.MinValue;
                bool edge = false;
                for (int head = 0; head < queue.Length; head++)
                {
                    int i = queue[head], x = i % Side, z = i / Side;
                    for (int k = 0; k < 4; k++)
                    {
                        int ox = x + (k == 0 ? 1 : k == 1 ? -1 : 0), oz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (ox < 0 || oz < 0 || ox >= Side || oz >= Side) { edge = true; continue; }
                        int j = ox + oz * Side;
                        if (Water[j] > Ground[j]) { edge = true; continue; }
                        if ((Cover[j] & GeoBlocks.Stone) != 0) continue;
                        int g = Ground[j];
                        if (g > level) over = math.min(over, g);
                        else if (g < level) under = math.max(under, g);
                        else if (!seen[j] && Mine(j)) { seen[j] = true; queue.Add(j); }
                    }
                }
                if (queue.Length >= Least || edge || (over != int.MaxValue) == (under != int.MinValue)) continue;
                for (int k = 0; k < queue.Length; k++) Ground[queue[k]] = (short)(over != int.MaxValue ? over : under);
            }
            seen.Dispose();
            queue.Dispose();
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
        [ReadOnly] public NativeArray<float> Height, Bare, WaterOf, River, Humidity, Salt;
        [ReadOnly] public NativeArray<GeoTable> Tables;
        [ReadOnly] public NativeArray<byte> Table;
        [ReadOnly] public NativeArray<byte> BiomeAt, PlaceAt, Woods, Rock;
        [ReadOnly] public NativeArray<short> Level, Surface;
        [ReadOnly] public NativeArray<sbyte> Edge;
        [WriteOnly] public NativeArray<short> Ground, Water;
        [WriteOnly] public NativeArray<ushort> Cover;

        /// <summary>De altura acima do mar para a altura do mundo.</summary>
        const int Sea = WorldMap.SeaLevel;
        /// <summary>De que altura para cima a serra tem lascas, e até quantos blocos.</summary>
        const float CragFrom = 20f, CragMost = 11f;
        /// <summary>O ruído acima do qual a parede de um patamar é escada.</summary>
        const float StairFrom = 0.05f;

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
            for (int dx = 0; dx < 3; dx++) sum += Bare[Id(c + new int2(dx - 1, dz - 1))] * wx[dx] * wz[dz];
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
            int own = Table[cell] - 1;
            GeoTable table = own < 0 ? default : Tables[own];
            float inside = own < 0 ? -100f : table.Depth(Plan, p);
            // O nível do rio aqui: em cima do platô das quedas, o topo; na frente dele, o pé.
            int flow = Surface[i];
            if (own >= 0 && table.Kind == GeoTable.Falls && edge < 4)
            {
                if (inside > 0f) flow = math.max(flow, table.Top);
                else if (math.dot(p - table.At, table.Way) > 0f) flow = math.min(flow, table.Foot);
            }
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
                ground = Sea + (cone ? (int)math.floor(h) : GeoTerraces.Ground(rough, slope, Plan.Noise(p, 46f, 1, 95f) > StairFrom));
                bool ramp = false;
                if (inside > 0f) ground = math.max(ground, Sea + table.Floor(p, inside));
                else if (own >= 0)
                {
                    int step = Sea + table.Ramp(p, inside);
                    ramp = step > ground && step > Sea;
                    if (ramp) ground = step;
                }

                // Dunas: ondas de areia atravessadas no vento, de um bloco em um bloco, no deserto aberto e plano.
                if (sand && slope < 0.12f && edge > 10 && inside <= 0f && !ramp)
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
                    int level = Sea + flow;
                    bool ford = Plan.Noise(p, 74f, 1, 87f) > 0.5f;
                    int depth = edge <= -3 && !ford ? 2 : 1;
                    water = level - 1;
                    ground = water - depth;
                    if (ford) flags |= GeoBlocks.Ford;
                    float rock = math.hash(new int3(column / 2, (int)Plan.Seed ^ 0x57A)) % 1000u / 1000f;
                    if (rock < (ford ? 0.09f : 0.02f) && !ByFall(p)) { ground = water + 1; flags |= GeoBlocks.Stone; }
                }
                else if (edge < 2 && water == GeoBlocks.Dry)
                {
                    // A margem, no nível do rio: a água nunca fica acima do chão ao lado.
                    ground = Sea + flow;
                    flags |= GeoBlocks.Clay;
                    if (Plan.Noise(p, 9f, 1, 88f) > 0.1f) flags |= GeoBlocks.Beach;
                }
                else if (water == GeoBlocks.Dry)
                {
                    if (edge < 4 && ground < Sea + flow) ground = Sea + flow;
                    if (edge < 6) flags |= GeoBlocks.Clay;
                    // Praia: chão baixo e manso junto do mar. Onde a terra chega alta é falésia, sem areia.
                    if (salt < 15f + 9f * Plan.Noise(p, 40f, 2, 89f) && ground <= Sea + 2 && slope < 0.25f) flags |= GeoBlocks.Beach;
                    // Pedra: afloramento na encosta e pedregulhos no campo.
                    if (!cone && !ramp && Rock[bare] > 110)
                    {
                        flags |= GeoBlocks.Rock;
                        if (slope < 0.35f && !sand && Plan.Noise(p, 9f, 1, 90f) > 0.3f) { ground += Plan.Noise(p, 9f, 1, 91f) > 0.25f ? 2 : 1; flags |= GeoBlocks.Stone; }
                    }
                }
            }
            int bank = edge >= 16 ? 0 : (int)math.round(7f * (1f - math.max(0, (int)edge) / 16f));
            int woods = water != GeoBlocks.Dry || Open(p, edge) ? 0 : (Woods[mixed] * 7 + 127) / 255;
            Biome kind = biome == GeoBiome.Desert ? Biome.Desert : biome == GeoBiome.Cold ? Biome.Cold : Biome.Temperate;
            Ground[i] = (short)ground;
            Water[i] = (short)water;
            Cover[i] = (ushort)((int)kind | ((int)place << GeoBlocks.PlaceAt) | flags | (woods << GeoBlocks.WoodsAt) | (bank << GeoBlocks.BankAt));
        }

        /// <summary>Junto de uma grande queda: nenhuma pedra parte a água.</summary>
        bool ByFall(float2 p)
        {
            for (int k = 0; k < Tables.Length; k++)
                if (Tables[k].Kind == GeoTable.Falls && math.distancesq(p, Tables[k].Fall) < 26f * 26f) return true;
            return false;
        }

        /// <summary>As clareiras da beira d'água: em trechos do rio, nos vaus e na frente das grandes quedas, para a água
        /// aparecer de longe; entre elas a mata vai até a margem.</summary>
        bool Open(float2 p, int edge)
        {
            for (int k = 0; k < Tables.Length; k++)
            {
                if (Tables[k].Kind != GeoTable.Falls) continue;
                float2 d = p - Tables[k].Fall;
                float ahead = math.dot(d, Tables[k].FallWay), aside = math.abs(d.x * Tables[k].FallWay.y - d.y * Tables[k].FallWay.x);
                if (ahead > -10f && ahead < 70f && aside < 17f + math.max(0f, ahead) * 0.45f + 5f * Plan.Noise(p, 16f, 1, 97f)) return true;
            }
            if (edge > StampJob.Reach) return false;
            float wide = 9f + 6f * Plan.Noise(p, 24f, 1, 98f);
            return edge < wide && (Plan.Noise(p, 95f, 1, 99f) > -0.05f || Plan.Noise(p, 74f, 1, 87f) > 0.42f);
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
