using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Water scenarios carved into solid rock deep underground (y -128..-113 is stone in every
    /// seed), so the shapes are exact. One simulation step per Tick.
    /// </summary>
    public class WaterSimulationTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit, _water;

        static readonly int3 Deep = new int3(1, -8, 1);   // voxels 16..31, -128..-113, 16..31
        const int Floor = -124;                            // carved shapes sit on y = -125 (stone)

        void CreateWorld(VoxelWorldConfig config)
        {
            _world = new Unity.Entities.World("WaterTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _water = _world.CreateSystem<WaterSimulationSystem>();
            VoxelWorldBootstrap.CreateWorld(_em, config);
            using var q = _em.CreateEntityQuery(typeof(WaterSettings));
            var settings = q.GetSingleton<WaterSettings>();
            settings.FixedStepsPerUpdate = 1;
            q.SetSingleton(settings);
        }

        [SetUp]
        public void SetUp()
        {
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            CreateWorld(config);
            VoxelWorldBootstrap.RequestLoad(_em, Deep);
            VoxelWorldBootstrap.RequestLoad(_em, Deep + new int3(1, 0, 0));
            Tick();
        }

        [TearDown]
        public void TearDown()
        {
            if (_world != null && _world.IsCreated)
                _world.Dispose();
        }

        void Tick(int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                _streaming.Update(_world.Unmanaged);
                _edit.Update(_world.Unmanaged);
                _water.Update(_world.Unmanaged);
            }
        }

        /// <summary>Water that moved is saved and comes back: water set in a dug pocket of deep
        /// rock, a dam's spring; saved, read into a fresh world, the pocket's subchunk loaded: the
        /// water is there as it was, and the spring is back after the rivers' own.</summary>
        [Test]
        public void MovedWater_AndDamSprings_SurviveSaveAndLoad()
        {
            int3 origin = VoxelMath.SubchunkOrigin(Deep, new int3(16));
            var pocket = origin + new int3(4, 6, 4);
            VoxelWorldBootstrap.RequestEdit(_em, pocket, BlockIds.Air);
            Tick();
            VoxelWorldBootstrap.RequestWater(_em, pocket, 40);
            Tick();
            Assert.IsTrue(VoxelWorldBootstrap.TryGetWater(_em, pocket, out byte before));
            Assert.Greater(before, 0, "water in the pocket");
            using (var q = _em.CreateEntityQuery(typeof(VoxelWorldState)))
            {
                VoxelWorldState state = q.GetSingleton<VoxelWorldState>();
                Assert.IsTrue(state.WaterChanged.Contains(Deep), "the pocket's subchunk is marked as changed");
            }
            var dam = new WaterSpring { Voxel = origin + new int3(9, 9, 9), RatePerStep = 48 };
            using (var q = _em.CreateEntityQuery(typeof(WaterState)))
            {
                WaterState ws = q.GetSingleton<WaterState>();
                ws.Springs.Add(dam);
            }
            byte[] bytes;
            using (var stream = new System.IO.MemoryStream())
            {
                VoxelWorldSaveData data = VoxelWorldSave.Capture(_em);
                Assert.IsTrue(data.Water.Exists(w => w.Voxel.Equals(pocket)), "the save holds the pocket's water");
                Assert.IsTrue(data.Springs.Exists(sp => sp.Voxel.Equals(dam.Voxel)), "and the dam's spring");
                VoxelWorldSave.Write(stream, data);
                bytes = stream.ToArray();
            }
            _world.Dispose();

            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            _world = new Unity.Entities.World("WaterAfterLoad");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _water = _world.CreateSystem<WaterSimulationSystem>();
            VoxelWorldSave.Restore(_em, VoxelWorldSave.Read(new System.IO.MemoryStream(bytes)));
            VoxelWorldBootstrap.RequestLoad(_em, Deep);
            Tick();
            Assert.IsTrue(VoxelWorldBootstrap.TryGetWater(_em, pocket, out byte after));
            Assert.Greater(after, 0, "the pocket's water came back");
            using (var q = _em.CreateEntityQuery(typeof(WaterState)))
            {
                WaterState ws = q.GetSingleton<WaterState>();
                bool back = false;
                for (int i = ws.HeadSprings; i < ws.Springs.Length; i++) back |= ws.Springs[i].Voxel.Equals(dam.Voxel);
                Assert.IsTrue(back, "the dam's spring is back, after the rivers' own");
            }
        }

        void Carve(int3 min, int3 max)
        {
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
        }

        byte WaterAt(int3 voxel)
        {
            Assert.IsTrue(VoxelWorldBootstrap.TryGetWater(_em, voxel, out byte amount));
            return amount;
        }

        long Total => VoxelWorldBootstrap.TotalWater(_em);

        int ActiveCells
        {
            get
            {
                using var q = _em.CreateEntityQuery(typeof(WaterState));
                return q.GetSingleton<WaterState>().Active.Count();
            }
        }

        [Test]
        public void Water_FallsToTheBottomOfAShaft()
        {
            Carve(new int3(20, Floor, 20), new int3(20, Floor + 8, 20));
            VoxelWorldBootstrap.RequestWater(_em, new int3(20, Floor + 8, 20), Water.Max);
            Tick(12);
            Assert.AreEqual(Water.Max, WaterAt(new int3(20, Floor, 20)), "all of it reached the bottom");
            Assert.AreEqual(0, WaterAt(new int3(20, Floor + 8, 20)));
            Assert.AreEqual(Water.Max, Total);
        }

        [Test]
        public void Water_SpreadsAlongAFloor_ConservesVolume_AndFallsAsleep()
        {
            Carve(new int3(18, Floor, 24), new int3(30, Floor, 24));
            VoxelWorldBootstrap.RequestWater(_em, new int3(24, Floor, 24), Water.Max);
            Tick();
            for (int i = 0; i < 200; i++)
            {
                Tick();
                Assert.AreEqual(Water.Max, Total, $"volume is conserved (step {i})");
            }

            int wet = 0;
            for (int x = 18; x <= 30; x++)
            {
                int a = WaterAt(new int3(x, Floor, 24));
                if (a > 0) wet++;
                if (x > 18) Assert.LessOrEqual(math.abs(a - WaterAt(new int3(x - 1, Floor, 24))), 1, "settled: neighbours differ by at most one unit");
            }
            Assert.Greater(wet, 4, "it spread out");
            Assert.AreEqual(0, ActiveCells, "settled water falls asleep");
        }

        [Test]
        public void WaterFalls_FindsWaterPouringDownAShaft_NotStillWater()
        {
            // A shaft eight deep with water pouring in at its top, and a still puddle on the floor beside it.
            Carve(new int3(20, Floor, 20), new int3(20, Floor + 8, 20));
            Carve(new int3(24, Floor, 24), new int3(26, Floor, 24));
            VoxelWorldBootstrap.RequestWater(_em, new int3(25, Floor, 24), Water.Max);
            Tick(40);
            VoxelWorldBootstrap.RequestWater(_em, new int3(20, Floor + 8, 20), Water.Max);
            Tick();

            using var falls = new NativeList<WaterFalls.Fall>(8, Allocator.Temp);
            WaterFalls.Find(_em, new int3(22, Floor, 22), 1, 8, falls);
            Assert.AreEqual(1, falls.Length, "one fall: the shaft, not the puddle");
            Assert.AreEqual(new int2(20, 20), falls[0].Top.xz, "found in the shaft");
            Assert.GreaterOrEqual(falls[0].Top.y, Floor + 6, "near its top: the water has only begun to fall");
            Assert.AreEqual(Floor, falls[0].Landing, 0.01f, "lands on the shaft's floor");

            Tick(20);
            WaterFalls.Find(_em, new int3(22, Floor, 22), 1, 8, falls);
            Assert.AreEqual(0, falls.Length, "once it has all fallen, nothing is falling");
        }

        [Test]
        public void OpeningADam_ReleasesWaterGradually()
        {
            // Reservoir x 17..21 full, dam at x 22, empty channel x 23..30 (crosses into the next subchunk).
            Carve(new int3(17, Floor, 20), new int3(30, Floor, 20));
            VoxelWorldBootstrap.RequestEdit(_em, new int3(22, Floor, 20), BlockIds.Stone);
            Tick();
            for (int x = 17; x <= 21; x++)
                VoxelWorldBootstrap.RequestWater(_em, new int3(x, Floor, 20), Water.Max);
            Tick(10);
            long total = Total;
            Assert.AreEqual(5 * Water.Max, total);

            VoxelWorldBootstrap.RequestEdit(_em, new int3(22, Floor, 20), BlockIds.Air);
            Tick(2);
            long released = 0;
            for (int x = 23; x <= 30; x++) released += WaterAt(new int3(x, Floor, 20));
            Assert.Less(released, total / 3, "right after opening, only a little has passed the dam");

            Tick(300);
            for (int x = 18; x <= 30; x++)
                Assert.LessOrEqual(math.abs(WaterAt(new int3(x, Floor, 20)) - WaterAt(new int3(x - 1, Floor, 20))), 1,
                    "settled: the surface is level to within one unit (1/16 voxel) between neighbours");
            Assert.Greater(WaterAt(new int3(30, Floor, 20)), 0, "water reached the far end of the channel");
            Assert.AreEqual(total, Total, "no water created or lost");
        }

        [Test]
        public void Building_IntoWater_PushesItUp()
        {
            Carve(new int3(20, Floor, 26), new int3(20, Floor + 1, 26));
            VoxelWorldBootstrap.RequestWater(_em, new int3(20, Floor, 26), Water.Max);
            Tick();
            VoxelWorldBootstrap.RequestEdit(_em, new int3(20, Floor, 26), BlockIds.Stone);
            Tick();
            Assert.AreEqual(0, WaterAt(new int3(20, Floor, 26)));
            Assert.AreEqual(Water.Max, WaterAt(new int3(20, Floor + 1, 26)));
            Assert.AreEqual(Water.Max, Total);
        }

        [Test]
        public void Springs_RefillAtALimitedRate()
        {
            Carve(new int3(18, Floor, 28), new int3(26, Floor, 28));
            var spring = new int3(18, Floor, 28);
            using (var q = _em.CreateEntityQuery(typeof(WaterState)))
                q.GetSingleton<WaterState>().Springs.Add(new WaterSpring { Voxel = spring, RatePerStep = 2 });

            for (int step = 1; step <= 10; step++)
            {
                Tick();
                Assert.LessOrEqual(Total, step * 2, "a spring adds at most its rate per step");
            }
            Assert.Greater(Total, 0);
            Assert.Greater(WaterAt(new int3(19, Floor, 28)), 0, "the spring's water spreads");
        }

        [Test]
        public void Water_GetsAWaterMesh()
        {
            var render = _world.CreateSystemManaged<SubchunkRenderSystem>();
            Carve(new int3(20, Floor, 18), new int3(22, Floor, 18));
            VoxelWorldBootstrap.RequestWater(_em, new int3(21, Floor, 18), Water.Max);
            Tick();
            render.Update();
            Assert.IsTrue(render.TryGetWaterMesh(Deep, out UnityEngine.Mesh mesh));
            Assert.Greater(mesh.vertexCount, 0);
        }
    }

    public class SeaTests
    {
        /// <summary>Water poured above the sea falls in and is swallowed; the sea stays full.</summary>
        [Test]
        public void TheSea_SwallowsWaterThatFallsIntoIt()
        {
            using var world = new Unity.Entities.World("SeaTest");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            var streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var edit = world.CreateSystem<VoxelEditSystem>();
            var water = world.CreateSystem<WaterSimulationSystem>();
            VoxelWorldBootstrap.CreateWorld(em, VoxelWorldBootstrap.DefaultConfig(12345));
            using (var q = em.CreateEntityQuery(typeof(WaterSettings)))
            {
                var settings = q.GetSingleton<WaterSettings>();
                settings.FixedStepsPerUpdate = 1;
                q.SetSingleton(settings);
            }

            // A sea column well inside the sea.
            WorldMap map = VoxelWorldBootstrap.TerrainContextOf(em).Map;
            int2 seaCell = new int2(-1);
            for (int i = 0; i < map.Height.Length && seaCell.x < 0; i++)
            {
                int2 c = map.CellOfIndex(i);
                if (!map.IsSea(i) || math.any(c < 1) || math.any(c >= map.Size - 1)) continue;
                bool allSea = true;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    allSea &= map.IsSea(map.Index(c + new int2(dx, dz)));
                if (allSea) seaCell = c;
            }
            Assert.GreaterOrEqual(seaCell.x, 0, "the world has sea");
            int2 column = seaCell * WorldMap.CellSize + WorldMap.CellSize / 2;
            int3 sub = VoxelMath.WorldToSubchunk(new int3(column.x, WorldMap.SeaWaterTop, column.y), new int3(16));
            VoxelWorldBootstrap.RequestLoad(em, sub);
            VoxelWorldBootstrap.RequestLoad(em, sub + new int3(0, 1, 0));
            for (int i = 0; i < 2; i++) { streaming.Update(world.Unmanaged); edit.Update(world.Unmanaged); water.Update(world.Unmanaged); }

            Assert.IsTrue(VoxelWorldBootstrap.TryGetWater(em, new int3(column.x, WorldMap.SeaWaterTop, column.y), out byte seaSurface));
            Assert.AreEqual(Water.Max, seaSurface, "the sea is generated full");
            long before = VoxelWorldBootstrap.TotalWater(em);

            var poured = new int3(column.x, WorldMap.SeaWaterTop + 3, column.y);
            VoxelWorldBootstrap.RequestWater(em, poured, Water.Max);
            for (int i = 0; i < 8; i++) { streaming.Update(world.Unmanaged); edit.Update(world.Unmanaged); water.Update(world.Unmanaged); }

            Assert.AreEqual(before, VoxelWorldBootstrap.TotalWater(em), "the poured water is gone into the sea");
            Assert.IsTrue(VoxelWorldBootstrap.TryGetWater(em, new int3(column.x, WorldMap.SeaWaterTop, column.y), out seaSurface));
            Assert.AreEqual(Water.Max, seaSurface, "the sea stays full");
        }
    
    }
}
