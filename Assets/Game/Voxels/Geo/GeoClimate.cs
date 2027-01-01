using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>A temperatura (do plano, menos a altitude), a umidade (chuva, beira d'água, costa) e o bioma que sai delas.</summary>
    [BurstCompile]
    struct ClimateJob : IJob
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell;
        [ReadOnly] public NativeArray<float> Height, Water, River, Rain;
        public NativeArray<float> Temperature, Humidity;
        public NativeArray<byte> Biome;

        /// <summary>O que cada bloco de altura tira da temperatura.</summary>
        public const float Lapse = 0.0024f;
        /// <summary>Frio abaixo disto; e só onde o nível do mar já é fresco. Deserto acima disto e abaixo desta umidade.</summary>
        public const float ColdBelow = 0.27f, ColdSea = 0.40f, DesertAbove = 0.62f, DesertDry = 0.33f;

        public void Execute()
        {
            int n = Size * Size;
            var fresh = new NativeArray<float>(n, Allocator.Temp);
            var salt = new NativeArray<float>(n, Allocator.Temp);
            for (int i = 0; i < n; i++)
            {
                bool sea = Height[i] < 0f;
                salt[i] = sea ? 0f : 1e6f;
                fresh[i] = !sea && Water[i] > Height[i] ? 0f : 1e6f;
            }
            Spread(fresh, Size, Cell);
            Spread(salt, Size, Cell);
            for (int i = 0; i < n; i++)
            {
                float2 p = (new float2(i % Size, i / Size) + 0.5f) * Cell;
                float sea = Plan.Temperature(p), ragged = Plan.Noise(p, 60f, 3, 41f);
                float t = sea - math.max(0f, Height[i]) * Lapse;
                Temperature[i] = t;
                float wet = 0.10f + 0.52f * math.saturate(Rain[i] / 1.7f) + 0.34f * math.exp(-fresh[i] / 34f) + 0.14f * math.exp(-salt[i] / 90f);
                Humidity[i] = math.saturate(wet + ragged * 0.05f);
                // A borda entre biomas é recortada pelo mesmo ruído, nas duas medidas.
                float near = ragged * 0.02f;
                Biome[i] = (byte)(Height[i] < 0f ? GeoBiome.Sea : t + near < ColdBelow && sea + near < ColdSea ? GeoBiome.Cold
                    : sea + near > DesertAbove && Humidity[i] < DesertDry ? GeoBiome.Desert : GeoBiome.Temperate);
            }
            Specks((byte)GeoBiome.Desert, 160);
            Specks((byte)GeoBiome.Cold, 160);
            Specks((byte)GeoBiome.Temperate, 90);
        }

        /// <summary>Manchinhas soltas de um bioma entram no que as cerca.</summary>
        void Specks(byte kind, int least)
        {
            var seen = new NativeArray<bool>(Biome.Length, Allocator.Temp);
            var queue = new NativeList<int>(256, Allocator.Temp);
            for (int s = 0; s < Biome.Length; s++)
            {
                if (seen[s] || Biome[s] != kind) continue;
                queue.Clear();
                queue.Add(s);
                seen[s] = true;
                int4 around = 0;
                for (int head = 0; head < queue.Length; head++)
                {
                    int i = queue[head], x = i % Size, z = i / Size;
                    for (int k = 0; k < 4; k++)
                    {
                        int ox = x + (k == 0 ? 1 : k == 1 ? -1 : 0), oz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (ox < 0 || oz < 0 || ox >= Size || oz >= Size) continue;
                        int j = ox + oz * Size;
                        if (Biome[j] != kind) { around[Biome[j]]++; continue; }
                        if (seen[j]) continue;
                        seen[j] = true;
                        queue.Add(j);
                    }
                }
                if (queue.Length >= least) continue;
                byte into = around.y >= around.z && around.y >= around.w ? (byte)1 : around.z >= around.w ? (byte)2 : (byte)3;
                if (math.csum(around.yzw) == 0) continue;
                for (int k = 0; k < queue.Length; k++) Biome[queue[k]] = into;
            }
            seen.Dispose();
            queue.Dispose();
        }

        /// <summary>A distância até o zero mais perto, em blocos (duas varreduras).</summary>
        public static void Spread(NativeArray<float> d, int size, float cell)
        {
            float side = cell, corner = cell * 1.4142f;
            for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                int i = x + z * size;
                float v = d[i];
                if (x > 0) v = math.min(v, d[i - 1] + side);
                if (z > 0) v = math.min(v, d[i - size] + side);
                if (x > 0 && z > 0) v = math.min(v, d[i - size - 1] + corner);
                if (x < size - 1 && z > 0) v = math.min(v, d[i - size + 1] + corner);
                d[i] = v;
            }
            for (int z = size - 1; z >= 0; z--)
            for (int x = size - 1; x >= 0; x--)
            {
                int i = x + z * size;
                float v = d[i];
                if (x < size - 1) v = math.min(v, d[i + 1] + side);
                if (z < size - 1) v = math.min(v, d[i + size] + side);
                if (x < size - 1 && z < size - 1) v = math.min(v, d[i + size + 1] + corner);
                if (x > 0 && z < size - 1) v = math.min(v, d[i + size - 1] + corner);
                d[i] = v;
            }
        }
    }

    /// <summary>O que cobre o chão: a mata (densidade 0 a 255), em bosques com clareiras, mais fechada no úmido e na beira
    /// d'água; e os afloramentos de pedra, na encosta e soltos no campo.</summary>
    [BurstCompile]
    struct CoverJob : IJobParallelFor
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell;
        /// <summary>Bare: o chão sem os platôs (a parede deles já é de pedra).</summary>
        [ReadOnly] public NativeArray<float> Height, Bare, Water, Humidity, Temperature;
        [ReadOnly] public NativeArray<byte> Biome, Place;
        [WriteOnly] public NativeArray<byte> Woods, Rock;

        float H(int x, int z) => math.max(0f, Bare[math.clamp(x, 0, Size - 1) + math.clamp(z, 0, Size - 1) * Size]);

        public void Execute(int i)
        {
            Woods[i] = 0;
            Rock[i] = 0;
            if (Biome[i] == (byte)GeoBiome.Sea || Water[i] > Height[i]) return;
            int x = i % Size, z = i / Size;
            float2 p = (new float2(x, z) + 0.5f) * Cell;
            float slope = math.length(new float2(H(x + 1, z) - H(x - 1, z), H(x, z + 1) - H(x, z - 1))) / (2f * Cell);
            var place = (GeoPlace)Place[i];
            bool cone = place == GeoPlace.Volcano || place == GeoPlace.Crater || place == GeoPlace.Ash;

            // Pedra: onde a encosta é forte, e uns poucos afloramentos em qualquer chão.
            float stone = math.saturate((slope - 0.85f) / 0.4f) + math.saturate((Plan.Noise(p, 34f, 2, 71f) - 0.68f) / 0.1f) * math.saturate(0.2f + slope * 3f);
            if (cone || place == GeoPlace.Swamp) stone = 0f;
            Rock[i] = (byte)(255f * math.saturate(stone));

            float wet = math.saturate((Humidity[i] - 0.28f) / 0.35f);
            // Bosques: manchas grandes; e clareiras dentro delas. No berço mais campo que mata, em bosques soltos.
            float home = math.distance(p, Plan.Cradle) / Plan.CradleRadius;
            float need = math.lerp(0.55f, -0.35f, wet);
            if (home < 1.3f) need = math.lerp(0.08f, need, math.smoothstep(0.9f, 1.3f, home));
            float grove = Plan.Noise(p, 130f, 2, 72f) + 0.35f * Plan.Noise(p, 48f, 2, 73f);
            float woods = math.saturate((grove - need) / 0.35f) * (1f - math.smoothstep(0.42f, 0.6f, Plan.Noise(p, 62f, 1, 74f)));
            if (Biome[i] == (byte)GeoBiome.Desert) woods *= 0.08f;
            if (Biome[i] == (byte)GeoBiome.Cold) woods *= 0.7f * (1f - math.smoothstep(52f, 66f, Height[i]));
            if (place == GeoPlace.Forest) woods = math.max(woods, 0.8f);
            if (cone) woods = 0f;
            Woods[i] = (byte)(255f * woods * (1f - math.saturate(stone)) * (1f - math.smoothstep(66f, 78f, Height[i])));
        }
    }

    /// <summary>
    /// Onde cada lugar ficou. O plano diz a região; o ponto é o de maior nota perto dela, no mundo já erodido, e a forma
    /// cresce dali pelo chão que combina com o lugar (o pântano pela baixada do rio, o maciço pela crista, a floresta
    /// pelo vale úmido) até a área que o lugar pede: inteira, sem ilhas, do jeito do terreno.
    /// </summary>
    [BurstCompile]
    struct PlacesJob : IJob
    {
        public GeoPlan Plan;
        public int Size;
        public float Cell;
        public NativeArray<float> Height;
        [ReadOnly] public NativeArray<float> Water, River, Flow, Temperature, Humidity;
        [ReadOnly] public NativeArray<byte> Biome;
        public NativeArray<byte> Place;

        // Feitos dentro do próprio trabalho (Temp): o Unity não os espera prontos ao agendar.
        [NativeDisableContainerSafetyRestriction] NativeArray<float> _slope, _river, _desert, _ash, _cold;
        /// <summary>As distâncias mínimas (WorldSense.Rules) do pântano e da floresta ancestral até deserto, cinza e Frio.</summary>
        public float3 SwampAway, ForestAway;

        struct Node { public float Key; public int Index; }

        public void Execute()
        {
            int n = Size * Size;
            _slope = new NativeArray<float>(n, Allocator.Temp);
            _river = new NativeArray<float>(n, Allocator.Temp);
            for (int i = 0; i < n; i++)
            {
                int x = i % Size, z = i / Size;
                float gx = H(x + 2, z) - H(x - 2, z), gz = H(x, z + 2) - H(x, z - 2);
                _slope[i] = math.sqrt(gx * gx + gz * gz) / (4f * Cell);
                _river[i] = Flow[i] > GeoRules.RiverFrom(Plan.Side) * 6f && River[i] > 0f ? 0f : 1e6f;
            }
            ClimateJob.Spread(_river, Size, Cell);

            // O vulcão: o cone, a cratera e a cinza levada pelo vento.
            for (int i = 0; i < n; i++)
            {
                if (Height[i] < 0f) continue;
                float2 p = (new float2(i % Size, i / Size) + 0.5f) * Cell;
                float cone = ConeJob.Shape(Plan, p, out float d);
                float r = math.distance(p, Plan.Volcano);
                if (r < 24f + Plan.Noise(p, 26f, 2, 51f) * 5f) { Place[i] = (byte)GeoPlace.Crater; continue; }
                if (cone > GeoRules.ConeHeight * 0.07f) { Place[i] = (byte)GeoPlace.Volcano; continue; }
                float lee = math.dot(math.normalizesafe(p - Plan.Volcano), Plan.Wind);
                float reach = 1.25f + 0.22f + 0.75f * math.smoothstep(-0.2f, 1f, lee);
                if (d < reach + Plan.Noise(p, 48f, 3, 52f) * 0.28f) Place[i] = (byte)GeoPlace.Ash;
            }
            _desert = Away((byte)GeoBiome.Desert, 0);
            _cold = Away((byte)GeoBiome.Cold, 0);
            _ash = Away(255, (byte)GeoPlace.Volcano);
            float scale = Plan.Side <= 1536f ? 0f : Plan.Side <= 2304f ? 1f : 2f;
            Grow(GeoPlace.Massif, Plan.Massif, 120f + 35f * scale);
            Grow(GeoPlace.Swamp, Plan.Swamp, 110f + 30f * scale);
            Grow(GeoPlace.Forest, Plan.Forest, 142f + 40f * scale);
            // A boca da cratera, por último (o chão de lá não conta para nada acima).
            float rim = 0f;
            for (int i = 0; i < n; i++) if (Place[i] == (byte)GeoPlace.Volcano) rim = math.max(rim, Height[i]);
            for (int i = 0; i < n; i++)
                if (Place[i] == (byte)GeoPlace.Crater)
                    Height[i] = math.min(Height[i], rim - 16f + 0.02f * math.distancesq((new float2(i % Size, i / Size) + 0.5f) * Cell, Plan.Volcano));
        }

        /// <summary>A distância até um bioma ou até o vulcão (cone, cratera e cinza).</summary>
        NativeArray<float> Away(byte biome, byte volcano)
        {
            var d = new NativeArray<float>(Height.Length, Allocator.Temp);
            for (int i = 0; i < d.Length; i++)
                d[i] = (volcano == 0 ? Biome[i] == biome : Place[i] >= (byte)GeoPlace.Volcano && Place[i] <= (byte)GeoPlace.Ash) ? 0f : 1e6f;
            ClimateJob.Spread(d, Size, Cell);
            return d;
        }

        float H(int x, int z) => math.max(0f, Height[math.clamp(x, 0, Size - 1) + math.clamp(z, 0, Size - 1) * Size]);

        /// <summary>Quanto custa ao lugar entrar numa célula (0: o chão dele; infinito: nunca).</summary>
        float Cost(GeoPlace kind, int i, float top)
        {
            float h = Height[i], t = Temperature[i];
            if (h < 0f || (Place[i] != 0 && Place[i] != (byte)kind)) return float.PositiveInfinity;
            // O berço é do jogador: nenhum lugar especial entra nele.
            float2 at = (new float2(i % Size, i / Size) + 0.5f) * Cell;
            if (math.distance(at, Plan.Cradle) < Plan.CradleRadius * (1.08f + 0.1f * Plan.Noise(at, 90f, 2, 75f))) return float.PositiveInfinity;
            switch (kind)
            {
                case GeoPlace.Massif:
                    return (Biome[i] == (byte)GeoBiome.Cold ? 0f : 12f) + math.max(0f, top - 14f - h) * 0.09f;
                case GeoPlace.Swamp:
                    if (_desert[i] < SwampAway.x || _ash[i] < SwampAway.y || _cold[i] < SwampAway.z) return float.PositiveInfinity;
                    return math.max(0f, h - 4f) * 0.9f + _slope[i] * 14f + math.max(0f, _river[i] - 24f) * 0.03f + math.max(0f, 0.36f - t) * 60f + math.max(0f, t - 0.6f) * 60f
                        + (Biome[i] == (byte)GeoBiome.Temperate ? 0f : 30f);
                default:
                    if (_desert[i] < ForestAway.x || _ash[i] < ForestAway.y || _cold[i] < ForestAway.z) return float.PositiveInfinity;
                    return _slope[i] * 7f + math.max(0f, 0.6f - Humidity[i]) * 9f + math.max(0f, h - 34f) * 0.12f + math.max(0f, 0.33f - t) * 60f + math.max(0f, t - 0.57f) * 60f
                        + (Biome[i] == (byte)GeoBiome.Temperate ? 0f : 30f);
            }
        }

        void Grow(GeoPlace kind, float2 near, float radius)
        {
            int target = (int)(math.PI * radius * radius / (Cell * Cell));
            // A nota média num disco em volta, para o começo não ser um acaso de uma célula.
            float search = Plan.Side * (kind == GeoPlace.Massif ? CeilingJob.Around : 0.2f), best = float.MaxValue, top = 0f;
            int start = -1;
            if (kind == GeoPlace.Massif)
                for (int i = 0; i < Height.Length; i++)
                    if (math.distance((new float2(i % Size, i / Size) + 0.5f) * Cell, near) < search) top = math.max(top, Height[i]);
            int step = math.max(2, Size / 128), reach = (int)(radius * 0.55f / Cell);
            for (int z = 0; z < Size; z += step)
            for (int x = 0; x < Size; x += step)
            {
                float d = math.distance((new float2(x, z) + 0.5f) * Cell, near);
                if (d > search) continue;
                float sum = 0f;
                int all = 0;
                for (int dz = -reach; dz <= reach; dz += math.max(1, reach / 3))
                for (int dx = -reach; dx <= reach; dx += math.max(1, reach / 3))
                {
                    int ox = x + dx, oz = z + dz;
                    all++;
                    sum += ox < 0 || oz < 0 || ox >= Size || oz >= Size ? 40f : math.min(40f, Cost(kind, ox + oz * Size, top));
                }
                float here = Cost(kind, x + z * Size, top);
                if (float.IsInfinity(here)) continue;
                // O maciço começa no pico; os outros, no melhor chão perto do que o plano marcou.
                float score = kind == GeoPlace.Massif ? here * 3f + sum / all * 0.3f + d / search * 0.4f : sum / all + here + d / search * 1.2f;
                if (score < best) { best = score; start = x + z * Size; }
            }
            if (start < 0) return;

            var heap = new NativeList<Node>(target * 2, Allocator.Temp);
            var queued = new NativeArray<bool>(Height.Length, Allocator.Temp);
            Push(heap, new Node { Key = 0f, Index = start });
            queued[start] = true;
            int taken = 0;
            float2 from = (new float2(start % Size, start / Size) + 0.5f) * Cell;
            while (heap.Length > 0 && taken < target)
            {
                Node node = Pop(heap);
                Place[node.Index] = (byte)kind;
                taken++;
                int x = node.Index % Size, z = node.Index / Size;
                for (int k = 0; k < 4; k++)
                {
                    int ox = x + (k == 0 ? 1 : k == 1 ? -1 : 0), oz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (ox < 0 || oz < 0 || ox >= Size || oz >= Size) continue;
                    int j = ox + oz * Size;
                    if (queued[j]) continue;
                    float cost = Cost(kind, j, top);
                    if (float.IsInfinity(cost)) continue;
                    queued[j] = true;
                    float2 p = (new float2(ox, oz) + 0.5f) * Cell;
                    // Longe do meio também custa: o lugar é um só, não um fio pela paisagem.
                    float key = math.distance(p, from) / radius + cost + (Plan.Noise(p, 40f, 3, 61f + (int)kind) + 1f) * 0.3f;
                    Push(heap, new Node { Key = math.max(node.Key * 0.6f + key * 0.4f, key * 0.7f), Index = j });
                }
            }
            heap.Dispose();
            queued.Dispose();
            Fill((byte)kind);
        }

        /// <summary>O que ficou cercado pelo lugar é dele também (menos a água).</summary>
        void Fill(byte kind)
        {
            var outside = new NativeArray<bool>(Height.Length, Allocator.Temp);
            var queue = new NativeList<int>(Size * 4, Allocator.Temp);
            for (int k = 0; k < Size; k++)
                for (int e = 0; e < 4; e++)
                {
                    int i = e == 0 ? k : e == 1 ? k + (Size - 1) * Size : e == 2 ? k * Size : Size - 1 + k * Size;
                    if (outside[i] || Place[i] == kind) continue;
                    outside[i] = true;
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
                    if (outside[j] || Place[j] == kind) continue;
                    outside[j] = true;
                    queue.Add(j);
                }
            }
            for (int i = 0; i < outside.Length; i++) if (!outside[i] && Place[i] == 0 && Height[i] >= 0f) Place[i] = kind;
            outside.Dispose();
            queue.Dispose();
        }

        static bool Before(in Node a, in Node b) => a.Key < b.Key || (a.Key == b.Key && a.Index < b.Index);

        static void Push(NativeList<Node> heap, Node node)
        {
            heap.Add(node);
            int i = heap.Length - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (!Before(heap[i], heap[parent])) break;
                (heap[i], heap[parent]) = (heap[parent], heap[i]);
                i = parent;
            }
        }

        static Node Pop(NativeList<Node> heap)
        {
            Node top = heap[0];
            heap[0] = heap[heap.Length - 1];
            heap.RemoveAt(heap.Length - 1);
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, s = i;
                if (l < heap.Length && Before(heap[l], heap[s])) s = l;
                if (r < heap.Length && Before(heap[r], heap[s])) s = r;
                if (s == i) return top;
                (heap[i], heap[s]) = (heap[s], heap[i]);
                i = s;
            }
        }
    }
}
