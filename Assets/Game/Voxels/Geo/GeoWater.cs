using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// Onde a terra cede e a água junta: umas poucas bacias no caminho dos rios, no pé da serra e na planície, fundas de
    /// alguns blocos. O que enche até a beira mais baixa vira lago, com o rio entrando de um lado e saindo do outro.
    /// </summary>
    [BurstCompile]
    struct BasinJob : IJob
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell, Channel;
        public NativeArray<float> Height;
        /// <summary>1 nas células cavadas: só nelas a água parada é lago.</summary>
        public NativeArray<byte> Basin;
        [ReadOnly] public NativeArray<float> Flow, Rain;
        [ReadOnly] public NativeArray<int> Down;

        public void Execute()
        {
            var random = Random.CreateFromIndex(Plan.Seed ^ 0x1A6Eu);
            int wanted = 3 + (int)(Size / 192f) + random.NextInt(0, 2) + Plan.MoreLakes;
            var made = new NativeList<float3>(16, Allocator.Temp);
            for (int tries = 0; tries < 6000 && made.Length < wanted; tries++)
            {
                int i = random.NextInt(0, Size * Size);
                float h = Height[i];
                if (h < 3f || h > 70f || Down[i] < 0 || Plan.Parched((new float2(i % Size, i / Size) + 0.5f) * Cell, Rain[i]) > 0.1f) continue;
                // Num rio de tamanho médio, onde ele já corre devagar.
                if (Flow[i] < Channel * 1.5f || Flow[i] > Channel * 40f) continue;
                int away = i;
                for (int k = 0; k < 10 && Down[away] >= 0; k++) away = Down[away];
                float slope = (h - math.max(0f, Height[away])) / (10f * Cell);
                if (slope > 0.05f) continue;
                float2 p = (new float2(i % Size, i / Size) + 0.5f) * Cell;
                float radius = random.NextFloat(20f, 46f) * math.min(1.3f, math.sqrt(Plan.Side / 2300f));
                if (math.any(p < radius * 3f) || math.any(p > Plan.Side - radius * 3f) || Plan.Land(p) < radius * 3f) continue;
                if (math.distance(p, Plan.Volcano) < GeoRules.ConeRadius * 1.6f + radius) continue;
                bool apart = true;
                for (int k = 0; k < made.Length; k++) apart &= math.distance(p, made[k].xy) > (radius + made[k].z) * 3f + 60f;
                if (!apart) continue;
                made.Add(new float3(p, radius));
                Dig(i, away, radius, random.NextFloat(1.2f, 2f), random.NextFloat(4f, 8f));
            }

            // As lagoas do berço: pequenas, em riachos que mal chegam a rio.
            int ponds = random.NextInt(3, 6), planned = ponds;
            for (int tries = 0; tries < 4000 && ponds > 0; tries++)
            {
                float turn = random.NextFloat(0f, 2f * math.PI);
                float2 p = Plan.Cradle + new float2(math.cos(turn), math.sin(turn)) * Plan.CradleRadius * math.sqrt(random.NextFloat(0.08f, ponds == planned && tries < 2000 ? 0.22f : 1f)); // a primeira, perto do centro
                int2 c = (int2)(p / Cell);
                if (math.any(c < 4) || math.any(c >= Size - 4)) continue;
                int i = c.x + c.y * Size;
                float radius = random.NextFloat(8f, 15f);
                if (Height[i] < 2f || Down[i] < 0 || Flow[i] < Channel * 0.12f || Flow[i] > Channel * 3f || math.distance(p, Plan.Landmark) < 60f) continue;
                bool apart = true;
                for (int k = 0; k < made.Length; k++) apart &= math.distance(p, made[k].xy) > (radius + made[k].z) * 2f + 40f;
                if (!apart) continue;
                int away = i;
                for (int k = 0; k < 4 && Down[away] >= 0; k++) away = Down[away];
                made.Add(new float3(p, radius));
                Dig(i, away, radius, random.NextFloat(1f, 1.5f), random.NextFloat(2.5f, 4f));
                ponds--;
            }
        }

        /// <summary>Cava uma bacia alongada no sentido do vale, com a margem recortada.</summary>
        void Dig(int i, int away, float radius, float stretch, float depth)
        {
            float2 p = (new float2(i % Size, i / Size) + 0.5f) * Cell;
            float h = Height[i];
            {
                // Alongada no sentido do vale, com a margem recortada.
                float2 along = math.normalizesafe((new float2(away % Size, away / Size) + 0.5f) * Cell - p, new float2(1f, 0f));
                int r = (int)math.ceil(radius * 2.2f / Cell);
                int2 c = new int2(i % Size, i / Size);
                for (int z = math.max(0, c.y - r); z <= math.min(Size - 1, c.y + r); z++)
                for (int x = math.max(0, c.x - r); x <= math.min(Size - 1, c.x + r); x++)
                {
                    float2 q = (new float2(x, z) + 0.5f) * Cell, d = q - p;
                    d += Plan.Warp(q, 46f, radius * 0.35f, 2, 31f);
                    float u = math.dot(d, along) / stretch, v = math.dot(d, new float2(-along.y, along.x)) * math.sqrt(stretch) * 0.85f;
                    float t = math.sqrt(u * u + v * v) / radius;
                    if (t >= 1.35f) continue;
                    int j = x + z * Size;
                    // O fundo, e a margem que desce até ele: nada fica acima da curva da bacia.
                    float floor = h - depth * (1f - math.smoothstep(0.35f, 1f, t)) + math.max(0f, t - 1f) * 14f;
                    if (Height[j] < 0f) continue;
                    if (t < 1f) Basin[j] = 1;
                    Height[j] = math.max(0.1f, math.min(Height[j], floor));
                }
            }
        }
    }

    /// <summary>
    /// Os meandros: onde um rio grande corre devagar, o caminho dele balança de um lado para o outro, em curvas da medida
    /// da largura do rio, e o leito novo é cavado nesse caminho (a água, refeita depois, segue por ele).
    /// </summary>
    [BurstCompile]
    struct MeanderJob : IJob
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell, Channel;
        public NativeArray<float> Height;
        [ReadOnly] public NativeArray<float> Filled, Flow;
        [ReadOnly] public NativeArray<int> Down;

        public void Execute()
        {
            int n = Size * Size;
            var seen = new NativeArray<bool>(n, Allocator.Temp);
            var fed = new NativeArray<bool>(n, Allocator.Temp);
            for (int i = 0; i < n; i++)
                if (Slow(i) && Down[i] >= 0) fed[Down[i]] = true;
            var path = new NativeList<float3>(512, Allocator.Temp);
            for (int s = 0; s < n; s++)
            {
                if (!Slow(s) || fed[s]) continue;
                path.Clear();
                float flow = 0f;
                for (int i = s; i >= 0 && Height[i] >= 0f && Slow(i) && !seen[i]; i = Down[i])
                {
                    seen[i] = true;
                    path.Add(new float3((new float2(i % Size, i / Size) + 0.5f) * Cell, Filled[i]));
                    flow += Flow[i];
                }
                if (path.Length < 24) continue;
                Carve(path, 1.8f + 1.5f * math.pow(flow / path.Length / Channel, 0.4f), (uint)s);
            }
        }

        /// <summary>Um rio que corre em terra baixa e quase plana.</summary>
        bool Slow(int i) => Height[i] >= 0f && Flow[i] > Channel * 2.5f && Filled[i] < 22f;

        void Carve(NativeList<float3> path, float width, uint salt)
        {
            // O caminho alisado: as curvas partem dele e não da escada da grade.
            var soft = new NativeArray<float3>(path.Length, Allocator.Temp);
            for (int i = 0; i < path.Length; i++)
            {
                float3 sum = 0f;
                int all = 0;
                for (int k = math.max(0, i - 6); k <= math.min(path.Length - 1, i + 6); k++) { sum += path[k]; all++; }
                soft[i] = sum / all;
            }
            float wave = math.clamp(width * 14f, 60f, 170f), along = (salt % 97u) * 0.13f;
            float2 last = soft[0].xy;
            for (int i = 1; i < soft.Length - 1; i++)
            {
                float2 dir = math.normalizesafe(soft[i + 1].xy - soft[i - 1].xy, new float2(1f, 0f));
                float step = math.distance(soft[i + 1].xy, soft[i].xy);
                // Perto da serra e nas pontas do trecho o balanço some; no meio da planície é inteiro.
                float ends = math.saturate(math.min(i, soft.Length - 1 - i) / 14f);
                float fall = (soft[math.max(0, i - 8)].z - soft[math.min(soft.Length - 1, i + 8)].z) / (16f * Cell);
                float calm = 1f - math.smoothstep(0.006f, 0.02f, fall);
                along += step / wave * 2f * math.PI * (1f + 0.6f * Plan.Noise(soft[i].xy, 210f, 2, 25f));
                // Trechos quase retos entre trechos bem dobrados.
                float swing = wave * 0.42f * ends * calm * math.saturate(0.45f + 0.9f * Plan.Noise(soft[i].xy, 300f, 2, 26f));
                float2 at = soft[i].xy + new float2(-dir.y, dir.x) * (math.sin(along) + 0.35f * math.sin(along * 0.47f + 1.3f)) * swing;
                // Cava do ponto anterior até este, um pouco abaixo do leito antigo (que assoreia).
                int cuts = (int)math.ceil(math.distance(last, at) / (Cell * 0.5f)) + 1;
                for (int k = 0; k <= cuts; k++)
                {
                    int2 c = (int2)(math.lerp(last, at, k / (float)cuts) / Cell);
                    if (math.any(c < 1) || math.any(c >= Size - 1)) continue;
                    int j = c.x + c.y * Size;
                    if (Height[j] >= 0f && swing > 2f) Height[j] = math.max(0.02f, math.min(Height[j], path[i].z - 1.6f));
                }
                last = at;
            }
            soft.Dispose();
        }
    }

    /// <summary>O vale que o rio alargou: em volta de quem leva muita água devagar, o chão baixa até perto do nível dele.
    /// Sem isto todo canal teria uma célula de largura e paredes de serra.</summary>
    [BurstCompile]
    struct ValleyJob : IJob
    {
        public int Size;
        public float Cell;
        public GeoPlan Plan;
        /// <summary>A área de um rio (GeoRules.RiverFrom).</summary>
        public float Channel;
        public NativeArray<float> Height;
        [ReadOnly] public NativeArray<float> Filled, Flow;
        [ReadOnly] public NativeArray<int> Down;

        /// <summary>Em volta do marco, até onde o rio não alarga o vale.</summary>
        const float Hold = 55f;

        public void Execute()
        {
            var to = new NativeArray<float>(Height, Allocator.Temp);
            for (int i = 0; i < Height.Length; i++)
            {
                if (Height[i] < 0f || Flow[i] < Channel * 0.6f || Down[i] < 0) continue;
                int away = i;
                float run = 0f;
                for (int k = 0; k < 6 && Down[away] >= 0; k++) { away = Down[away]; run += Cell * 1.2f; }
                float level = Filled[i], slope = math.max(0f, level - math.max(0f, Filled[away])) / math.max(run, 1f);
                float width = math.min(95f, 9f * math.sqrt(Flow[i] / Channel) / (1f + slope * 45f));
                // No frio alto o vale foi de geleira: fundo largo e chato, paredes a pique (em U).
                float ice = math.saturate((0.3f - Plan.Temperature((new float2(i % Size, i / Size) + 0.5f) * Cell)) / 0.08f) * math.smoothstep(10f, 24f, Height[i]);
                width *= 1f + 1.3f * ice;
                int r = (int)math.ceil(width * 1.6f / Cell);
                int2 c = new int2(i % Size, i / Size);
                for (int z = math.max(0, c.y - r); z <= math.min(Size - 1, c.y + r); z++)
                for (int x = math.max(0, c.x - r); x <= math.min(Size - 1, c.x + r); x++)
                {
                    float t = math.length(new float2(x - c.x, z - c.y)) * Cell / width;
                    if (t > 1.6f) continue;
                    int j = x + z * Size;
                    if (to[j] < 0f) continue;
                    // O marco do berço é rocha: o vale para no pé dele.
                    if (math.distance((new float2(x, z) + 0.5f) * Cell, Plan.Landmark) < Hold && t > 0.35f) continue;
                    to[j] = math.min(to[j], math.max(0.2f, level + 0.35f + (ice > 0.5f ? 15f * t * t * t * t * t * t : 7f * t * t * t)));
                }
            }
            Height.CopyFrom(to);
            to.Dispose();
        }
    }

    /// <summary>
    /// Os lagos e os rios na forma final. Lago: a bacia cheia que é grande e funda o bastante; a rasa vira chão. Rio:
    /// nasce onde a encosta junta água que chegue (no plano precisa de mais) e daí não some até o mar; a largura vem da
    /// vazão, e o nível só desce.
    /// </summary>
    [BurstCompile]
    struct RiverJob : IJob
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell, Channel;
        /// <summary>1 na linha do meio de um rio (onde ele nasce, 2).</summary>
        public NativeArray<byte> Line;
        [ReadOnly] public NativeArray<float> Ground, Filled, Flow, Rain;
        [ReadOnly] public NativeArray<byte> Basin;
        [ReadOnly] public NativeArray<int> Down, Order;
        public NativeArray<float> Height, Water, River;

        public const float Dry = -1000f;

        public void Execute()
        {
            int n = Size * Size;
            var lake = new NativeArray<int>(n, Allocator.Temp);
            var queue = new NativeList<int>(1024, Allocator.Temp);
            int lakes = 0;
            for (int i = 0; i < n; i++)
            {
                Height[i] = Ground[i];
                Water[i] = Ground[i] < 0f ? 0f : Dry;
                River[i] = 0f;
            }
            for (int s = 0; s < n; s++)
            {
                if (lake[s] != 0 || Ground[s] < 0f || Filled[s] - Ground[s] < 0.25f) continue;
                queue.Clear();
                queue.Add(s);
                lake[s] = -1;
                float deep = 0f, level = float.MaxValue;
                int dug = 0;
                for (int head = 0; head < queue.Length; head++)
                {
                    int i = queue[head];
                    deep = math.max(deep, Filled[i] - Ground[i]);
                    dug += Basin[i] == 1 ? 1 : 0;
                    level = math.min(level, Filled[i]); // a beira por onde sai
                    for (int k = 0; k < 4; k++)
                    {
                        int j = Next(i, k);
                        if (j < 0 || lake[j] != 0 || Ground[j] < 0f || Filled[j] - Ground[j] < 0.25f) continue;
                        lake[j] = -1;
                        queue.Add(j);
                    }
                }
                // Um leito velho de meandro ou uma poça da erosão não é lago: assoreia.
                bool holds = queue.Length * Cell * Cell > 130f && deep > 1.1f && dug * 4 >= queue.Length;
                if (holds) lakes++;
                for (int k = 0; k < queue.Length; k++)
                {
                    int i = queue[k];
                    if (holds) { lake[i] = lakes; Water[i] = level; }
                    else { lake[i] = -1; Height[i] = Filled[i]; }
                }
            }

            // Os rios, da nascente para a foz (quem vem de cima já foi visto).
            var runs = new NativeArray<bool>(n, Allocator.Temp);
            var main = new NativeArray<int>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) main[i] = -1;
            for (int k = n - 1; k >= 0; k--)
            {
                int i = Order[k], d = Down[i];
                if (Ground[i] < 0f || d < 0) continue;
                // De onde vem mais água a cada célula: o braço principal, rio acima.
                if (main[d] < 0 || Flow[i] > Flow[main[d]]) main[d] = i;
                if (!runs[i]) runs[i] = Basin[i] == TableJob.Spring || Flow[i] >= Channel * math.lerp(5f, 1f, math.smoothstep(4f, 18f, Ground[i]))
                    * Thirst((new float2(i % Size, i / Size) + 0.5f) * Cell, Rain[i]);
                if (runs[i]) runs[d] = true;
            }
            // Rio não brota no meio do campo: o que começaria baixo sobe pelo braço principal até a serra que o alimenta.
            // Se não há serra lá em cima, é só um filete: seca até encontrar outro.
            var fed = new NativeArray<bool>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) if (runs[i] && Down[i] >= 0) fed[Down[i]] = true;
            for (int k = n - 1; k >= 0; k--)
            {
                int i = Order[k];
                if (!runs[i] || fed[i] || Ground[i] < 0f || Ground[i] >= SourceFrom || lake[i] > 0 || Basin[i] == TableJob.Spring) continue;
                int up = i;
                while (main[up] >= 0 && !OnCone(main[up]) && Ground[up] < SourceFrom && Flow[main[up]] > Channel * 0.08f && lake[up] <= 0) up = main[up];
                if (Ground[up] >= SourceFrom || lake[up] > 0)
                    for (int j = up; j != i; j = Down[j]) runs[j] = true;
                else
                    for (int j = i; j >= 0 && Ground[j] >= 0f && runs[j]; j = Down[j])
                    {
                        if (j != i && Fed(j, runs)) break;
                        runs[j] = false;
                    }
            }
            for (int k = n - 1; k >= 0; k--)
            {
                int i = Order[k];
                if (!runs[i] || Ground[i] < 0f) continue;
                if (Line[i] == 0) Line[i] = 2; // a primeira célula de um rio é a nascente dele
                if (Down[i] >= 0 && Ground[Down[i]] >= 0f && Line[Down[i]] == 0) Line[Down[i]] = 1;
            }
            for (int k = 0; k < n; k++)
            {
                int i = Order[k];
                if (!runs[i] || Ground[i] < 0f || lake[i] > 0) continue;
                float half = HalfWidth(Flow[i]), level = Filled[i];
                int r = (int)math.ceil(half / Cell);
                int2 c = new int2(i % Size, i / Size);
                for (int z = math.max(0, c.y - r); z <= math.min(Size - 1, c.y + r); z++)
                for (int x = math.max(0, c.x - r); x <= math.min(Size - 1, c.x + r); x++)
                {
                    int j = x + z * Size;
                    float d = math.length(new float2(x - c.x, z - c.y)) * Cell;
                    if (d > math.max(half, Cell * 0.5f) || Ground[j] < 0f || lake[j] > 0) continue;
                    // Na linha do rio vale o nível dela (que só desce); na beira que dois trechos cobrem, o mais baixo.
                    Water[j] = Line[j] != 0 ? Filled[j] : Water[j] <= Dry + 1f ? level : math.min(Water[j], level);
                    River[j] = math.max(River[j], half);
                    Height[j] = math.max(0f, math.min(Height[j], Water[j] - 1f)); // o leito perto da foz não vira mar
                }
            }
            var levels = new NativeArray<float>(lakes + 1, Allocator.Temp);
            for (int i = 0; i <= lakes; i++) levels[i] = float.MaxValue;
            for (int i = 0; i < n; i++) if (lake[i] > 0) levels[lake[i]] = math.min(levels[lake[i]], Water[i]);
            Level(lake, levels);
        }

        /// <summary>O encher das bacias inclina a água um fio de nada para ela ter caminho; o lago é liso, no nível da
        /// saída. Aqui o rio que o atravessa ou sai dele acompanha: o nível nunca sobe rio abaixo.</summary>
        void Level(NativeArray<int> lake, NativeArray<float> levels)
        {
            for (int pass = 0; pass < 2; pass++)
            for (int k = Order.Length - 1; k >= 0; k--)
            {
                int i = Order[k], d = Down[i];
                if (Line[i] == 0 || Ground[i] < 0f) continue;
                if (lake[i] > 0) { levels[lake[i]] = math.min(levels[lake[i]], Water[i]); Water[i] = levels[lake[i]]; }
                if (d < 0 || Line[d] == 0 || Water[d] <= Water[i]) continue;
                Water[d] = Water[i];
                if (lake[d] <= 0) Height[d] = math.max(0f, math.min(Height[d], Water[d] - 1f));
            }
            for (int i = 0; i < lake.Length; i++)
                if (lake[i] > 0) Water[i] = levels[lake[i]];
        }

        /// <summary>Outro rio chega a esta célula.</summary>
        bool Fed(int i, NativeArray<bool> runs)
        {
            int x = i % Size, z = i / Size;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (x + dx < 0 || x + dx >= Size || z + dz < 0 || z + dz >= Size) continue;
                int j = i + dx + dz * Size;
                if (j != i && Down[j] == i && runs[j]) return true;
            }
            return false;
        }

        /// <summary>Quanto mais (ou menos) água um rio precisa para nascer aqui: no quente seco, muito mais; nunca na
        /// encosta do vulcão; e no berço basta um riacho.</summary>
        float Thirst(float2 p, float rain)
        {
            if (math.distance(p, Plan.Volcano) < GeoRules.ConeRadius * 1.5f) return 1e6f;
            float home = 1f - math.smoothstep(1f, 1.5f, math.distance(p, Plan.Cradle) / Plan.CradleRadius);
            return (1f + 24f * Plan.Parched(p, rain)) * math.lerp(1f, 0.3f, home) * (Plan.Type == GeoType.Island ? 0.45f : 1f);
        }

        bool OnCone(int i) => math.distance((new float2(i % Size, i / Size) + 0.5f) * Cell, Plan.Volcano) < GeoRules.ConeRadius * 1.4f;

        /// <summary>A nascente fica pelo menos nesta altura.</summary>
        const float SourceFrom = 14f;

        float HalfWidth(float flow) => 0.9f + 0.75f * math.pow(flow / Channel, 0.4f);

        int Next(int i, int k)
        {
            int x = i % Size, z = i / Size;
            if (k == 0) return x + 1 < Size ? i + 1 : -1;
            if (k == 1) return x > 0 ? i - 1 : -1;
            if (k == 2) return z + 1 < Size ? i + Size : -1;
            return z > 0 ? i - Size : -1;
        }
    }
}
