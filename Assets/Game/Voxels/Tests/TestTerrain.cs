using System;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>A world map for a seed and a square world size, with its terrain context, for
    /// tests that call the generator directly. Dispose it.</summary>
    sealed class TestTerrain : IDisposable
    {
        public readonly WorldMap Map;
        public readonly TerrainContext Context;
        public readonly int WorldSize;

        public TestTerrain(ulong seed, int worldSize)
        {
            WorldSize = worldSize;
            Map = WorldMap.Create(seed, new int2(worldSize), Allocator.Persistent);
            Context = TerrainContext.For(seed, Map);
        }

        /// <summary>The world as an older generator made it (for saves made with it).</summary>
        public TestTerrain(ulong seed, int worldSize, int version)
        {
            WorldSize = worldSize;
            Map = WorldMap.Create(seed, new int2(worldSize), Allocator.Persistent, version);
            Context = TerrainContext.For(seed, Map);
        }

        /// <summary>A context with a feature-site table for the given columns; dispose its Sites.</summary>
        public TerrainContext WithSites(int2 minVoxel, int2 maxVoxel) =>
            Context.WithSites(minVoxel, maxVoxel, Allocator.TempJob);

        public void Dispose() => Map.Dispose();
    }
}
