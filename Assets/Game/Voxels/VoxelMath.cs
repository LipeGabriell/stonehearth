using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>Coordinate conversions between world voxels, subchunks and buffer indices.</summary>
    public static class VoxelMath
    {
        /// <summary>The six face neighbours. Water and connectivity never cross diagonally.</summary>
        public static readonly int3[] FaceDirections =
        {
            new int3(1, 0, 0), new int3(-1, 0, 0),
            new int3(0, 1, 0), new int3(0, -1, 0),
            new int3(0, 0, 1), new int3(0, 0, -1),
        };

        /// <summary>Floor division that rounds toward negative infinity, so voxel -1 is in subchunk -1.</summary>
        public static int3 FloorDiv(int3 a, int3 b)
        {
            int3 q = a / b;
            int3 r = a % b;
            return math.select(q, q - 1, (r != 0) & ((r < 0) != (b < 0)));
        }

        public static int3 WorldToSubchunk(int3 voxel, int3 subchunkSize) => FloorDiv(voxel, subchunkSize);

        public static int3 WorldToLocal(int3 voxel, int3 subchunkSize) =>
            voxel - WorldToSubchunk(voxel, subchunkSize) * subchunkSize;

        public static int3 SubchunkOrigin(int3 subchunk, int3 subchunkSize) => subchunk * subchunkSize;

        /// <summary>Linear index: x + sizeX * (z + sizeZ * y). Horizontal layers are contiguous.</summary>
        public static int LocalIndex(int3 local, int3 subchunkSize) =>
            local.x + subchunkSize.x * (local.z + subchunkSize.z * local.y);

        public static int3 LocalFromIndex(int index, int3 subchunkSize)
        {
            int layer = subchunkSize.x * subchunkSize.z;
            int y = index / layer;
            int rest = index - y * layer;
            int z = rest / subchunkSize.x;
            int x = rest - z * subchunkSize.x;
            return new int3(x, y, z);
        }

        public static bool IsSubchunkInWorld(int3 subchunk, in VoxelWorldConfig config)
        {
            int minSubY = config.MinY / config.SubchunkSize.y;
            int maxSubY = config.MaxY / config.SubchunkSize.y;
            return subchunk.x >= 0 && subchunk.x < config.WorldSizeInColumns.x
                && subchunk.z >= 0 && subchunk.z < config.WorldSizeInColumns.y
                && subchunk.y >= minSubY && subchunk.y < maxSubY;
        }

        public static bool IsVoxelInWorld(int3 voxel, in VoxelWorldConfig config)
        {
            int2 extent = config.WorldSizeInColumns * config.SubchunkSize.xz;
            return voxel.x >= 0 && voxel.x < extent.x
                && voxel.z >= 0 && voxel.z < extent.y
                && voxel.y >= config.MinY && voxel.y < config.MaxY;
        }
    }
}
