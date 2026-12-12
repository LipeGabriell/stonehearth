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
        public void Miners_DigOreOut_AndItReachesTheStockpile()
        {
            // A little outcrop in the hall: iron and coal over stone.
            VoxelWorldBootstrap.RequestEdit(_em, new int3(40, Floor, 22), BlockIds.Iron);
            VoxelWorldBootstrap.RequestEdit(_em, new int3(41, Floor, 22), BlockIds.Stone);
            VoxelWorldBootstrap.RequestEdit(_em, new int3(40, Floor + 1, 22), BlockIds.Coal);
            VoxelWorldBootstrap.RequestEdit(_em, new int3(41, Floor + 1, 22), BlockIds.Gold);
            Tick();
            Assert.IsTrue(ConstructionApi.SubmitDig(_em, new int3(40, Floor, 22), new int3(41, Floor + 1, 22), out Entity site).Ok);
            Entity miner = Villager(new int3(30, Floor, 22), Profession.Miner);
            for (int tick = 0; tick < 2000; tick++)
            {
                FeedAndRest(miner);
                Tick();
                if (InStock(Item.IronOre) + InStock(Item.Coal) + InStock(Item.GoldOre) + InStock(Item.Stone) == 4) break;
            }
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status);
            Assert.AreEqual(BlockIds.Air, Block(new int3(40, Floor, 22)));
            Assert.AreEqual(1, InStock(Item.IronOre), "the iron vein gives iron ore");
            Assert.AreEqual(1, InStock(Item.Coal));
            Assert.AreEqual(1, InStock(Item.GoldOre));
            Assert.AreEqual(1, InStock(Item.Stone), "plain rock still gives stone");
        }

        [Test]
        public void Mood_IsWhatTheThoughtsAddUpTo()
        {
            Entity v = Villager(new int3(30, Floor, 24), Profession.Woodcutter);
            FeedAndRest(v);
            Tick(4);
            DynamicBuffer<Thought> thoughts = _em.GetBuffer<Thought>(v);
            Assert.IsTrue(Thoughts.Has(thoughts, ThoughtKind.WellFed));
            Assert.IsTrue(Thoughts.Has(thoughts, ThoughtKind.HasATrade));
            Assert.AreEqual(Thoughts.Mood(thoughts), _em.GetComponentData<VillagerNeeds>(v).Mood, 1e-5f);

            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0f;
            _em.SetComponentData(v, n);
            Tick();
            thoughts = _em.GetBuffer<Thought>(v);
            Assert.IsTrue(Thoughts.Has(thoughts, ThoughtKind.Starving), "hunger shows as a thought");
            Assert.IsFalse(Thoughts.Has(thoughts, ThoughtKind.WellFed));
            Assert.Less(_em.GetComponentData<VillagerNeeds>(v).Mood, 0.6f);
        }

        [Test]
        public void CitizenSort_OrdersByColumn_AndTheSecondClickReverses()
        {
            var rows = new List<CitizenRow>
            {
                new CitizenRow { Name = "Bia", Profession = Profession.Farmer, Experience = 10, Status = "colhendo", Mood = 0.7f },
                new CitizenRow { Name = "Ana", Profession = Profession.Miner, Experience = 70, Status = "à toa", Mood = 0.4f },
                new CitizenRow { Name = "Caio", Profession = Profession.Farmer, Experience = 40, Status = "dormindo", Mood = 0.9f },
            };
            CitizenSort.Sort(rows, CitizenSortKey.Mood, descending: false);
            CollectionAssert.AreEqual(new[] { "Ana", "Bia", "Caio" }, rows.ConvertAll(r => r.Name), "mood, lowest first");
            CitizenSort.Sort(rows, CitizenSortKey.Mood, descending: true);
            CollectionAssert.AreEqual(new[] { "Caio", "Bia", "Ana" }, rows.ConvertAll(r => r.Name), "and the other way round");
            CitizenSort.Sort(rows, CitizenSortKey.Profession, descending: false);
            CollectionAssert.AreEqual(new[] { "Ana", "Caio", "Bia" }, rows.ConvertAll(r => r.Name), "the miner, then the farmers (the more experienced first)");
            CitizenSort.Sort(rows, CitizenSortKey.Name, descending: true);
            CollectionAssert.AreEqual(new[] { "Caio", "Bia", "Ana" }, rows.ConvertAll(r => r.Name));
        }

        [Test]
        public void HungryVillager_WithNoFood_ShowsWhy_UntilFoodArrives()
        {
            Entity v = Villager(new int3(35, Floor, 25));
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0.1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
            bool shown = false;
            for (int i = 0; i < 8 && !shown; i++) // two seconds of game time
            {
                Tick();
                shown = _em.GetComponentData<VillagerStatus>(v).Shown == IdleReason.NoFood;
            }
            Assert.IsTrue(shown, "no food in stock: the hungry villager shows why");

            Stock(Item.Bread, 2);
            bool cleared = false;
            for (int i = 0; i < 200 && !cleared; i++)
            {
                Tick();
                cleared = _em.GetComponentData<VillagerStatus>(v).Shown != IdleReason.NoFood;
            }
            Assert.IsTrue(cleared, "food arrived: the reason goes");
        }

        [Test]
        public void StockpileFull_RaisesWarning_AndClearsWithNewPile()
        {
            Stock(Item.Stone, _em.GetBuffer<StockpileSlot>(_pile).Length * Stockpile.SlotCapacity); // every slot full
            StockpileOps.Drop(_em, Item.Log, 3, new int3(40, Floor, 28));
            Tick();
            Entity colony = Colony.Ensure(_em);
            StorageStatus status = _em.GetComponentData<StorageStatus>(colony);
            Assert.AreEqual(status.Capacity, status.Used, "the pile is full");
            Assert.IsTrue(status.IsFullFor(Item.Log), "a log on the ground has no room");
            int Warnings()
            {
                int n = 0;
                foreach (ColonyMessage m in _em.GetBuffer<ColonyMessage>(colony))
                    if (m.Text.ToString().StartsWith("Sem lugar para tora")) n++;
                return n;
            }
            Tick(20);
            Assert.AreEqual(1, Warnings(), "one warning, not one per update");

            StockpileOps.Create(_em, new int3(26, Floor, 26), new int2(2, 1));
            Tick();
            Assert.IsFalse(_em.GetComponentData<StorageStatus>(colony).IsFullFor(Item.Log), "a new pile makes room");
        }

        [Test]
        public void StorageStatus_CountsUsedAndCapacity()
        {
            Entity small = StockpileOps.Create(_em, new int3(26, Floor, 26), new int2(2, 1));
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(small), Item.Stone, 30);
            Tick();
            StorageStatus status = _em.GetComponentData<StorageStatus>(Colony.Ensure(_em));
            int bigCapacity = _em.GetBuffer<StockpileSlot>(_pile).Length * Stockpile.SlotCapacity;
            Assert.AreEqual(bigCapacity + 40, status.Capacity, "a 2x1 pile holds 40");
            Assert.AreEqual(30, status.Used);
        }

        [Test]
        public void Stockpile_Filter_RejectsOtherItems()
        {
            Stockpile main = _em.GetComponentData<Stockpile>(_pile);
            main.Allowed = Stockpile.Bit(Item.Bread) | Stockpile.Bit(Item.Apple);
            _em.SetComponentData(_pile, main);
            Entity v = Villager(new int3(30, Floor, 24));
            FeedAndRest(v);
            StockpileOps.Drop(_em, Item.Log, 2, new int3(40, Floor, 28));
            StockpileOps.Drop(_em, Item.Apple, 2, new int3(38, Floor, 28));
            for (int i = 0; i < 400; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(2, InStock(Item.Apple), "food goes in");
            Assert.AreEqual(0, InStock(Item.Log), "a food-only pile refuses logs");
        }

        [Test]
        public void HighPriorityPile_IsRestockedFromLow_AndNothingShuttles()
        {
            // The hall's pile is the big, low one; a small bread-only pile near the oven is high.
            Stockpile main = _em.GetComponentData<Stockpile>(_pile);
            main.Priority = 1;
            _em.SetComponentData(_pile, main);
            Stock(Item.Bread, 6);
            Stock(Item.Log, 4);
            Entity kitchen = StockpileOps.Create(_em, new int3(40, Floor, 26), new int2(2, 1));
            Stockpile k = _em.GetComponentData<Stockpile>(kitchen);
            k.Priority = 3;
            k.Allowed = Stockpile.Bit(Item.Bread);
            _em.SetComponentData(kitchen, k);
            Entity v = Villager(new int3(30, Floor, 24));
            for (int i = 0; i < 800; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(6, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(kitchen), Item.Bread), "the bread went up to the high pile");
            Assert.AreEqual(4, InStock(Item.Log), "logs stay: the kitchen does not take them");

            // Two piles of the same priority: nothing moves between them.
            k.Priority = 1;
            _em.SetComponentData(kitchen, k);
            main.Allowed = 0;
            _em.SetComponentData(_pile, main);
            for (int i = 0; i < 300; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(6, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(kitchen), Item.Bread), "same priority: no shuttling");
        }

        [Test]
        public void ATraveller_BuysFromTheStall_AndTheVillagePaysIn()
        {
            Entity colony = Colony.Ensure(_em);
            if (!_em.HasComponent<ColonyBanner>(colony)) _em.AddComponentData(colony, new ColonyBanner { Cell = new int3(30, Floor, 24) });
            var stallAt = new int3(40, Floor, 26);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.MarketStall, stallAt, 0, out Entity stall, built: true));
            Tick();
            Entity store = Entity.Null;
            using (var q = _em.CreateEntityQuery(typeof(Stockpile)))
            using (var piles = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity p in piles)
                    if (_em.GetComponentData<Stockpile>(p).Container == stall) store = p;
            Assert.AreNotEqual(Entity.Null, store, "the stall has its shelf");
            Assert.IsTrue(_em.GetComponentData<Stockpile>(store).Accepts(Item.Stew), "it takes dishes at first");
            Assert.IsFalse(_em.GetComponentData<Stockpile>(store).Accepts(Item.Stone), "not stone");
            DynamicBuffer<StockpileSlot> shelf = _em.GetBuffer<StockpileSlot>(store);
            StockpileOps.Deposit(shelf, Item.Bread, 4); // a stall's shelf holds one kind of thing
            int coins = _em.GetComponentData<Treasury>(colony).Coins;

            Entity traveller = ColonySetup.SpawnVillager(_em, "Viajante", new int3(30, Floor, 24), Profession.Worker, 4242u, trader: true);
            _em.AddComponentData(traveller, new Traveller { LeaveAt = 1e9, Exit = new int3(30, Floor, 24) });
            for (int i = 0; i < 1500 && _em.GetComponentData<Treasury>(colony).Coins == coins; i++) Tick();
            int paid = Travellers.MostBought * ItemCatalog.Value(Item.Bread);
            Assert.AreEqual(coins + paid, _em.GetComponentData<Treasury>(colony).Coins, "the goods on the stall became coins");
            Assert.AreEqual(4 - Travellers.MostBought, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(store), Item.Bread), "three bought, one left");
        }

        [Test]
        public void TravellersBed_IsLeftAlone_AndOnlyWithItDoTheyStayTheNight()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Bed, new int3(40, Floor, 21), 0, out Entity bed, built: true));
            _em.AddComponentData(bed, new BedOwner { OwnerId = Travellers.BedForTravellers });
            Assert.AreEqual(bed, Travellers.FreeBed(_em), "set aside for travellers");
            Entity v = Villager(new int3(36, Floor, 22));
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Energy = 0.05f;
            n.Food = 1f;
            _em.SetComponentData(v, n);
            for (int i = 0; i < 400; i++)
            {
                Tick();
                VillagerTask t = _em.GetComponentData<VillagerTask>(v);
                Assert.IsFalse(t.Kind == TaskKind.Sleep && t.Entity == bed, $"tick {i}: a villager never takes the travellers' bed");
            }
            Assert.AreEqual(Travellers.BedForTravellers, _em.GetComponentData<BedOwner>(bed).OwnerId, "and it stays theirs");

            // Arriving at noon: with a bed, off tomorrow morning; without, off this evening.
            double noon = WorldTime.DayLength * 10.5;
            double day = WorldTime.DayLength;
            Assert.AreEqual(day * (11 + 8.0 / 24.0), Travellers.LeaveAt(noon, hasBed: true), 1e-6);
            Assert.AreEqual(day * (10 + (WorldTime.NightStarts - 1.0) / 24.0), Travellers.LeaveAt(noon, hasBed: false), 1e-6);
            Assert.Greater(Travellers.ChancePerDay(10f), Travellers.ChancePerDay(0f), "a pretty village sees more travellers");
        }

        [Test]
        public void Chest_StoresLessThanAnOpenCell_AndIsReachedFromTheSide()
        {
            var chestAt = new int3(40, Floor, 26);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Chest, chestAt, 0, out Entity chest, built: true));
            Stockpile main = _em.GetComponentData<Stockpile>(_pile);
            main.Priority = 1; // the chest (normal priority) comes first
            _em.SetComponentData(_pile, main);
            Tick();
            Entity store = Entity.Null;
            using (var q = _em.CreateEntityQuery(typeof(Stockpile)))
            using (var piles = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity p in piles)
                    if (_em.GetComponentData<Stockpile>(p).Container == chest) store = p;
            Assert.AreNotEqual(Entity.Null, store, "a built chest has its storage");
            Assert.AreEqual(16, _em.GetComponentData<Stockpile>(store).PerSlot, "less than an open cell's 20");

            StockpileOps.Drop(_em, Item.Stone, 20, new int3(36, Floor, 28));
            Entity v = Villager(new int3(30, Floor, 24));
            bool stoodIn = false;
            for (int i = 0; i < 1500; i++)
            {
                FeedAndRest(v);
                Tick();
                stoodIn |= _em.GetComponentData<VillagerBody>(v).Feet.Equals(chestAt);
            }
            Assert.AreEqual(16, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(store), Item.Stone), "the chest takes 16");
            Assert.AreEqual(4, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), Item.Stone), "the rest goes to the open pile");
            Assert.IsFalse(stoodIn, "items go in from beside the chest, never standing on it");

            MechanicsApi.Remove(_em, chest);
            Tick();
            int dropped = 0;
            using (var gq = _em.CreateEntityQuery(typeof(GroundItem)))
            using (var ground = gq.ToComponentDataArray<GroundItem>(Unity.Collections.Allocator.Temp))
                foreach (GroundItem g in ground)
                    if (g.Item == Item.Stone && g.Cell.Equals(chestAt)) dropped += g.Count;
            Assert.AreEqual(16, dropped, "taking the chest down leaves what it held on the ground");
        }

        [Test]
        public void Wheelbarrow_CarriesSixLogsInOneTrip_AndGoesBackWhenTheyTakeATrade()
        {
            Stock(Item.Wheelbarrow, 1);
            StockpileOps.Drop(_em, Item.Log, 6, new int3(40, Floor, 28));
            Entity v = Villager(new int3(30, Floor, 24));
            int most = 0;
            for (int i = 0; i < 1500 && InStock(Item.Log) < 6; i++)
            {
                FeedAndRest(v);
                Tick();
                Carrying c = _em.GetComponentData<Carrying>(v);
                if (c.Item == Item.Log) most = math.max(most, c.Count);
            }
            Assert.IsTrue(_em.GetComponentData<HaulGear>(v).Cart, "the hauler took the wheelbarrow");
            Assert.AreEqual(6, InStock(Item.Log));
            Assert.AreEqual(6, most, "six logs in one trip");
            Assert.AreEqual(0, InStock(Item.Wheelbarrow), "one wheelbarrow, one hauler");

            Stock(Item.Axe, 1);
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Woodcutter, Pending = true });
            for (int i = 0; i < 400 && _em.GetComponentData<HaulGear>(v).Cart; i++) { FeedAndRest(v); Tick(); }
            Assert.IsFalse(_em.GetComponentData<HaulGear>(v).Cart, "a woodcutter leaves the wheelbarrow");
        }

        [Test]
        public void WithoutAWheelbarrow_FourLogsATrip()
        {
            StockpileOps.Drop(_em, Item.Log, 6, new int3(40, Floor, 28));
            Entity v = Villager(new int3(30, Floor, 24));
            int most = 0;
            for (int i = 0; i < 1500 && InStock(Item.Log) < 6; i++)
            {
                FeedAndRest(v);
                Tick();
                Carrying c = _em.GetComponentData<Carrying>(v);
                if (c.Item == Item.Log) most = math.max(most, c.Count);
            }
            Assert.AreEqual(6, InStock(Item.Log));
            Assert.AreEqual(4, most);
        }

        [Test]
        public void HungryVillager_CarryingLogs_StoresThemBeforeEating()
        {
            Stock(Item.Bread, 2);
            Entity v = Villager(new int3(36, Floor, 25));
            _em.SetComponentData(v, new Carrying { Item = Item.Log, Count = 3 });
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0.2f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
            for (int i = 0; i < 400 && _em.GetComponentData<VillagerNeeds>(v).Food < 0.5f; i++) Tick();
            Assert.AreEqual(3, InStock(Item.Log), "the logs reached the stockpile");
            using (var q = _em.CreateEntityQuery(typeof(GroundItem)))
                Assert.AreEqual(0, q.CalculateEntityCount(), "nothing left lying about");
            Assert.Greater(_em.GetComponentData<VillagerNeeds>(v).Food, 0.5f, "then they ate");
        }

        [Test]
        public void StarvingVillager_EatsEvenWhileCarrying()
        {
            Stock(Item.Bread, 2);
            Entity v = Villager(new int3(36, Floor, 25));
            _em.SetComponentData(v, new Carrying { Item = Item.Log, Count = 3 });
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
            Tick(2);
            Assert.AreEqual(TaskKind.Eat, _em.GetComponentData<VillagerTask>(v).Kind, "starving: straight to the food");
        }

        [Test]
        public void NeedsPolicy_ChangesWhenTheyStopToEat()
        {
            Stock(Item.Bread, 3);
            Entity v = Villager(new int3(36, Floor, 25));
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0.45f; // above the default (0.35), below the early setting (0.5)
            n.Energy = 1f;
            _em.SetComponentData(v, n);
            Tick(3);
            Assert.AreNotEqual(TaskKind.Eat, _em.GetComponentData<VillagerTask>(v).Kind, "with the default, not hungry enough yet");
            NeedsPolicy.Set(_em, new NeedsPolicy { EatBelow = 0.5f, SleepBelow = VillagerRules.TiredBelow });
            bool ate = false;
            for (int i = 0; i < 60 && !ate; i++) { Tick(); ate = _em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Eat; }
            Assert.IsTrue(ate, "the village eats earlier now");
        }

        [Test]
        public void Miner_FarAway_TakesALunch_AndEatsItThere()
        {
            float before = VillagerRules.LunchDistance;
            VillagerRules.LunchDistance = 10f; // the hall is small: "far" is past ten cells here
            try
            {
                Stock(Item.Bread, 3);
                for (int x = 42; x <= 45; x++)
                for (int y = Floor; y < Floor + 3; y++)
                    VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, 29), BlockIds.Stone);
                Tick();
                Assert.IsTrue(ConstructionApi.SubmitDig(_em, new int3(42, Floor, 29), new int3(45, Floor + 2, 29), out _).Ok);
                Entity miner = Villager(new int3(40, Floor, 26), Profession.Miner);
                VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(miner);
                n.Food = 0.6f; // not quite full
                n.Energy = 1f;
                _em.SetComponentData(miner, n);
                bool tookLunch = false;
                for (int i = 0; i < 1500 && !tookLunch; i++) { Tick(); tookLunch = _em.GetComponentData<Lunch>(miner).Count > 0; }
                Assert.IsTrue(tookLunch, "going back to work far away, a lunch comes along");
                Assert.AreEqual(2, InStock(Item.Bread), "taken out of the stock");

                // Hungry later, at the dig: eaten there, not back at the stockpile.
                for (int i = 0; i < 200 && _em.GetComponentData<VillagerBody>(miner).Feet.x < 36; i++) Tick();
                n = _em.GetComponentData<VillagerNeeds>(miner);
                n.Food = 0.2f;
                _em.SetComponentData(miner, n);
                bool ate = false;
                int farthestBack = int.MaxValue;
                for (int i = 0; i < 300 && !ate; i++)
                {
                    Tick();
                    farthestBack = math.min(farthestBack, _em.GetComponentData<VillagerBody>(miner).Feet.x);
                    ate = _em.GetComponentData<Lunch>(miner).Count == 0;
                }
                Assert.IsTrue(ate, "the lunch was eaten");
                Assert.Greater(_em.GetComponentData<VillagerNeeds>(miner).Food, 0.5f);
                Assert.AreEqual(2, InStock(Item.Bread), "nothing more from the stock");
                Assert.Greater(farthestBack, 30, "no walk back to the stockpile");
            }
            finally { VillagerRules.LunchDistance = before; }
        }

        [Test]
        public void EarlyRiser_IsUpBeforeTheOthers()
        {
            Entity colony = Colony.Ensure(_em);
            WorldTime time = _em.GetComponentData<WorldTime>(colony);
            time.Seconds = (time.Day - 1) * WorldTime.DayLength + WorldTime.DayLength * 23f / 24f; // 23h
            _em.SetComponentData(colony, time);
            Entity early = Villager(new int3(30, Floor, 22));
            Entity common = Villager(new int3(30, Floor, 26));
            Hearth.Village.Villager e = _em.GetComponentData<Hearth.Village.Villager>(early);
            e.Trait = Trait.EarlyRiser;
            _em.SetComponentData(early, e);
            foreach (Entity v in new[] { early, common })
            {
                VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 0.05f; // tired enough to still be short of full rest before dawn
                _em.SetComponentData(v, n);
            }
            int earlyUp = -1, commonUp = -1;
            bool earlySlept = false, commonSlept = false;
            for (int i = 0; i < 1400 && (earlyUp < 0 || commonUp < 0); i++)
            {
                foreach (Entity v in new[] { early, common })
                {
                    VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
                    n.Food = 1f;
                    _em.SetComponentData(v, n);
                }
                Tick();
                bool a = _em.GetComponentData<VillagerBody>(early).Sleeping, b = _em.GetComponentData<VillagerBody>(common).Sleeping;
                earlySlept |= a;
                commonSlept |= b;
                if (earlySlept && !a && earlyUp < 0) earlyUp = i;
                if (commonSlept && !b && commonUp < 0) commonUp = i;
            }
            Assert.IsTrue(earlySlept && commonSlept, "both went to sleep");
            Assert.GreaterOrEqual(earlyUp, 0);
            Assert.IsTrue(commonUp < 0 || earlyUp < commonUp, $"the early riser is up first (tick {earlyUp} vs {commonUp})");
        }

        [Test]
        public void Meals_AreVaried_WhenThereIsAChoice()
        {
            Stock(Item.Bread, 3);
            Stock(Item.Apple, 3);
            Stock(Item.Berries, 3);
            Entity v = Villager(new int3(35, Floor, 25));
            _em.SetComponentData(v, new Tastes()); // no favourites: only the variety counts here
            var eaten = new List<Item>();
            for (int meal = 0; meal < 3; meal++)
            {
                VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
                n.Food = 0.1f;
                n.Energy = 1f;
                _em.SetComponentData(v, n);
                int before = _em.GetBuffer<MealMemory>(v).Length;
                for (int i = 0; i < 400 && _em.GetBuffer<MealMemory>(v).Length == before; i++) Tick();
                DynamicBuffer<MealMemory> memory = _em.GetBuffer<MealMemory>(v);
                Assert.Greater(memory.Length, before, $"meal {meal + 1} eaten");
                eaten.Add(memory[memory.Length - 1].Food);
            }
            CollectionAssert.AllItemsAreUnique(eaten, "three meals, three different foods");
            Assert.IsTrue(Thoughts.Has(_em.GetBuffer<Thought>(v), ThoughtKind.VariedMenu), "a varied menu cheers them up");
        }

        [Test]
        public void ADish_GivesALift_UntilTheyWakeUp()
        {
            Stock(Item.Stew, 1);
            Entity v = Villager(new int3(35, Floor, 25));
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0.1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
            for (int i = 0; i < 400 && _em.GetComponentData<MealBuff>(v).Kind == BuffKind.None; i++) Tick();
            MealBuff buff = _em.GetComponentData<MealBuff>(v);
            double now = _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;
            Assert.AreEqual(BuffKind.Work, buff.Kind, "stew: a lift at work");
            Assert.AreEqual(MealBuff.Bonus, MealBuff.Factor(buff, BuffKind.Work, now), 1e-5f);
            Assert.AreEqual(1f, MealBuff.Factor(buff, BuffKind.Walk, now), "only the one kind");
            Assert.IsTrue(Thoughts.Has(_em.GetBuffer<Thought>(v), ThoughtKind.SavoredAMeal));

            // Off to bed, and up again: the lift is gone.
            n = _em.GetComponentData<VillagerNeeds>(v);
            n.Energy = 0.05f;
            n.Food = 1f;
            _em.SetComponentData(v, n);
            bool slept = false, woke = false;
            for (int i = 0; i < 3000 && !woke; i++)
            {
                Tick();
                bool sleeping = _em.GetComponentData<VillagerBody>(v).Sleeping;
                slept |= sleeping;
                woke = slept && !sleeping;
            }
            Assert.IsTrue(woke, "slept and woke");
            Assert.AreEqual(BuffKind.None, _em.GetComponentData<MealBuff>(v).Kind, "the lift ends with the night's sleep");
        }

        [Test]
        public void Cook_MakesStew_AtTheOven()
        {
            Stock(Item.Grain, 2);
            Stock(Item.Apple, 1);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Oven, new int3(34, Floor, 22), 0, out _));
            Entity cook = Villager(new int3(30, Floor, 24), Profession.Cook);
            int recipe = System.Array.FindIndex(Recipes.All, r => r.Out == Item.Stew);
            Assert.GreaterOrEqual(recipe, 0);
            Entity order = ProductionApi.AddOrder(_em, recipe, OrderMode.Once, 1);
            for (int i = 0; i < 1500 && !_em.GetComponentData<ProductionOrder>(order).Finished; i++) { FeedAndRest(cook); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(order).Finished, _em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
            Tick(100);
            Assert.AreEqual(2, InStock(Item.Stew));
        }

        [Test]
        public void OnlyAnExperiencedMiner_BecomesASmith_WhoForgesBars_AndAnvilWorkWaitsForAnAnvil()
        {
            var beginner = new Hearth.Village.Villager { Profession = Profession.Miner, Experience = 5 };
            var miner = new Hearth.Village.Villager { Profession = Profession.Miner, Experience = 25 };
            Assert.IsNotNull(Professions.Requirement(Profession.Smith, beginner, default, false), "a beginner miner cannot");
            Assert.IsNull(Professions.Requirement(Profession.Smith, miner, default, false), "an experienced one can");
            var kept = new TradeExperience();
            kept.Set(Profession.Miner, 30);
            Assert.IsNull(Professions.Requirement(Profession.Smith, new Hearth.Village.Villager { Profession = Profession.Farmer }, kept, false),
                "mining experience kept from before counts");
            Assert.IsNotNull(Professions.Requirement(Profession.Mason, miner, default, false), "a mason needs a mason's bench");

            // The beginner asks to be a smith and is told why not.
            Stock(Item.Hammer, 1);
            Entity v = Villager(new int3(30, Floor, 24), Profession.Miner);
            FeedAndRest(v);
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Smith, Pending = true });
            Tick(20);
            Assert.AreEqual(Profession.Miner, _em.GetComponentData<Hearth.Village.Villager>(v).Profession, "still a miner");

            // An experienced smith forges iron bars from ore and coal at the forge.
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Forge, new int3(34, Floor, 22), 0, out _, built: true));
            Stock(Item.IronOre, 2);
            Stock(Item.Coal, 1);
            Entity smith = Villager(new int3(32, Floor, 26), Profession.Smith);
            Hearth.Village.Villager s = _em.GetComponentData<Hearth.Village.Villager>(smith);
            s.Experience = 25;
            _em.SetComponentData(smith, s);
            int bar = System.Array.FindIndex(Recipes.All, r => r.Out == Item.IronBar);
            Assert.IsNull(Recipes.Missing(_em, bar), "a smith and a forge: nothing missing");
            Entity order = ProductionApi.AddOrder(_em, bar, OrderMode.Once, 1);
            for (int i = 0; i < 1500 && !_em.GetComponentData<ProductionOrder>(order).Finished; i++) { FeedAndRest(smith); FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(order).Finished, _em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
            Tick(100);
            Assert.AreEqual(1, InStock(Item.IronBar), "an iron bar");
            Assert.AreEqual(0, InStock(Item.IronOre), "the ore went into it");

            int pick = System.Array.FindIndex(Recipes.All, r => r.Out == Item.IronPickaxe);
            Assert.AreEqual("precisa de uma bigorna", Recipes.Missing(_em, pick), "without an anvil the recipe says what it lacks");
            int sword = System.Array.FindIndex(Recipes.All, r => r.Out == Item.Sword);
            Assert.AreEqual("precisa de um ferreiro especialista", Recipes.Missing(_em, sword));
        }

        [Test]
        public void AMiner_TakesUpAnIronPickaxe_AndDigsFaster()
        {
            Stock(Item.IronPickaxe, 1);
            Entity miner = Villager(new int3(30, Floor, 24), Profession.Miner);
            for (int i = 0; i < 400 && !_em.GetComponentData<ToolGrade>(miner).Iron; i++) { FeedAndRest(miner); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ToolGrade>(miner).Iron, "picked up the iron pickaxe");
            Assert.AreEqual(0, InStock(Item.IronPickaxe));
            Assert.Greater(Professions.IronToolSpeed, 1f, "iron works faster than wood");
        }

        [Test]
        public void IdleVillager_TrainsAtTheDummy_UpToExperienced()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.TrainingDummy, new int3(36, Floor, 22), 0, out _, built: true));
            Entity v = Villager(new int3(30, Floor, 24), Profession.Woodcutter);
            Hearth.Village.Villager w = _em.GetComponentData<Hearth.Village.Villager>(v);
            w.Experience = 57;
            _em.SetComponentData(v, w);
            bool trained = false;
            for (int i = 0; i < 3000; i++)
            {
                FeedAndRest(v);
                Tick();
                trained |= _em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Train;
            }
            Assert.IsTrue(trained, "with nothing to do, they practise at the dummy");
            Assert.AreEqual(Training.Cap, _em.GetComponentData<Hearth.Village.Villager>(v).Experience, "practice stops at 59: expert takes real work");
            Assert.AreEqual(PartKind.ApprenticeBench, Training.PieceFor(Profession.Carpenter));
            Assert.AreEqual(PartKind.TrainingDummy, Training.PieceFor(Profession.Miner));
        }

        [Test]
        public void TwoIdleVillagers_ChatTogether_AndEndTogether()
        {
            Entity a = Villager(new int3(30, Floor, 22));
            Entity b = Villager(new int3(32, Floor, 22));
            bool chatting = false, ended = false;
            for (int i = 0; i < 2000 && !ended; i++)
            {
                FeedAndRest(a);
                FeedAndRest(b);
                Tick();
                VillagerTask ta = _em.GetComponentData<VillagerTask>(a), tb = _em.GetComponentData<VillagerTask>(b);
                bool both = ta.Kind == TaskKind.Leisure && tb.Kind == TaskKind.Leisure && ta.Entity == b && tb.Entity == a;
                if (both) chatting = true;
                else if (chatting && ta.Kind != TaskKind.Leisure && tb.Kind != TaskKind.Leisure) ended = true;
            }
            Assert.IsTrue(chatting, "two idle villagers nearby start a chat, each with the other");
            Assert.IsTrue(ended, "and end it together");
            Assert.IsTrue(Thoughts.Has(_em.GetBuffer<Thought>(a), ThoughtKind.HadAChat));
            Assert.IsTrue(Thoughts.Has(_em.GetBuffer<Thought>(b), ThoughtKind.HadAChat));
        }

        [Test]
        public void AtNight_IdleVillagers_SitByTheCampfire()
        {
            Entity colony = Colony.Ensure(_em);
            var banner = new int3(30, Floor, 22);
            _em.AddComponentData(colony, new ColonyBanner { Cell = banner });
            WorldTime time = _em.GetComponentData<WorldTime>(colony);
            time.Seconds = (time.Day - 1) * WorldTime.DayLength + WorldTime.DayLength * 22f / 24f;
            _em.SetComponentData(colony, time);
            Entity v = Villager(new int3(40, Floor, 26));
            float3 fire = VillageSpots.Campfire(banner);
            bool byTheFire = false;
            for (int i = 0; i < 1000 && !byTheFire; i++)
            {
                FeedAndRest(v);
                Tick();
                VillagerTask t = _em.GetComponentData<VillagerTask>(v);
                float d = math.distance(_em.GetComponentData<VillagerBody>(v).Position.xz, fire.xz);
                byTheFire = t.Kind == TaskKind.Leisure && t.Index == Leisure.Campfire && !_em.GetComponentData<PathState>(v).Active && d <= 3f;
            }
            Assert.IsTrue(byTheFire, "after dark, free time is spent close to the campfire");
        }

        [Test]
        public void Tastes_AreFoundOut_AndADislike_OnlyTakesTheTreatAway()
        {
            Stock(Item.Apple, 1); // one apple: eaten at the first meal, so only berries are left after
            Entity v = Villager(new int3(35, Floor, 25));
            _em.SetComponentData(v, new Tastes { LovesFood = Item.Apple, DislikesFood = Item.Berries, LovesThing = PartKind.Lamp });
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0.1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
            for (int i = 0; i < 400 && _em.GetBuffer<MealMemory>(v).Length == 0; i++) Tick();
            Tastes known = _em.GetComponentData<Tastes>(v);
            Assert.AreNotEqual(0, known.Known & Tastes.KnowsFood, "eating the favourite reveals it");
            Assert.IsTrue(Thoughts.Has(_em.GetBuffer<Thought>(v), ThoughtKind.AteFavouriteFood));

            // Only berries left, which they dislike: eaten all the same, with no bad thought.
            Stock(Item.Berries, 2);
            int meals = _em.GetBuffer<MealMemory>(v).Length;
            n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 0.1f;
            _em.SetComponentData(v, n);
            float before = Thoughts.Mood(_em.GetBuffer<Thought>(v));
            for (int i = 0; i < 400 && _em.GetBuffer<MealMemory>(v).Length == meals; i++) Tick();
            Assert.AreEqual(Item.Berries, _em.GetBuffer<MealMemory>(v)[_em.GetBuffer<MealMemory>(v).Length - 1].Food);
            Assert.AreNotEqual(0, _em.GetComponentData<Tastes>(v).Known & Tastes.KnowsDislike, "now they know they do not like it");
            foreach (Thought t in _em.GetBuffer<Thought>(v)) Assert.GreaterOrEqual((int)t.Value, t.Kind is ThoughtKind.Hungry or ThoughtKind.Starving or ThoughtKind.Tired or ThoughtKind.Exhausted or ThoughtKind.Weak ? -100 : 0, $"{t.Kind}: no thought against the food");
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
        public void StoppingBuildingForEveryone_PausesTheSite_AndResumingFinishesIt()
        {
            Stock(Item.Plank, 200);
            Stock(Item.Stone, 100);
            var spec = new RoomSpec
            {
                Corner = new int3(26, Floor, 20),
                Size = new int2(5, 4),
                WallHeight = 3,
                Floor = BlockIds.StoneBrick,
                Wall = BlockIds.Planks,
                Roof = BlockIds.RoofTiles,
                Foundation = BlockIds.StoneBrick,
                RoofStyle = RoofStyle.Flat,
                DoorSide = 0,
                Windows = false,
            };
            WorkRules.SetSuspended(_em, WorkKind.Build, true);
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 0).Ok);
            var team = new[] { Villager(new int3(20, Floor, 24)), Villager(new int3(21, Floor, 24)) };
            Tick(5); // the site ticks off by itself what the ground already matches (air where air goes)
            int before = _em.GetComponentData<ConstructionSite>(site).Remaining;
            for (int tick = 0; tick < 1500; tick++)
            {
                foreach (Entity v in team) FeedAndRest(v);
                Tick();
                foreach (Entity v in team)
                    Assert.AreNotEqual(TaskKind.Build, _em.GetComponentData<VillagerTask>(v).Kind, $"tick {tick}: nobody takes building work");
            }
            Assert.AreEqual(before, _em.GetComponentData<ConstructionSite>(site).Remaining, "nobody builds while building is stopped for everyone");
            foreach (Entity v in team) Assert.IsTrue(_em.GetComponentData<Villager>(v).CanBuild, "each one's own box stays ticked");

            WorkRules.SetSuspended(_em, WorkKind.Build, false);
            for (int tick = 0; tick < 12000 && _em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; tick++)
            {
                foreach (Entity v in team) FeedAndRest(v);
                Tick();
            }
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status, "resumed, the house gets finished");
        }

        [Test]
        public void JobBoxes_FollowTheTrade_AndEachVillagersChoice()
        {
            var miner = new Villager { Profession = Profession.Miner, CanHaul = true, CanBuild = true };
            var worker = new Villager { Profession = Profession.Worker, CanHaul = true, CanBuild = true };
            var rules = new ColonyRules();
            Assert.IsTrue(WorkRules.Allowed(miner, rules, WorkKind.Mine));
            Assert.IsFalse(WorkRules.Allowed(worker, rules, WorkKind.Mine), "only miners mine");
            Assert.IsNotNull(WorkRules.CannotBecause(worker, WorkKind.Mine));
            Assert.IsNotNull(WorkRules.CannotBecause(worker, WorkKind.Trade), "a worker has no trade of their own");
            WorkRules.SetOwn(ref miner, WorkKind.Mine, false);
            Assert.IsFalse(WorkRules.Allowed(miner, rules, WorkKind.Mine), "their own box unticked");
            WorkRules.SetOwn(ref miner, WorkKind.Mine, true);
            rules.Suspended = WorkRules.Bit(WorkKind.Mine);
            Assert.IsFalse(WorkRules.Allowed(miner, rules, WorkKind.Mine), "suspended for everyone");
            Assert.IsTrue(WorkRules.Own(miner, WorkKind.Mine), "without touching their box");
            Assert.AreEqual(0, new Villager().WorkOff, "an old save's villager has every job on");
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
        public void Paths_TakeTheRoad_EvenWhenItIsLonger()
        {
            // A U-shaped road three cells off the straight line: 30% more steps, but quicker.
            for (int x = 20; x <= 40; x++) VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - 1, 23), BlockIds.Road);
            for (int z = 20; z <= 23; z++)
            {
                VoxelWorldBootstrap.RequestEdit(_em, new int3(20, Floor - 1, z), BlockIds.Road);
                VoxelWorldBootstrap.RequestEdit(_em, new int3(40, Floor - 1, z), BlockIds.Road);
            }
            RoadIndex.Mark(_em);
            Tick();
            VoxelReader reader = VoxelReader.Create(_em);
            var path = new List<int3>();
            Nav.Expansions = 0;
            Assert.IsTrue(Nav.FindPath(ref reader, new int3(20, Floor, 20), new List<int3> { new int3(40, Floor, 20) }, path));
            int onRoad = 0;
            foreach (int3 p in path) if (reader.Block(p - new int3(0, 1, 0)) == BlockIds.Road) onRoad++;
            UnityEngine.Debug.Log($"[Road] path of {path.Count} steps, {onRoad} on the road, {Nav.Expansions} expansions");
            Assert.GreaterOrEqual(onRoad, path.Count - 2, "the way goes by the road");
            Assert.Greater(path.Count, 22, "the long way round");
        }

        [Test]
        public void WalkingOnARoad_IsAboutAThirdQuicker()
        {
            for (int x = 18; x <= 42; x++) VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - 1, 22), BlockIds.Road);
            Tick();
            int Walk(int z)
            {
                Entity v = Villager(new int3(20, Floor, z));
                DynamicBuffer<PathStep> steps = _em.GetBuffer<PathStep>(v);
                steps.Clear();
                for (int x = 21; x <= 40; x++) steps.Add(new PathStep { Cell = new int3(x, Floor, z) });
                _em.SetComponentData(v, new PathState { Active = true, Next = 0 });
                int ticks = 0;
                while (_em.GetComponentData<PathState>(v).Active && ticks < 2000) { FeedAndRest(v); Tick(); ticks++; }
                _em.DestroyEntity(v);
                return ticks;
            }
            int road = Walk(22), rock = Walk(28);
            UnityEngine.Debug.Log($"[Road] 20 voxels: {road} ticks on the road, {rock} off it");
            Assert.Less(road, rock * 0.8f, "quicker on the road");
            Assert.Greater(road, rock * 0.6f, "but not a sprint");
        }

        [Test]
        public void AtNight_WorkIsSlowerInTheDark_ButNotByALampPost_OrWithALantern()
        {
            Entity v = Villager(new int3(36, Floor, 26));
            Entity colony = Colony.Ensure(_em);
            void At(double hour) { _em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.DayLength * (3 + hour / 24.0) }); FeedAndRest(v); Tick(); }
            At(12);
            float day = _villagers.WorkSpeedNow(v);
            At(23);
            float dark = _villagers.WorkSpeedNow(v);
            Assert.AreEqual(day * Lighting.DarkFactor, dark, day * 0.03f, "in the dark: 40% slower");

            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.LampPost, new int3(40, Floor, 26), 0, out Entity post));
            At(23);
            Assert.AreEqual(day, _villagers.WorkSpeedNow(v), day * 0.03f, "by a lamp post: as by day");
            _em.DestroyEntity(post);

            // Far from any light, a lantern from the stock: they fetch it at dusk and work on.
            Stock(Item.Lantern, 1);
            At(19);
            for (int i = 0; i < 400 && !_em.GetComponentData<Hearth.Village.Villager>(v).Lantern; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<Hearth.Village.Villager>(v).Lantern, "took the lantern");
            Assert.AreEqual(0, InStock(Item.Lantern));
            At(23);
            Assert.AreEqual(day, _villagers.WorkSpeedNow(v), day * 0.03f, "with a lantern: as by day");
        }

        [Test]
        public void Fisher_CatchesFish_AtALake_AndWithoutWaterSaysSo()
        {
            // No water anywhere: the fisher says so.
            Entity fisher = Villager(new int3(30, Floor, 24), Profession.Fisher);
            for (int i = 0; i < 60; i++) { FeedAndRest(fisher); Tick(); }
            StringAssert.Contains("sem água", _em.GetComponentData<VillagerStatus>(fisher).Text.ToString());

            // A pond dug into the floor (4 x 4, two deep), filled.
            for (int x = 38; x < 42; x++)
            for (int z = 22; z < 26; z++)
            for (int y = Floor - 2; y < Floor; y++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
            for (int x = 38; x < 42; x++)
            for (int z = 22; z < 26; z++)
            for (int y = Floor - 2; y < Floor; y++)
                VoxelWorldBootstrap.RequestWater(_em, new int3(x, y, z), Water.Max);
            Tick(3);
            VoxelReader reader = VoxelReader.Create(_em);
            Assert.AreEqual(Water.Max, reader.Water(new int3(40, Floor - 1, 24)), "the reader sees the water");
            Entity colony = Colony.Ensure(_em);
            for (int i = 0; i < 3000 && InStock(Item.Fish) + GroundFish() < 1; i++) { FeedAndRest(fisher); Tick(); }
            Assert.GreaterOrEqual(InStock(Item.Fish) + GroundFish(), 1, "a fish from the pond");
            Assert.Greater(ItemCatalog.FoodValue(Item.RoastFish), ItemCatalog.FoodValue(Item.Fish), "roast fish feeds better");
        }

        /// <summary>All of an item the village has: in the piles, on the ground, in hands and in lunch bags.</summary>
        int Produced(Item item)
        {
            int n = InStock(item);
            using (var q = _em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Unity.Collections.Allocator.Temp))
                foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
            using (var q = _em.CreateEntityQuery(typeof(Carrying)))
            using (var all = q.ToComponentDataArray<Carrying>(Unity.Collections.Allocator.Temp))
                foreach (Carrying c in all) if (c.Item == item) n += c.Count;
            using (var q = _em.CreateEntityQuery(typeof(Lunch)))
            using (var all = q.ToComponentDataArray<Lunch>(Unity.Collections.Allocator.Temp))
                foreach (Lunch l in all) if (l.Food == item) n += l.Count;
            return n;
        }

        int GroundFish()
        {
            int n = 0;
            using var q = _em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToComponentDataArray<GroundItem>(Unity.Collections.Allocator.Temp);
            foreach (GroundItem g in all) if (g.Item == Item.Fish) n += g.Count;
            return n;
        }

        [Test]
        public void Beehive_FillsByTheFlowers_StopsAtThree_AndAFarmerGathersIt()
        {
            Assert.Greater(Beekeeping.CombsPerDay(14), Beekeeping.CombsPerDay(1) * 5, "a meadow gives far more than desert or snow");
            Assert.AreEqual(0f, Beekeeping.CombsPerDay(0));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Beehive, new int3(40, Floor, 26), 0, out Entity hive));
            for (int d = 0; d < 12; d++) Beekeeping.Day(_em);
            Assert.IsTrue(_em.HasComponent<Hive>(hive));
            Assert.LessOrEqual(_em.GetComponentData<Hive>(hive).Stored, Beekeeping.MaxCombs, "left alone, it stops at the most it holds");
            _em.SetComponentData(hive, new Hive { Stored = 2.5f });
            Entity farmer = Villager(new int3(30, Floor, 24), Profession.Farmer);
            for (int i = 0; i < 2500 && (InStock(Item.Honey) < 2 || InStock(Item.Wax) < 2); i++) { FeedAndRest(farmer); Tick(); }
            Assert.AreEqual(2, InStock(Item.Honey), "two whole combs of honey");
            Assert.AreEqual(2, InStock(Item.Wax), "and their wax");
            Assert.AreEqual(0.5f, _em.GetComponentData<Hive>(hive).Stored, 1e-4f, "the half comb stays");
        }

        [Test]
        public void RainCatchesACold_OnlyOutside_ItSlowsButNeverStops_AndTeaCuresIt()
        {
            float chance = Colds.ChancePerHour;
            Colds.ChancePerHour = 1f;
            try
            {
                // A closed little hut (walls all round and a roof): whoever is inside stays inside.
                for (int x = 39; x <= 43; x++)
                for (int z = 25; z <= 29; z++)
                {
                    bool wall = x == 39 || x == 43 || z == 25 || z == 29;
                    for (int y = Floor; y <= Floor + 4; y++)
                        if (wall || y == Floor + 4) VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Stone);
                }
                Tick();
                Entity outside = Villager(new int3(24, Floor, 20));
                Entity inside = Villager(new int3(41, Floor, 27));
                WeatherSystem.Set(_em, true, 6f);
                for (int i = 0; i < 40; i++) { FeedAndRest(outside); FeedAndRest(inside); Tick(); }
                Assert.IsTrue(_em.HasComponent<Illness>(outside), "out in the rain: a cold");
                Assert.IsFalse(_em.HasComponent<Illness>(inside), "under the roof: well");
                WeatherSystem.Set(_em, false, 12f);
                Tick();
                Assert.Less(_villagers.WorkSpeedNow(outside), _villagers.WorkSpeedNow(inside) * 0.9f, "slower at work");
                Assert.Greater(_villagers.WorkSpeedNow(outside), 0f, "but still working");

                Stock(Item.HerbalTea, 1);
                for (int i = 0; i < 600 && _em.HasComponent<Illness>(outside); i++) { FeedAndRest(outside); FeedAndRest(inside); Tick(); }
                Assert.IsFalse(_em.HasComponent<Illness>(outside), "the tea cured it before the days did");
                Assert.AreEqual(0, InStock(Item.HerbalTea));
            }
            finally { Colds.ChancePerHour = chance; }
        }

        [Test]
        public void TheSick_SleepInTheInfirmary_AndTheHealthyNever()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Bed, new int3(20, Floor, 26), 0, out Entity common));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Bed, new int3(30, Floor, 26), 0, out Entity care));
            Colds.SetInfirmary(_em, care, true);
            Entity colony = Colony.Ensure(_em);
            _em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.DayLength * (2 + 23.0 / 24.0) });
            Entity sick = Villager(new int3(26, Floor, 22));
            Entity well = Villager(new int3(28, Floor, 22));
            _em.AddComponentData(sick, new Illness { Severity = 0.5f, Until = 1e9 });
            foreach (Entity v in new[] { sick, well })
            {
                VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
                n.Energy = 0.1f; n.Food = 1f;
                _em.SetComponentData(v, n);
            }
            Entity BedOf(Entity v) => _em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Sleep ? _em.GetComponentData<VillagerTask>(v).Entity : Entity.Null;
            for (int i = 0; i < 60 && (BedOf(sick) == Entity.Null || BedOf(well) == Entity.Null); i++) Tick();
            Assert.AreEqual(care, BedOf(sick), "the sick one goes to the infirmary");
            Assert.AreEqual(common, BedOf(well), "the healthy one to the common bed");

            // A healthy villager with only the infirmary free sleeps on the floor.
            Entity another = Villager(new int3(24, Floor, 22));
            VillagerNeeds tired = _em.GetComponentData<VillagerNeeds>(another);
            tired.Energy = 0.1f;
            _em.SetComponentData(another, tired);
            for (int i = 0; i < 30 && _em.GetComponentData<VillagerTask>(another).Kind != TaskKind.Sleep; i++) Tick();
            Assert.AreEqual(TaskKind.Sleep, _em.GetComponentData<VillagerTask>(another).Kind);
            Assert.AreNotEqual(care, _em.GetComponentData<VillagerTask>(another).Entity, "never the infirmary bed");
        }

        [Test]
        public void APet_FollowsItsOwner_NeverIntoThem_AndCheersThemAtRest()
        {
            Entity owner = Villager(new int3(30, Floor, 24));
            Entity colony = Colony.Ensure(_em);
            Hearth.Village.Villager v = _em.GetComponentData<Hearth.Village.Villager>(owner);
            // Rabbits in this region to take in.
            int2 region = Regions.Of(new int2(30, 24));
            Fauna.Set(_em, colony, new FaunaPopulation { Region = region, Rabbits = 3 });
            Entity pet = Pets.Adopt(_em, owner, out string why);
            Assert.AreNotEqual(Entity.Null, pet, why);
            Assert.AreEqual(Entity.Null, Pets.Adopt(_em, owner, out why), "one pet each");
            Assert.AreEqual(2, Fauna.Get(_em, colony, region).Rabbits, "a rabbit less in the wild");
            var pets = _world.CreateSystemManaged<PetSystem>();
            int close = 0;
            for (int i = 0; i < 400; i++)
            {
                FeedAndRest(owner);
                Tick();
                pets.Update();
                float3 a = _em.GetComponentData<Pet>(pet).Position, b = _em.GetComponentData<VillagerBody>(owner).Position;
                float gap = math.distance(a.xz, b.xz);
                Assert.Greater(gap, 0.6f, $"tick {i}: never inside its owner");
                if (gap < 4f) close++;
            }
            Assert.Greater(close, 300, "it keeps close by");
        }

        [Test]
        public void TheTrapper_LetsCatchesGo_ByDefault_AndBringsPetsWhenAsked()
        {
            Assert.AreEqual(CatchPolicy.Release, TrapperRules.Of(_em), "by default nobody is harmed");
            Entity a = Villager(new int3(30, Floor, 24));
            Entity b = Villager(new int3(32, Floor, 24));
            TrapperRules.Set(_em, CatchPolicy.Pet);
            Assert.AreEqual(CatchPolicy.Pet, TrapperRules.Of(_em));
            Assert.AreNotEqual(Entity.Null, Pets.GiveCaught(_em, new float3(31, Floor, 25)));
            Assert.AreNotEqual(Entity.Null, Pets.GiveCaught(_em, new float3(31, Floor, 25)));
            Assert.AreEqual(Entity.Null, Pets.GiveCaught(_em, new float3(31, Floor, 25)), "everyone has one: no third pet");
            Assert.AreNotEqual(Entity.Null, Pets.PetOf(_em, _em.GetComponentData<Hearth.Village.Villager>(a).Id));
            Assert.AreNotEqual(Entity.Null, Pets.PetOf(_em, _em.GetComponentData<Hearth.Village.Villager>(b).Id));
        }

        [Test]
        public void AFence_StopsTheWay_AndItsGateLetsVillagersThrough()
        {
            // A fence right across the hall (z 16..31 at x = 32), with a gate at z = 24.
            for (int z = 16; z <= 31; z++)
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, z == 24 ? PartKind.Gate : PartKind.Fence, new int3(32, Floor, z), 2, out _));
            VoxelReader reader = VoxelReader.Create(_em);
            var path = new List<int3>();
            Assert.IsTrue(Nav.FindPath(ref reader, new int3(26, Floor, 20), new List<int3> { new int3(38, Floor, 20) }, path), "through the gate");
            bool viaGate = false;
            foreach (int3 p in path)
            {
                if (p.x == 32) Assert.AreEqual(24, p.z, "the only way over the fence line is the gate");
                viaGate |= p.Equals(new int3(32, Floor, 24));
            }
            Assert.IsTrue(viaGate);
        }

        [Test]
        public void AHappyCouple_GetsAChild_WhoNeverWorks_AndGrowsUpKeepingTheirTrait()
        {
            Entity a = Villager(new int3(30, Floor, 24));
            Entity b = Villager(new int3(32, Floor, 24));
            Entity sad = Villager(new int3(34, Floor, 24));
            void Mood(Entity v, float m) { VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v); n.Mood = m; _em.SetComponentData(v, n); }
            Mood(a, 0.9f); Mood(b, 0.9f); Mood(sad, 0.4f);
            Families.Day(_em, 1);
            Assert.IsTrue(_em.HasComponent<Family>(a) && _em.HasComponent<Family>(b), "two happy villagers make a family");
            Assert.IsFalse(_em.HasComponent<Family>(sad));
            Entity child = Entity.Null;
            for (uint d = 2; d < 6 && child == Entity.Null; d++)
            {
                Mood(a, 0.9f); Mood(b, 0.9f);
                child = Families.Day(_em, d);
            }
            Assert.AreNotEqual(Entity.Null, child, "three happy days: a child");
            Assert.IsTrue(_em.HasComponent<Child>(child));

            // Unhappy days break the run: no child.
            Mood(a, 0.5f);
            for (uint d = 10; d < 14; d++) Assert.AreEqual(Entity.Null, Families.Day(_em, d));

            // A child never takes work, even with a building site waiting.
            Stock(Item.Plank, 50);
            Stock(Item.Stone, 50);
            ConstructionApi.SubmitRoom(_em, RoomSpec.Cottage(new int3(36, Floor, 20)), out _);
            for (int i = 0; i < 300; i++)
            {
                FeedAndRest(child);
                Tick();
                TaskKind k = _em.GetComponentData<VillagerTask>(child).Kind;
                Assert.IsFalse(k is TaskKind.Build or TaskKind.Haul or TaskKind.Mine or TaskKind.Chop, $"a child at {k}");
            }
            Trait trait = _em.GetComponentData<Hearth.Village.Villager>(child).Trait;
            for (uint d = 20; d < 32; d++) Families.Day(_em, d);
            Assert.IsFalse(_em.HasComponent<Child>(child), "grown up");
            Assert.AreEqual(trait, _em.GetComponentData<Hearth.Village.Villager>(child).Trait, "and still themselves");
        }

        [Test]
        public void MarkedMushrooms_ArePicked_AndBecomeFood()
        {
            var clump = new int3(40, Floor, 26);
            VoxelWorldBootstrap.RequestEdit(_em, clump, BlockIds.Mushroom);
            Tick();
            _em.GetBuffer<HarvestOrder>(Colony.Ensure(_em)).Add(new HarvestOrder { Kind = HarvestKind.Bush, Voxel = clump });
            Entity v = Villager(new int3(30, Floor, 24));
            for (int i = 0; i < 600 && InStock(Item.Mushroom) < 3; i++)
            {
                FeedAndRest(v);
                Tick();
            }
            Assert.AreEqual(BlockIds.Air, Block(clump));
            Assert.AreEqual(3, InStock(Item.Mushroom));
            Assert.IsTrue(ItemCatalog.IsFood(Item.Mushroom), "and they can be eaten");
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
        public void PausedOrder_IsNotWorked_AndGoesOnWhenResumed()
        {
            Stock(Item.Log, 3);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(34, Floor, 22), 0, out _));
            Entity v = Villager(new int3(30, Floor, 24), Profession.Carpenter);
            Entity order = ProductionApi.AddOrder(_em, 0, OrderMode.Once, 2); // planks
            ProductionApi.SetPaused(_em, order, true);
            for (int i = 0; i < 300; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(0, _em.GetComponentData<ProductionOrder>(order).Made, "a paused order is not worked");
            Assert.AreEqual("pausado", _em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
            ProductionApi.SetPaused(_em, order, false);
            for (int i = 0; i < 1200 && !_em.GetComponentData<ProductionOrder>(order).Finished; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(order).Finished, "and it goes on when resumed");
        }

        [Test]
        public void MovingAJob_ToTheFrontOfTheQueue_MakesItNext()
        {
            Entity v = Villager(new int3(30, Floor, 24), Profession.Carpenter);
            DynamicBuffer<QueuedCraft> queue = _em.GetBuffer<QueuedCraft>(v);
            for (int r = 0; r < 3; r++) queue.Add(new QueuedCraft { Recipe = r });
            Assert.IsTrue(ProductionApi.MoveInQueue(queue, 2, 0));
            CollectionAssert.AreEqual(new[] { 2, 0, 1 }, new[] { queue[0].Recipe, queue[1].Recipe, queue[2].Recipe });
            Assert.IsFalse(ProductionApi.MoveInQueue(queue, 0, 3), "no place past the end");
        }

        [Test]
        public void UrgentOrder_GoesAheadOfTheQueue()
        {
            Stock(Item.Log, 2);
            Stock(Item.Plank, 20);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(34, Floor, 22), 0, out _));
            Entity v = Villager(new int3(30, Floor, 24), Profession.Carpenter);
            Entity chairs = ProductionApi.AddOrder(_em, 9, OrderMode.Once, 5);
            for (int i = 0; i < 1500 && _em.GetComponentData<ProductionOrder>(chairs).Made < 1; i++) { FeedAndRest(v); Tick(); }
            int madeBefore = _em.GetComponentData<ProductionOrder>(chairs).Made;
            Assert.GreaterOrEqual(madeBefore, 1);
            Entity planks = ProductionApi.AddOrder(_em, 0, OrderMode.Once, 1);
            ProductionApi.SetUrgent(_em, planks, true);
            for (int i = 0; i < 1500 && !_em.GetComponentData<ProductionOrder>(planks).Finished; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(planks).Finished, "the urgent order is done");
            Assert.LessOrEqual(_em.GetComponentData<ProductionOrder>(chairs).Made, madeBefore + 1,
                "at most the chair in hand finished first: the urgent job went to the front");
            for (int i = 0; i < 3000 && !_em.GetComponentData<ProductionOrder>(chairs).Finished; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(chairs).Finished, "and the chairs carry on afterwards");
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
        public void SwitchingTrade_KeepsTheExperience_AndRetiredEldersLiftTheirTrade()
        {
            Stock(Item.Hoe, 1);
            Stock(Item.Axe, 1);
            Entity v = Villager(new int3(30, Floor, 24), Profession.Woodcutter);
            Hearth.Village.Villager w = _em.GetComponentData<Hearth.Village.Villager>(v);
            w.Experience = 30;
            _em.SetComponentData(v, w);
            FeedAndRest(v);
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Farmer, Pending = true });
            for (int i = 0; i < 300 && _em.GetComponentData<Hearth.Village.Villager>(v).Profession != Profession.Farmer; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Farmer, _em.GetComponentData<Hearth.Village.Villager>(v).Profession);
            Assert.AreEqual(0, _em.GetComponentData<Hearth.Village.Villager>(v).Experience, "new to farming");
            Assert.AreEqual(30, _em.GetComponentData<TradeExperience>(v).Get(Profession.Woodcutter), "the woodcutting is kept");

            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Woodcutter, Pending = true });
            for (int i = 0; i < 600 && _em.GetComponentData<Hearth.Village.Villager>(v).Profession != Profession.Woodcutter; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Woodcutter, _em.GetComponentData<Hearth.Village.Villager>(v).Profession);
            Assert.AreEqual(30, _em.GetComponentData<Hearth.Village.Villager>(v).Experience, "back to woodcutting with 30, as before");

            Assert.AreEqual(1.10f, Retirement.Bonus(2), 1e-5f, "two retired carpenters: the active one works x1.10");
            Assert.AreEqual(1.30f, Retirement.Bonus(9), 1e-5f, "never more than +30%");
            var expert = new Hearth.Village.Villager { Profession = Profession.Carpenter, Experience = 70 };
            var beginner = new Hearth.Village.Villager { Profession = Profession.Carpenter, Experience = 10 };
            Assert.IsTrue(Retirement.CanRetire(expert));
            Assert.IsFalse(Retirement.CanRetire(beginner), "only a specialist retires");

            // A retired villager takes no work: they rest.
            expert.Retired = true;
            Entity elder = Villager(new int3(32, Floor, 24), Profession.Carpenter);
            Hearth.Village.Villager e = _em.GetComponentData<Hearth.Village.Villager>(elder);
            e.Retired = true;
            _em.SetComponentData(elder, e);
            StockpileOps.Drop(_em, Item.Log, 3, new int3(36, Floor, 28));
            for (int i = 0; i < 300; i++)
            {
                FeedAndRest(elder);
                Tick();
                TaskKind k = _em.GetComponentData<VillagerTask>(elder).Kind;
                Assert.IsTrue(k is TaskKind.None or TaskKind.Wander or TaskKind.Leisure or TaskKind.Eat or TaskKind.Sleep, $"tick {i}: a retired villager only rests ({k})");
            }
        }

        [Test]
        public void AFinishedHouse_GetsANewWindow_AndAClosedDoor()
        {
            Stock(Item.Plank, 300);
            Stock(Item.Stone, 150);
            var spec = RoomSpec.Cottage(new int3(26, Floor, 20));
            spec.Size = new int2(7, 7);
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 4).Ok);
            for (int tick = 0; tick < 6000 && _em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; tick++)
                Tick();
            Tick(2);
            RoomSpec house = _em.GetComponentData<BuildingSpec>(site).Room;
            int Parts(PartKind kind)
            {
                int n = 0;
                using var q = _em.CreateEntityQuery(typeof(MechanicalPart));
                using var all = q.ToComponentDataArray<MechanicalPart>(Unity.Collections.Allocator.Temp);
                foreach (MechanicalPart p in all) if (p.Kind == kind) n++;
                return n;
            }
            int windows = Parts(PartKind.Window);

            // A second window in the +z wall, beside the one it has in the middle.
            int3 wall = new int3(house.Corner.x + 1, house.Corner.y + 2, house.Corner.z + house.Size.y - 1);
            Assert.IsTrue(ConstructionApi.TryBuildingAt(_em, wall, out RoomSpec found));
            Assert.AreEqual(house.Corner, found.Corner);
            Assert.IsFalse(ConstructionApi.SubmitOpening(_em, house, new int3(house.Corner.x, house.Corner.y + 2, house.Corner.z), false, out _).Ok, "not in a corner");
            Assert.IsTrue(ConstructionApi.SubmitOpening(_em, house, wall, false, out Entity opening).Ok);
            Entity v = Villager(new int3(36, Floor, 26));
            for (int tick = 0; tick < 3000 && _em.Exists(opening) && _em.GetComponentData<ConstructionSite>(opening).Status != SiteStatus.Complete; tick++) { FeedAndRest(v); Tick(); }
            Tick(2);
            Assert.AreEqual(BlockIds.Air, Block(wall), "the wall is opened");
            Assert.AreEqual(windows + 1, Parts(PartKind.Window), "and a window fitted");

            // The door closed up with the house's own wall.
            Entity door = MechanicsApi.PartAt(_em, new int3(house.Corner.x + house.Size.x / 2, house.Corner.y + 1, house.Corner.z));
            Assert.AreNotEqual(Entity.Null, door);
            Assert.AreEqual(PartKind.Door, _em.GetComponentData<MechanicalPart>(door).Kind);
            Assert.IsTrue(ConstructionApi.SubmitCloseOpening(_em, door, house.Wall, out Entity closing).Ok);
            Assert.AreEqual(0, Parts(PartKind.Door), "the door is gone");
            for (int tick = 0; tick < 3000 && _em.GetComponentData<ConstructionSite>(closing).Status != SiteStatus.Complete; tick++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(house.Wall, Block(new int3(house.Corner.x + house.Size.x / 2, house.Corner.y + 1, house.Corner.z)), "and the wall filled in");
        }

        [Test]
        public void Storm_SendsVillagersUnderARoof_ButAShowerDoesNot()
        {
            // A little stone roof in the open hall (open to the sky everywhere else).
            for (int x = 40; x <= 42; x++)
            for (int z = 26; z <= 28; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor + 4, z), BlockIds.Stone);
            Tick();
            Entity v = Villager(new int3(24, Floor, 20));
            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsFalse(Nav.IsSheltered(ref reader, new int3(24, Floor, 20)));
            Assert.IsTrue(Nav.IsSheltered(ref reader, new int3(41, Floor, 27)));

            WeatherSystem.Set(_em, true, 6f, heavy: false);
            for (int i = 0; i < 200; i++) { FeedAndRest(v); Tick(); }
            Assert.AreNotEqual(TaskKind.Shelter, _em.GetComponentData<VillagerTask>(v).Kind, "a shower: they carry on");

            WeatherSystem.Set(_em, true, 6f, heavy: true);
            bool under = false;
            for (int i = 0; i < 1500 && !under; i++)
            {
                FeedAndRest(v);
                Tick();
                reader = VoxelReader.Create(_em);
                under = Nav.IsSheltered(ref reader, _em.GetComponentData<VillagerBody>(v).Feet);
            }
            Assert.IsTrue(under, "a storm: they run under the roof");
            for (int i = 0; i < 100; i++) { FeedAndRest(v); Tick(); }
            reader = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.IsSheltered(ref reader, _em.GetComponentData<VillagerBody>(v).Feet), "and wait there");

            WeatherSystem.Set(_em, false, 12f);
            for (int i = 0; i < 20; i++) { FeedAndRest(v); Tick(); }
            Assert.AreNotEqual(TaskKind.Shelter, _em.GetComponentData<VillagerTask>(v).Kind, "the storm passes: back to work");
        }

        [Test]
        public void Crops_GrowFasterInTheRain_AndSlowerInADrySpell()
        {
            const float Hour = WorldTime.DayLength / 24f;
            var w = new Weather { Raining = true };
            Assert.AreEqual(1.5f, WeatherSystem.GrowthFactor(w, 100 * Hour));
            w = new Weather { Raining = false, LastRainEnd = 100 * Hour };
            Assert.AreEqual(1.5f, WeatherSystem.GrowthFactor(w, 104 * Hour), "the ground is still wet");
            Assert.AreEqual(1f, WeatherSystem.GrowthFactor(w, 120 * Hour));
            Assert.AreEqual(0.7f, WeatherSystem.GrowthFactor(w, 100 * Hour + 3.5 * WorldTime.DayLength), "three dry days");
            Assert.AreEqual(1f, WeatherSystem.GrowthFactor(default, 9999), "before any rain: as usual");

            // In the game: one field in the rain, measured against the dry.
            Entity field = _em.CreateEntity(typeof(Field), typeof(FieldCell));
            _em.SetComponentData(field, new Field { Min = new int3(36, Floor - 1, 22), Size = new int2(1, 1) });
            _em.GetBuffer<FieldCell>(field).Add(new FieldCell { Stage = CropStage.Growing });
            Villager(new int3(20, Floor, 20));
            WeatherSystem.Set(_em, false, 12f);
            Tick(50);
            float dry = _em.GetBuffer<FieldCell>(field)[0].Growth;
            WeatherSystem.Set(_em, true, 12f);
            Tick(50);
            float wet = _em.GetBuffer<FieldCell>(field)[0].Growth - dry;
            Assert.Greater(wet, dry * 1.3f, "rain makes it grow faster");
        }

        [Test]
        public void ACarrotField_GivesCarrots_AndAFallowFieldIsLeftAlone()
        {
            for (int x = 36; x < 39; x++)
            for (int z = 22; z < 24; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - 1, z), BlockIds.Dirt);
            Tick();
            Entity carrots = _em.CreateEntity(typeof(Field), typeof(FieldCell));
            _em.SetComponentData(carrots, new Field { Min = new int3(36, Floor - 1, 22), Size = new int2(3, 1), Crop = Crop.Carrot });
            Entity resting = _em.CreateEntity(typeof(Field), typeof(FieldCell));
            _em.SetComponentData(resting, new Field { Min = new int3(36, Floor - 1, 23), Size = new int2(3, 1), Crop = Crop.Fallow });
            for (int i = 0; i < 3; i++) { _em.GetBuffer<FieldCell>(carrots).Add(default); _em.GetBuffer<FieldCell>(resting).Add(default); }
            Entity v = Villager(new int3(30, Floor, 24), Profession.Farmer);
            for (int i = 0; i < 800; i++)
            {
                FeedAndRest(v);
                Tick();
                DynamicBuffer<FieldCell> grow = _em.GetBuffer<FieldCell>(carrots);
                for (int c = 0; c < grow.Length; c++)
                    if (grow[c].Stage == CropStage.Growing) grow[c] = new FieldCell { Stage = CropStage.Growing, Growth = 1f }; // skip the growing days
                if (Produced(Item.Carrot) >= 6) break;
            }
            Assert.GreaterOrEqual(Produced(Item.Carrot), 6, "three cells, two carrots each (carrots are food: some may be in a lunch bag)");
            Assert.AreEqual(0, InStock(Item.Grain), "and no wheat");
            foreach (FieldCell c in _em.GetBuffer<FieldCell>(resting))
                Assert.AreEqual(CropStage.Untilled, c.Stage, "the fallow field is left to rest");
        }

        [Test]
        public void Crops_GrowFastestInTheirSeason_AndNotAtAllInWinter()
        {
            Assert.Greater(Crops.Speed(Crop.Pumpkin, Season.Summer), Crops.Speed(Crop.Pumpkin, Season.Spring) * 1.4f, "pumpkins like summer");
            Assert.Greater(Crops.Speed(Crop.Carrot, Season.Autumn), Crops.Speed(Crop.Carrot, Season.Summer), "carrots like autumn");
            Assert.AreEqual(0f, Crops.Speed(Crop.Wheat, Season.Winter));
            Assert.AreEqual(0f, Crops.Speed(Crop.Fallow, Season.Spring));
            for (int c = 0; c < Crops.Count - 1; c++)
            {
                Item yield = Crops.Yield((Crop)c, out int count);
                Assert.Greater(count, 0);
                Assert.AreNotEqual("?", ItemCatalog.Name(yield), $"{(Crop)c} gives a known item");
            }
        }

        [Test]
        public void AnExperiencedFarmer_PlantsASapling_ThatGrowsIntoATree()
        {
            Entity colony = Colony.Ensure(_em);
            var spot = new int3(40, Floor, 26);
            _em.AddBuffer<TreePlantOrder>(colony).Add(new TreePlantOrder { Spot = spot });
            Stock(Item.Sapling, 1);
            Entity novice = Villager(new int3(30, Floor, 24), Profession.Farmer);
            for (int i = 0; i < 200; i++) { FeedAndRest(novice); Tick(); }
            Assert.IsFalse(_em.HasBuffer<PlantedTree>(colony) && _em.GetBuffer<PlantedTree>(colony).Length > 0, "a beginner does not plant trees");

            Hearth.Village.Villager skilled = _em.GetComponentData<Hearth.Village.Villager>(novice);
            skilled.Experience = 25;
            _em.SetComponentData(novice, skilled);
            for (int i = 0; i < 800 && !(_em.HasBuffer<PlantedTree>(colony) && _em.GetBuffer<PlantedTree>(colony).Length > 0); i++) { FeedAndRest(novice); Tick(); }
            Assert.AreEqual(1, _em.GetBuffer<PlantedTree>(colony).Length, "the experienced farmer planted it");
            Assert.AreEqual(-1, _em.GetBuffer<PlantedTree>(colony)[0].Stage, "a sapling first");
            Assert.AreEqual(0, InStock(Item.Sapling));
            Assert.AreEqual(0, _em.GetBuffer<TreePlantOrder>(colony).Length, "the order is done");

            // The days go by: small, then medium.
            Entity worldState;
            using (var q = _em.CreateEntityQuery(typeof(VoxelWorldState))) worldState = q.GetSingletonEntity();
            VoxelReader reader = VoxelReader.Create(_em);
            Saplings.Grow(_em, colony, WorldTime.DayLength * 2.1f, Season.Spring, _em.GetBuffer<VoxelEditRequest>(worldState), ref reader);
            Tick();
            Assert.AreEqual((int)TreeSize.Small, _em.GetBuffer<PlantedTree>(colony)[0].Stage);
            Assert.AreEqual(BlockIds.Log, Block(spot), "a small tree stands there");
            reader = VoxelReader.Create(_em);
            Saplings.Grow(_em, colony, WorldTime.DayLength * 3f, Season.Spring, _em.GetBuffer<VoxelEditRequest>(worldState), ref reader);
            Tick();
            Assert.AreEqual((int)TreeSize.Medium, _em.GetBuffer<PlantedTree>(colony)[0].Stage, "then a medium one");
            Assert.AreEqual(BlockIds.Log, Block(spot));
            reader = VoxelReader.Create(_em);
            Saplings.Grow(_em, colony, WorldTime.DayLength * 9f, Season.Winter, _em.GetBuffer<VoxelEditRequest>(worldState), ref reader);
            Assert.AreEqual((int)TreeSize.Medium, _em.GetBuffer<PlantedTree>(colony)[0].Stage, "nothing grows in winter");

            // Felled, it gives its logs (and the village forgets it).
            _em.GetBuffer<HarvestOrder>(colony).Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = spot });
            Entity cutter = Villager(new int3(30, Floor, 22), Profession.Woodcutter);
            for (int i = 0; i < 800 && Block(spot) == BlockIds.Log; i++) { FeedAndRest(cutter); FeedAndRest(novice); Tick(); }
            Assert.AreNotEqual(BlockIds.Log, Block(spot), "felled");
            for (int i = 0; i < 800 && InStock(Item.Log) < 5; i++) { FeedAndRest(cutter); FeedAndRest(novice); Tick(); }
            Assert.GreaterOrEqual(InStock(Item.Log), 5, "a medium tree's logs");
            Assert.AreEqual(0, _em.GetBuffer<PlantedTree>(colony).Length);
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
