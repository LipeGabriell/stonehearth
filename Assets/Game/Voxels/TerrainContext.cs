using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Everything the generator reads besides voxel coordinates: the seed's noise offset, the
    /// world map (eroded height, rivers, sea) and, optionally, a precomputed table of feature
    /// sites for the region being generated. Passed by reference into generator functions and
    /// Burst jobs; it owns nothing.
    /// </summary>
    public struct TerrainContext
    {
        public float2 SeedOffset;
        [ReadOnly] public WorldMap Map;
        [ReadOnly] public FeatureSiteGrid Sites;

        public static TerrainContext For(ulong seed, in WorldMap map) =>
            new TerrainContext { SeedOffset = TerrainGenerator.SeedOffset(seed), Map = map };

        /// <summary>A copy with a feature-site table for voxel columns from minVoxel to maxVoxel.
        /// The caller disposes the returned context's Sites.</summary>
        public TerrainContext WithSites(int2 minVoxel, int2 maxVoxel, Allocator allocator)
        {
            TerrainContext copy = this;
            copy.Sites = FeatureSiteGrid.Create(minVoxel, maxVoxel, this, allocator);
            return copy;
        }

        /// <summary>The same, the table still being filled: a job that reads it must come after filled.</summary>
        public TerrainContext WithSites(int2 minVoxel, int2 maxVoxel, Allocator allocator, out Unity.Jobs.JobHandle filled)
        {
            TerrainContext copy = this;
            copy.Sites = FeatureSiteGrid.Begin(minVoxel, maxVoxel, this, allocator, out filled);
            return copy;
        }
    }
}
