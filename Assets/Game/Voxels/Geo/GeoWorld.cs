using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>O que uma célula é, pela água, pelo clima e pelos lugares.</summary>
    public enum GeoBiome : byte { Sea, Temperate, Cold, Desert }

    /// <summary>Os lugares do mundo novo (GeoWorld.Place), 0 onde não há nenhum.</summary>
    public enum GeoPlace : byte { None, Massif, Swamp, Forest, Volcano, Crater, Ash, Desert }

    /// <summary>Um mundo pronto na grade fina.</summary>
    public sealed class GeoWorld : System.IDisposable
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell;
        /// <summary>Altura do chão em blocos acima do mar; o nível da água de rio, lago e mar (abaixo do chão: seco);
        /// a vazão; a meia largura do rio, 0 fora dele.</summary>
        public NativeArray<float> Height, Water, Flow, River;
        public NativeArray<int> Down;
        public NativeArray<float> Temperature, Rain, Humidity;
        public NativeArray<byte> Biome, Place;
        /// <summary>1 na linha do meio de um rio, 2 na nascente.</summary>
        public NativeArray<byte> Line;
        /// <summary>A mata (densidade) e a pedra à mostra, de 0 a 255.</summary>
        public NativeArray<byte> Woods, Rock;
        /// <summary>Os platôs; em cada célula o de perto (1 em diante; 0: nenhum); e o chão sem eles.</summary>
        public NativeArray<GeoTable> Tables;
        public NativeArray<byte> Table;
        public NativeArray<float> Bare;
        /// <summary>Quanto cada etapa levou (ms).</summary>
        public string Times = "";

        public float2 Centre(int i) => (new float2(i % Size, i / Size) + 0.5f) * Cell;

        public void Dispose()
        {
            Height.Dispose(); Water.Dispose(); Flow.Dispose(); River.Dispose(); Down.Dispose(); Temperature.Dispose();
            Rain.Dispose(); Humidity.Dispose(); Biome.Dispose(); Place.Dispose(); Line.Dispose(); Woods.Dispose(); Rock.Dispose();
            Tables.Dispose(); Table.Dispose(); Bare.Dispose();
        }

        public static GeoWorld Make(ulong seed, int side, Allocator allocator) => Make(GeoPlan.Draw(seed, side), side, allocator);

        public static GeoWorld Make(GeoPlan plan, int side, Allocator allocator)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string times = "";
            void Mark(string what) { times += $"{what} {clock.ElapsedMilliseconds}; "; clock.Restart(); }

            int fine = side / GeoRules.Cell;
            GeoGrid grid = default;
            for (int level = 0; level < 3; level++)
            {
                int size = fine >> (2 - level);
                var next = new GeoGrid(size, side / (float)size, Allocator.TempJob);
                JobHandle h = new PlanJob { Plan = plan, Grid = size, Cell = next.Cell, Uplift = next.Uplift, Cut = next.Cut, Height = next.Height, Rain = next.Rain, First = level == 0 }.Schedule(size * size, 128);
                if (level > 0)
                {
                    h = new RefineJob { Plan = plan, Size = size, Cell = next.Cell, From = grid.Height, FromRain = grid.Rain, FromSize = grid.Size, Height = next.Height, Rain = next.Rain }.Schedule(size * size, 128, h);
                    h.Complete();
                    grid.Dispose();
                }
                h.Complete();
                grid = next;
                new SeaJob { Size = size, Height = grid.Height }.Schedule().Complete();
                int steps = level == 0 ? GeoRules.Coarse : level == 1 ? GeoRules.Middle : GeoRules.Fine;
                for (int s = 0; s < steps; s++)
                {
                    // A chuva muda com o relevo: duas vezes na grade grossa e uma na média.
                    if ((level == 0 && (s == steps / 3 || s == steps * 2 / 3)) || (level == 1 && s == steps / 2)) Rainfall(plan, grid);
                    if (level == 2 && s == steps - GeoRules.ConeSteps)
                        new ConeJob { Plan = plan, Size = size, Cell = grid.Cell, Height = grid.Height, Uplift = grid.Uplift, Cut = grid.Cut }.Schedule(size * size, 256).Complete();
                    grid.Step(plan.Seed, 1f, level > 0).Complete();
                }
                Mark($"erosão {size}");
            }
            Rainfall(plan, grid);
            Mark("chuva");

            var world = new GeoWorld { Plan = plan, Size = fine, Cell = grid.Cell };
            int n = fine * fine;
            world.Height = new NativeArray<float>(n, allocator);
            world.Water = new NativeArray<float>(n, allocator);
            world.Flow = new NativeArray<float>(n, allocator);
            world.River = new NativeArray<float>(n, allocator);
            world.Down = new NativeArray<int>(n, allocator);
            world.Temperature = new NativeArray<float>(n, allocator);
            world.Rain = new NativeArray<float>(grid.Rain, allocator);
            world.Humidity = new NativeArray<float>(n, allocator);
            world.Biome = new NativeArray<byte>(n, allocator);
            world.Place = new NativeArray<byte>(n, allocator);
            world.Line = new NativeArray<byte>(n, allocator);
            world.Woods = new NativeArray<byte>(n, allocator);
            world.Rock = new NativeArray<byte>(n, allocator);
            world.Table = new NativeArray<byte>(n, allocator);
            world.Bare = new NativeArray<float>(n, allocator);

            // O teto do mundo: o que passa dele é comprimido (sempre crescente: a água continua descendo pelo mesmo caminho).
            new CeilingJob { Plan = plan, Size = fine, Cell = grid.Cell, Height = grid.Height }.Schedule().Complete();
            // O serpentear final: rio de planície não corre em linha reta, nem a costa.
            grid.Scratch.CopyFrom(grid.Height);
            new WindJob { Plan = plan, Size = fine, Cell = grid.Cell, From = grid.Scratch, To = grid.Height }.Schedule(fine * fine, 256).Complete();
            new SeaJob { Size = fine, Height = grid.Height }.Schedule().Complete();
            // A água final: bacias de lago, os vales alargados, os rios.
            float channel = GeoRules.RiverFrom(side);
            var basin = new NativeArray<byte>(n, Allocator.TempJob);
            new BasinJob { Plan = plan, Size = fine, Cell = grid.Cell, Channel = channel, Rain = grid.Rain, Basin = basin, Height = grid.Height, Flow = grid.Flow, Down = grid.Down }.Schedule(grid.Water(plan.Seed)).Complete();
            new MeanderJob { Plan = plan, Size = fine, Cell = grid.Cell, Channel = channel, Height = grid.Height, Filled = grid.Filled, Flow = grid.Flow, Down = grid.Down }.Schedule(grid.Water(plan.Seed)).Complete();
            JobHandle water = grid.Water(plan.Seed);
            water = new ValleyJob { Plan = plan, Size = fine, Cell = grid.Cell, Channel = channel, Height = grid.Height, Filled = grid.Filled, Flow = grid.Flow, Down = grid.Down }.Schedule(water);
            grid.Water(plan.Seed, water).Complete();
            // Os platôs e as grandes quedas; depois deles a água é traçada de novo.
            var tables = new NativeList<GeoTable>(32, Allocator.TempJob);
            new TableJob
            {
                Plan = plan, Size = fine, Cell = grid.Cell, Channel = channel, Height = grid.Height, Basin = basin, Table = world.Table, Bare = world.Bare, Filled = grid.Filled, Flow = grid.Flow,
                Rain = grid.Rain, Down = grid.Down, Tables = tables,
            }.Schedule().Complete();
            world.Tables = new NativeArray<GeoTable>(tables.AsArray(), allocator);
            tables.Dispose();
            grid.Water(plan.Seed).Complete();
            new RiverJob
            {
                Size = fine, Cell = grid.Cell, Channel = channel, Line = world.Line, Plan = plan, Rain = grid.Rain, Basin = basin, Ground = grid.Height, Filled = grid.Filled, Flow = grid.Flow, Down = grid.Down, Order = grid.Order,
                Height = world.Height, Water = world.Water, River = world.River,
            }.Schedule().Complete();
            basin.Dispose();
            // O chão sem os platôs acompanha o que os rios cavaram fora deles.
            new BareJob { Plan = plan, Size = fine, Cell = grid.Cell, Height = world.Height, Table = world.Table, Tables = world.Tables, Bare = world.Bare }.Schedule(n, 512).Complete();
            world.Flow.CopyFrom(grid.Flow);
            world.Down.CopyFrom(grid.Down);
            Mark("água");

            new ClimateJob
            {
                Plan = plan, Size = fine, Cell = grid.Cell, Height = world.Height, Water = world.Water, River = world.River, Rain = world.Rain,
                Temperature = world.Temperature, Humidity = world.Humidity, Biome = world.Biome,
            }.Schedule().Complete();
            Mark("clima");
            WorldSize planned = WorldSizes.OfVoxels(side);
            new PlacesJob
            {
                SwampAway = new float3(Least(LandKind.Swamp, LandKind.Desert, planned), Least(LandKind.Swamp, LandKind.Volcano, planned), Least(LandKind.Swamp, LandKind.Cold, planned)),
                ForestAway = new float3(Least(LandKind.AncientForest, LandKind.Desert, planned), Least(LandKind.AncientForest, LandKind.Volcano, planned), Least(LandKind.AncientForest, LandKind.Snow, planned)),
                Plan = plan, Size = fine, Cell = grid.Cell, Height = world.Height, Water = world.Water, River = world.River, Flow = world.Flow,
                Temperature = world.Temperature, Humidity = world.Humidity, Biome = world.Biome, Place = world.Place,
            }.Schedule().Complete();
            new CoverJob
            {
                Plan = plan, Size = fine, Cell = grid.Cell, Height = world.Height, Bare = world.Bare, Water = world.Water, Humidity = world.Humidity, Temperature = world.Temperature,
                Biome = world.Biome, Place = world.Place, Woods = world.Woods, Rock = world.Rock,
            }.Schedule(n, 256).Complete();
            Mark("lugares");
            grid.Dispose();
            world.Times = times;
            return world;
        }

        /// <summary>Testes: a grade com o chão de partida do plano.</summary>
        public static void StartForTests(in GeoPlan plan, GeoGrid grid) =>
            new PlanJob { Plan = plan, Grid = grid.Size, Cell = grid.Cell, Uplift = grid.Uplift, Cut = grid.Cut, Height = grid.Height, Rain = grid.Rain, First = true }.Schedule(grid.Size * grid.Size, 128).Complete();

        /// <summary>Até onde a borda de um bioma se mistura com a do vizinho, nos blocos.</summary>
        const float MixReach = 16f;

        /// <summary>A distância mínima da tabela de vizinhanças, com a folga da mistura das bordas.</summary>
        static float Least(LandKind a, LandKind b, WorldSize size)
        {
            foreach (WorldSense.Rule rule in WorldSense.Rules) if (rule.A == a && rule.B == b) return rule.Least(size) + MixReach;
            return 0f;
        }

        static void Rainfall(in GeoPlan plan, GeoGrid grid) =>
            new RainJob { Plan = plan, Size = grid.Size, Cell = grid.Cell, Height = grid.Height, Rain = grid.Rain }.Schedule().Complete();
    }

    /// <summary>O chão sem os platôs: fora deles, o do mundo pronto.</summary>
    [BurstCompile]
    struct BareJob : IJobParallelFor
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell;
        [ReadOnly] public NativeArray<float> Height;
        [ReadOnly] public NativeArray<byte> Table;
        [ReadOnly] public NativeArray<GeoTable> Tables;
        public NativeArray<float> Bare;

        public void Execute(int i)
        {
            int t = Table[i];
            if (t == 0 || Tables[t - 1].Depth(Plan, (new float2(i % Size, i / Size) + 0.5f) * Cell) <= 0f) Bare[i] = Height[i];
        }
    }

    /// <summary>O soerguimento, a dureza e o chão de partida, do plano.</summary>
    [BurstCompile]
    struct PlanJob : IJobParallelFor
    {
        public GeoPlan Plan;
        public int Grid;
        public float Cell;
        public bool First;
        [WriteOnly] public NativeArray<float> Uplift, Cut, Height, Rain;

        public void Execute(int i)
        {
            float2 p = (new float2(i % Grid, i / Grid) + 0.5f) * Cell;
            float land = Plan.Land(p), lift = Plan.Uplift(p);
            // Perto da praia a terra sobe menos; a cadeia que chega ao mar faz falésia.
            lift *= math.lerp(0.35f, 1f, math.saturate(land / (Plan.Side * 0.05f)));
            Uplift[i] = lift * GeoRules.Rise * GeoRules.Cut;
            Cut[i] = GeoRules.Cut / Plan.Hardness(p);
            Rain[i] = 1f;
            if (First) Height[i] = Ground(p, land, lift);
        }

        /// <summary>Antes da água: a plataforma do mar, e a terra subindo da praia para dentro com um pouco de ruído.</summary>
        float Ground(float2 p, float land, float lift) => land < 0f
            ? math.max(-34f, -1.5f + land * 0.14f)
            : 1f + land * 0.012f + lift * 40f + (Plan.Noise(p, Plan.Side * 0.05f, 3, 11f) + 1f) * 2.5f;
    }

    /// <summary>A grade seguinte, com o dobro da resolução: o relevo de antes, interpolado, com ruído miúdo para os
    /// vales novos nascerem; a costa redesenhada pelo plano.</summary>
    [BurstCompile]
    struct RefineJob : IJobParallelFor
    {
        public GeoPlan Plan;
        public int Size, FromSize;
        public float Cell;
        [ReadOnly] public NativeArray<float> From, FromRain;
        [WriteOnly] public NativeArray<float> Height, Rain;

        float Read(NativeArray<float> of, int x, int z) => of[math.clamp(x, 0, FromSize - 1) + math.clamp(z, 0, FromSize - 1) * FromSize];

        float Smooth(NativeArray<float> of, float2 g)
        {
            var c = (int2)math.floor(g);
            float2 f = g - c;
            return math.lerp(math.lerp(Read(of, c.x, c.y), Read(of, c.x + 1, c.y), f.x), math.lerp(Read(of, c.x, c.y + 1), Read(of, c.x + 1, c.y + 1), f.x), f.y);
        }

        public void Execute(int i)
        {
            float2 cell = new float2(i % Size, i / Size) + 0.5f, p = cell * Cell, g = cell * FromSize / Size - 0.5f;
            // Um serpentear leve: os vales da grade grossa seguem os eixos dela, e aqui perdem a régua.
            float2 wind = Plan.Warp(p, Cell * 11f, 1.25f, 2, 12f);
            Rain[i] = Smooth(FromRain, g);
            float land = Plan.Land(p), h = Smooth(From, g + wind);
            if (land < 0f) { Height[i] = math.max(-34f, -1.5f + land * 0.14f); return; }
            h = math.max(h, 0.3f);
            Height[i] = h + (noise.snoise(p / (Cell * 5f) + Plan.NoiseOffset) + 1f) * math.min(1f, 0.08f + h * 0.014f);
        }
    }

    /// <summary>Mar é só a água que chega à borda do mundo: um baixio fechado em terra vira baixada (e, se tiver rio, lago).</summary>
    [BurstCompile]
    struct SeaJob : IJob
    {
        public int Size;
        public NativeArray<float> Height;

        public void Execute()
        {
            var sea = new NativeArray<bool>(Height.Length, Allocator.Temp);
            var queue = new NativeList<int>(Size * 4, Allocator.Temp);
            for (int k = 0; k < Size; k++)
                for (int e = 0; e < 4; e++)
                {
                    int i = e == 0 ? k : e == 1 ? k + (Size - 1) * Size : e == 2 ? k * Size : Size - 1 + k * Size;
                    if (sea[i] || Height[i] >= 0f) continue;
                    sea[i] = true;
                    queue.Add(i);
                }
            for (int head = 0; head < queue.Length; head++)
            {
                int i = queue[head], x = i % Size, z = i / Size;
                for (int k = 0; k < 4; k++)
                {
                    int ox = x + (k == 0 ? 1 : k == 1 ? -1 : 0), oz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (ox < 0 || oz < 0 || ox >= Size || oz >= Size) continue;
                    int j = ox + oz * Size;
                    if (sea[j] || Height[j] >= 0f) continue;
                    sea[j] = true;
                    queue.Add(j);
                }
            }
            for (int i = 0; i < sea.Length; i++) if (!sea[i] && Height[i] < 0f) Height[i] = 0.4f;
        }
    }

    /// <summary>O mapa inteiro ondulado de leve: cada ponto lê a altura de um vizinho a poucos blocos.</summary>
    [BurstCompile]
    struct WindJob : IJobParallelFor
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell;
        [ReadOnly] public NativeArray<float> From;
        [WriteOnly] public NativeArray<float> To;

        float Read(int x, int z) => From[math.clamp(x, 0, Size - 1) + math.clamp(z, 0, Size - 1) * Size];

        public void Execute(int i)
        {
            float2 p = (new float2(i % Size, i / Size) + 0.5f) * Cell;
            // Só na baixada do plano: serra e cone ficam como a água os cortou. O peso muda devagar (pela altura de cada
            // célula, a garganta andaria menos que o leito e o vale ficaria represado).
            float low = (1f - math.smoothstep(0.05f, 0.16f, Plan.Uplift(p))) * math.smoothstep(1.6f, 2.4f, math.distance(p, Plan.Volcano) / GeoRules.ConeRadius);
            if (low <= 0f) { To[i] = From[i]; return; }
            float2 g = (p + (Plan.Warp(p, 95f, 17f, 1, 13f) + Plan.Warp(p, 38f, 5f, 1, 14f)) * low) / Cell - 0.5f;
            var c = (int2)math.floor(g);
            float2 f = g - c;
            To[i] = math.lerp(math.lerp(Read(c.x, c.y), Read(c.x + 1, c.y), f.x), math.lerp(Read(c.x, c.y + 1), Read(c.x + 1, c.y + 1), f.x), f.y);
        }
    }

    /// <summary>Nenhum pico passa do teto: as alturas grandes são comprimidas sem trocar de ordem.</summary>
    [BurstCompile]
    struct CeilingJob : IJob
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell;
        public NativeArray<float> Height;

        const float From = 80f, Room = 40f;
        /// <summary>O pico do maciço tem pelo menos esta altura antes do teto (a neve eterna e o cristal pedem); se a erosão
        /// o deixou menor, tudo o que passa de Hills cresce na mesma proporção (sempre crescente: a água não muda de
        /// caminho).</summary>
        const float Peak = 140f, Hills = 42f, Most = 3f;
        /// <summary>E pelo menos esta área dele (blocos quadrados) passa da linha da neve.</summary>
        /// <summary>Até onde do ponto do plano se procura o pico do maciço (parte do lado do mundo).</summary>
        public const float Around = 0.13f;
        const float SnowArea = 7000f, SnowHeight = 80f;

        public void Execute()
        {
            float top = 0f;
            var tops = new NativeList<float>(4096, Allocator.Temp);
            for (int i = 0; i < Height.Length; i++)
            {
                if (Height[i] <= Hills || math.distance((new float2(i % Size, i / Size) + 0.5f) * Cell, Plan.Massif) >= Plan.Side * Around) continue;
                top = math.max(top, Height[i]);
                tops.Add(Height[i]);
            }
            tops.Sort();
            int rank = tops.Length - 1 - (int)(SnowArea / (Cell * Cell));
            float white = rank >= 0 ? tops[rank] : Hills + 5f;
            if (top > Hills && (top < Peak || white < SnowHeight))
            {
                float grow = math.min(Most, math.max((Peak - Hills) / (top - Hills), (SnowHeight - Hills) / math.max(white - Hills, 1f)));
                for (int i = 0; i < Height.Length; i++) if (Height[i] > Hills) Height[i] = Hills + (Height[i] - Hills) * grow;
            }
            for (int i = 0; i < Height.Length; i++)
                if (Height[i] > From) Height[i] = From + Room * math.tanh((Height[i] - From) / Room);
        }
    }

    /// <summary>O cone do vulcão, de rocha dura, somado perto do fim: jovem, com os sulcos que a chuva ainda abre.</summary>
    [BurstCompile]
    struct ConeJob : IJobParallelFor
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell;
        public NativeArray<float> Height, Uplift, Cut;

        public void Execute(int i)
        {
            float2 p = (new float2(i % Size, i / Size) + 0.5f) * Cell;
            float cone = Shape(Plan, p, out float d);
            if (cone <= 0f || Height[i] < 0f) return;
            // O cone cobre o chão que havia: a encosta de baixo é a do terreno.
            float under = Height[i] * math.smoothstep(0.35f, 1.25f, d);
            Height[i] = math.max(Height[i], under + cone);
            Uplift[i] *= 0.3f;
            Cut[i] *= math.lerp(0.10f, 1f, math.smoothstep(0.6f, 1.3f, d));
        }

        /// <summary>A altura do cone num ponto, com a base recortada por derrames; d: a distância em raios.</summary>
        public static float Shape(in GeoPlan plan, float2 p, out float d)
        {
            float2 to = p - plan.Volcano;
            float r = math.length(to);
            float2 way = r > 1f ? to / r : new float2(1f, 0f);
            // Derrames: em algumas direções a lava antiga foi mais longe.
            float lobes = plan.Noise(plan.Volcano + way * 90f, 70f, 2, 21f) * 0.22f + plan.Noise(p, 60f, 2, 22f) * 0.08f;
            d = r / (GeoRules.ConeRadius * (1f + lobes * math.smoothstep(0.15f, 0.8f, r / GeoRules.ConeRadius)));
            float t = math.saturate(1f - d / 1.45f);
            return GeoRules.ConeHeight * math.pow(t, 1.75f) * 1.35f;
        }
    }

    /// <summary>
    /// A chuva, numa varredura na direção do vento: o ar pega água sobre o mar, larga um pouco em todo lugar e muito
    /// quando sobe a serra, e chega seco atrás dela. Média 1 em terra.
    /// </summary>
    [BurstCompile]
    struct RainJob : IJob
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell;
        [ReadOnly] public NativeArray<float> Height;
        public NativeArray<float> Rain;

        struct Along : System.Collections.Generic.IComparer<int>
        {
            public NativeArray<float> Key;
            public int Compare(int a, int b) { int c = Key[a].CompareTo(Key[b]); return c != 0 ? c : a.CompareTo(b); }
        }

        public void Execute()
        {
            // Basta uma grade de 96: a chuva é larga.
            const int N = 96;
            int n = N * N;
            float side = Size * Cell, step = side / N;
            var h = new NativeArray<float>(n, Allocator.Temp);
            var key = new NativeArray<float>(n, Allocator.Temp);
            var order = new NativeArray<int>(n, Allocator.Temp);
            int per = math.max(1, Size / N);
            for (int i = 0; i < n; i++)
            {
                int2 c = new int2(i % N, i / N) * Size / N;
                float sum = 0f;
                for (int z = 0; z < per; z++) for (int x = 0; x < per; x++) sum += math.max(0f, Height[math.min(c.x + x, Size - 1) + math.min(c.y + z, Size - 1) * Size]);
                bool sea = Height[math.min(c.x + per / 2, Size - 1) + math.min(c.y + per / 2, Size - 1) * Size] < 0f;
                h[i] = sea ? -1f : sum / (per * per);
                key[i] = math.dot((new float2(i % N, i / N) + 0.5f) * step, Plan.Wind);
                order[i] = i;
            }
            order.Sort(new Along { Key = key });
            var air = new NativeArray<float>(n, Allocator.Temp);
            var fall = new NativeArray<float>(n, Allocator.Temp);
            for (int k = 0; k < n; k++)
            {
                int i = order[k];
                float2 from = new float2(i % N, i / N) - Plan.Wind * 1.5f;
                // O ar que chega: a mistura das células de onde o vento vem (fora do mundo, ar do mar já meio seco).
                bool inside = math.all(from >= 0f) && math.all(from <= N - 1);
                var c = (int2)math.floor(from);
                float2 f = from - c;
                float Mix(NativeArray<float> of) => math.lerp(math.lerp(of[Id(c)], of[Id(c + new int2(1, 0))], f.x), math.lerp(of[Id(c + new int2(0, 1))], of[Id(c + new int2(1, 1))], f.x), f.y);
                float wet = inside ? Mix(air) : 0.8f;
                if (h[i] < 0f) { air[i] = math.min(1f, wet + 0.12f); fall[i] = 0.4f; continue; }
                float up = inside ? math.max(0f, h[i] - math.max(0f, Mix(h))) : 0f;
                float drop = wet * math.min(0.55f, 0.018f + up * 0.03f);
                fall[i] = drop;
                // Um pouco volta ao ar (mata, chão molhado).
                air[i] = wet - drop + 0.0035f * (1f - wet);
            }
            // Espalha e põe na média.
            for (int pass = 0; pass < 3; pass++)
            {
                air.CopyFrom(fall);
                for (int i = 0; i < n; i++)
                {
                    float sum = 0f;
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) sum += air[Id(new int2(i % N + dx, i / N + dz))];
                    fall[i] = sum / 9f;
                }
            }
            double total = 0; int land = 0;
            for (int i = 0; i < n; i++) if (h[i] >= 0f) { total += fall[i]; land++; }
            float mean = land > 0 ? (float)(total / land) : 1f;
            for (int i = 0; i < Rain.Length; i++)
            {
                float2 g = (new float2(i % Size, i / Size) + 0.5f) * N / Size - 0.5f;
                var c = (int2)math.floor(g);
                float2 f = g - c;
                float r = math.lerp(math.lerp(fall[Id(c)], fall[Id(c + new int2(1, 0))], f.x), math.lerp(fall[Id(c + new int2(0, 1))], fall[Id(c + new int2(1, 1))], f.x), f.y);
                Rain[i] = math.clamp(r / mean, 0.12f, 3f);
            }

            int Id(int2 c) { c = math.clamp(c, 0, N - 1); return c.x + c.y * N; }
        }
    }
}
