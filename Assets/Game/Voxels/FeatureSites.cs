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

        public bool TryGet(int2 cell, in TerrainContext ctx, out FeatureSite site)
        {
            int2 local = cell - MinCell;
            if (Sites.IsCreated && math.all(local >= 0) && math.all(local < Size))
            {
                site = Sites[local.x + local.y * Size.x];
                return site.Exists;
            }
            return TerrainGenerator.TryGetFeatureSite(cell, ctx, out site);
        }

        /// <summary>Sites for every feature cell that can affect voxel columns from
        /// <paramref name="minVoxel"/> to <paramref name="maxVoxel"/> (inclusive, x and z).</summary>
        public static FeatureSiteGrid Create(int2 minVoxel, int2 maxVoxel, in TerrainContext ctx, Allocator allocator)
        {
            FeatureSiteGrid grid = Begin(minVoxel, maxVoxel, ctx, allocator, out JobHandle filled);
            filled.Complete();
            return grid;
        }

        /// <summary>The same, still being filled (see filled) on the worker threads.</summary>
        public static FeatureSiteGrid Begin(int2 minVoxel, int2 maxVoxel, in TerrainContext ctx, Allocator allocator, out JobHandle filled)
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
            // Jobs need every container allocated: an empty table, so lookups fall back to
            // computing (the job only asks about its own cell).
            TerrainContext withoutSites = ctx;
            withoutSites.Sites = new FeatureSiteGrid { Sites = new NativeArray<FeatureSite>(0, allocator == Allocator.Persistent ? Allocator.Persistent : Allocator.TempJob) };
            filled = new FeatureSiteJob
            {
                MinCell = minCell,
                Width = size.x,
                Context = withoutSites,
                Sites = grid.Sites,
            }.Schedule(grid.Sites.Length, 1);
            withoutSites.Sites.Sites.Dispose(filled);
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
        [ReadOnly] public TerrainContext Context;
        [WriteOnly] public NativeArray<FeatureSite> Sites;

        public void Execute(int i)
        {
            int2 cell = MinCell + new int2(i % Width, i / Width);
            TerrainGenerator.TryGetFeatureSite(cell, Context, out FeatureSite site);
            Sites[i] = site;
        }
    }
}
