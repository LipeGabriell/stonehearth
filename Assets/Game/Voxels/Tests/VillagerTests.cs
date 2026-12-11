using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>Villagers working in a hall carved from the rock (x 16..47, z 16..31, y -124..-113).</summary>
    public class VillagerTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit, _water;
        ConstructionSystem _construction;
        StockSystem _stockSystem;
        VillagerSystem _villagers;
        MechanicsSystem _mechanics;
        WindowFittingSystem _windowFitting;
        Entity _pile;

        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        const float Dt = 0.25f;

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("VillagerTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _construction = _world.CreateSystemManaged<ConstructionSystem>();
            _stockSystem = _world.CreateSystemManaged<StockSystem>();
            _villagers = _world.CreateSystemManaged<VillagerSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _water = _world.CreateSystem<WaterSimulationSystem>();
            _mechanics = _world.CreateSystemManaged<MechanicsSystem>();
            _windowFitting = _world.CreateSystemManaged<WindowFittingSystem>();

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
                _windowFitting.Update();
            }
        }

        void Stock(Item item, int count) => StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(_pile), item, count);

        int InStock(Item item) => StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), item);

        Entity Villager(int3 feet, Profession profession = Profession.Worker) =>
            ColonySetup.SpawnVillager(_em, "Teste", feet, profession, 7);

        void FeedAndRest(Entity v)
        {
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
        }

        ushort Block(int3 v)
        {
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(_em, v, out ushort block));
            return block;
        }

        [Test]
        public void Nav_ClimbsTwo_ButNotThree()
        {
            // A step of two voxels and, further on, a wall of three.
            for (int z = 16; z <= 31; z++)
            {
                for (int y = Floor; y < Floor + 2; y++) VoxelWorldBootstrap.RequestEdit(_em, new int3(30, y, z), BlockIds.Stone);
                for (int y = Floor; y < Floor + 3; y++) VoxelWorldBootstrap.RequestEdit(_em, new int3(36, y, z), BlockIds.Stone);
            }
            Tick();
            VoxelReader reader = VoxelReader.Create(_em);
            var path = new List<int3>();
            Assert.IsTrue(Nav.FindPath(ref reader, new int3(25, Floor, 20), new List<int3> { new int3(30, Floor + 2, 20) }, path), "two voxels up is a step");
            Assert.IsFalse(Nav.FindPath(ref reader, new int3(25, Floor, 20), new List<int3> { new int3(40, Floor, 20) }, path), "three voxels needs stairs");

            // A ladder makes it passable.
            for (int y = Floor; y <= Floor + 3; y++) VoxelWorldBootstrap.RequestEdit(_em, new int3(35, y, 20), BlockIds.Ladder);
            Tick();
            reader = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.FindPath(ref reader, new int3(25, Floor, 20), new List<int3> { new int3(36, Floor + 3, 20) }, path), "up the ladder onto the wall");
        }

        [Test]
        public void Villagers_HaulGroundItemsToTheStockpile()
        {
            Entity v = Villager(new int3(30, Floor, 24));
            FeedAndRest(v);
            StockpileOps.Drop(_em, Item.Log, 3, new int3(40, Floor, 28));
            StockpileOps.Drop(_em, Item.Stone, 5, new int3(25, Floor, 30));
            Tick(400);
            Assert.AreEqual(3, InStock(Item.Log));
            Assert.AreEqual(5, InStock(Item.Stone));
            using var q = _em.CreateEntityQuery(typeof(GroundItem));
            Assert.AreEqual(0, q.CalculateEntityCount());
        }

        [Test]
        public void HungryVillagers_FetchFoodAndEat()
        {
            Stock(Item.Bread, 3);
            Entity v = Villager(new int3(35, Floor, 25));
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0.1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
            Tick(200);
            Assert.Greater(_em.GetComponentData<VillagerNeeds>(v).Food, 0.5f);
            Assert.AreEqual(2, InStock(Item.Bread));
        }

        [Test]
        public void Villagers_BuildAHouse_WithScaffolding()
        {
            Stock(Item.Plank, 200);
            Stock(Item.Stone, 100);
            var spec = new RoomSpec
            {
                Corner = new int3(26, Floor, 20),
                Size = new int2(6, 5),
                WallHeight = 4,
                Floor = BlockIds.StoneBrick,
                Wall = BlockIds.Planks,
                Roof = BlockIds.RoofTiles,
                Foundation = BlockIds.StoneBrick,
                RoofStyle = RoofStyle.Gable,
                DoorSide = 0,
                Windows = false,
            };
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 0).Ok);
            var team = new[] { Villager(new int3(20, Floor, 24)), Villager(new int3(21, Floor, 24)), Villager(new int3(22, Floor, 24)) };
            bool sawScaffold = false;
            for (int tick = 0; tick < 12000; tick++)
            {
                foreach (Entity v in team) FeedAndRest(v);
                Tick();
                sawScaffold |= _em.GetBuffer<ScaffoldTower>(site).Length > 0;
                if (_em.GetComponentData<ConstructionSite>(site).Status == SiteStatus.Complete) break;
            }
            ConstructionSite done = _em.GetComponentData<ConstructionSite>(site);
            Assert.AreEqual(SiteStatus.Complete, done.Status, done.Describe() + " at " + done.ReasonVoxel);
            Assert.IsTrue(sawScaffold, "the roof needed scaffolding");
            Assert.AreEqual(0, _em.GetBuffer<ScaffoldTower>(site).Length);
        }

        [Test]
        public void Windows_GoIntoAFinishedHouse_OpenByDay_AndShutInTheRain()
        {
            Stock(Item.Plank, 300);
            Stock(Item.Stone, 150);
            var spec = RoomSpec.Cottage(new int3(26, Floor, 20));
            spec.Size = new int2(7, 7);
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 4).Ok);
            for (int tick = 0; tick < 6000 && _em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; tick++)
                Tick();
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status);
            Tick(2);
            var windows = new List<Entity>();
            int doors = 0;
            using (var q = _em.CreateEntityQuery(typeof(MechanicalPart), typeof(Hinged)))
            using (var all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity e in all)
                {
                    PartKind kind = _em.GetComponentData<MechanicalPart>(e).Kind;
                    if (kind == PartKind.Window) windows.Add(e);
                    if (kind == PartKind.Door) doors++;
                }
            Assert.AreEqual(3, windows.Count, "a window in each wall but the door's");
            Assert.AreEqual(1, doors, "and a door in the doorway");
            foreach (Entity w in windows)
                Assert.IsFalse(_em.GetComponentData<Hinged>(w).Open, "windows come shut");

            // Morning, dry: someone inside goes round opening them.
            Entity colony = Colony.Ensure(_em);
            _em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.DayLength * 9.0 / 24.0 });
            WeatherSystem.Set(_em, false, 12f);
            Entity v = Villager(new int3(29, Floor + 1, 23));
            bool AllAre(bool open)
            {
                foreach (Entity w in windows) if (_em.GetComponentData<Hinged>(w).Open != open) return false;
                return true;
            }
            for (int tick = 0; tick < 3000 && !AllAre(true); tick++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(AllAre(true), "windows open in the morning");

            // Rain: they go and shut them.
            WeatherSystem.Set(_em, true, 4f);
            for (int tick = 0; tick < 3000 && !AllAre(false); tick++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(AllAre(false), "windows shut when it rains");
        }

        [Test]
        public void Woodcutter_ChopsAMarkedTree_AndTheLogsReachTheStockpile()
        {
            var trunk = new int3(40, Floor, 26);
            for (int y = 0; y < 4; y++) VoxelWorldBootstrap.RequestEdit(_em, trunk + new int3(0, y, 0), BlockIds.Log);
            Tick();
            _em.GetBuffer<HarvestOrder>(Colony.Ensure(_em)).Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = trunk });
            Entity v = Villager(new int3(30, Floor, 24), Profession.Woodcutter);
            for (int i = 0; i < 600 && InStock(Item.Log) < 4; i++)
            {
                FeedAndRest(v);
                Tick();
            }
            Assert.AreEqual(BlockIds.Air, Block(trunk));
            Assert.AreEqual(4, InStock(Item.Log));
            Assert.Greater(_em.GetComponentData<Hearth.Village.Villager>(v).Experience, 0);
        }

        [Test]
        public void Carpenter_FillsAnOrder_AtAWorkbench()
        {
            Stock(Item.Log, 3);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(34, Floor, 22), 0, out _));
            Entity v = Villager(new int3(30, Floor, 24), Profession.Carpenter);
            Entity order = ProductionApi.AddOrder(_em, 0, OrderMode.Once, 2); // planks
            for (int i = 0; i < 1200 && !_em.GetComponentData<ProductionOrder>(order).Finished; i++)
            {
                FeedAndRest(v);
                Tick();
            }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(order).Finished, _em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
            Tick(100);
            Assert.AreEqual(8, InStock(Item.Plank));
            Assert.AreEqual(1, InStock(Item.Log));
        }

        [Test]
        public void Order_WithoutTheProfession_SaysWhy()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Oven, new int3(34, Floor, 22), 0, out _));
            Entity order = ProductionApi.AddOrder(_em, 11, OrderMode.Once, 1); // bread
            Villager(new int3(30, Floor, 24));
            Tick(10);
            StringAssert.Contains("cozinheiro", _em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
        }

        [Test]
        public void Villager_TakesUpAProfession_WithItsTool()
        {
            Stock(Item.Hoe, 1);
            Entity v = Villager(new int3(30, Floor, 24));
            FeedAndRest(v);
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Farmer, Pending = true });
            Tick(200);
            Assert.AreEqual(Profession.Farmer, _em.GetComponentData<Hearth.Village.Villager>(v).Profession);
            Assert.AreEqual(0, InStock(Item.Hoe));
        }

        [Test]
        public void Farmer_TillsPlantsAndHarvests()
        {
            // Ground of the field: dirt at the hall floor level.
            for (int x = 36; x < 39; x++)
            for (int z = 22; z < 24; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - 1, z), BlockIds.Dirt);
            Tick();
            Entity field = _em.CreateEntity(typeof(Field), typeof(FieldCell));
            _em.SetComponentData(field, new Field { Min = new int3(36, Floor - 1, 22), Size = new int2(3, 2) });
            DynamicBuffer<FieldCell> fresh = _em.GetBuffer<FieldCell>(field);
            fresh.ResizeUninitialized(6);
            for (int i = 0; i < 6; i++) fresh[i] = default;
            Entity v = Villager(new int3(30, Floor, 24), Profession.Farmer);
            for (int i = 0; i < 800; i++)
            {
                FeedAndRest(v);
                Tick();
            }
            DynamicBuffer<FieldCell> cells = _em.GetBuffer<FieldCell>(field);
            for (int i = 0; i < cells.Length; i++)
            {
                Assert.AreEqual(CropStage.Growing, cells[i].Stage, "tilled and planted");
                Assert.AreEqual(BlockIds.Farmland, Block(_em.GetComponentData<Field>(field).Ground(i)));
                FieldCell c = cells[i];
                c.Growth = 0.999f; // skip the growing days
                cells[i] = c;
            }
            for (int i = 0; i < 800 && InStock(Item.Grain) < 12; i++)
            {
                FeedAndRest(v);
                Tick();
            }
            Assert.AreEqual(12, InStock(Item.Grain), "two grain per cell, carried to the stockpile");
        }
    }
}
