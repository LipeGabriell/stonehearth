using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Villagers walk around placed objects (machines, workshops, furniture) instead of through them,
    /// and still step onto the chair they sit on. In a hall carved from the rock
    /// (x 16..47, z 16..31, y -124..-113), with a corridor through rock (z 20..26, x 26..40).
    /// </summary>
    public class NavObjectTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit, _water;
        ConstructionSystem _construction;
        StockSystem _stockSystem;
        VillagerSystem _villagers;
        MechanicsSystem _mechanics;
        Entity _pile;

        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        const float Dt = 0.25f;
        // The corridor: open ground z 20..26, with rock three voxels high on both sides.
        const int CorridorStart = 26, CorridorEnd = 40, WallLow = 19, WallHigh = 27;

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("NavObjectTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _construction = _world.CreateSystemManaged<ConstructionSystem>();
            _stockSystem = _world.CreateSystemManaged<StockSystem>();
            _villagers = _world.CreateSystemManaged<VillagerSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _water = _world.CreateSystem<WaterSimulationSystem>();
            _mechanics = _world.CreateSystemManaged<MechanicsSystem>();

            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            using (var q = _em.CreateEntityQuery(typeof(WaterSettings)))
            {
                var settings = q.GetSingleton<WaterSettings>();
                settings.FixedStepsPerUpdate = 1;
                q.SetSingleton(settings);
            }
            Entity colony = Colony.Ensure(_em);
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
            _em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });

            for (int sx = 1; sx <= 2; sx++)
                VoxelWorldBootstrap.RequestLoad(_em, new int3(sx, -8, 1));
            Tick();
            for (int x = HallMin.x; x <= HallMax.x; x++)
            for (int y = HallMin.y; y <= HallMax.y; y++)
            for (int z = HallMin.z; z <= HallMax.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
            // Rock three voxels high on both sides, to the hall's walls: the corridor is the only way along.
            for (int x = CorridorStart; x <= CorridorEnd; x++)
            for (int y = Floor; y < Floor + 3; y++)
            for (int z = HallMin.z; z <= HallMax.z; z++)
                if (z <= WallLow || z >= WallHigh)
                    VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Stone);
            Tick();
            _pile = StockpileOps.Create(_em, new int3(17, Floor, 17), new int2(6, 4));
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
                _construction.Update();
                _stockSystem.Update();
                _villagers.Update();
                _edit.Update(_world.Unmanaged);
                _water.Update(_world.Unmanaged);
                _mechanics.Update();
            }
        }

        Entity Villager(int3 feet) => ColonySetup.SpawnVillager(_em, "Teste", feet, Profession.Worker, 7);

        void FeedAndRest(Entity v)
        {
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
        }

        Entity Place(PartKind kind, int3 anchor, byte orientation = 0)
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, kind, anchor, orientation, out Entity part));
            return part;
        }

        /// <summary>The placed object a body standing in this feet voxel would be inside, if any.</summary>
        Entity ObjectInBody(int3 feet)
        {
            MechanicsState state = MechanicsApi.State(_em);
            for (int h = 0; h < CharacterScale.BodyCells; h++)
                if (state.Occupancy.TryGetValue(feet + new int3(0, h, 0), out Entity part)) return part;
            return Entity.Null;
        }

        /// <summary>Every step is clear of objects, and no diagonal step cuts the corner of one.</summary>
        void AssertPathClear(int3 start, List<int3> path, int3 allowedEnd = default, bool hasAllowedEnd = false)
        {
            int3 previous = start;
            foreach (int3 cell in path)
            {
                bool end = hasAllowedEnd && cell.Equals(allowedEnd);
                if (!end) Assert.AreEqual(Entity.Null, ObjectInBody(cell), $"the path goes through an object at {cell}");
                int3 d = cell - previous;
                if (d.x != 0 && d.z != 0)
                {
                    Assert.AreEqual(Entity.Null, ObjectInBody(new int3(cell.x, previous.y, previous.z)), $"cuts a corner at {cell}");
                    Assert.AreEqual(Entity.Null, ObjectInBody(new int3(previous.x, previous.y, cell.z)), $"cuts a corner at {cell}");
                }
                previous = cell;
            }
        }

        [Test]
        public void ScaffoldConnectsAnIntermediateMiningLedgeInBothDirections()
        {
            int3 top = new int3(29, Floor + 9, 24);
            int3 landing = new int3(30, Floor + 4, 24);
            for (int y = Floor; y < top.y; y++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(top.x, y, top.z), BlockIds.Scaffold);
            VoxelWorldBootstrap.RequestEdit(_em, landing - new int3(0, 1, 0), BlockIds.Stone);
            Tick();

            var reader = VoxelReader.Create(_em);
            var steps = new NativeList<NavStep>(Allocator.Temp);
            try
            {
                bool Reaches(int3 from, int3 to)
                {
                    steps.Clear();
                    NavCore.Neighbours(ref reader, from, ref steps, default);
                    foreach (NavStep option in steps) if (option.Cell.Equals(to)) return true;
                    return false;
                }
                Assert.IsTrue(Reaches(landing, top), "can climb up from the ledge");
                Assert.IsTrue(Reaches(top, landing), "can climb down to the same ledge");
            }
            finally { steps.Dispose(); }
        }

        [Test]
        public void Nav_GoesAroundAMillstone_InACorridor()
        {
            var start = new int3(27, Floor, 23);
            var goal = new int3(39, Floor, 23);
            var path = new List<int3>();
            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.FindPath(ref reader, start, new List<int3> { goal }, path));
            Assert.AreEqual(12, path.Count, "straight down the empty corridor");

            // A millstone in the middle (x 32..34, z 22..24) leaves a lane of two voxels each side.
            Place(PartKind.Millstone, new int3(33, Floor, 23));
            reader = VoxelReader.Create(_em);
            Assert.IsFalse(Nav.IsWalkable(ref reader, new int3(33, Floor, 23)), "nobody stands inside the millstone");
            Assert.IsTrue(Nav.IsStandable(ref reader, new int3(33, Floor, 23)), "the terrain alone is fine there");
            Assert.IsTrue(Nav.FindPath(ref reader, start, new List<int3> { goal }, path), "there is a way around");
            AssertPathClear(start, path);
            Assert.IsTrue(path.Exists(c => c.z <= 21 || c.z >= 25), "it takes a side lane");
            Assert.AreEqual(goal, path[path.Count - 1]);
        }

        [Test]
        public void Nav_AShaftOnTheGround_BlocksTheWay()
        {
            // A wall of shafts and gearboxes across the whole corridor, at foot level: no way through.
            for (int z = WallLow + 1; z < WallHigh; z++)
                Place(z % 2 == 0 ? PartKind.Shaft : PartKind.Gearbox, new int3(33, Floor, z), 2);
            VoxelReader reader = VoxelReader.Create(_em);
            var path = new List<int3>();
            Assert.IsFalse(Nav.FindPath(ref reader, new int3(27, Floor, 23), new List<int3> { new int3(39, Floor, 23) }, path),
                "axles are objects too: villagers do not walk through them");

            // At head height (the third voxel of the body) a shaft still blocks the lane it is in.
            MechanicsApi.Remove(_em, MechanicsApi.State(_em).Occupancy[new int3(33, Floor, 26)]);
            reader = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.FindPath(ref reader, new int3(27, Floor, 23), new List<int3> { new int3(39, Floor, 23) }, path), "one lane open");
            Place(PartKind.Shaft, new int3(33, Floor + 2, 26), 2);
            reader = VoxelReader.Create(_em);
            Assert.IsFalse(Nav.FindPath(ref reader, new int3(27, Floor, 23), new List<int3> { new int3(39, Floor, 23) }, path), "head height");
            // Above the body it is fine to walk under.
            MechanicsApi.Remove(_em, MechanicsApi.State(_em).Occupancy[new int3(33, Floor + 2, 26)]);
            Place(PartKind.Shaft, new int3(33, Floor + 3, 26), 2);
            reader = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.FindPath(ref reader, new int3(27, Floor, 23), new List<int3> { new int3(39, Floor, 23) }, path), "under a raised axle");
            AssertPathClear(new int3(27, Floor, 23), path);
        }

        [Test]
        public void Villager_HaulsPastAWorkbenchAndAMillstone_WithoutWalkingThroughThem()
        {
            Place(PartKind.Millstone, new int3(33, Floor, 23));
            Place(PartKind.Workbench, new int3(29, Floor, 22));
            Place(PartKind.Workbench, new int3(29, Floor, 24));
            Entity v = Villager(new int3(27, Floor, 23));
            StockpileOps.Drop(_em, Item.Log, 2, new int3(39, Floor, 23));
            for (int i = 0; i < 600 && StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), Item.Log) < 2; i++)
            {
                FeedAndRest(v);
                Tick();
                int3 feet = _em.GetComponentData<VillagerBody>(v).Feet;
                Assert.AreEqual(Entity.Null, ObjectInBody(feet), $"tick {i}: the villager is inside an object at {feet}");
            }
            Assert.AreEqual(2, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), Item.Log), "fetched the logs from the far end of the corridor");
        }

        [Test]
        public void Villager_WalkingAlready_GoesAroundAnObjectPlacedOnItsWay()
        {
            var start = new int3(27, Floor, 23);
            var goal = new int3(39, Floor, 23);
            Entity v = Villager(start);
            VoxelReader reader = VoxelReader.Create(_em);
            var path = new List<int3>();
            Assert.IsTrue(Nav.FindPath(ref reader, start, new List<int3> { goal }, path));
            DynamicBuffer<PathStep> steps = _em.GetBuffer<PathStep>(v);
            steps.Clear();
            foreach (int3 cell in path) steps.Add(new PathStep { Cell = cell });
            _em.SetComponentData(v, new PathState { Next = 0, Active = true });

            // Placed right on the straight path after it was planned.
            Place(PartKind.Millstone, new int3(33, Floor, 23));
            bool arrived = false;
            for (int i = 0; i < 200 && !arrived; i++)
            {
                FeedAndRest(v);
                Tick();
                int3 feet = _em.GetComponentData<VillagerBody>(v).Feet;
                Assert.AreEqual(Entity.Null, ObjectInBody(feet), $"tick {i}: the villager walked into the millstone at {feet}");
                arrived = feet.Equals(goal);
            }
            Assert.IsTrue(arrived, "found another way to the same spot");
        }

        [Test]
        public void Nav_StillReachesTheChairItSitsOn()
        {
            var chairAt = new int3(30, Floor, 24);
            Place(PartKind.Table, new int3(31, Floor, 24));
            Place(PartKind.Chair, chairAt);
            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsFalse(Nav.IsWalkable(ref reader, chairAt), "the chair is not a place to walk through");
            var start = new int3(36, Floor, 24);
            var path = new List<int3>();
            Assert.IsTrue(Nav.FindPath(ref reader, start, new List<int3> { chairAt }, path), "but it can be the goal");
            Assert.AreEqual(chairAt, path[path.Count - 1]);
            AssertPathClear(start, path, chairAt, true);

            // Getting up again: from the chair it walks off.
            Assert.IsTrue(Nav.HasWayOut(ref reader, chairAt));
            Assert.IsTrue(Nav.FindPath(ref reader, chairAt, new List<int3> { start }, path));
            AssertPathClear(chairAt, path);
        }

        /// <summary>Each villager keeps to their own bed night after night; nobody owns two.</summary>
        [Test]
        public void Villagers_SleepInTheirOwnBeds_NightAfterNight()
        {
            // Past the corridor, in the open end of the hall.
            Entity bedA = Place(PartKind.Bed, new int3(42, Floor, 20));
            Entity bedB = Place(PartKind.Bed, new int3(42, Floor, 26));
            Entity a = Villager(new int3(36, Floor, 22));
            Entity b = Villager(new int3(36, Floor, 26));
            var first = new System.Collections.Generic.Dictionary<Entity, Entity>();
            for (int night = 0; night < 3; night++)
            {
                foreach (Entity v in new[] { a, b })
                {
                    VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
                    n.Energy = 0.05f;
                    n.Food = 1f;
                    _em.SetComponentData(v, n);
                }
                var slept = new System.Collections.Generic.Dictionary<Entity, Entity>();
                for (int i = 0; i < 2000 && slept.Count < 2; i++)
                {
                    Tick();
                    foreach (Entity v in new[] { a, b })
                    {
                        VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
                        n.Food = 1f;
                        _em.SetComponentData(v, n);
                        VillagerTask t = _em.GetComponentData<VillagerTask>(v);
                        if (_em.GetComponentData<VillagerBody>(v).Sleeping && t.Kind == TaskKind.Sleep && t.Entity != Entity.Null)
                            slept[v] = t.Entity;
                    }
                }
                Assert.AreEqual(2, slept.Count, $"night {night + 1}: both in a bed");
                Assert.AreNotEqual(slept[a], slept[b]);
                foreach (var pair in slept)
                {
                    if (night == 0) first[pair.Key] = pair.Value;
                    else Assert.AreEqual(first[pair.Key], pair.Value, $"night {night + 1}: the same bed as the first night");
                }
                // Awake again before the next night.
                for (int i = 0; i < 2000 && (_em.GetComponentData<VillagerBody>(a).Sleeping || _em.GetComponentData<VillagerBody>(b).Sleeping); i++) Tick();
            }
            int ownerA = _em.GetComponentData<BedOwner>(first[a]).OwnerId;
            Assert.AreEqual(_em.GetComponentData<Hearth.Village.Villager>(a).Id, ownerA, "the bed is theirs");
            Assert.AreNotEqual(_em.GetComponentData<BedOwner>(bedA).OwnerId, _em.GetComponentData<BedOwner>(bedB).OwnerId, "one owner each");
        }

        [Test]
        public void HungryVillager_SitsOnTheChairAtTheTable()
        {
            var chairAt = new int3(30, Floor, 24);
            Entity table = Place(PartKind.Table, new int3(31, Floor, 24));
            Entity chair = Place(PartKind.Chair, chairAt);
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(_pile), Item.Bread, 2);
            Entity v = Villager(new int3(36, Floor, 24));
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0.1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);

            bool sat = false;
            for (int i = 0; i < 300 && _em.GetComponentData<VillagerNeeds>(v).Food < 0.5f; i++)
            {
                Tick();
                int3 feet = _em.GetComponentData<VillagerBody>(v).Feet;
                Entity inside = ObjectInBody(feet);
                Assert.IsTrue(inside == Entity.Null || inside == chair, $"tick {i}: inside the {(inside == table ? "table" : "object")} at {feet}");
                sat |= feet.Equals(chairAt);
            }
            Assert.Greater(_em.GetComponentData<VillagerNeeds>(v).Food, 0.5f, "ate");
            Assert.IsTrue(sat, "reached the chair");
            Assert.IsTrue(Thoughts.Has(_em.GetBuffer<Thought>(v), ThoughtKind.AteAtTable), "ate at the table");
        }
    }
}
