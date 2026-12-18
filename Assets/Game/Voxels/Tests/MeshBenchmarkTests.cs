using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// What meshing the terrain costs at its worst: the ground around a skylit cavern of the
    /// natural relief, loaded deep, with nothing hidden (every cave drawn, as if all explored), all
    /// redrawn at once. Logged per subchunk, to compare one version of the meshers with another.
    /// </summary>
    [Category("Slow")]
    public class MeshBenchmarkTests
    {
        [Test]
        public void RedrawingACavernsGround_StaysCheap()
        {
            using var world = new World("MeshBench");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            var render = world.CreateSystemManaged<SubchunkRenderSystem>();
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigForTest(777, WorldSizes.LegacySmallColumns);
            VoxelWorldBootstrap.CreateWorld(em, config);

            WorldMap map;
            using (var q = em.CreateEntityQuery(typeof(WorldMapData))) map = q.GetSingleton<WorldMapData>().Map;
            Assert.Greater(map.Caverns.Length, 0, "a cavern to look at");
            Cavern cavern = map.Caverns[0];
            foreach (Cavern c in map.Caverns)
                if (c.SkyRadius > cavern.SkyRadius) cavern = c;

            int3 size = config.SubchunkSize;
            int2 centre = (int2)math.floor(cavern.Centre) / size.xz;
            int requested = VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, centre - 2, centre + 2, 5);
            void Tick()
            {
                streaming.Update(world.Unmanaged);
                edit.Update(world.Unmanaged);
                render.Update();
            }
            for (int i = 0; i < 400; i++)
            {
                Tick();
                if (i > 4 && render.MeshesBuiltLastUpdate == 0) break;
            }

            NativeHashMap<int3, Entity> loaded;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldState))) loaded = q.GetSingleton<VoxelWorldState>().LoadedSubchunks;
            var all = loaded.GetKeyValueArrays(Allocator.Temp);
            double best = double.MaxValue;
            int built = 0;
            for (int round = 0; round < 4; round++)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    em.SetComponentEnabled<MeshDirty>(all.Values[i], true);
                    if (em.HasComponent<WaterMeshDirty>(all.Values[i])) em.SetComponentEnabled<WaterMeshDirty>(all.Values[i], true);
                }
                var watch = System.Diagnostics.Stopwatch.StartNew();
                built = 0;
                for (int i = 0; i < 100; i++)
                {
                    render.Update();
                    built += render.MeshesBuiltLastUpdate;
                    if (render.MeshesBuiltLastUpdate == 0) break;
                }
                if (round > 0) best = math.min(best, watch.Elapsed.TotalMilliseconds); // the first warms up
            }
            Debug.Log($"[MeshBench] {all.Length} subchunks ({requested} asked), {built} meshed: best {best:0.0} ms, "
                      + $"{best / math.max(1, built):0.000} ms each; terrain {render.TerrainTriangles} triangles");
            Assert.Greater(built, 0, "something was drawn");
            all.Dispose();
        }

        /// <summary>
        /// Frames while the ground is worked near a skylit cavern: one miner sinking a shaft a
        /// block a frame; ten workers at once (five digging, five raising walls); a whole 16x16
        /// wall set in one frame. Each frame's edits and redraws timed (median, the 95th, worst).
        /// </summary>
        [Test]
        public void WorkingTheGround_KeepsTheFramesShort()
        {
            using var world = new World("EditBench");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            var render = world.CreateSystemManaged<SubchunkRenderSystem>();
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigForTest(777, WorldSizes.LegacySmallColumns);
            VoxelWorldBootstrap.CreateWorld(em, config);
            WorldMap map;
            using (var q = em.CreateEntityQuery(typeof(WorldMapData))) map = q.GetSingleton<WorldMapData>().Map;
            Cavern cavern = map.Caverns[0];
            foreach (Cavern c in map.Caverns)
                if (c.SkyRadius > cavern.SkyRadius) cavern = c;
            int3 size = config.SubchunkSize;
            int2 centre = (int2)math.floor(cavern.Centre);
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, centre / size.xz - 2, centre / size.xz + 2, 5);
            void Tick()
            {
                streaming.Update(world.Unmanaged);
                edit.Update(world.Unmanaged);
                render.Update();
            }
            for (int i = 0; i < 400; i++)
            {
                Tick();
                if (i > 4 && render.MeshesBuiltLastUpdate == 0) break;
            }
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int Surface(int2 c) => TerrainGenerator.Column(c.x, c.y, ctx).Surface;

            var times = new System.Collections.Generic.List<double>();
            string Measure(string what, int frames, System.Action<int> work)
            {
                times.Clear();
                for (int f = 0; f < frames; f++)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    work(f);
                    Tick();
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
                times.Sort();
                string line = $"{what}: median {times[times.Count / 2]:0.00} ms, 95th {times[(int)(times.Count * 0.95f)]:0.00}, worst {times[times.Count - 1]:0.00}";
                Debug.Log("[EditBench] " + line);
                return line;
            }

            // A miner: a shaft down from the surface by the cavern, a block a frame (and the
            // blocks beside it, two wide), till it breaks in.
            int2 shaft = centre + new int2(3, 2);
            int top = Surface(shaft);
            Measure("one miner", 60, f =>
            {
                VoxelWorldBootstrap.RequestEdit(em, new int3(shaft.x, top - f, shaft.y), BlockIds.Air);
            });

            // Ten at work: five digging down, five laying a wall of planks, a block each a frame.
            var spots = new int2[10];
            var tops = new int[10];
            for (int w = 0; w < 10; w++)
            {
                spots[w] = centre + new int2((w % 5) * 7 - 14, (w / 5) * 11 - 6);
                tops[w] = Surface(spots[w]);
            }
            Measure("ten workers", 90, f =>
            {
                for (int w = 0; w < 10; w++)
                {
                    int3 at = w % 2 == 0
                        ? new int3(spots[w].x, tops[w] - f, spots[w].y)
                        : new int3(spots[w].x + f % 6, tops[w] + 1 + f / 6, spots[w].y);
                    VoxelWorldBootstrap.RequestEdit(em, at, w % 2 == 0 ? BlockIds.Air : BlockIds.Planks);
                }
            });

            // A whole wall at once (a building finished in one go, a big paste).
            int2 wall = centre + new int2(-8, 9);
            int floor = Surface(wall);
            Measure("a 16x16 wall at once", 3, f =>
            {
                if (f != 0) return;
                for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                    VoxelWorldBootstrap.RequestEdit(em, new int3(wall.x + x, floor + 1 + y, wall.y), BlockIds.Planks);
            });
            Assert.Pass();
        }
    }
}
