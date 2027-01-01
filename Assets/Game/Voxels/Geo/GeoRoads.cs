using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>Aonde uma estrada ou trilha leva.</summary>
    public struct GeoTarget
    {
        public float2 At;
        /// <summary>1: estrada (larga, de um em um bloco, com vau nos rios); 0: trilha, só se a pé não se chega.</summary>
        public byte Road;
        /// <summary>A altura dos pés de quem chega; e a quantas colunas, e com que diferença de altura, já se chegou. Um paredão
        /// ao lado do destino não é chegar.</summary>
        public int Feet, Wide, Tall;

        public bool Reached(int side, NativeArray<short> ground, NativeArray<byte> seen)
        {
            for (int z = -Wide; z <= Wide; z++)
            for (int x = -Wide; x <= Wide; x++)
            {
                int2 p = math.clamp((int2)At + new int2(x, z), 0, side - 1);
                int i = p.x + p.y * side;
                if (seen[i] != 0 && math.abs(ground[i] + 1 - Feet) <= Tall) return true;
            }
            return false;
        }
    }

    /// <summary>
    /// As estradas e as trilhas da serra. Um caminho só, o mais barato, do berço a cada destino: ele prefere o plano, desvia
    /// de paredão e passa os rios no trecho mais raso; daí é aberto nos blocos, com rampa suave cortada na parede e vau de um
    /// de fundo. Os caminhos saem da mesma árvore, então as estradas se juntam perto da vila.
    /// </summary>
    [BurstCompile]
    struct RoadJob : IJob
    {
        public GeoPlan Plan;
        public int Side;
        public NativeArray<short> Ground;
        [ReadOnly] public NativeArray<short> Water;
        public NativeArray<ushort> Cover;
        [ReadOnly] public NativeArray<GeoTarget> Targets;
        /// <summary>Colunas em que não se mexe (o que o mundo já pôs nelas).</summary>
        [ReadOnly] public NativeHashSet<int2> Keep;
        /// <summary>O que já se alcança a pé (ReachJob).</summary>
        [ReadOnly] public NativeArray<byte> Seen;

        const int Cell = 4;
        /// <summary>Meia largura da estrada e da trilha; quanto sobem por bloco; e a mata que abrem dos lados.</summary>
        const float RoadHalf = 2.4f, TrailHalf = 1.9f, Slope = 0.5f, Clearing = 4.5f;
        /// <summary>A parte do raio do berço em que nenhuma estrada entra.</summary>
        const float Core = 0.3f;
        /// <summary>O que pesa num passo: cada bloco de paredão, a água, e a água funda.</summary>
        const float WallCost = 7f, WaterCost = 26f, DeepCost = 60f, Trodden = 0.3f;

        int Index(int2 c) { c = math.clamp(c, 0, Side - 1); return c.x + c.y * Side; }

        struct Node { public float Key; public int Index; }

        public void Execute()
        {
            int n = Side / Cell;
            var cost = new NativeArray<float>(n * n, Allocator.Temp);
            var from = new NativeArray<int>(n * n, Allocator.Temp);
            for (int i = 0; i < cost.Length; i++) { cost[i] = float.MaxValue; from[i] = -1; }
            var heap = new NativeList<Node>(n * 8, Allocator.Temp);
            int start = At(Plan.Cradle, n);
            cost[start] = 0f;
            Push(heap, new Node { Key = 0f, Index = start });
            while (heap.Length > 0)
            {
                Node node = Pop(heap);
                int i = node.Index, x = i % n, z = i / n;
                if (node.Key > cost[i]) continue;
                int here = Level(i, n, out _);
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ox = x + dx, oz = z + dz;
                    if ((dx == 0 && dz == 0) || ox < 2 || oz < 2 || ox >= n - 2 || oz >= n - 2) continue;
                    int j = ox + oz * n;
                    int there = Level(j, n, out int deep);
                    if (there < WorldMap.SeaLevel) continue;
                    int rise = math.abs(there - here);
                    float step = (dx != 0 && dz != 0 ? 1.4142f : 1f) * (1f + 0.35f * (1f + Plan.Noise(new float2(ox, oz) * Cell, 60f, 1, 121f)));
                    step += rise <= 1 ? 0f : rise * WallCost;
                    if (deep > 0) step += deep > 1 ? DeepCost : WaterCost;
                    if (GeoBlocks.PlaceOf(Cover[Column(j, n)]) == GeoPlace.Swamp) step += 3f;
                    // Por onde já há caminho, segue-se por ele.
                    int column = Column(j, n);
                    if ((Cover[column] & (GeoBlocks.Ford | GeoBlocks.Stone)) == GeoBlocks.Ford && Water[column] <= Ground[column]) step *= Trodden;
                    if (cost[i] + step >= cost[j]) continue;
                    cost[j] = cost[i] + step;
                    from[j] = i;
                    Push(heap, new Node { Key = cost[j], Index = j });
                }
            }
            var path = new NativeList<float2>(1024, Allocator.Temp);
            for (int t = 0; t < Targets.Length; t++)
            {
                GeoTarget target = Targets[t];
                if (target.Road == 0 && target.Reached(Side, Ground, Seen)) continue;
                int end = Closest(target.At, n, cost);
                if (end < 0) continue;
                path.Clear();
                if (target.Road == 0) path.Add(target.At);
                for (int i = end; i >= 0; i = from[i]) path.Add((new float2(i % n, i / n) + 0.5f) * Cell);
                Lay(path, target.Road != 0, target.Feet - 1);
            }
        }

        int At(float2 p, int n) { int2 c = math.clamp((int2)(p / Cell), 2, n - 3); return c.x + c.y * n; }

        int Closest(float2 p, int n, NativeArray<float> cost)
        {
            int2 c = math.clamp((int2)(p / Cell), 2, n - 3);
            for (int r = 0; r < 12; r++)
            for (int z = -r; z <= r; z++)
            for (int x = -r; x <= r; x++)
            {
                int2 o = c + new int2(x, z);
                if (math.max(math.abs(x), math.abs(z)) != r || math.any(o < 0) || math.any(o >= n)) continue;
                if (cost[o.x + o.y * n] < float.MaxValue) return o.x + o.y * n;
            }
            return -1;
        }

        int Column(int i, int n) => Index(new int2(i % n, i / n) * Cell + Cell / 2);

        /// <summary>Onde se pisa numa célula: o chão, ou a margem em volta da água (com o fundo dela).</summary>
        int Level(int i, int n, out int deep)
        {
            int c = Column(i, n);
            deep = math.max(0, Water[c] - Ground[c]);
            return deep > 0 ? Water[c] <= WorldMap.SeaWaterTop && Ground[c] < WorldMap.SeaLevel - 3 ? int.MinValue / 2 : Water[c] + 1 : Ground[c];
        }

        /// <summary>Abre um caminho nos blocos.</summary>
        void Lay(NativeList<float2> raw, bool road, int goal)
        {
            // Alisado, e um ponto a cada bloco.
            var line = new NativeList<float2>(raw.Length * Cell * 2, Allocator.Temp);
            var soft = new NativeArray<float2>(raw.Length, Allocator.Temp);
            for (int i = 0; i < raw.Length; i++)
            {
                float2 sum = 0f;
                int all = 0;
                int reach = math.min(3, math.min(i, raw.Length - 1 - i));
                for (int k = i - reach; k <= i + reach; k++) { sum += raw[k]; all++; }
                // Ninguém abre estrada com régua: ela balança um pouco, menos nas pontas.
                float ends = math.saturate(math.min(i, raw.Length - 1 - i) / 10f);
                soft[i] = sum / all + Plan.Warp(raw[i], 58f, 5f * ends, 2, 123f);
            }
            for (int i = 0; i + 1 < soft.Length; i++)
            {
                int steps = math.max(1, (int)math.ceil(math.distance(soft[i], soft[i + 1])));
                for (int k = 0; k < steps; k++) line.Add(math.lerp(soft[i], soft[i + 1], k / (float)steps));
            }
            int m = line.Length;
            if (m < 2) return;
            // A altura ao longo dele: no meio entre cortar e aterrar, sem passar da rampa.
            var level = new NativeArray<float>(m, Allocator.Temp);
            var low = new NativeArray<float>(m, Allocator.Temp);
            var high = new NativeArray<float>(m, Allocator.Temp);
            for (int s = 0; s < m; s++)
            {
                int c = Index((int2)line[s]);
                level[s] = Water[c] > Ground[c] ? Water[c] + 1 : Ground[c];
                low[s] = high[s] = level[s];
            }
            for (int s = 1; s < m; s++) { low[s] = math.min(low[s], low[s - 1] + Slope); high[s] = math.max(high[s], high[s - 1] - Slope); }
            for (int s = m - 2; s >= 0; s--) { low[s] = math.min(low[s], low[s + 1] + Slope); high[s] = math.max(high[s], high[s + 1] - Slope); }
            // Na água o nível é o dela: a rampa começa na margem.
            for (int s = 0; s < m; s++) level[s] = math.lerp(low[s], high[s], 0.35f);
            // A trilha acaba na altura do destino.
            if (!road) for (int s = 0; s < m; s++) level[s] = math.clamp(level[s], goal - Slope * s, goal + Slope * s);

            // De cada coluna, o ponto mais perto do caminho.
            float half = road ? RoadHalf : TrailHalf;
            int wide = (int)math.ceil(Clearing) + 1;
            var near = new NativeHashMap<int, float2>(m * 12, Allocator.Temp);
            for (int s = 0; s < m; s++)
            {
                var c = (int2)line[s];
                for (int z = -wide; z <= wide; z++)
                for (int x = -wide; x <= wide; x++)
                {
                    int2 p = c + new int2(x, z);
                    if (math.any(p < 1) || math.any(p >= Side - 1)) continue;
                    // O miolo do berço fica limpo para a vila.
                    if (road && math.distance((float2)p, Plan.Cradle) < Plan.CradleRadius * Core) continue;
                    float d = math.distance((float2)p + 0.5f, line[s]);
                    if (d > Clearing) continue;
                    int i = p.x + p.y * Side;
                    if (near.TryGetValue(i, out float2 was) && was.x <= d) continue;
                    near[i] = new float2(d, level[s]);
                }
            }
            NativeKeyValueArrays<int, float2> all2 = near.GetKeyValueArrays(Allocator.Temp);
            for (int k = 0; k < all2.Keys.Length; k++)
            {
                int i = all2.Keys[k];
                float2 v = all2.Values[k];
                ushort cover = (ushort)(Cover[i] & ~(7 << GeoBlocks.WoodsAt));
                // A beira do caminho não é uma régua.
                bool on = v.x <= half + 0.5f * Plan.Noise(new float2(i % Side, i / Side), 7f, 1, 122f) && !Keep.Contains(new int2(i % Side, i / Side));
                if (on && Water[i] > Ground[i])
                {
                    // O vau: um bloco de fundo, com cascalho.
                    if (Water[i] > WorldMap.SeaWaterTop)
                    {
                        Ground[i] = (short)(Water[i] - 1);
                        cover = (ushort)((cover | GeoBlocks.Ford) & ~GeoBlocks.Stone);
                    }
                }
                else if (on)
                {
                    int ground = (int)math.round(v.y), wet = Wet(i);
                    Ground[i] = (short)math.max(ground, wet);
                    // Na beira do vau, um bloco abaixo da margem: a carroça entra e sai.
                    if (wet > int.MinValue && ground <= wet + 1) Ground[i] = (short)wet;
                    cover = (ushort)((cover | GeoBlocks.Ford) & ~(GeoBlocks.Stone | GeoBlocks.Rock | GeoBlocks.Beach | GeoBlocks.Clay));
                }
                Cover[i] = cover;
            }
        }

        /// <summary>A água mais alta encostada numa coluna.</summary>
        int Wet(int i)
        {
            int most = int.MinValue;
            for (int k = 0; k < 4; k++)
            {
                int j = k == 0 ? i + 1 : k == 1 ? i - 1 : k == 2 ? i + Side : i - Side;
                if (Water[j] > Ground[j]) most = math.max(most, Water[j]);
            }
            return most;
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
