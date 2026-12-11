using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Deterministic terrain. Every voxel depends only on the seed, the generator version and its
    /// own world coordinates, never on which subchunks were generated before, so borders always
    /// match whatever order subchunks load in.
    ///
    /// Version 1 is a placeholder heightmap (bedrock, stone, dirt, grass) so the ECS foundation has
    /// something to store and edit. Macrogeography, rivers, biomes and caves replace it later; bump
    /// <see cref="CurrentVersion"/> whenever output for an existing seed changes.
    /// </summary>
    public static class TerrainGenerator
    {
        public const int CurrentVersion = 1;

        const int DirtDepth = 3;

        /// <summary>Per-seed noise offset. Kept small so float precision stays good far from the origin.</summary>
        public static float2 SeedOffset(ulong seed)
        {
            uint lo = (uint)seed;
            uint hi = (uint)(seed >> 32);
            uint a = math.hash(new uint2(lo, hi));
            uint b = math.hash(new uint3(lo, hi, 0x9E3779B9u));
            return new float2(a % 4096u, b % 4096u) * 0.25f;
        }

        public static int SurfaceHeight(int x, int z, float2 seedOffset)
        {
            float2 p = new float2(x, z);
            float h = 12f
                + noise.snoise(p * 0.004f + seedOffset) * 24f
                + noise.snoise(p * 0.02f + seedOffset * 1.7f) * 6f
                + noise.snoise(p * 0.08f + seedOffset * 2.3f) * 1.5f;
            return (int)math.floor(h);
        }

        public static ushort BlockAt(int y, int surface, int minY)
        {
            if (y == minY) return BlockIds.Bedrock;
            if (y > surface) return BlockIds.Air;
            if (y == surface) return BlockIds.Grass;
            if (y >= surface - DirtDepth) return BlockIds.Dirt;
            return BlockIds.Stone;
        }

        /// <summary>Fill one subchunk's cells (length must equal the subchunk volume).</summary>
        public static void Fill(NativeArray<VoxelCell> cells, int3 subchunk, in VoxelWorldConfig config, float2 seedOffset)
        {
            int3 size = config.SubchunkSize;
            int3 origin = VoxelMath.SubchunkOrigin(subchunk, size);
            for (int z = 0; z < size.z; z++)
            for (int x = 0; x < size.x; x++)
            {
                int surface = SurfaceHeight(origin.x + x, origin.z + z, seedOffset);
                for (int y = 0; y < size.y; y++)
                {
                    ushort block = BlockAt(origin.y + y, surface, config.MinY);
                    cells[VoxelMath.LocalIndex(new int3(x, y, z), size)] = new VoxelCell(block);
                }
            }
        }
    }

    /// <summary>Generates freshly created subchunks in parallel, then re-applies their stored edits.</summary>
    [BurstCompile]
    public struct GenerateSubchunksJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Entity> Entities;
        [ReadOnly] public NativeArray<int3> Coords;

        // Each index writes only its own entity's buffer.
        [NativeDisableParallelForRestriction] public BufferLookup<VoxelCell> Cells;

        [ReadOnly] public NativeHashMap<VoxelDeltaKey, ushort> Deltas;
        [ReadOnly] public NativeParallelMultiHashMap<int3, int> DeltaIndex;

        public VoxelWorldConfig Config;
        public float2 SeedOffset;

        public void Execute(int i)
        {
            int3 coord = Coords[i];
            NativeArray<VoxelCell> cells = Cells[Entities[i]].AsNativeArray();
            TerrainGenerator.Fill(cells, coord, Config, SeedOffset);

            if (DeltaIndex.TryGetFirstValue(coord, out int local, out var it))
            {
                do
                {
                    cells[local] = new VoxelCell(Deltas[new VoxelDeltaKey(coord, local)]);
                } while (DeltaIndex.TryGetNextValue(out local, ref it));
            }
        }
    }
}
