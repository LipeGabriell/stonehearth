using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// What the cave light alone costs a subchunk (CaveLight: the ground tops around it, then the
    /// darkness of its open cells), in Burst over the ground around a skylit cavern, set beside
    /// what meshing it costs (MeshBenchmarkTests): to see where a redraw's time goes.
    /// </summary>
    [Category("Slow")]
    public class LightPassBenchmarkTests
    {
        [BurstCompile]
        struct LightPassJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<int3> Coords;
            [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
            [ReadOnly] public BufferLookup<VoxelCell> Cells;
            public int3 Size;
            /// <summary>0: the tops only; 1: and the darkness.</summary>
            public int Mode;
            [NativeDisableParallelForRestriction] public NativeArray<int> Out;

            public void Execute(int index)
            {
                int3 coord = Coords[index];
                CaveLight.Window window = CaveLight.Tops(coord, Size, Loaded, Cells);
                int sum = window.Tops[0];
                if (Mode == 1)
                {
                    int3 ps = GreedyMesher.PaddedSize(Size);
                    var wanted = new NativeArray<bool>(ps.x * ps.y * ps.z, Allocator.Temp);
                    DynamicBuffer<VoxelCell> cells = Cells[Loaded[coord]];
                    for (int y = 0; y < Size.y; y++)
                    for (int z = 0; z < Size.z; z++)
                    for (int x = 0; x < Size.x; x++)
                        wanted[GreedyMesher.PaddedIndex(new int3(x, y, z), Size)] =
                            cells[VoxelMath.LocalIndex(new int3(x, y, z), Size)].Block == BlockIds.Air;
                    NativeArray<byte> dark = CaveLight.Mark(wanted, coord, Size, int.MaxValue, window);
                    if (dark.IsCreated) sum += dark[GreedyMesher.PaddedIndex(new int3(8, 8, 8), Size)];
                }
                Out[index] = sum;
            }
        }

        [Test]
        public void TheCaveLight_CostsLittleBesideMeshing()
        {
            using var world = new World("LightBench");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var render = world.CreateSystemManaged<SubchunkRenderSystem>();
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigForTest(777, WorldSizes.LegacySmallColumns);
            VoxelWorldBootstrap.CreateWorld(em, config);
            WorldMap map;
            using (var q = em.CreateEntityQuery(typeof(WorldMapData))) map = q.GetSingleton<WorldMapData>().Map;
            Cavern cavern = map.Caverns[0];
            foreach (Cavern c in map.Caverns)
                if (c.SkyRadius > cavern.SkyRadius) cavern = c;
            int3 size = config.SubchunkSize;
            int2 centre = (int2)math.floor(cavern.Centre) / size.xz;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, centre - 2, centre + 2, 5);
            for (int i = 0; i < 20; i++) streaming.Update(world.Unmanaged);

            NativeHashMap<int3, Entity> loaded;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldState))) loaded = q.GetSingleton<VoxelWorldState>().LoadedSubchunks;
            using NativeArray<int3> coords = loaded.GetKeyArray(Allocator.TempJob);
            using var output = new NativeArray<int>(coords.Length, Allocator.TempJob);
            var best = new double[2];
            for (int mode = 0; mode < 2; mode++)
            {
                best[mode] = double.MaxValue;
                for (int round = 0; round < 6; round++)
                {
                    var job = new LightPassJob
                    {
                        Coords = coords, Loaded = loaded, Cells = render.GetBufferLookup<VoxelCell>(true),
                        Size = size, Mode = mode, Out = output,
                    };
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    job.Schedule(coords.Length, 1).Complete();
                    if (round > 0) best[mode] = math.min(best[mode], watch.Elapsed.TotalMilliseconds);
                }
            }
            Debug.Log($"[LightBench] {coords.Length} subchunks: the tops {best[0]:0.0} ms ({best[0] / coords.Length:0.000} each), "
                      + $"tops and darkness {best[1]:0.0} ms ({best[1] / coords.Length:0.000} each)");
            Assert.Greater(coords.Length, 0);
        }
    }
}
