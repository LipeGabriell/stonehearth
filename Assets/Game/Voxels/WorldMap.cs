using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Low-resolution map of the whole finite world, computed once per world from its seed and
    /// size, before any subchunk is generated. It holds the macro height after hydraulic and
    /// hillslope erosion, where every cell drains and how much water flows through it. Rivers,
    /// the sea and the terraces are all read from it, so they agree everywhere.
    ///
    /// Pipeline (BuildWorldMapJob):
    /// 1. Macro height from noise, lowered toward the coast the seed picks (one world edge), so
    ///    that edge becomes sea and the land tilts gently toward it.
    /// 2. Repeated: priority-flood from the sea (fills pits, so all land drains to the sea, and
    ///    gives each cell a downstream neighbour); flow accumulation; stream-power erosion (cuts
    ///    more where more water flows, carving valleys); hillslope diffusion (softens crests and
    ///    peaks, the "wind" part).
    /// 3. A last flood and accumulation, so heights strictly fall downstream and every river runs
    ///    downhill to the sea.
    /// </summary>
    public struct WorldMap : IDisposable
    {
        /// <summary>Voxels per map cell, on each horizontal axis.</summary>
        public const int CellSize = 8;

        /// <summary>Height of the shore: terrace level -1. Sea water stops one voxel below it.</summary>
        public const int SeaLevel = -13;
        public const int SeaWaterTop = SeaLevel - 1;

        /// <summary>Drainage area, in map cells, from which a stream becomes a river. Prototype value.</summary>
        public const float RiverMinFlow = 400f;

        [ReadOnly] public NativeArray<float> Height;
        [ReadOnly] public NativeArray<float> Flow;
        [ReadOnly] public NativeArray<int> Downstream;
        public int2 Size;
        /// <summary>Which world edge is the coast: 0 = -x, 1 = +x, 2 = -z, 3 = +z.</summary>
        public int CoastSide;

        public bool IsCreated => Height.IsCreated;

        public int Index(int2 cell) => cell.x + cell.y * Size.x;
        public int2 CellOfIndex(int i) => new int2(i % Size.x, i / Size.x);
        public bool InBounds(int2 cell) => math.all(cell >= 0) && math.all(cell < Size);
        public static int2 CellOf(float2 p) => (int2)math.floor(p / CellSize);
        public static float2 CellCentre(int2 cell) => ((float2)cell + 0.5f) * CellSize;

        float HeightOfCell(int2 cell) => Height[Index(math.clamp(cell, 0, Size - 1))];

        /// <summary>Eroded macro height at a point, interpolated between cell centres; clamped at the world edge.</summary>
        public float HeightAt(float2 p)
        {
            float2 g = p / CellSize - 0.5f;
            var c = (int2)math.floor(g);
            float2 f = g - c;
            float a = math.lerp(HeightOfCell(c), HeightOfCell(c + new int2(1, 0)), f.x);
            float b = math.lerp(HeightOfCell(c + new int2(0, 1)), HeightOfCell(c + new int2(1, 1)), f.x);
            return math.lerp(a, b, f.y);
        }

        public bool IsSea(int i) => Height[i] < SeaLevel;

        public bool IsRiver(int i) => Flow[i] >= RiverMinFlow && !IsSea(i) && Downstream[i] >= 0;

        /// <summary>River half width in voxels, growing with the water it carries.</summary>
        public float RiverHalfWidth(int i) => math.clamp(1f + 0.09f * math.sqrt(Flow[i]), 1.5f, 7f);

        public static WorldMap Create(ulong seed, int2 worldSizeInVoxels, Allocator allocator)
        {
            int2 size = math.max(new int2(4), worldSizeInVoxels / CellSize);
            int n = size.x * size.y;
            var map = new WorldMap
            {
                Height = new NativeArray<float>(n, allocator),
                Flow = new NativeArray<float>(n, allocator),
                Downstream = new NativeArray<int>(n, allocator),
                Size = size,
                CoastSide = PickCoastSide(seed),
            };
            new BuildWorldMapJob
            {
                Size = size,
                SeedOffset = TerrainGenerator.SeedOffset(seed),
                CoastSide = map.CoastSide,
                Height = map.Height,
                Flow = map.Flow,
                Downstream = map.Downstream,
            }.Schedule().Complete();
            return map;
        }

        /// <summary>One of the four world edges, from the seed (SplitMix64, so every seed bit matters).</summary>
        static int PickCoastSide(ulong seed)
        {
            ulong x = seed + 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            x ^= x >> 31;
            return (int)(x >> 62);
        }

        public void Dispose()
        {
            if (Height.IsCreated) Height.Dispose();
            if (Flow.IsCreated) Flow.Dispose();
            if (Downstream.IsCreated) Downstream.Dispose();
        }
    }

    [BurstCompile]
    struct BuildWorldMapJob : IJob
    {
        public int2 Size;
        public float2 SeedOffset;
        public int CoastSide;
        public NativeArray<float> Height;
        public NativeArray<float> Flow;
        public NativeArray<int> Downstream;

        const int Iterations = 20;
        /// <summary>Stream-power erodibility per iteration: the cut is this times sqrt(flow).</summary>
        const float Erodibility = 0.004f;
        /// <summary>Hillslope diffusion per iteration.</summary>
        const float Diffusion = 0.06f;
        /// <summary>Least drop per cell downstream, so rivers always run downhill.</summary>
        const float MinDrop = 0.01f;
        /// <summary>Raises the noise so most of the interior starts above sea level.</summary>
        const float BaseLift = 12f;

        struct Node
        {
            public float Height;
            public int Index;
            public bool Before(in Node other) => Height < other.Height || (Height == other.Height && Index < other.Index);
        }

        public void Execute()
        {
            int n = Size.x * Size.y;
            float2 extent = (float2)Size * WorldMap.CellSize;

            // 1. Macro height, lowered toward the coast.
            for (int i = 0; i < n; i++)
            {
                int2 cell = new int2(i % Size.x, i / Size.x);
                float2 p = WorldMap.CellCentre(cell);
                float h = TerrainGenerator.SmoothHeight(p, SeedOffset) + BaseLift;

                float along = CoastSide < 2 ? p.y : p.x;
                float across = CoastSide switch
                {
                    0 => p.x,
                    1 => extent.x - p.x,
                    2 => p.y,
                    _ => extent.y - p.y,
                };
                float span = CoastSide < 2 ? extent.x : extent.y;
                // A wobbly shoreline instead of a straight one.
                float distance = across + noise.snoise(new float2(along * 0.004f, 7.7f) + SeedOffset * 0.9f) * 60f;
                float band = math.max(160f, span * 0.22f);
                float toSea = math.saturate(1f - distance / band);
                h -= toSea * toSea * 90f;                              // the coastal strip sinks into the sea
                h -= (1f - math.saturate(distance / span)) * 20f;      // the land tilts gently toward the coast
                Height[i] = h;
            }

            var heap = new NativeList<Node>(n, Allocator.Temp);
            var order = new NativeList<int>(n, Allocator.Temp);
            var closed = new NativeArray<bool>(n, Allocator.Temp);
            var scratch = new NativeArray<float>(n, Allocator.Temp);

            KeepSeaOnTheCoast(order, closed);

            for (int iteration = 0; ; iteration++)
            {
                PriorityFlood(heap, order, closed);
                Accumulate(order);
                if (iteration == Iterations)
                    break;
                StreamPowerErosion(order);
                HillslopeDiffusion(scratch);
            }
        }

        /// <summary>
        /// Only water connected to the coastal edge is sea. Low ground elsewhere in the interior
        /// is lifted just above sea level, becoming lowland plains that drain like the rest.
        /// </summary>
        void KeepSeaOnTheCoast(NativeList<int> queue, NativeArray<bool> isSea)
        {
            int n = Size.x * Size.y;
            queue.Clear();
            for (int i = 0; i < n; i++)
            {
                isSea[i] = false;
                int2 c = new int2(i % Size.x, i / Size.x);
                bool onCoast = CoastSide switch
                {
                    0 => c.x == 0,
                    1 => c.x == Size.x - 1,
                    2 => c.y == 0,
                    _ => c.y == Size.y - 1,
                };
                if (onCoast && Height[i] < WorldMap.SeaLevel)
                {
                    isSea[i] = true;
                    queue.Add(i);
                }
            }
            for (int head = 0; head < queue.Length; head++)
            {
                int i = queue[head];
                int2 c = new int2(i % Size.x, i / Size.x);
                for (int k = 0; k < 4; k++)
                {
                    int2 nc = c + (k == 0 ? new int2(1, 0) : k == 1 ? new int2(-1, 0) : k == 2 ? new int2(0, 1) : new int2(0, -1));
                    if (math.any(nc < 0) || math.any(nc >= Size)) continue;
                    int j = nc.x + nc.y * Size.x;
                    if (isSea[j] || Height[j] >= WorldMap.SeaLevel) continue;
                    isSea[j] = true;
                    queue.Add(j);
                }
            }
            for (int i = 0; i < n; i++)
                if (!isSea[i] && Height[i] < WorldMap.SeaLevel)
                    Height[i] = WorldMap.SeaLevel + 0.5f;
        }

        /// <summary>
        /// Fills pits and gives every cell a downstream neighbour, flooding outward from the sea
        /// (or, without sea, from the lowest border cell). Cells come out in order of filled
        /// height, so a cell's downstream neighbour always precedes it in <paramref name="order"/>.
        /// </summary>
        void PriorityFlood(NativeList<Node> heap, NativeList<int> order, NativeArray<bool> closed)
        {
            int n = Size.x * Size.y;
            heap.Clear();
            order.Clear();
            for (int i = 0; i < n; i++)
            {
                closed[i] = false;
                Downstream[i] = -1;
            }

            for (int i = 0; i < n; i++)
            {
                if (Height[i] < WorldMap.SeaLevel)
                {
                    closed[i] = true;
                    Push(heap, new Node { Height = Height[i], Index = i });
                }
            }
            if (heap.Length == 0)
            {
                int lowest = 0;
                for (int i = 1; i < n; i++)
                {
                    int2 c = new int2(i % Size.x, i / Size.x);
                    bool border = c.x == 0 || c.y == 0 || c.x == Size.x - 1 || c.y == Size.y - 1;
                    if (border && Height[i] < Height[lowest]) lowest = i;
                }
                closed[lowest] = true;
                Push(heap, new Node { Height = Height[lowest], Index = lowest });
            }

            while (heap.Length > 0)
            {
                Node node = Pop(heap);
                order.Add(node.Index);
                int2 c = new int2(node.Index % Size.x, node.Index / Size.x);
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int2 nc = c + new int2(dx, dz);
                    if (math.any(nc < 0) || math.any(nc >= Size)) continue;
                    int j = nc.x + nc.y * Size.x;
                    if (closed[j]) continue;
                    closed[j] = true;
                    float drop = (dx != 0 && dz != 0) ? MinDrop * 1.4142f : MinDrop;
                    Height[j] = math.max(Height[j], node.Height + drop);
                    Downstream[j] = node.Index;
                    Push(heap, new Node { Height = Height[j], Index = j });
                }
            }
        }

        void Accumulate(NativeList<int> order)
        {
            for (int i = 0; i < Flow.Length; i++)
                Flow[i] = 1f;
            for (int k = order.Length - 1; k >= 0; k--)
            {
                int i = order[k];
                int r = Downstream[i];
                if (r >= 0) Flow[r] += Flow[i];
            }
        }

        /// <summary>Implicit stream-power step, downstream first: each cell moves toward its
        /// downstream neighbour by a fraction that grows with the water flowing through it.</summary>
        void StreamPowerErosion(NativeList<int> order)
        {
            for (int k = 0; k < order.Length; k++)
            {
                int i = order[k];
                int r = Downstream[i];
                if (r < 0 || Height[i] < WorldMap.SeaLevel) continue;
                float target = math.max(Height[r], WorldMap.SeaLevel); // rivers end at the shore, not on the sea floor
                float f = Erodibility * math.sqrt(Flow[i]);
                Height[i] = math.max((Height[i] + f * target) / (1f + f), WorldMap.SeaLevel + 0.5f);
            }
        }

        /// <summary>Softens crests and peaks: each land cell moves a little toward the mean of its
        /// four neighbours.</summary>
        void HillslopeDiffusion(NativeArray<float> scratch)
        {
            scratch.CopyFrom(Height);
            for (int z = 1; z < Size.y - 1; z++)
            for (int x = 1; x < Size.x - 1; x++)
            {
                int i = x + z * Size.x;
                if (scratch[i] < WorldMap.SeaLevel) continue;
                float lap = scratch[i - 1] + scratch[i + 1] + scratch[i - Size.x] + scratch[i + Size.x] - 4f * scratch[i];
                Height[i] = math.max(scratch[i] + Diffusion * lap, WorldMap.SeaLevel + 0.5f);
            }
        }

        static void Push(NativeList<Node> heap, Node node)
        {
            heap.Add(node);
            int i = heap.Length - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (!heap[i].Before(heap[parent])) break;
                Node swap = heap[i];
                heap[i] = heap[parent];
                heap[parent] = swap;
                i = parent;
            }
        }

        static Node Pop(NativeList<Node> heap)
        {
            Node top = heap[0];
            int last = heap.Length - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, smallest = i;
                if (l < heap.Length && heap[l].Before(heap[smallest])) smallest = l;
                if (r < heap.Length && heap[r].Before(heap[smallest])) smallest = r;
                if (smallest == i) break;
                Node swap = heap[i];
                heap[i] = heap[smallest];
                heap[smallest] = swap;
                i = smallest;
            }
            return top;
        }
    }
}
