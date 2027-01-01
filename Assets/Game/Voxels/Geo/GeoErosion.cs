using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>As camadas de uma grade enquanto a erosão roda nela. Alturas em blocos acima do nível do mar.</summary>
    public struct GeoGrid
    {
        public int Size;
        /// <summary>Blocos por célula.</summary>
        public float Cell;
        public NativeArray<float> Height, Filled, Uplift, Cut, Rain, Flow, Scratch;
        public NativeArray<int> Down, Order, Rank;

        public GeoGrid(int size, float cell, Allocator allocator)
        {
            int n = size * size;
            Size = size; Cell = cell;
            Height = new NativeArray<float>(n, allocator); Filled = new NativeArray<float>(n, allocator);
            Uplift = new NativeArray<float>(n, allocator); Cut = new NativeArray<float>(n, allocator);
            Rain = new NativeArray<float>(n, allocator); Flow = new NativeArray<float>(n, allocator);
            Scratch = new NativeArray<float>(n, allocator); Down = new NativeArray<int>(n, allocator);
            Order = new NativeArray<int>(n, allocator); Rank = new NativeArray<int>(n, allocator);
        }

        public float2 Centre(int i) => (new float2(i % Size, i / Size) + 0.5f) * Cell;

        public void Dispose()
        {
            Height.Dispose(); Filled.Dispose(); Uplift.Dispose(); Cut.Dispose(); Rain.Dispose(); Flow.Dispose();
            Scratch.Dispose(); Down.Dispose(); Order.Dispose(); Rank.Dispose();
        }

        /// <summary>Um passo completo: bacias, caminho da água, vazão, corte com soerguimento, deposição e encosta.</summary>
        public JobHandle Step(uint seed, float dt, bool deposit, JobHandle after = default)
        {
            int n = Size * Size, batch = math.max(256, Size);
            JobHandle h = new FloodJob { Size = Size, Cell = Cell, Height = Height, Filled = Filled, Order = Order, Rank = Rank }.Schedule(after);
            h = new DownJob { Size = Size, Seed = seed, Filled = Filled, Rank = Rank, Down = Down }.Schedule(n, batch, h);
            h = new CutJob { Size = Size, Cell = Cell, Dt = dt, Deposit = deposit, Height = Height, Filled = Filled, Uplift = Uplift, Cut = Cut, Rain = Rain, Flow = Flow, Down = Down, Order = Order }.Schedule(h);
            h = new SlopeJob { Size = Size, Cell = Cell, From = Height, To = Scratch }.Schedule(n, batch, h);
            return new CopyJob { From = Scratch, To = Height }.Schedule(h);
        }

        /// <summary>Só a água, sobre o relevo como está.</summary>
        public JobHandle Water(uint seed, JobHandle after = default)
        {
            JobHandle h = new FloodJob { Size = Size, Cell = Cell, Height = Height, Filled = Filled, Order = Order, Rank = Rank }.Schedule(after);
            h = new DownJob { Size = Size, Seed = seed, Filled = Filled, Rank = Rank, Down = Down }.Schedule(Size * Size, math.max(256, Size), h);
            return new FlowJob { Size = Size, Cell = Cell, Rain = Rain, Flow = Flow, Down = Down, Order = Order }.Schedule(h);
        }
    }

    [BurstCompile]
    struct CopyJob : IJob
    {
        [ReadOnly] public NativeArray<float> From;
        public NativeArray<float> To;
        public void Execute() => To.CopyFrom(From);
    }

    /// <summary>
    /// Priority-Flood (Barnes e outros, 2014): enche as bacias a partir do mar, sempre pela beira mais baixa, e dá a
    /// ordem em que a água desce (quem vem antes está mais perto da foz). A fila de prioridade são baldes por altura,
    /// cada um por ordem de chegada: o mesmo resultado sempre, e em tempo linear. A borda de terra do mundo é parede.
    /// </summary>
    [BurstCompile]
    struct FloodJob : IJob
    {
        public int Size;
        public float Cell;
        [ReadOnly] public NativeArray<float> Height;
        public NativeArray<float> Filled;
        public NativeArray<int> Order, Rank;

        const float PerBlock = 48f;

        public void Execute()
        {
            int n = Size * Size;
            float top = 1f;
            for (int i = 0; i < n; i++) top = math.max(top, Height[i]);
            int buckets = (int)(top * PerBlock) + 64;
            var head = new NativeArray<int>(buckets, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var tail = new NativeArray<int>(buckets, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            var next = new NativeArray<int>(n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int b = 0; b < buckets; b++) head[b] = tail[b] = -1;
            for (int i = 0; i < n; i++) Rank[i] = -1;

            void Push(int i, float h)
            {
                int b = math.clamp((int)(h * PerBlock) + 1, 0, buckets - 1);
                next[i] = -1;
                if (tail[b] < 0) head[b] = i; else next[tail[b]] = i;
                tail[b] = i;
            }

            // O mar inteiro já está cheio; só a beira dele entra na fila.
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                if (Height[i] >= 0f) continue;
                Filled[i] = 0f;
                Rank[i] = 0;
                int x = i % Size, z = i / Size;
                bool shore = (x > 0 && Height[i - 1] >= 0f) || (x < Size - 1 && Height[i + 1] >= 0f) || (z > 0 && Height[i - Size] >= 0f) || (z < Size - 1 && Height[i + Size] >= 0f)
                    || (x > 0 && z > 0 && Height[i - Size - 1] >= 0f) || (x < Size - 1 && z > 0 && Height[i - Size + 1] >= 0f)
                    || (x > 0 && z < Size - 1 && Height[i + Size - 1] >= 0f) || (x < Size - 1 && z < Size - 1 && Height[i + Size + 1] >= 0f);
                if (shore) Push(i, 0f); else { Order[count] = i; Rank[i] = count++; }
            }
            for (int b = 0; b < buckets; b++)
            {
                while (head[b] >= 0)
                {
                    int i = head[b];
                    head[b] = next[i];
                    if (head[b] < 0) tail[b] = -1;
                    Rank[i] = count;
                    Order[count++] = i;
                    int x = i % Size, z = i / Size;
                    for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if ((dx == 0 && dz == 0) || x + dx < 0 || x + dx >= Size || z + dz < 0 || z + dz >= Size) continue;
                        int j = i + dx + dz * Size;
                        if (Rank[j] != -1) continue;
                        Rank[j] = -2; // na fila
                        float step = Cell * GeoRules.Epsilon * (dx != 0 && dz != 0 ? 1.4142f : 1f);
                        Filled[j] = math.max(Height[j], Filled[i] + step);
                        Push(j, Filled[j]);
                    }
                }
            }
            // Mundo sem mar: nada foi alcançado.
            for (int i = 0; i < n && count < n; i++)
                if (Rank[i] < 0) { Filled[i] = Height[i]; Rank[i] = count; Order[count++] = i; }
        }
    }

    /// <summary>Para onde a água de cada célula vai: a vizinha de maior queda no relevo cheio, com um pouco de ruído
    /// fixo por célula (senão os rios seguem os eixos da grade); nunca uma que ainda não tem saída.</summary>
    [BurstCompile]
    struct DownJob : IJobParallelFor
    {
        public int Size;
        public uint Seed;
        [ReadOnly] public NativeArray<float> Filled;
        [ReadOnly] public NativeArray<int> Rank;
        [WriteOnly] public NativeArray<int> Down;

        public void Execute(int i)
        {
            int x = i % Size, z = i / Size, best = -1;
            float most = 0f;
            uint h = math.hash(new uint2((uint)i, Seed));
            for (int dz = -1, k = 0; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                k++;
                if (x + dx < 0 || x + dx >= Size || z + dz < 0 || z + dz >= Size) continue;
                int j = i + dx + dz * Size;
                if (Rank[j] >= Rank[i]) continue;
                float drop = (Filled[i] - Filled[j]) * (dx != 0 && dz != 0 ? 0.70711f : 1f);
                drop *= 0.72f + 0.56f * ((h >> (k * 3)) & 7u) / 7f;
                if (drop <= most) continue;
                most = drop;
                best = j;
            }
            Down[i] = best;
        }
    }

    /// <summary>A área que escorre por cada célula, em blocos quadrados, pesada pela chuva.</summary>
    [BurstCompile]
    struct FlowJob : IJob
    {
        public int Size;
        public float Cell;
        [ReadOnly] public NativeArray<float> Rain;
        [ReadOnly] public NativeArray<int> Down, Order;
        public NativeArray<float> Flow;

        public static void Run(int n, float cell, NativeArray<float> rain, NativeArray<int> down, NativeArray<int> order, NativeArray<float> flow)
        {
            for (int i = 0; i < n; i++) flow[i] = rain[i] * cell * cell;
            for (int k = n - 1; k >= 0; k--)
            {
                int i = order[k], d = down[i];
                if (d >= 0) flow[d] += flow[i];
            }
        }

        public void Execute() => Run(Size * Size, Cell, Rain, Down, Order, Flow);
    }

    /// <summary>
    /// O corte da água pela área drenada, implícito (Braun e Willett, 2013): da foz para cima, cada célula se aproxima
    /// da de baixo tanto mais quanto mais água passa, enquanto a terra sobe. O que o corte tira desce com o rio, e onde
    /// a corrente perde força (chão quase plano) parte dele fica: a planície e o leque.
    /// </summary>
    [BurstCompile]
    struct CutJob : IJob
    {
        public int Size;
        public float Cell, Dt;
        public bool Deposit;
        public NativeArray<float> Height, Flow;
        [ReadOnly] public NativeArray<float> Filled, Uplift, Cut, Rain;
        [ReadOnly] public NativeArray<int> Down, Order;

        public void Execute()
        {
            int n = Size * Size;
            FlowJob.Run(n, Cell, Rain, Down, Order, Flow);
            var load = new NativeArray<float>(Deposit ? n : 0, Allocator.Temp);
            for (int k = 0; k < n; k++)
            {
                int i = Order[k];
                if (Height[i] < 0f) continue;
                int d = Down[i];
                if (d < 0) { Height[i] = Filled[i]; continue; }
                bool diagonal = d % Size != i % Size && d / Size != i / Size;
                float run = Cell * (diagonal ? 1.4142f : 1f);
                float force = Cut[i] * Dt * math.sqrt(Flow[i]) / run;
                float below = math.max(0f, Height[d]);
                float before = Filled[i] + Uplift[i] * Dt;
                float now = (before + force * below) / (1f + force);
                Height[i] = now;
                if (Deposit) load[i] = before - now;
            }
            if (!Deposit) return;
            for (int k = n - 1; k >= 0; k--)
            {
                int i = Order[k], d = Down[i];
                if (d < 0 || Height[i] < 0f) continue;
                bool diagonal = d % Size != i % Size && d / Size != i / Size;
                float slope = (Height[i] - math.max(0f, Height[d])) / (Cell * (diagonal ? 1.4142f : 1f));
                // Quase plano: a corrente larga uma parte do que traz, sem nunca erguer o leito acima de quem deságua nele.
                float share = 0.05f * math.saturate(1f - slope / 0.03f);
                float left = math.min(load[i] * share, 0.05f);
                Height[i] += left;
                load[d] += load[i] - left;
            }
        }
    }

    /// <summary>A encosta: o solo escorre devagar, e o que passa do talude cai.</summary>
    [BurstCompile]
    struct SlopeJob : IJobParallelFor
    {
        public int Size;
        public float Cell;
        [ReadOnly] public NativeArray<float> From;
        [WriteOnly] public NativeArray<float> To;

        public void Execute(int i)
        {
            float h = From[i];
            if (h < 0f) { To[i] = h; return; }
            int x = i % Size, z = i / Size;
            float sum = 0f, slide = 0f;
            for (int k = 0; k < 8; k++)
            {
                int dx = k == 0 || k == 4 || k == 7 ? 1 : k == 1 || k == 5 || k == 6 ? -1 : 0;
                int dz = k == 2 || k == 4 || k == 5 ? 1 : k == 3 || k == 6 || k == 7 ? -1 : 0;
                if (x + dx < 0 || x + dx >= Size || z + dz < 0 || z + dz >= Size) continue;
                float o = math.max(0f, From[i + dx + dz * Size]);
                float run = Cell * (k < 4 ? 1f : 1.4142f), gap = o - h, hold = GeoRules.Talus * run;
                if (k < 4) sum += gap;
                slide += math.max(0f, gap - hold) - math.max(0f, -gap - hold);
            }
            // O solo escorre pela mesma medida em qualquer grade (o alcance é em blocos).
            float creep = math.min(0.2f, GeoRules.Creep * 16f / (Cell * Cell) * 4f);
            To[i] = math.max(0.02f, h + sum * creep + slide * 0.055f);
        }
    }
}
