using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Precomputed feature sites for a rectangle of feature cells. Finding where a feature meets
    /// the real wall is expensive, so it is done once per cell here, before generation, instead
    /// of once per voxel column. Cells outside the rectangle (or a default grid) fall back to
    /// computing the site on the spot: correct, just slow, fine for a handful of lookups.
    /// </summary>
    public struct FeatureSiteGrid : System.IDisposable
    {
        [ReadOnly] public NativeArray<FeatureSite> Sites;
        public int2 MinCell;
        public int2 Size;

        public bool IsCreated => Sites.IsCreated;

        public bool TryGet(int2 cell, float2 seedOffset, out FeatureSite site)
        {
            int2 local = cell - MinCell;
            if (Sites.IsCreated && math.all(local >= 0) && math.all(local < Size))
            {
                site = Sites[local.x + local.y * Size.x];
                return site.Exists;
            }
            return TerrainGenerator.TryGetFeatureSite(cell, seedOffset, out site);
        }

        /// <summary>Sites for every feature cell that can affect voxel columns from
        /// <paramref name="minVoxel"/> to <paramref name="maxVoxel"/> (inclusive, x and z).</summary>
        public static FeatureSiteGrid Create(int2 minVoxel, int2 maxVoxel, float2 seedOffset, Allocator allocator)
        {
            int2 minCell = (int2)math.floor((float2)(minVoxel - TerrainGenerator.FeatureReach) / TerrainGenerator.FeatureCellSize) - 1;
            int2 maxCell = (int2)math.floor((float2)(maxVoxel + TerrainGenerator.FeatureReach) / TerrainGenerator.FeatureCellSize) + 1;
            int2 size = maxCell - minCell + 1;
            var grid = new FeatureSiteGrid
            {
                Sites = new NativeArray<FeatureSite>(size.x * size.y, allocator),
                MinCell = minCell,
                Size = size,
            };
            new FeatureSiteJob
            {
                MinCell = minCell,
                Width = size.x,
                SeedOffset = seedOffset,
                Sites = grid.Sites,
            }.Schedule(grid.Sites.Length, 1).Complete();
            return grid;
        }

        public void Dispose()
        {
            if (Sites.IsCreated)
                Sites.Dispose();
        }
    }

    [BurstCompile]
    struct FeatureSiteJob : IJobParallelFor
    {
        public int2 MinCell;
        public int Width;
        public float2 SeedOffset;
        [WriteOnly] public NativeArray<FeatureSite> Sites;

        public void Execute(int i)
        {
            int2 cell = MinCell + new int2(i % Width, i / Width);
            TerrainGenerator.TryGetFeatureSite(cell, SeedOffset, out FeatureSite site);
            Sites[i] = site;
        }
    }
}
