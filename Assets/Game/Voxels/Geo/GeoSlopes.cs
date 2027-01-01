using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// Nas Terras da vila não há chão sem subida: o estandarte pode ser fincado em qualquer ponto delas, e de qualquer ponto
    /// tem de se chegar a pé ao resto do mundo (a vila nunca fica fora de alcance). Cada patamar isolado ganha uma encosta de
    /// terra caída encostada na parede, no lado mais baixo dela; a lasca de poucos blocos desce ao nível do vizinho.
    /// </summary>
    [BurstCompile]
    struct HeapJob : IJob
    {
        [ReadOnly] public GeoPlan Plan;
        public int Side;
        public NativeArray<short> Ground;
        [ReadOnly] public NativeArray<short> Water;
        public NativeArray<ushort> Cover;
        /// <summary>Colunas em que não se mexe (o que o mundo já pôs nelas).</summary>
        [ReadOnly] public NativeHashSet<int2> Keep;
        /// <summary>O que já se alcança a pé; cresce a cada encosta.</summary>
        public NativeArray<byte> Seen;
        /// <summary>Quantas colunas secas das Terras ficaram sem caminho.</summary>
        public NativeArray<int> Lost;
        /// <summary>Onde nasceram as encostas (o alto de cada uma).</summary>
        public NativeList<int2> Heaps;

        /// <summary>Lascas até este tamanho são niveladas; quantas encostas se tentam por patamar; a parede mais alta.</summary>
        const int Splinter = 10, Tries = 24, Tallest = 40;

        public void Execute()
        {
            var asked = new NativeHashSet<int>(1024, Allocator.Temp);
            var pocket = new NativeList<int>(1024, Allocator.Temp);
            int2 low = math.max((int2)math.floor(Plan.Cradle - Plan.CradleRadius), 2), high = math.min((int2)math.ceil(Plan.Cradle + Plan.CradleRadius), Side - 3);
            // Um patamar em cima do outro: o de baixo primeiro, e outra volta enquanto alguma encosta abrir caminho.
            for (bool opened = true; opened;)
            {
                opened = false;
                asked.Clear();
                for (int z = low.y; z <= high.y; z++)
                for (int x = low.x; x <= high.x; x++)
                {
                    int i = x + z * Side;
                    if (!Stranded(i) || asked.Contains(i)) continue;
                    Collect(i, asked, pocket);
                    if ((pocket.Length <= Splinter ? Level(pocket) : Heap(pocket)) || Ford(pocket)) opened = true;
                }
            }
            int lost = 0;
            for (int z = low.y; z <= high.y; z++)
            for (int x = low.x; x <= high.x; x++)
                if (Stranded(x + z * Side)) lost++;
            Lost[0] = lost;
        }

        /// <summary>Seca, nas Terras da vila, e sem caminho.</summary>
        bool Stranded(int i) => Seen[i] == 0 && Water[i] <= Ground[i] && math.distance(new float2(i % Side, i / Side) + 0.5f, Plan.Cradle) <= Plan.CradleRadius;

        bool Walks(int a, int b) => Water[b] - Ground[b] <= ReachJob.Wade && math.abs(Ground[b] - Ground[a]) <= ReachJob.CharacterScaleClimb;

        int Next(int i, int k)
        {
            int x = i % Side, z = i / Side;
            x += k == 0 ? 1 : k == 1 ? -1 : 0;
            z += k == 2 ? 1 : k == 3 ? -1 : 0;
            return x < 1 || z < 1 || x >= Side - 1 || z >= Side - 1 ? -1 : x + z * Side;
        }

        void Collect(int from, NativeHashSet<int> asked, NativeList<int> into)
        {
            into.Clear();
            into.Add(from);
            asked.Add(from);
            for (int head = 0; head < into.Length; head++)
                for (int k = 0; k < 4; k++)
                {
                    int j = Next(into[head], k);
                    if (j >= 0 && Seen[j] == 0 && Walks(into[head], j) && asked.Add(j)) into.Add(j);
                }
        }

        /// <summary>O que passou a ter caminho a partir de uma coluna alcançada.</summary>
        void Flood(int from)
        {
            var queue = new NativeList<int>(256, Allocator.Temp);
            queue.Add(from);
            for (int head = 0; head < queue.Length; head++)
                for (int k = 0; k < 4; k++)
                {
                    int j = Next(queue[head], k);
                    if (j < 0 || Seen[j] != 0 || !Walks(queue[head], j)) continue;
                    Seen[j] = 1;
                    queue.Add(j);
                }
            queue.Dispose();
        }

        /// <summary>A água mais alta encostada numa coluna.</summary>
        int Wet(int i)
        {
            int most = int.MinValue;
            for (int k = 0; k < 4; k++)
            {
                int j = Next(i, k);
                if (j >= 0 && Water[j] > Ground[j]) most = math.max(most, Water[j]);
            }
            return most;
        }

        bool Free(int i) => !Keep.Contains(new int2(i % Side, i / Side));

        bool Level(NativeList<int> pocket)
        {
            bool any = false;
            for (int n = 0; n < pocket.Length; n++)
            {
                int i = pocket[n], to = int.MinValue, from = -1;
                if (Seen[i] != 0 || !Free(i)) continue;
                for (int k = 0; k < 4; k++)
                {
                    int j = Next(i, k);
                    if (j < 0 || Seen[j] == 0 || Water[j] > Ground[j] || Ground[j] <= to) continue;
                    to = Ground[j];
                    from = j;
                }
                if (from < 0) continue;
                Ground[i] = (short)math.max(to, Wet(i));
                if (!Walks(from, i)) continue;
                Flood(from);
                any = true;
            }
            return any;
        }

        /// <summary>A encosta: do pé alcançado mais perto em altura até a beira do patamar, em meio cone, um bloco por bloco.</summary>
        bool Heap(NativeList<int> pocket)
        {
            // Qualquer beira serve; a de menor parede dá a encosta menor.
            var edges = new NativeList<int3>(256, Allocator.Temp); // parede, em cima, embaixo
            for (int n = 0; n < pocket.Length; n++)
            {
                int i = pocket[n];
                if (Water[i] > Ground[i]) continue;
                for (int k = 0; k < 4; k++)
                {
                    int j = Next(i, k);
                    if (j < 0 || Seen[j] == 0 || Water[j] > Ground[j]) continue;
                    int wall = math.abs(Ground[i] - Ground[j]);
                    if (wall <= Tallest) edges.Add(new int3(wall, i, j));
                }
            }
            bool done = false;
            for (int t = 0; t < Tries && edges.Length > 0 && !done; t++)
            {
                int best = 0;
                for (int e = 1; e < edges.Length; e++) if (edges[e].x < edges[best].x) best = e;
                int3 edge = edges[best];
                // As outras beiras coladas nesta dariam no mesmo.
                for (int e = edges.Length - 1; e >= 0; e--)
                    if (math.distancesq(new float2(edges[e].y % Side, edges[e].y / Side), new float2(edge.y % Side, edge.y / Side)) < 25f) edges.RemoveAtSwapBack(e);
                // Um buraco alcança-se de cima do mesmo jeito: o cone nasce do lado alto.
                bool up = Ground[edge.y] > Ground[edge.z];
                Cone(up ? edge.y : edge.z);
                Flood(edge.z);
                done = Seen[edge.y] != 0;
                if (done) Heaps.Add(new int2(edge.y % Side, edge.y / Side));
            }
            edges.Dispose();
            return done;
        }

        /// <summary>A ilhota: um vau de um bloco de fundo até a margem alcançada mais perto pela água.</summary>
        bool Ford(NativeList<int> pocket)
        {
            var from = new NativeHashMap<int, int>(1024, Allocator.Temp);
            var queue = new NativeList<int>(1024, Allocator.Temp);
            for (int n = 0; n < pocket.Length; n++) if (Water[pocket[n]] <= Ground[pocket[n]]) { queue.Add(pocket[n]); from.TryAdd(pocket[n], -1); }
            int end = -1;
            for (int head = 0; head < queue.Length && queue.Length < MostWater && end < 0; head++)
            {
                int i = queue[head];
                for (int k = 0; k < 4 && end < 0; k++)
                {
                    int j = Next(i, k);
                    if (j < 0 || from.ContainsKey(j) || !Free(j) || math.abs(Bed(j) - Bed(i)) > ReachJob.CharacterScaleClimb) continue;
                    if (Seen[j] == 0 && Water[j] <= Ground[j]) continue;
                    from.TryAdd(j, i);
                    if (Seen[j] != 0) end = j; else queue.Add(j);
                }
            }
            if (end >= 0)
            {
                for (int i = from[end]; i >= 0 && Water[i] > Ground[i]; i = from[i])
                {
                    Shallow(i);
                    for (int k = 0; k < 4; k++) { int j = Next(i, k); if (j >= 0 && Free(j) && Water[j] == Water[i]) Shallow(j); }
                }
                Flood(end);
            }
            from.Dispose();
            queue.Dispose();
            return end >= 0;
        }

        /// <summary>Quanto de água a procura do vau percorre, no máximo.</summary>
        const int MostWater = 6000;

        /// <summary>Onde se pisa, com o vau feito.</summary>
        int Bed(int i) => Water[i] > Ground[i] ? math.max(Ground[i], Water[i] - ReachJob.Wade) : Ground[i];

        void Shallow(int i)
        {
            if (Water[i] <= Ground[i]) return;
            Ground[i] = (short)Bed(i);
            Cover[i] = (ushort)((Cover[i] | GeoBlocks.Ford) & ~GeoBlocks.Stone);
        }

        void Cone(int top)
        {
            var c = new int2(top % Side, top / Side);
            int height = Ground[top];
            for (int z = -Tallest; z <= Tallest; z++)
            for (int x = -Tallest; x <= Tallest; x++)
            {
                int2 p = c + new int2(x, z);
                if (math.any(p < 2) || math.any(p >= Side - 2)) continue;
                int i = p.x + p.y * Side;
                float far = math.length(new float2(x, z)) + 1.2f * Plan.Noise(p, 9f, 2, 137f);
                int level = height - math.max(0, (int)math.round(far - 1.5f));
                if (Ground[i] >= level || Water[i] > Ground[i] || Wet(i) > int.MinValue || !Free(i)) continue;
                Ground[i] = (short)level;
                Cover[i] = (ushort)(Cover[i] & ~(GeoBlocks.Stone | GeoBlocks.Rock | GeoBlocks.Ford | GeoBlocks.Beach | (7 << GeoBlocks.WoodsAt)));
            }
        }
    }
}
