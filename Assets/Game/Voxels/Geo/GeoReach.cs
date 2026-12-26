using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels.Geo
{
    /// <summary>
    /// Até onde se anda a pé a partir de um ponto, no mundo em blocos: como os aldeões, os orcs e os bichos (sobe e desce
    /// dois blocos; atravessa água de até um bloco de fundo; a funda e o mar não). 1 em cada coluna alcançada.
    /// </summary>
    [BurstCompile]
    public struct ReachJob : IJob
    {
        [ReadOnly] public GeoBlocks Blocks;
        public int2 From;
        public NativeArray<byte> Seen;
        /// <summary>De carroça, sem abrir degrau: sobe um bloco por passo.</summary>
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)] public bool Cart;

        public void Execute()
        {
            int side = Blocks.Side, climb = Cart ? 1 : CharacterScaleClimb;
            var queue = new NativeList<int>(side * 8, Allocator.Temp);
            int start = Dry(From);
            if (start < 0) return;
            Seen[start] = 1;
            queue.Add(start);
            for (int head = 0; head < queue.Length; head++)
            {
                int i = queue[head], x = i % side, z = i / side;
                for (int k = 0; k < 4; k++)
                {
                    int ox = x + (k == 0 ? 1 : k == 1 ? -1 : 0), oz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (ox < 0 || oz < 0 || ox >= side || oz >= side) continue;
                    int j = ox + oz * side;
                    if (Seen[j] != 0 || Blocks.Water[j] - Blocks.Ground[j] > Wade || math.abs(Blocks.Ground[j] - Blocks.Ground[i]) > climb) continue;
                    Seen[j] = 1;
                    queue.Add(j);
                }
            }
        }

        /// <summary>O que se sobe num passo, e a água em que se anda.</summary>
        public const int CharacterScaleClimb = 2, Wade = 1;

        /// <summary>A coluna seca mais perto de um ponto.</summary>
        int Dry(int2 from)
        {
            for (int r = 0; r < 80; r++)
            for (int z = -r; z <= r; z++)
            for (int x = -r; x <= r; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) != r) continue;
                int i = Blocks.Index(from + new int2(x, z));
                if (Blocks.Water[i] <= Blocks.Ground[i]) return i;
            }
            return -1;
        }
    }
}
