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

        [Test]
        public void PriorityArea_SwitchesFromNearHaulAndReleasesReservation()
        {
            Entity v = Villager(new int3(26, Floor, 24));
            FeedAndRest(v);
            Entity near = _em.CreateEntity(typeof(GroundItem));
            Entity far = _em.CreateEntity(typeof(GroundItem));
            _em.SetComponentData(near, new GroundItem { ReservedBy = v, Cell = new int3(30, Floor, 24), Item = Item.Log, Count = 1 });
            _em.SetComponentData(far, new GroundItem { Cell = new int3(40, Floor, 24), Item = Item.Log, Count = 1 });
            _em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Haul, Entity = near });
            Assert.AreEqual(1, WorkPriority.CollectArea(_em, new int2(38,22), new int2(42,26)));
            Tick();
            Assert.AreEqual(Entity.Null, _em.GetComponentData<GroundItem>(near).ReservedBy);
            Assert.AreEqual(far, _em.GetComponentData<VillagerTask>(v).Entity);
        }

        [Test]
        public void DirectOrder_WalksToSelectedCellAndReleasesHaul()
        {
            var start = new int3(22, Floor, 22);
            var target = new int3(30, Floor, 22);
            Entity v = Villager(start);
            FeedAndRest(v);
            Entity item = _em.CreateEntity(typeof(GroundItem));
            _em.SetComponentData(item, new GroundItem { ReservedBy = v, Cell = start, Item = Item.Log, Count = 1 });
            _em.SetComponentData(v, new VillagerTask { Kind = TaskKind.Haul, Entity = item });
            Assert.IsTrue(_villagers.OrderMove(v, target));
            Tick();
            Assert.AreEqual(Entity.Null, _em.GetComponentData<GroundItem>(item).ReservedBy);
            Assert.AreEqual(TaskKind.MoveOrder, _em.GetComponentData<VillagerTask>(v).Kind);
            for (int i = 0; i < 100 && !_em.GetComponentData<VillagerBody>(v).Feet.Equals(target); i++) Tick();
            Assert.AreEqual(target, _em.GetComponentData<VillagerBody>(v).Feet);
        }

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
        public void Ladder_WorkerRemovesOnlyTheConnectedColumn()
        {
            var bottom = new int3(29, Floor, 22);
            var up = new int3(0, 1, 0);
            for (int i = 0; i < 3; i++) VoxelWorldBootstrap.RequestEdit(_em, bottom + i * up, BlockIds.Ladder);
            VoxelWorldBootstrap.RequestEdit(_em, bottom + 3 * up, BlockIds.Stone);
            Tick();
            var v = Villager(bottom + new int3(2, 0, 0));
            FeedAndRest(v);
            Assert.IsTrue(ConstructionApi.RemoveLadder(_em, bottom + up, out var site).Ok);
            Assert.AreEqual(3, _em.GetBuffer<BuildTask>(site).Length);
            Tick(300);
            for (int i = 0; i < 3; i++) Assert.AreEqual(BlockIds.Air, Block(bottom + i * up));
            Assert.AreEqual(BlockIds.Stone, Block(bottom + 3 * up));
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
        public void OrganizeStacks_PreservesHolesSpoilageAndCost()
        {
            var slots = _em.GetBuffer<StockpileSlot>(_pile);
            slots[0] = new StockpileSlot { Item = Item.Bread, Count = 2, Spoil = 0.75f, UnitCost = 5 };
            slots[1] = StockpileSlot.NoCell;
            slots[2] = new StockpileSlot { Item = Item.Log, Count = 4 };
            slots[4] = new StockpileSlot { Item = Item.Bread, Count = 2, Spoil = 0.25f, UnitCost = 3 };
            StockpileOps.Organize(slots, 5);
            Assert.IsTrue(slots[1].Outside);
            Assert.AreEqual(4, InStock(Item.Log));
            Assert.AreEqual(4, InStock(Item.Bread));
            var bread = slots[0].Item == Item.Bread ? slots[0] : slots[2];
            Assert.AreEqual(4, bread.Count);
            Assert.AreEqual(4, bread.UnitCost);
            Assert.AreEqual(0.5f, bread.Spoil);
            Assert.AreEqual(5, ItemCatalog.CarryLimit(Item.Log));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MixedHaul_ThreeStacksArriveOnceEvenAfterInterruption(bool interrupt)
        {
            var at = new int3(39, Floor, 25);
            var v = Villager(at);
            FeedAndRest(v);
            foreach (var kind in new[] { Item.Log, Item.Stone, Item.Coal })
                StockpileOps.Drop(_em, kind, 5, at);
            for (int i = 0; i < 100 && _em.GetBuffer<ExtraLoad>(v).Length == 0; i++) Tick();
            Assert.AreEqual(2, _em.GetBuffer<ExtraLoad>(v).Length);
            Assert.AreEqual(5, _em.GetComponentData<Carrying>(v).Count);
            if (interrupt)
            {
                Assert.IsTrue(_villagers.OrderMove(v, at + new int3(3, 0, 0)));
                Tick();
                Assert.AreEqual(0, _em.GetBuffer<ExtraLoad>(v).Length);
            }
            Tick(400);
            foreach (var kind in new[] { Item.Log, Item.Stone, Item.Coal }) Assert.AreEqual(5, InStock(kind), kind.ToString());
            Assert.AreEqual(0, _em.GetBuffer<ExtraLoad>(v).Length);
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
            for (int z = 22; z < 26; z++)
            {
                VoxelWorldBootstrap.RequestEdit(_em, new int3(40, Floor, z), BlockIds.Iron);
                VoxelWorldBootstrap.RequestEdit(_em, new int3(41, Floor, z), BlockIds.Stone);
                VoxelWorldBootstrap.RequestEdit(_em, new int3(40, Floor + 1, z), BlockIds.Coal);
                VoxelWorldBootstrap.RequestEdit(_em, new int3(41, Floor + 1, z), BlockIds.Gold);
            }
            Tick();
            Assert.IsTrue(ConstructionApi.SubmitDig(_em, new int3(40, Floor, 22), new int3(41, Floor + 1, 25), out Entity site).Ok);
            Entity miner = Villager(new int3(30, Floor, 22), Profession.Weaver);
            for (int tick = 0; tick < 2000; tick++)
            {
                FeedAndRest(miner);
                Tick();
                if (InStock(Item.IronOre) + InStock(Item.Coal) + InStock(Item.GoldOre) == 3 && _em.GetComponentData<ConstructionSite>(site).Status == SiteStatus.Complete) break;
            }
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status);
            Assert.AreEqual(BlockIds.Air, Block(new int3(40, Floor, 22)));
            Assert.AreEqual(1, InStock(Item.IronOre), "the iron vein gives iron ore");
            Assert.AreEqual(1, InStock(Item.Coal));
            Assert.AreEqual(1, InStock(Item.GoldOre));
            Assert.AreEqual(0, InStock(Item.Stone), "plain rock gives a stone only every 48 blocks (four dug here)");
        }

        [Test]
        public void Miners_DigATallWall_FromTheGround_WithScaffolding_AndTakeItDown()
        {
            Stock(Item.Log, 10);
            var lo = new int3(40, Floor, 24);
            var hi = new int3(43, Floor + 8, 25);
            for (int x = lo.x; x <= hi.x; x++)
            for (int y = lo.y; y <= hi.y; y++)
            for (int z = lo.z; z <= hi.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Stone);
            Tick();
            Assert.IsTrue(ConstructionApi.SubmitDig(_em, lo, hi, out Entity site).Ok);
            Entity miner = Villager(new int3(30, Floor, 22), Profession.Weaver);
            for (int tick = 0; tick < 8000 && _em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; tick++)
            {
                FeedAndRest(miner);
                Tick();
            }
            ConstructionSite s = _em.GetComponentData<ConstructionSite>(site);
            Assert.AreEqual(SiteStatus.Complete, s.Status, $"{s.Remaining} of {s.Total} left, {s.Reason} at {s.ReasonVoxel}");
            for (int x = lo.x - 3; x <= hi.x + 3; x++)
            for (int y = lo.y; y <= hi.y; y++)
            for (int z = lo.z - 3; z <= hi.z + 3; z++)
                Assert.AreEqual(BlockIds.Air, Block(new int3(x, y, z)), $"nothing left standing at {x},{y},{z}");
        }

        [Test]
        public void RockGivesAStoneInFortyEight_WhatWasBuiltOneInTwentyFour()
        {
            var credit = new BuildCredit();
            int rock = 0, built = 0;
            for (int i = 0; i < 96; i++) if (credit.GiveBack(Item.Stone, natural: true)) rock++;
            for (int i = 0; i < 48; i++) if (credit.GiveBack(Item.Stone)) built++;
            Assert.AreEqual(2, rock);
            Assert.AreEqual(2, built);
            Assert.AreEqual(4, VillagerSystem.BlocksPerDrop(BlockIds.Iron));
            foreach (var pair in new[] { (BlockIds.Copper, 4), (BlockIds.LooseStone, 4), (BlockIds.Log, 12), (BlockIds.Stone, 48) })
            {
                Item item = VillagerSystem.DropFor(pair.Item1).Value;
                int ratio = VillagerSystem.BlocksPerDrop(pair.Item1);
                Assert.AreEqual(pair.Item2, ratio);
                for (int n = 1; n < ratio; n++) Assert.IsFalse(credit.Recover(item, ratio));
                credit = BuildCredit.Restore(credit.Capture());
                Assert.IsTrue(credit.Recover(item, ratio));
            }
        }

        [Test]
        public void Stockpile_TakesOnlyTheCellsWithGround_AndNoneOfAnotherZone()
        {
            // A pit at one end of the rectangle, a block standing at the other.
            VoxelWorldBootstrap.RequestEdit(_em, new int3(33, Floor - 1, 20), BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(_em, new int3(30, Floor, 21), BlockIds.Stone);
            Tick();
            Entity pile = Zones.CreateStockpile(_em, new int3(30, Floor, 20), new int2(4, 2));
            DynamicBuffer<StockpileSlot> slots = _em.GetBuffer<StockpileSlot>(pile);
            Assert.AreEqual(8, slots.Length);
            Assert.IsTrue(slots[3].Outside, "over the pit");
            Assert.IsTrue(slots[4].Outside, "inside the block");
            Assert.AreEqual(6 * Stockpile.SlotCapacity, StockpileOps.Deposit(slots, Item.Log, 1000), "only its own cells hold things");
            Assert.AreEqual(0, StockpileOps.Space(slots, Item.Log));
            Assert.AreEqual(Entity.Null, Zones.StockpileAt(_em, new int3(33, Floor, 20)));
            Assert.AreEqual(pile, Zones.StockpileAt(_em, new int3(32, Floor, 20)));
            Assert.AreEqual(Entity.Null, Zones.CreateStockpile(_em, new int3(31, Floor, 20), new int2(2, 2)), "taken already");
            Assert.AreEqual(Entity.Null, Zones.CreateStockpile(_em, new int3(31, Floor + 4, 24), new int2(3, 3)), "in the air");
        }

        [Test]
        public void JoinedStockpiles_KeepWhatTheyHeld_AndVillagersUseThem()
        {
            Entity a = Zones.CreateStockpile(_em, new int3(30, Floor, 20), new int2(2, 4));
            Entity b = Zones.CreateStockpile(_em, new int3(32, Floor, 22), new int2(3, 2));
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(a), Item.Log, 30);
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(b), Item.Stone, 7);
            Assert.AreEqual(b, Zones.StockpileBeside(_em, a));
            Assert.AreEqual(Entity.Null, Zones.StockpileBeside(_em, _pile));
            Entity joined = Zones.JoinStockpiles(_em, a, b);
            DynamicBuffer<StockpileSlot> slots = _em.GetBuffer<StockpileSlot>(joined);
            int cells = 0;
            foreach (StockpileSlot s in slots) if (!s.Outside) cells++;
            Assert.AreEqual(14, cells, "both areas, not the corner between them");
            Assert.AreEqual(30, StockpileOps.Count(slots, Item.Log));
            Assert.AreEqual(7, StockpileOps.Count(slots, Item.Stone));
            Assert.AreEqual(joined, Zones.StockpileAt(_em, new int3(34, Floor, 23)));
            Assert.AreEqual(Entity.Null, Zones.StockpileAt(_em, new int3(34, Floor, 20)));

            Zones.RemoveStockpile(_em, _pile);
            Entity v = Villager(new int3(38, Floor, 24));
            StockpileOps.Drop(_em, Item.Clay, 3, new int3(40, Floor, 28));
            for (int i = 0; i < 400; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(3, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(joined), Item.Clay));
        }

        [Test]
        public void RemovedStockpile_LeavesItsThingsOnTheGround_AndTheCountFollows()
        {
            Stock(Item.Log, 25);
            Tick();
            Assert.AreEqual(25, Colony.Stock(_em).Get(Item.Log));
            Zones.RemoveStockpile(_em, _pile);
            Tick();
            Assert.AreEqual(0, Colony.Stock(_em).Get(Item.Log), "no stockpile, nothing in stock");
            int lying = 0;
            using var q = _em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
            foreach (GroundItem g in all) lying += g.Count;
            Assert.AreEqual(25, lying);
        }

        [Test]
        public void Fields_Join_AndGoBackToPlainEarth()
        {
            Entity a = Zones.CreateField(_em, new int3(30, Floor, 20), new int2(2, 2), Crop.Corn);
            Entity b = Zones.CreateField(_em, new int3(32, Floor, 20), new int2(2, 3), Crop.Wheat);
            VoxelWorldBootstrap.RequestEdit(_em, new int3(30, Floor - 1, 20), BlockIds.Farmland);
            Tick();
            Assert.AreEqual(b, Zones.FieldBeside(_em, a));
            Entity joined = Zones.JoinFields(_em, a, b);
            Assert.AreEqual(Crop.Corn, _em.GetComponentData<Field>(joined).Crop);
            Assert.AreEqual(joined, Zones.FieldAt(_em, new int3(33, Floor, 22)));
            Assert.AreEqual(Entity.Null, Zones.FieldAt(_em, new int3(30, Floor, 22)));
            Zones.RemoveField(_em, joined);
            Tick();
            Assert.AreEqual(BlockIds.Dirt, Block(new int3(30, Floor - 1, 20)));
        }

        [Test]
        public void Pen_IsMadeWithoutAFence_OnLevelGroundOnly()
        {
            Assert.AreEqual(Entity.Null, Zones.CreatePen(_em, new int3(17, Floor, 17), new int2(6, 6), AnimalKind.Sheep), "over the stockpile");
            Entity pen = Zones.CreatePen(_em, new int3(30, Floor, 20), new int2(6, 6), AnimalKind.Sheep);
            Assert.AreNotEqual(Entity.Null, pen);
            Assert.AreEqual(2, Pens.Count(_em, pen), "a neighbour's two to start with");
            Pens.Remove(_em, pen);
            using var q = _em.CreateEntityQuery(typeof(Animal));
            Assert.AreEqual(0, q.CalculateEntityCount());
        }

        [Test]
        public void Mood_IsWhatTheThoughtsAddUpTo()
        {
            Entity v = Villager(new int3(30, Floor, 24), Profession.Tanner);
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
                new CitizenRow { Name = "Ana", Profession = Profession.Worker, Experience = 70, Status = "à toa", Mood = 0.4f },
                new CitizenRow { Name = "Caio", Profession = Profession.Farmer, Experience = 40, Status = "dormindo", Mood = 0.9f },
            };
            CitizenSort.Sort(rows, CitizenSortKey.Mood, descending: false);
            CollectionAssert.AreEqual(new[] { "Ana", "Bia", "Caio" }, rows.ConvertAll(r => r.Name), "mood, lowest first");
            CitizenSort.Sort(rows, CitizenSortKey.Mood, descending: true);
            CollectionAssert.AreEqual(new[] { "Caio", "Bia", "Ana" }, rows.ConvertAll(r => r.Name), "and the other way round");
            CitizenSort.Sort(rows, CitizenSortKey.Profession, descending: false);
            CollectionAssert.AreEqual(new[] { "Ana", "Caio", "Bia" }, rows.ConvertAll(r => r.Name), "the worker, then the farmers (the more experienced first)");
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
        public void Wolf_BitesBacksOffAndWarnsOnce()
        {
            int3 at = new int3(24, Floor, 24);
            RaidWorld(at);
            Entity v = Villager(at);
            var who = _em.GetComponentData<Villager>(v);
            who.Stats.Spirit = 6;
            _em.SetComponentData(v, who);
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            var wolf = _em.CreateEntity(typeof(WildAnimal));
            _em.SetComponentData(wolf, new WildAnimal { Kind = WildAnimalKind.Wolf, Health = 10, MaxHealth = 10,
                Position = VillagerBody.Centre(at) + new float3(1,0,0) });
            sim.Update();
            float hp = _em.GetComponentData<VillagerNeeds>(v).Health;
            var animal = _em.GetComponentData<WildAnimal>(wolf);
            Assert.Less(animal.Health, 10);
            Assert.Greater(math.distance(animal.Position, VillagerBody.Centre(at)), 1f);
            sim.Update();
            Assert.AreEqual(hp, _em.GetComponentData<VillagerNeeds>(v).Health);
            int warnings = 0;
            foreach (var m in _em.GetBuffer<ColonyMessage>(Colony.Ensure(_em))) if (m.PauseOnArrival) warnings++;
            Assert.AreEqual(1, warnings);
            double now = _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;
            Assert.IsTrue(Defense.Guard(_em, v, now));
            Assert.IsFalse(Defense.Guard(_em, v, now + 1));
            Assert.AreEqual(0.5f, Defense.Exposure(_em, v, now + 9));
            Assert.AreEqual(1f, Defense.Exposure(_em, v, now + 10));
        }

        [TestCase(Profession.Shepherd)]
        [TestCase(Profession.Trapper)]
        public void Wolf_ExpertBringsMeatAndTheWolfGuardsStock(Profession trade)
        {
            var at = new int3(32, Floor, 24);
            RaidWorld(at);
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            Stock(Item.Meat, 1);
            var v = Villager(new int3(23, Floor, 22), trade);
            var wolf = _em.CreateEntity(typeof(WildAnimal));
            var a = new WildAnimal { Kind = WildAnimalKind.Wolf, Health = 10, MaxHealth = 10, Position = VillagerBody.Centre(at) };
            _em.SetComponentData(wolf, a);
            Assert.IsFalse(WolfTraining.Request(_em, wolf, true));
            var who = _em.GetComponentData<Villager>(v);
            who.Experience = 600;
            _em.SetComponentData(v, who);
            Assert.IsTrue(WolfTraining.Request(_em, wolf, true));
            Assert.IsTrue(WolfTraining.Request(_em, wolf, false));
            Assert.IsTrue(WolfTraining.Request(_em, wolf, true));
            for (int i = 0; i < 500 && !_em.GetComponentData<WildAnimal>(wolf).Tamed; i++)
            {
                FeedAndRest(v);
                Tick();
                sim.Update();
            }
            var trained = _em.GetComponentData<WildAnimal>(wolf);
            Assert.IsTrue(trained.Tamed);
            Assert.AreEqual(10f, trained.Health);
            sim.Update();
            Assert.AreEqual(10f, _em.GetComponentData<WildAnimal>(wolf).Health);
            Assert.AreEqual(0, InStock(Item.Meat));
            Assert.IsFalse(WolfTraining.Request(_em, wolf, true));
            _em.DestroyEntity(v);
            Entity sheep = _em.CreateEntity(typeof(Animal));
            _em.SetComponentData(sheep, new Animal { Kind = AnimalKind.Sheep, Position = trained.Position });
            Entity other = _em.CreateEntity(typeof(WildAnimal));
            a.AtPen = 10;
            a.Position = trained.Position;
            _em.SetComponentData(other, a);
            sim.Update();
            Assert.IsTrue(_em.Exists(sheep));
            Assert.AreEqual(0f, _em.GetComponentData<WildAnimal>(other).AtPen);
            _em.DestroyEntity(other);
            Assert.IsFalse(WolfTraining.Patrol(_em, wolf, new int3(20, Floor - 1, 22)));
            int3 destination = new int3(43, Floor, 24);
            Assert.IsTrue(WolfTraining.Patrol(_em, wolf, destination));
            for (int i = 0; i < 180 && _em.GetBuffer<PatrolStep>(wolf).Length > 0; i++) sim.Update();
            Assert.AreEqual(0, _em.GetBuffer<PatrolStep>(wolf).Length);
            Assert.Less(math.distance(_em.GetComponentData<WildAnimal>(wolf).Position, VillagerBody.Centre(destination)), 1f);
        }

        [Test]
        public void WolvesTakeExposedStockOnceButRespectTheShepherd()
        {
            var at = new int3(24, Floor, 24);
            RaidWorld(at);
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            Entity sheep = _em.CreateEntity(typeof(Animal));
            _em.SetComponentData(sheep, new Animal { Kind = AnimalKind.Sheep, Position = VillagerBody.Centre(at) });
            Entity shepherd = Villager(at + new int3(4, 0, 0), Profession.Shepherd);
            var wolves = new Entity[2];
            for (int i = 0; i < 2; i++)
            {
                Entity wolf = wolves[i] = _em.CreateEntity(typeof(WildAnimal));
                _em.SetComponentData(wolf, new WildAnimal { Kind = WildAnimalKind.Wolf, Health = 10, MaxHealth = 10,
                    Position = VillagerBody.Centre(at), AtPen = 10 });
            }
            sim.Update();
            Assert.IsTrue(_em.Exists(sheep));
            _em.DestroyEntity(shepherd);
            foreach (Entity wolf in wolves)
            {
                WildAnimal a = _em.GetComponentData<WildAnimal>(wolf);
                Assert.AreEqual(0f, a.AtPen);
                a.AtPen = 10;
                _em.SetComponentData(wolf, a);
            }
            sim.Update();
            Assert.IsFalse(_em.Exists(sheep));
            int losses = 0;
            foreach (var message in _em.GetBuffer<ColonyMessage>(Colony.Ensure(_em)))
                if (message.Text.ToString().Contains("levou uma ovelha")) losses++;
            Assert.AreEqual(1, losses);
        }

        // ------------------------------------------------------------------ predators (H1-5)

        void SetClock(double seconds)
        {
            Entity colony = Colony.Ensure(_em);
            WorldTime t = _em.GetComponentData<WorldTime>(colony);
            t.Seconds = seconds;
            _em.SetComponentData(colony, t);
        }

        static double At(int day, float hour) => (day - 1) * WorldTime.DayLength + hour / 24.0 * WorldTime.DayLength;

        List<Entity> Pack(int lair)
        {
            var list = new List<Entity>();
            using var q = _em.CreateEntityQuery(typeof(WildAnimal));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                WildAnimal a = _em.GetComponentData<WildAnimal>(e);
                if (a.Lair == lair && a.Health > 0f) list.Add(e);
            }
            return list;
        }

        PredatorLair Den(int id)
        {
            Assert.IsTrue(Lairs.Find(_em, Colony.Ensure(_em), id, out PredatorLair lair));
            return lair;
        }

        int Howls()
        {
            int n = 0;
            foreach (ColonyMessage m in _em.GetBuffer<ColonyMessage>(Colony.Ensure(_em)))
                if (m.Text.ToString().StartsWith("Uivos")) n++;
            return n;
        }

        [Test]
        public void Predators_APackKilledToTheLast_LeavesItsDenEmptyForTenDaysOrMore()
        {
            RaidWorld(new int3(17, Floor, 17));
            Entity colony = Colony.Ensure(_em);
            double now = At(1, 10f);
            SetClock(now);
            int id = Lairs.Add(_em, colony, WildAnimalKind.Wolf, new int3(40, Floor, 24), FaunaRules.PackStart, now);
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            sim.Update();
            Assert.AreEqual(FaunaRules.PackStart, Pack(id).Count, "the pack takes a body at its loaded den");
            Assert.IsTrue(Den(id).Marked, "and the den is marked on the ground");

            foreach (Entity wolf in Pack(id))
            {
                WildAnimal a = _em.GetComponentData<WildAnimal>(wolf);
                a.Health = 0f;
                _em.SetComponentData(wolf, a);
            }
            sim.Update();
            PredatorLair empty = Den(id);
            Assert.AreEqual(0, empty.Count);
            Assert.GreaterOrEqual(empty.ReturnAt - now, FaunaRules.NewPackMinDays * WorldTime.DayLength - 1);
            Assert.LessOrEqual(empty.ReturnAt - now, FaunaRules.NewPackMaxDays * WorldTime.DayLength + 1);

            for (int day = 2; day <= 10; day++)
            {
                SetClock(now + (day - 1) * WorldTime.DayLength - 30);
                sim.Update();
                Assert.AreEqual(0, Pack(id).Count, $"day {day}: no wolves from that den");
                Assert.AreEqual(0, Den(id).Count);
            }
            SetClock(empty.ReturnAt + 5);
            sim.Update();
            Assert.AreEqual(FaunaRules.PackStart, Den(id).Count, "a new pack of three moves in");
            Assert.AreEqual(FaunaRules.PackStart, Pack(id).Count);
        }

        [Test]
        public void Predators_APackWithoutPrey_GoesHungryAndHowlsOnceANight()
        {
            RaidWorld(new int3(17, Floor, 17));
            Entity colony = Colony.Ensure(_em);
            double now = At(1, 10f);
            SetClock(now);
            int id = Lairs.Add(_em, colony, WildAnimalKind.Wolf, new int3(40, Floor, 24), FaunaRules.PackStart, now);
            var regions = new List<int2>();
            Lairs.TerritoryRegions(_em, Den(id).Centre, FaunaRules.PackTerritory, regions);
            Assert.Greater(regions.Count, 0);
            foreach (int2 r in regions) Fauna.Set(_em, colony, new FaunaPopulation { Region = r });

            Lairs.Day(_em, colony, now);
            Assert.IsTrue(Den(id).Hungry, "nothing to eat: hungry the next day");
            Assert.AreEqual(1, Den(id).DaysUnfed);
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            sim.Update();
            Assert.AreEqual(0, Howls(), "no howl by day");
            SetClock(At(1, 22f));
            sim.Update();
            Assert.AreEqual(1, Howls(), "it howls at night");
            SetClock(At(2, 2f));
            sim.Update();
            Assert.AreEqual(1, Howls(), "once a night");

            Fauna.Set(_em, colony, new FaunaPopulation { Region = regions[0], Rabbits = 3 });
            Lairs.Day(_em, colony, At(2, 0f));
            Assert.IsFalse(Den(id).Hungry, "with prey it eats");
            Assert.AreEqual(2, Fauna.Get(_em, colony, regions[0]).Rabbits, "one of its territory");
            SetClock(At(2, 22f));
            sim.Update();
            Assert.AreEqual(1, Howls(), "a fed pack does not howl");
        }

        /// <summary>A pen closed with fence and gate, 7 by 7 from (18, 18), its gate at (21, 18), and a sheep inside.</summary>
        Entity PennedSheep()
        {
            for (int x = 18; x <= 24; x++)
            for (int z = 18; z <= 24; z++)
            {
                if (x != 18 && x != 24 && z != 18 && z != 24) continue;
                bool gate = x == 21 && z == 18;
                MechanicsApi.TryPlace(_em, gate ? PartKind.Gate : PartKind.Fence, new int3(x, Floor, z), (byte)(z == 18 || z == 24 ? 0 : 2), out _, built: true, check: false);
            }
            Entity sheep = _em.CreateEntity(typeof(Animal));
            _em.SetComponentData(sheep, new Animal { Kind = AnimalKind.Sheep, Position = VillagerBody.Centre(new int3(21, Floor, 21)) });
            Assert.IsTrue(Lairs.PenClosed(_em, new int3(21, Floor, 21)), "the pen is closed");
            return sheep;
        }

        int HungryPack(int3 den, double now)
        {
            Entity colony = Colony.Ensure(_em);
            int id = Lairs.Add(_em, colony, WildAnimalKind.Wolf, den, FaunaRules.PackStart, now);
            PredatorLair lair = Den(id);
            lair.Hungry = true;
            lair.DaysUnfed = 2;
            Lairs.Set(_em, colony, lair);
            return id;
        }

        [Test]
        public void Predators_AHungryPack_TakesTheFlockOutsideAClosedPen_AndThatIsItsMeal()
        {
            RaidWorld(new int3(17, Floor, 30));
            Entity colony = Colony.Ensure(_em);
            double now = At(1, 22f);
            SetClock(now);
            int id = HungryPack(new int3(44, Floor, 28), now);
            Entity penned = PennedSheep();
            Entity open = _em.CreateEntity(typeof(Animal));
            _em.SetComponentData(open, new Animal { Kind = AnimalKind.Sheep, Position = VillagerBody.Centre(new int3(36, Floor, 20)) });
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            for (int i = 0; i < 600 && _em.Exists(open); i++)
            {
                now += Dt;
                SetClock(now);
                sim.Update();
                if (_em.Exists(open)) Assert.AreEqual(_em.GetComponentData<Animal>(open).Position, Den(id).Quarry, "the open flock is the quarry");
                foreach (Entity wolf in Pack(id))
                {
                    float3 p = _em.GetComponentData<WildAnimal>(wolf).Position;
                    Assert.IsFalse(p.x > 18f && p.x < 25f && p.z > 18f && p.z < 25f, "no wolf inside the closed pen");
                }
            }
            Assert.IsFalse(_em.Exists(open), "the open flock loses a sheep");
            Assert.IsTrue(_em.Exists(penned), "the penned one is safe");
            PredatorLair fed = Den(id);
            Assert.IsFalse(fed.Hungry, "the sheep was its meal");
            Assert.AreEqual(0, fed.DaysUnfed);

            var regions = new List<int2>();
            Lairs.TerritoryRegions(_em, fed.Centre, FaunaRules.PackTerritory, regions);
            foreach (int2 r in regions) Fauna.Set(_em, colony, new FaunaPopulation { Region = r });
            Lairs.Day(_em, colony, At(2, 0f));
            Assert.IsFalse(Den(id).Hungry, "the meal counts for the day");
            Lairs.Day(_em, colony, At(3, 0f));
            Assert.IsTrue(Den(id).Hungry, "the next day, with no prey, it is hungry again");
        }

        [Test]
        public void Predators_AHungryPack_DoesNotGoForAClosedPen()
        {
            RaidWorld(new int3(17, Floor, 30));
            double now = At(1, 22f);
            SetClock(now);
            int id = HungryPack(new int3(44, Floor, 28), now);
            Entity penned = PennedSheep();
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            for (int i = 0; i < 160; i++)
            {
                now += Dt;
                SetClock(now);
                sim.Update();
                Assert.IsFalse(Den(id).Raiding, "nothing to go after: it stays in its territory");
                foreach (Entity wolf in Pack(id))
                {
                    WildAnimal a = _em.GetComponentData<WildAnimal>(wolf);
                    Assert.Greater(math.distance(a.Position.xz, new float2(21.5f, 21.5f)), 6f, "no wolf comes up to the fence");
                }
            }
            Assert.AreEqual(FaunaRules.PackStart, Pack(id).Count);
            Assert.IsTrue(_em.Exists(penned));
        }

        [Test]
        public void Predators_AStarvingPackWithNothingInReach_ShrinksToTwo()
        {
            RaidWorld(new int3(17, Floor, 17));
            Entity colony = Colony.Ensure(_em);
            int id = Lairs.Add(_em, colony, WildAnimalKind.Wolf, new int3(40, Floor, 24), 4, 0);
            var regions = new List<int2>();
            Lairs.TerritoryRegions(_em, Den(id).Centre, FaunaRules.PackTerritory, regions);
            foreach (int2 r in regions) Fauna.Set(_em, colony, new FaunaPopulation { Region = r });
            int day = 1;
            void Days(int n, bool quarry)
            {
                for (int i = 0; i < n; i++, day++)
                {
                    if (quarry) { PredatorLair l = Den(id); l.QuarrySeen = true; Lairs.Set(_em, colony, l); }
                    Lairs.Day(_em, colony, At(day, 0f));
                }
            }
            Days(1, false);
            Assert.IsTrue(Den(id).Hungry);
            Assert.AreEqual(4, Den(id).Count, "the first hungry day costs nothing");
            Days(6, true);
            Assert.AreEqual(4, Den(id).Count, "with a quarry in reach it does not starve away");
            Days(2, false);
            Assert.AreEqual(4, Den(id).Count);
            Days(1, false);
            Assert.AreEqual(3, Den(id).Count, "three hungry nights with nothing in reach: a wolf goes");
            Days(3, false);
            Assert.AreEqual(FaunaRules.StarvingFewest, Den(id).Count);
            Days(9, false);
            Assert.AreEqual(FaunaRules.StarvingFewest, Den(id).Count, "never fewer than two");
        }

        [Test]
        public void Predators_TheBear_NeverLeavesItsTerritory()
        {
            RaidWorld(new int3(17, Floor, 17));
            Entity colony = Colony.Ensure(_em);
            double now = At(1, 10f);
            SetClock(now);
            int3 den = new int3(17, Floor, 17);
            int id = Lairs.Add(_em, colony, WildAnimalKind.Bear, den, 1, now);
            Entity bear = _em.CreateEntity(typeof(WildAnimal));
            float3 start = VillagerBody.Centre(new int3(44, Floor, 28));
            _em.SetComponentData(bear, new WildAnimal { Kind = WildAnimalKind.Bear, Health = 24, MaxHealth = 24, Lair = id,
                Position = start, WanderTarget = start, Den = VillagerBody.Centre(den) });
            Villager(new int3(47, Floor, 31)); // within the bear's reach, beyond its territory
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            float farthest = 0f;
            for (int i = 0; i < 400; i++)
            {
                now += Dt;
                SetClock(now);
                sim.Update();
                if (!_em.Exists(bear)) break;
                farthest = math.max(farthest, math.distance(_em.GetComponentData<WildAnimal>(bear).Position.xz, VillagerBody.Centre(den).xz));
            }
            Assert.AreEqual(1, Pack(id).Count, "no second bear: the den has one");
            Assert.LessOrEqual(farthest, FaunaRules.BearTerritory + 0.01f);
        }

        [Test]
        public void Predators_AnEmptiedRegion_GetsDeerFromAFullNeighbour()
        {
            Entity colony = Colony.Ensure(_em);
            int2 empty = default, full = default;
            bool found = false;
            var caps = new Dictionary<int2, int>();
            int CapAt(int2 r) { if (!caps.TryGetValue(r, out int c)) caps[r] = c = Fauna.Cap(Fauna.RatingOf(_em, r)).y; return c; }
            for (int z = 0; z < 16 && !found; z++)
            for (int x = 0; x < 16 && !found; x++)
            {
                int2 a = new int2(x, z);
                if (CapAt(a) < 2) continue;
                foreach (int2 side in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
                    if (CapAt(a + side) >= 1) { empty = a; full = a + side; found = true; break; }
            }
            Assume.That(found, "two neighbouring regions that hold deer");
            Fauna.Set(_em, colony, new FaunaPopulation { Region = empty, Deer = 1 });
            Fauna.Day(_em, colony, 2);
            Assert.AreEqual(1, Fauna.Get(_em, colony, empty).Deer, "a lone deer has no young");
            Fauna.Set(_em, colony, new FaunaPopulation { Region = empty, Deer = 0 });
            Fauna.Set(_em, colony, new FaunaPopulation { Region = full, Deer = (byte)Fauna.Cap(Fauna.RatingOf(_em, full)).y });
            for (int day = 1; day <= 6; day++) Fauna.Day(_em, colony, day);
            Assert.Greater(Fauna.Get(_em, colony, empty).Deer, 0, "deer came over within six days");
        }

        [Test]
        public void PausingAnActiveWall_ProtectsItFromDiscardAndStopsPlacement()
        {
            Stock(Item.Log, 10);
            Entity worker = Villager(new int3(21, Floor, 22));
            var a = new int3(27, Floor, 22);
            Assert.IsTrue(ConstructionApi.SubmitWall(_em, a, a + new int3(3, 0, 0), 3, BlockIds.Planks, out Entity site).Ok);
            for (int i = 0; i < 300; i++)
            {
                FeedAndRest(worker);
                Tick();
                var task = _em.GetComponentData<VillagerTask>(worker);
                if (task.Kind != TaskKind.Build || task.Step != 3) continue;
                ConstructionApi.SetPaused(_em, site, true);
                ConstructionApi.BuildDrafts(_em);
                Assert.IsTrue(_em.GetComponentData<ConstructionSite>(site).Paused);
                ConstructionApi.DiscardDrafts(_em);
                Assert.IsTrue(_em.Exists(site));
                Tick(40);
                Assert.AreEqual(BlockIds.Air, Block(task.Target));
                ConstructionApi.SetPaused(_em, site, false);
                for (int n = 0; n < 300 && Block(task.Target) != BlockIds.Planks; n++)
                {
                    FeedAndRest(worker);
                    Tick();
                }
                Assert.AreEqual(BlockIds.Planks, Block(task.Target));
                return;
            }
            Assert.Fail("Worker never reached the wall");
        }

        [Test]
        public void ManualHouse_OnePlan_SnapsToWallAndRequiresWorkers()
        {
            RaidWorld(new int3(19, Floor, 24));
            int3 a = new int3(27, Floor, 22);
            int3 b = a + new int3(5, 0, 0);
            int3 c = b + new int3(0, 0, 5);
            int3 down = new int3(0, 1, 0);
            Stock(Item.Log, 50);
            Entity site;
            ConstructionApi.Drafting = true;
            try
            {
                Assert.IsTrue(ConstructionApi.SubmitFloor(_em, a - down, c - down, BlockIds.Planks, out site).Ok);
                Assert.IsTrue(ConstructionApi.SubmitWall(_em, a, b, 5, BlockIds.Planks, out Entity first).Ok);
                Assert.IsTrue(ConstructionApi.SubmitWall(_em, b, c, 5, BlockIds.Planks, out Entity second).Ok);
                Assert.AreEqual(site, first);
                Assert.AreEqual(site, second);
                Assert.AreEqual(36 + 55, _em.GetBuffer<BuildTask>(site).Length, "one shared corner");
                Assert.IsTrue(ConstructionApi.PlannedTop(_em, (float3)a + new float3(.5f, 9, .5f), new float3(0,-1,0), 20, out var hit));
                Assert.AreEqual(a.y + 4, hit.Voxel.y);
                Assert.IsFalse(ConstructionApi.RoofFootprint(_em, hit.Voxel, out _, out _));
                int3 d = a + c - b;
                Assert.IsTrue(ConstructionApi.SubmitWall(_em, c, d, 5, BlockIds.Planks, out _).Ok);
                Assert.IsTrue(ConstructionApi.SubmitWall(_em, d, a, 5, BlockIds.Planks, out _).Ok);
                Assert.IsTrue(ConstructionApi.RoofFootprint(_em, hit.Voxel, out var lo, out var hi));
                Assert.AreEqual(a.xz, lo.xz);
                Assert.AreEqual(c.xz, hi.xz);
                int3 door = a + new int3(2, 1, 0);
                Assert.IsTrue(ConstructionApi.TryBuildingAt(_em, door, out var house));
                Assert.IsTrue(ConstructionApi.SubmitOpening(_em, house, door, true, out Entity frame).Ok);
                Assert.AreEqual(site, frame);
                var roof = RoomSpec.RoofOver(a, c, hit.Voxel.y, RoofStyle.Flat, BlockIds.RoofTiles, BlockIds.Planks);
                Assert.IsTrue(ConstructionApi.SubmitRoof(_em, roof, out Entity cover).Ok);
                Assert.AreEqual(site, cover);
                int segment = ConstructionApi.WallIndex(_em, site, a + new int3(1, 1, 0));
                Assert.IsTrue(ConstructionApi.EditWall(_em, site, segment, 7, BlockIds.StoneBrick));
                Assert.AreEqual(7, _em.GetComponentData<BuildingSpec>(site).Room.WallHeight);
                Assert.IsTrue(ConstructionApi.EditCover(_em, site, RoofStyle.Hip, BlockIds.Thatch));
                Assert.AreEqual(BlockIds.Thatch, _em.GetComponentData<BuildingSpec>(site).Room.Roof);
                Assert.IsTrue(ConstructionApi.EditCover(_em, site, RoofStyle.Flat, BlockIds.RoofTiles));
                Assert.IsTrue(ConstructionApi.EditWall(_em, site, segment, 5, BlockIds.Planks));
                var snapshot = GameSave.Capture(_em);
                Assert.AreEqual(1, snapshot.sites.Count);
                Assert.AreEqual(4, snapshot.sites[0].walls.Count);
                Assert.IsTrue(snapshot.sites[0].openings[0].door);
                Assert.IsTrue(snapshot.sites[0].hasRoom);
                Assert.AreEqual(1, ConstructionApi.Drafts(_em, null));
            }
            finally { ConstructionApi.Drafting = false; }
            ConstructionApi.BuildDrafts(_em);
            Tick(40);
            Assert.AreEqual(0, _em.GetComponentData<ConstructionSite>(site).Builders);
            Assert.AreNotEqual(BlockIds.Planks, Block(a - down));
            Entity worker = Villager(new int3(21, Floor, 22));
            for (int i = 0; i < 500; i++)
            {
                FeedAndRest(worker);
                Tick();
                foreach (var t in _em.GetBuffer<BuildTask>(site))
                    if (t.Done && t.Resurface)
                    {
                        int3 delta = t.Voxel - _em.GetComponentData<VillagerBody>(worker).Feet;
                        Assert.LessOrEqual(math.cmax(math.abs(delta.xz)), CharacterScale.ReachRadius);
                        return;
                    }
            }
            Assert.Fail("the worker never placed a block");
        }

        [Test]
        public void StartingGrainDoesNotCountAsAHarvest()
        {
            Stock(Item.Grain, 8);
            Tick();
            Assert.IsFalse(Milestones.Met(_em, 2));
            Entity farmer = Villager(new int3(24, Floor, 24), Profession.Farmer);
            Deeds.Add(_em, farmer, DeedKind.Harvested);
            Assert.IsTrue(Milestones.Met(_em, 2));
        }

        [Test]
        public void ConcurrentHauls_ReserveDistinctStacksAndDeliverEverything()
        {
            var workers = new Entity[8];
            for (int i = 0; i < workers.Length; i++)
            {
                Entity who = workers[i] = Villager(new int3(24, Floor, 19 + i));
                int3 cell = new int3(39, Floor, 19 + i);
                Entity item = StockpileOps.Drop(_em, Item.Stone, 4, cell);
                GroundItem stack = _em.GetComponentData<GroundItem>(item);
                stack.ReservedBy = who;
                _em.SetComponentData(item, stack);
                _em.SetComponentData(who, new VillagerTask { Kind = TaskKind.Haul, Target = cell, Entity = item });
            }
            Tick();
            foreach (Entity who in workers)
            {
                Assert.AreEqual(1, _em.GetComponentData<VillagerTask>(who).Step);
                Assert.IsTrue(_em.GetComponentData<PathState>(who).Active);
            }
            for (int i = 0; i < 500 && InStock(Item.Stone) < 32; i++)
            {
                foreach (Entity who in workers) FeedAndRest(who);
                Tick();
            }
            Assert.AreEqual(32, InStock(Item.Stone));
            using var items = _em.CreateEntityQuery(typeof(GroundItem));
            Assert.IsTrue(items.IsEmpty);
        }

        [Test]
        public void ManyPiles_CountOnlyValidSlotsAndRespectBothFilters()
        {
            Stock(Item.Log, 4);
            for (int i = 0; i < 32; i++)
            {
                Entity p = StockpileOps.Create(_em, new int3(22 + i % 16, Floor, 23 + i / 16), new int2(1, 1));
                Stockpile sp = _em.GetComponentData<Stockpile>(p);
                sp.Allowed2 = 1ul << ((int)Item.Helmet - 64);
                _em.SetComponentData(p, sp);
                var slots = _em.GetBuffer<StockpileSlot>(p);
                slots[0] = new StockpileSlot { Item = Item.Helmet, Count = i == 0 ? -1 : 2 };
            }
            Stockpile original = _em.GetComponentData<Stockpile>(_pile);
            original.Allowed = Stockpile.Bit(Item.Log);
            _em.SetComponentData(_pile, original);
            StockpileOps.Drop(_em, Item.Helmet, 2, new int3(30, Floor, 26));
            StockpileOps.Drop(_em, Item.Vest, 2, new int3(31, Floor, 26));
            StockpileOps.Drop(_em, Item.Stone, 2, new int3(32, Floor, 26));
            _stockSystem.Update();
            Entity colony = Colony.Ensure(_em);
            StorageStatus status = _em.GetComponentData<StorageStatus>(colony);
            Assert.AreEqual(66, status.Used);
            Assert.AreEqual((24 + 31) * Stockpile.SlotCapacity, status.Capacity);
            Assert.AreEqual(62, _em.GetComponentData<ColonyStock>(colony).Get(Item.Helmet));
            Assert.IsFalse(status.IsFullFor(Item.Helmet));
            Assert.IsTrue(status.IsFullFor(Item.Vest));
            Assert.IsTrue(status.IsFullFor(Item.Stone));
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
            // Bread worth 6 has a 15% default margin, rounded up to 7. The traveller accepts it.
            Assert.AreEqual(coins + 3 * 7, _em.GetComponentData<Treasury>(colony).Coins, "three breads sold at the stall's asking price");
            Assert.AreEqual(1, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(store), Item.Bread), "three bought, one left");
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
        public void PartActions_MoveChestWithoutLosingContentsAndPackOnce()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Chest, new int3(32, Floor, 22), 0, out var chest));
            Tick();
            using var q = _em.CreateEntityQuery(typeof(Stockpile));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity storage = Entity.Null;
            foreach (var e in all) if (_em.GetComponentData<Stockpile>(e).Container == chest) storage = e;
            Assert.AreNotEqual(Entity.Null, storage);
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(storage), Item.Log, 1);
            Assert.IsNotNull(StockpileOps.RemovePart(_em, chest, false));
            var dest = new int3(37, Floor, 23);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryMove(_em, chest, dest, 2));
            Assert.AreEqual(dest, _em.GetComponentData<Stockpile>(storage).Min);
            Assert.AreEqual(1, StockpileOps.Withdraw(_em.GetBuffer<StockpileSlot>(storage), Item.Log, 1));
            _em.AddComponentData(chest, new PartQuality { Quality = Quality.Fine });
            Stock(Item.Log, 480);
            Assert.IsNotNull(StockpileOps.RemovePart(_em, chest, true));
            Assert.IsTrue(_em.Exists(chest));
            StockpileOps.Withdraw(_em.GetBuffer<StockpileSlot>(_pile), Item.Log, 20);
            Assert.IsNull(StockpileOps.RemovePart(_em, chest, true));
            Assert.IsNotNull(StockpileOps.RemovePart(_em, chest, true));
            Assert.AreEqual(1, InStock(Item.Chest));
            Assert.AreEqual(1, FineStock.Count(FineStock.Of(_em), Item.Chest, Quality.Fine));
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

            Stock(Item.Saw, 1);
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Carpenter, Pending = true });
            for (int i = 0; i < 600 && InStock(Item.Wheelbarrow) == 0; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Carpenter, _em.GetComponentData<Villager>(v).Profession);
            Assert.IsFalse(_em.GetComponentData<HaulGear>(v).Cart, "a carpenter leaves the wheelbarrow");
            Assert.AreEqual(1, InStock(Item.Wheelbarrow), "the wheelbarrow is returned for another hauler");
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
                Entity miner = Villager(new int3(40, Floor, 26), Profession.Weaver);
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
        public void AnExperiencedMasonFiresPots_AndAWeaverMakesCloth()
        {
            Assert.IsTrue(Professions.Tool(Profession.Weaver, out Item spindle) && spindle == Item.Spindle, "the weaver's spindle");
            Assert.GreaterOrEqual(System.Array.FindIndex(Recipes.All, r => r.Out == Item.Spindle && r.Profession == Profession.Carpenter), 0);
            Stock(Item.Clay, 4);
            Stock(Item.Wool, 2);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Kiln, new int3(34, Floor, 22), 0, out _));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Loom, new int3(34, Floor, 26), 0, out _));
            Entity potter = Villager(new int3(30, Floor, 22), Profession.Mason);
            Villager firing = _em.GetComponentData<Villager>(potter);
            firing.Experience = Professions.ExperiencedAt;
            _em.SetComponentData(potter, firing);
            Entity weaver = Villager(new int3(30, Floor, 26), Profession.Weaver);
            Entity pots = ProductionApi.AddOrder(_em, System.Array.FindIndex(Recipes.All, r => r.Out == Item.Pot), OrderMode.Once, 1);
            Entity cloth = ProductionApi.AddOrder(_em, System.Array.FindIndex(Recipes.All, r => r.Out == Item.Cloth && r.In1 == Item.Wool), OrderMode.Once, 1);
            for (int i = 0; i < 2000 && !(_em.GetComponentData<ProductionOrder>(pots).Finished && _em.GetComponentData<ProductionOrder>(cloth).Finished); i++)
            {
                FeedAndRest(potter);
                FeedAndRest(weaver);
                Tick();
            }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(pots).Finished, "pot: " + _em.GetComponentData<ProductionOrder>(pots).Blocked);
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(cloth).Finished, "cloth: " + _em.GetComponentData<ProductionOrder>(cloth).Blocked);
            Tick(100);
            Assert.AreEqual(1, InStock(Item.Pot));
            Assert.AreEqual(2, InStock(Item.Cloth), "two lengths of cloth from the wool");
            Assert.AreEqual(1f, Spoilage.PotFactor(0));
            Assert.Less(Spoilage.PotFactor(4), 1f, "pots keep food longer");
            Assert.AreEqual(0.5f, Spoilage.PotFactor(40), 1e-5f, "but never more than twice as long");
        }

        [Test]
        public void Deeds_EarnATitle_AndASmokerLetsAnExperiencedFarmerGatherMoreHoney()
        {
            Entity v = Villager(new int3(30, Floor, 24));
            Assert.IsTrue(Deeds.Known(_em, Profession.Weaver), "other trades are not");
            Assert.IsNull(Deeds.TitleOf(_em, v));
            Deeds.Add(_em, v, DeedKind.Felled, 49);
            Deeds.Check(_em);
            Assert.IsNull(Deeds.TitleOf(_em, v), "49 trees are not yet a title");
            Assert.IsFalse(Milestones.Met(_em, 8), "and the hidden goal waits");
            Deeds.Add(_em, v, DeedKind.Felled);
            Deeds.Check(_em);
            Assert.AreEqual("Lenhador de mão cheia", Deeds.TitleOf(_em, v));
            Assert.IsTrue(Milestones.Met(_em, 8), "a legend of the village");
            Assert.IsTrue(Milestones.All[8].Hidden);

            // An experienced farmer gathers more from a hive once the village has a smoker.
            Stock(Item.Smoker, 1);
            Tick(5);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Beehive, new int3(36, Floor, 22), 0, out Entity hive));
            _em.AddComponentData(hive, new Hive { Stored = 2f });
            Entity keeper = Villager(new int3(32, Floor, 22), Profession.Farmer);
            Villager tending = _em.GetComponentData<Villager>(keeper);
            tending.Experience = Professions.ExperiencedAt;
            _em.SetComponentData(keeper, tending);
            for (int i = 0; i < 600 && _em.GetComponentData<Hive>(hive).Stored >= 1f; i++) { FeedAndRest(keeper); Tick(); }
            Tick(60);
            Assert.AreEqual(3, InStock(Item.Honey) + GroundItems(Item.Honey), "two combs and half again, with the smoker");
        }

        [Test]
        public void ALadderDownACliff_IsBuiltFromTheTop_WhenNobodyIsBelow()
        {
            // A plateau four blocks high, cut off from the hall: the villager and the logs are on top.
            for (int x = 38; x <= 43; x++)
            for (int z = 24; z <= 29; z++)
            for (int y = Floor; y <= Floor + 3; y++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Stone);
            Tick();
            NavIslands.LabelAll(_em);
            var ground = new int3(30, Floor, 26);
            var top = new int3(42, Floor + 4, 28);
            VoxelReader w = VoxelReader.Create(_em);
            var path = new List<int3>();
            Assert.IsFalse(Nav.FindPath(ref w, top, new List<int3> { ground }, path), "no way down yet");
            Entity pile = StockpileOps.Create(_em, new int3(40, Floor + 4, 27), new int2(2, 2));
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(pile), Item.Log, 6);
            Entity v = Villager(top);
            var bottom = new int3(37, Floor, 26);
            Assert.IsTrue(ConstructionApi.SubmitLadder(_em, bottom, 5, out _).Ok);
            bool done = false;
            for (int i = 0; i < 6000 && !done; i++)
            {
                FeedAndRest(v);
                Tick();
                if (i % 50 != 0) continue;
                w = VoxelReader.Create(_em);
                done = true;
                for (int y = 0; y < 5; y++) done &= w.Block(bottom + new int3(0, y, 0)) == BlockIds.Ladder;
            }
            Assert.IsTrue(done, "every rung is in, hung from the top down");
            NavIslands.LabelAll(_em);
            w = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.FindPath(ref w, top, new List<int3> { ground }, path), "and now there is a way down");
        }

        /// <summary>The islands: a plateau four blocks high is cut off (and the search agrees, and
        /// no "no" is ever wrong), until a ladder goes up its side.</summary>
        [Test]
        public void Islands_KnowAPlateauIsCutOff_UntilALadderGoesUp()
        {
            for (int x = 38; x <= 43; x++)
            for (int z = 24; z <= 29; z++)
            for (int y = Floor; y <= Floor + 3; y++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Stone);
            Tick();
            NavIslands.LabelAll(_em);
            var ground = new int3(30, Floor, 24);
            var top = new int3(40, Floor + 4, 26);
            var path = new List<int3>();
            VoxelReader w = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.IsStandable(ref w, ground) && Nav.IsStandable(ref w, top));
            Assert.AreEqual(Reach.No, NavIslands.Ask(_em, ground, new List<int3> { top }), "the plateau is an island");
            Assert.IsFalse(Nav.FindPath(ref w, ground, new List<int3> { top }, path), "and the search agrees");
            Assert.AreEqual(Reach.Maybe, NavIslands.Ask(_em, ground, new List<int3> { top, new int3(34, Floor, 28) }), "one goal on the ground is enough");

            // Never a wrong "no": every pair the islands turn down, the search turns down too.
            var cells = new List<int3>();
            for (int x = 17; x <= 46; x += 3)
            for (int z = 17; z <= 30; z += 3)
            for (int y = Floor; y <= Floor + 4; y++)
                if (Nav.IsStandable(ref w, new int3(x, y, z))) cells.Add(new int3(x, y, z));
            int no = 0;
            for (int i = 0; i < cells.Count; i += 4)
            foreach (int3 b in cells)
            {
                var one = new List<int3> { b };
                if (NavIslands.Ask(_em, cells[i], one) != Reach.No) continue;
                no++;
                Assert.IsFalse(Nav.FindPath(ref w, cells[i], one, path), $"the islands said no from {cells[i]} to {b}, but there is a way");
            }
            Assert.Greater(no, 0, "some pairs were turned down");

            // A ladder up the side: one island, and the way is there.
            for (int y = Floor; y <= Floor + 3; y++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(37, y, 26), BlockIds.Ladder);
            Tick();
            NavIslands.LabelAll(_em);
            w = VoxelReader.Create(_em);
            Assert.AreEqual(Reach.Maybe, NavIslands.Ask(_em, ground, new List<int3> { top }), "the ladder joins them");
            Assert.IsTrue(Nav.FindPath(ref w, ground, new List<int3> { top }, path), "and there is a way up");
        }

        [Test]
        public void Cook_MakesStew_AtTheOven()
        {
            Stock(Item.Grain, 2);
            Stock(Item.Apple, 1);
            Entity cook = Villager(new int3(30, Floor, 24), Profession.Cook);
            int recipe = System.Array.FindIndex(Recipes.All, r => r.Out == Item.Stew && r.Origin == 0);
            Assert.GreaterOrEqual(recipe, 0);
            Assert.AreEqual("precisa de um forno", Recipes.Missing(_em, recipe));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Oven, new int3(34, Floor, 22), 0, out _));
            Entity order = ProductionApi.AddOrder(_em, recipe, OrderMode.Once, 1);
            for (int i = 0; i < 1500 && !_em.GetComponentData<ProductionOrder>(order).Finished; i++) { FeedAndRest(cook); Tick(); }
            ProductionOrder cooked = _em.GetComponentData<ProductionOrder>(order);
            Assert.IsTrue(cooked.Finished, cooked.Blocked.ToString());
            Assert.AreEqual(1, cooked.Made, "one batch of stew");
            for (int i = 0; i < 300 && InStock(Item.Stew) < 5; i++) { FeedAndRest(cook); Tick(); }
            Assert.AreEqual(2, InStock(Item.Stew), "one batch yields two servings");
            Assert.AreEqual(0, InStock(Item.Grain));
            Assert.AreEqual(0, InStock(Item.Apple));
        }

        [Test]
        public void TradeTree_RequestsOnePracticeSwordEvenBeforeMaterialsArrive()
        {
            Assert.IsFalse(ProductionApi.RequestTool(_em, Profession.Worker));
            Assert.IsTrue(ProductionApi.RequestTool(_em, Profession.Guard));
            Assert.IsFalse(ProductionApi.RequestTool(_em, Profession.Guard));
            Assert.IsTrue(ProductionApi.ToolOnOrder(_em, Recipes.Making(Item.WoodenSword)));
        }

        [Test]
        public void TradeTree_AdvancedTradesWantTheParentLevel_ButATradeDoneBeforeIsOpen()
        {
            Assert.AreEqual(Profession.Worker, Professions.Parent(Profession.Farmer), "basic trades grow from the worker");
            Assert.IsNull(Professions.Requirement(Profession.Farmer, new Hearth.Village.Villager(), default));
            var guard = new Hearth.Village.Villager { Profession = Profession.Guard, Experience = 250 };
            Assert.IsNull(Professions.Requirement(Profession.Archer, guard, default), "an experienced guard can be an archer");
            Assert.IsNotNull(Professions.Requirement(Profession.Knight, guard, default), "a knight wants an expert guard");
            Assert.IsNotNull(Professions.Requirement(Profession.Cook, new Hearth.Village.Villager(), default), "a cook wants an experienced farmer");
            Assert.IsNull(Professions.Requirement(Profession.Cook, new Hearth.Village.Villager { Profession = Profession.Farmer, Experience = 200 }, default));
            Assert.IsNull(Professions.Requirement(Profession.Smith, new Hearth.Village.Villager(), default), "the blacksmith grows from the worker");
            var kept = new TradeExperience();
            kept.Set(Profession.Knight, 40);
            Assert.IsNull(Professions.Requirement(Profession.Knight, new Hearth.Village.Villager { Profession = Profession.Farmer }, kept),
                "a trade worked in before is open again");
            // Every trade fits in the kept experience (the last ones overflowed a smaller list).
            var all = new TradeExperience();
            for (int p = 0; p < Professions.Count; p++) all.Set((Profession)p, p + 1);
            Assert.AreEqual(Professions.Count, all.Get((Profession)(Professions.Count - 1)));
            // Changing trade starts the new one from nothing; going back brings the old back.
            var v = new Hearth.Village.Villager { Profession = Profession.Farmer, Experience = 120 };
            var memory = new TradeExperience();
            TradeExperience.Switch(ref v, ref memory, Profession.Cook);
            Assert.AreEqual(0, v.Experience);
            TradeExperience.Switch(ref v, ref memory, Profession.Farmer);
            Assert.AreEqual(120, v.Experience);
        }

        [Test]
        public void TradeTree_TheCookComesFromTheFarmerOrTheFisher_AndTheBardAndSlingerFromTheWorker()
        {
            Assert.IsTrue(Professions.AltParent(Profession.Cook, out Profession alt) && alt == Profession.Fisher);
            Assert.IsFalse(Professions.AltParent(Profession.Archer, out _), "the archer has only the guard");
            Assert.IsNull(Professions.Requirement(Profession.Cook, new Hearth.Village.Villager { Profession = Profession.Fisher, Experience = 200 }, default),
                "an experienced fisher can be a cook");
            Assert.IsNotNull(Professions.Requirement(Profession.Cook, new Hearth.Village.Villager { Profession = Profession.Fisher, Experience = 50 }, default),
                "a beginner fisher cannot");
            var kept = new TradeExperience();
            kept.Set(Profession.Fisher, 250);
            Assert.IsNull(Professions.Requirement(Profession.Cook, new Hearth.Village.Villager { Profession = Profession.Guard }, kept),
                "fisher's experience kept from before counts");

            Assert.IsNull(Professions.Requirement(Profession.Bard, new Hearth.Village.Villager(), default), "the bard grows from the worker");
            Assert.IsNull(Professions.Requirement(Profession.Slinger, new Hearth.Village.Villager(), default), "the slinger grows from the worker");
            Assert.IsTrue(Professions.Tool(Profession.Bard, out Item lute) && lute == Item.Lute, "the bard's lute");
            Assert.IsTrue(Professions.Tool(Profession.Slinger, out Item sling) && sling == Item.Sling, "the slinger's sling");
            Assert.IsTrue(Professions.Fights(Profession.Slinger) && Combat.Ranged(Profession.Slinger));
            Assert.Less(Combat.Reach(Profession.Slinger), Combat.Reach(Profession.Archer), "the sling reaches less than the bow");
            Assert.Greater(Combat.Reach(Profession.Slinger), Combat.Reach(Profession.Guard));
            Assert.IsFalse(Professions.Fights(Profession.Bard));
        }

        [Test]
        public void TradeTree_ThePathRunsFromTheWorker_ThroughTheParentTheVillagerIsFurtherAlongIn()
        {
            var worker = new Hearth.Village.Villager();
            CollectionAssert.AreEqual(new[] { Profession.Worker }, Professions.PathTo(Profession.Worker, worker, default));
            CollectionAssert.AreEqual(new[] { Profession.Worker, Profession.Trapper, Profession.Cartographer },
                Professions.PathTo(Profession.Cartographer, worker, default), "not by way of the shepherd");
            CollectionAssert.AreEqual(new[] { Profession.Worker, Profession.Guard, Profession.Archer },
                Professions.PathTo(Profession.Archer, worker, default));
            Assert.IsFalse(Professions.BetterWeapon(Profession.Archer, Professions.ExpertAt - 1, out _), "the crossbow is for the expert archer");
            Assert.IsTrue(Professions.BetterWeapon(Profession.Archer, Professions.ExpertAt, out Item crossbow) && crossbow == Item.Crossbow);
            Assert.Greater(Combat.Reach(Profession.Archer, true), Combat.Reach(Profession.Archer, false));
            Assert.Greater(Combat.Attack(Profession.Archer, true), Combat.Attack(Profession.Archer));
            CollectionAssert.AreEqual(new[] { Profession.Worker, Profession.Guard, Profession.Knight },
                Professions.PathTo(Profession.Knight, worker, default), "not by way of the archer");

            CollectionAssert.AreEqual(new[] { Profession.Worker, Profession.Farmer, Profession.Cook },
                Professions.PathTo(Profession.Cook, worker, default));
            CollectionAssert.AreEqual(new[] { Profession.Worker, Profession.Fisher, Profession.Cook },
                Professions.PathTo(Profession.Cook, new Hearth.Village.Villager { Profession = Profession.Fisher }, default));
            var kept = new TradeExperience();
            kept.Set(Profession.Fisher, 50);
            CollectionAssert.AreEqual(new[] { Profession.Worker, Profession.Fisher, Profession.Cook },
                Professions.PathTo(Profession.Cook, worker, kept));
        }

        [Test]
        public void AStandingTree_IsFoundByAnyOfItsBlocks_LeavesAndFruitToo()
        {
            foreach (TreeKind kind in new[] { TreeKind.Oak, TreeKind.Pine, TreeKind.Apple })
            {
                var site = new TreeSite { Kind = kind, Size = TreeSize.Medium, Turn = 1, Base = new int3(5000 + 100 * (int)kind, 60, 5000) };
                TreeEntitySystem.Of(_em, site);
                var seen = new System.Collections.Generic.HashSet<ushort>();
                for (int i = 0; i < Flora.BoxCount(site); i++)
                {
                    Flora.Box(site, i, out int3 lo, out _, out _);
                    ushort block = Flora.TreeBlock(site, lo);
                    seen.Add(block);
                    Assert.IsTrue(TreeEntitySystem.TryContaining(_em, lo, block, out TreeSite found), $"{kind}, block {block} at {lo}");
                    Assert.AreEqual(site.Base, found.Base);
                }
                Assert.IsTrue(seen.Contains(BlockIds.Log) && seen.Contains(Flora.LeafBlock(kind)), $"{kind}: wood and leaves were tried");
                Assert.IsFalse(TreeEntitySystem.TryContaining(_em, site.Base + new int3(0, 60, 0), Flora.LeafBlock(kind), out _), "nothing above the tree");
            }
        }

        [Test]
        public void OnlyAnExpertGuard_BecomesAKnight_AndASmithForgesBars_AndAnvilWorkWaitsForAnAnvil()
        {
            var experienced = new Hearth.Village.Villager { Profession = Profession.Guard, Experience = 599 };
            var expert = new Hearth.Village.Villager { Profession = Profession.Guard, Experience = 600 };
            Assert.IsNotNull(Professions.Requirement(Profession.Knight, experienced, default), "an experienced guard is not enough");
            Assert.IsNull(Professions.Requirement(Profession.Knight, expert, default), "an expert one can");
            var kept = new TradeExperience();
            kept.Set(Profession.Guard, 700);
            Assert.IsNull(Professions.Requirement(Profession.Knight, new Hearth.Village.Villager { Profession = Profession.Farmer }, kept),
                "guard's experience kept from before counts");
            Assert.IsNull(Professions.Requirement(Profession.Guard, expert, default));

            // An experienced guard is turned down. The same villager qualifies at expert level.
            Stock(Item.Shield, 1);
            Entity v = Villager(new int3(30, Floor, 24), Profession.Guard);
            Villager guard = _em.GetComponentData<Villager>(v);
            guard.Experience = 599;
            _em.SetComponentData(v, guard);
            FeedAndRest(v);
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Knight, Pending = true });
            Tick(20);
            Assert.AreEqual(Profession.Guard, _em.GetComponentData<Hearth.Village.Villager>(v).Profession, "still a guard");
            Assert.IsFalse(_em.GetComponentData<ProfessionRequest>(v).Pending, "the request was rejected");
            Assert.AreEqual(1, InStock(Item.Shield), "the rejected request consumed no tool");
            guard = _em.GetComponentData<Villager>(v);
            guard.Experience = 600;
            _em.SetComponentData(v, guard);
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Knight, Pending = true });
            for (int i = 0; i < 600 && _em.GetComponentData<Villager>(v).Profession != Profession.Knight; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Knight, _em.GetComponentData<Villager>(v).Profession);
            Assert.AreEqual(0, InStock(Item.Shield), "the new knight picked up the tool");

            // An experienced smith smelts iron bars from ore and a log in the smelter (Stonehearth).
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Smelter, new int3(34, Floor, 22), 0, out _, built: true));
            Stock(Item.IronOre, 2);
            Stock(Item.Log, 1);
            Entity smith = Villager(new int3(32, Floor, 26), Profession.Smith);
            Hearth.Village.Villager s = _em.GetComponentData<Hearth.Village.Villager>(smith);
            s.Experience = 200;
            _em.SetComponentData(smith, s);
            int bar = System.Array.FindIndex(Recipes.All, r => r.Out == Item.IronBar);
            Assert.IsNull(Recipes.Missing(_em, bar), "a smith and a smelter: nothing missing");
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
        public void ASmith_ForgesAtTheAnvil_HeatingAndQuenchingInTheForge()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Anvil, new int3(38, Floor, 25), 0, out Entity anvil, built: true));
            Entity smith = Villager(new int3(32, Floor, 26), Profession.Smith);
            Hearth.Village.Villager s = _em.GetComponentData<Hearth.Village.Villager>(smith);
            s.Experience = 199;
            // Leave the crafted pickaxe in stock so this test can inspect the delivery.
            WorkRules.SetOwn(ref s, WorkKind.Mine, false);
            _em.SetComponentData(smith, s);
            Stock(Item.IronBar, 2);
            Stock(Item.Log, 1);
            int pick = System.Array.FindIndex(Recipes.All, r => r.Out == Item.IronPickaxe);
            Assert.IsTrue(Recipes.All[pick].Forged, "tools are forged");
            Assert.AreEqual("precisa de um ferreiro experiente", Recipes.Missing(_em, pick));
            s.Experience = 200;
            _em.SetComponentData(smith, s);
            Assert.AreEqual("precisa de uma forja perto da bigorna", Recipes.Missing(_em, pick), "an anvil alone is not enough");

            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Forge, new int3(34, Floor, 22), 0, out Entity forge, built: true));
            Assert.AreEqual(forge, Smithing.ForgeNear(_em, anvil), "the forge is near the anvil");
            Assert.IsNull(Recipes.Missing(_em, pick), "a smith, an anvil and a forge by it: nothing missing");
            Entity order = ProductionApi.AddOrder(_em, pick, OrderMode.Once, 1);
            bool heated = false, shaped = false, quenched = false, lit = false;
            for (int i = 0; i < 3000 && !_em.GetComponentData<ProductionOrder>(order).Finished; i++)
            {
                FeedAndRest(smith);
                Tick();
                VillagerTask t = _em.GetComponentData<VillagerTask>(smith);
                if (t.Kind != TaskKind.Craft) continue;
                heated |= t.Step == 6;
                shaped |= t.Step == 5 && heated;
                quenched |= t.Step == 7 && shaped;
                lit |= Smithing.IsLit(forge);
            }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(order).Finished, _em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
            Assert.IsTrue(heated && shaped && quenched, $"heated in the forge {heated}, shaped on the anvil {shaped}, quenched in the forge {quenched}");
            Assert.IsTrue(lit, "the forge burns while the metal is in it");
            Tick(100);
            Assert.AreEqual(1, InStock(Item.IronPickaxe), "an iron pickaxe");
            Assert.AreEqual(0, InStock(Item.IronBar), "the bars went into it");
        }

        [Test]
        public void AStall_IsEnteredByItsOpenSides_AndASellerMindsItWhileATravellerShops()
        {
            Entity colony = Colony.Ensure(_em);
            if (!_em.HasComponent<ColonyBanner>(colony)) _em.AddComponentData(colony, new ColonyBanner { Cell = new int3(30, Floor, 24) });
            var stallAt = new int3(40, Floor, 26);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.MarketStall, stallAt, 0, out Entity stall, built: true));
            Tick();
            // Three by three (40..42, 26..28), the counter on +z: ways in on both sides and the back,
            // the corners beside them too, never over the counter.
            var spots = new System.Collections.Generic.List<int3>();
            VoxelReader w = VoxelReader.Create(_em);
            Stalls.Entrances(_em, ref w, stall, spots);
            Assert.Contains(new int3(43, Floor, 27), spots, "the +x side");
            Assert.Contains(new int3(39, Floor, 27), spots, "the -x side");
            Assert.Contains(new int3(41, Floor, 25), spots, "the back");
            Assert.Contains(new int3(39, Floor, 25), spots, "a corner beside an open side");
            Assert.IsFalse(spots.Contains(new int3(41, Floor, 29)), "not over the counter");

            // Shelves on both sides: only the back (and its corners) is a way in.
            MechanicsApi.SetClosed(_em, stall, (ushort)((1 << 0) | (1 << 4)));
            MechanicalPart part = _em.GetComponentData<MechanicalPart>(stall);
            Assert.IsTrue(Stalls.HasShelf(part, 0) && Stalls.HasShelf(part, 4) && !Stalls.HasShelf(part, 6));
            w = VoxelReader.Create(_em);
            Stalls.Entrances(_em, ref w, stall, spots);
            Assert.Greater(spots.Count, 0);
            Assert.IsTrue(spots.TrueForAll(c => c.z == 25), "only the back's row: " + string.Join(" ", spots));

            // Goods on it and a traveller who has not shopped: someone goes in behind the counter.
            Entity store = Entity.Null;
            using (var q = _em.CreateEntityQuery(typeof(Stockpile)))
            using (var piles = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity p in piles)
                    if (_em.GetComponentData<Stockpile>(p).Container == stall) store = p;
            StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(store), Item.Bread, 4);
            Entity seller = Villager(new int3(36, Floor, 22));
            Entity traveller = ColonySetup.SpawnVillager(_em, "Viajante", new int3(30, Floor, 24), Profession.Worker, 4242u, trader: true);
            _em.AddComponentData(traveller, new Traveller { LeaveAt = 1e9, Exit = new int3(30, Floor, 24) });
            bool inside = false;
            for (int i = 0; i < 1500 && !inside; i++)
            {
                FeedAndRest(seller);
                Tick();
                VillagerTask t = _em.GetComponentData<VillagerTask>(seller);
                inside = t.Kind == TaskKind.TendStall && t.Step == 2 && _em.GetComponentData<VillagerBody>(seller).Feet.Equals(Stalls.Middle(part));
            }
            Assert.IsTrue(inside, "a seller stands in the middle behind the counter");

            // The traveller buys; with nobody left to sell to, the seller comes out by a way in.
            for (int i = 0; i < 3000 && _em.GetComponentData<VillagerTask>(seller).Kind == TaskKind.TendStall; i++) { FeedAndRest(seller); Tick(); }
            Assert.AreNotEqual(TaskKind.TendStall, _em.GetComponentData<VillagerTask>(seller).Kind, "done selling");
            Assert.IsTrue(_em.GetComponentData<Traveller>(traveller).Shopped, "the traveller bought");
            Assert.IsFalse(Stalls.Inside(_em, _em.GetComponentData<VillagerBody>(seller).Feet, out _), "out from behind the counter");
        }

        [Test]
        public void AnArcher_KeepsWatchAtALookoutPost_OnlyByAWayUp()
        {
            // A tower of stone, two by two and five tall, with a lookout post on top.
            for (int y = Floor; y <= Floor + 4; y++)
            for (int x = 36; x <= 37; x++)
            for (int z = 22; z <= 23; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Stone);
            Tick();
            var post = new int3(36, Floor + 5, 22);
            Assert.IsTrue(Lookouts.Toggle(_em, post, out bool added) && added, "a post marked");
            VoxelReader w = VoxelReader.Create(_em);
            Assert.GreaterOrEqual(Lookouts.Height(ref w, post), 5, "five blocks above the ground around");
            Assert.Greater(Lookouts.WarningFactor(5), 1.5f, "a raid seen well earlier from up there");
            Assert.Greater(Lookouts.ReachBonus(5), 2f, "and the bow reaching farther");

            // Nobody climbs a wall: without a way up the archer says so.
            Entity archer = Villager(new int3(30, Floor, 26), Profession.Archer);
            bool told = false;
            for (int i = 0; i < 400 && !told; i++)
            {
                FeedAndRest(archer);
                Tick();
                told = _em.GetComponentData<VillagerStatus>(archer).Text.ToString().Contains("não consigo chegar");
            }
            Assert.IsTrue(told, "without a ladder: 'não consigo chegar ao posto de vigia'");
            Assert.IsFalse(Lookouts.OnWatch(_em, archer, out _));

            // A ladder up the side: up it, and on watch at the post.
            for (int y = Floor; y <= Floor + 5; y++) VoxelWorldBootstrap.RequestEdit(_em, new int3(35, y, 22), BlockIds.Ladder);
            Tick();
            bool onWatch = false;
            for (int i = 0; i < 3000 && !onWatch; i++)
            {
                FeedAndRest(archer);
                Tick();
                onWatch = Lookouts.OnWatch(_em, archer, out _);
            }
            Assert.IsTrue(onWatch, "up the ladder and keeping watch: " + _em.GetComponentData<VillagerStatus>(archer).Text);
            Assert.AreEqual(post, _em.GetComponentData<VillagerBody>(archer).Feet);

            // Taking the post away sends them down to other things.
            Lookouts.Toggle(_em, post, out _);
            Tick(4);
            Assert.AreNotEqual(TaskKind.Lookout, _em.GetComponentData<VillagerTask>(archer).Kind);
        }

        [TestCase(Profession.Worker)]
        [TestCase(Profession.Carpenter)]
        public void Villager_EquipsIronToolsSeparately_ForAllowedWork(Profession profession)
        {
            Stock(Item.IronPickaxe, 1);
            Stock(Item.IronAxe, 2);
            Entity v = Villager(new int3(30, Floor, 24), profession);
            var villager = _em.GetComponentData<Villager>(v);
            WorkRules.SetOwn(ref villager, WorkKind.Chop, false);
            _em.SetComponentData(v, villager);
            for (int i = 0; i < 600 && !_em.GetComponentData<ToolGrade>(v).IronPickaxe; i++)
            {
                FeedAndRest(v);
                Tick();
            }

            ToolGrade pickaxe = _em.GetComponentData<ToolGrade>(v);
            Assert.IsTrue(pickaxe.IronPickaxe);
            Assert.IsFalse(pickaxe.IronAxe, "does not equip an axe while woodcutting is off");
            Assert.AreEqual(0, InStock(Item.IronPickaxe));
            Assert.AreEqual(2, InStock(Item.IronAxe));
            VillagerTask before = _em.GetComponentData<VillagerTask>(v);

            void CheckSpeed(TaskKind task, ToolGrade tools, float factor)
            {
                _em.SetComponentData(v, new VillagerTask { Kind = task });
                _em.SetComponentData(v, default(ToolGrade));
                float withoutIron = _villagers.WorkSpeedNow(v);
                _em.SetComponentData(v, tools);
                Assert.AreEqual(withoutIron * factor, _villagers.WorkSpeedNow(v), 0.001f);
            }

            CheckSpeed(TaskKind.Mine, pickaxe, Professions.IronToolSpeed);
            CheckSpeed(TaskKind.Chop, pickaxe, 1f);

            _em.SetComponentData(v, before);
            villager = _em.GetComponentData<Villager>(v);
            WorkRules.SetOwn(ref villager, WorkKind.Chop, true);
            _em.SetComponentData(v, villager);
            for (int i = 0; i < 600 && !_em.GetComponentData<ToolGrade>(v).IronAxe; i++)
            {
                FeedAndRest(v);
                Tick();
            }

            ToolGrade both = _em.GetComponentData<ToolGrade>(v);
            Assert.IsTrue(both.IronPickaxe && both.IronAxe);
            Assert.AreEqual(1, InStock(Item.IronAxe), "each villager takes only one axe");
            CheckSpeed(TaskKind.Chop, both, Professions.IronToolSpeed);
            CheckSpeed(TaskKind.Craft, both, 1f);
            Assert.AreEqual(profession, _em.GetComponentData<Villager>(v).Profession);
            using var ground = _em.CreateEntityQuery(typeof(GroundItem));
            Assert.IsTrue(ground.IsEmpty, "equipping work tools does not drop a profession tool");
        }

        [Test]
        public void IdleVillager_TrainsAtTheDummy_UpToExperienced()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.TrainingDummy, new int3(36, Floor, 22), 0, out _, built: true));
            Entity v = Villager(new int3(30, Floor, 24), Profession.Tanner);
            Hearth.Village.Villager w = _em.GetComponentData<Hearth.Village.Villager>(v);
            w.Experience = Training.Cap - 2;
            _em.SetComponentData(v, w);
            bool trained = false;
            for (int i = 0; i < 3000; i++)
            {
                FeedAndRest(v);
                Tick();
                trained |= _em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Train;
            }
            Assert.IsTrue(trained, "with nothing to do, they practise at the dummy");
            Assert.AreEqual(Training.Cap, _em.GetComponentData<Hearth.Village.Villager>(v).Experience, "practice stops one short of expert: that takes real work");
            Assert.AreEqual(PartKind.ApprenticeBench, Training.PieceFor(Profession.Carpenter));
            Assert.AreEqual(PartKind.TrainingDummy, Training.PieceFor(Profession.Weaver));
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
            Stock(Item.Log, 200);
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
            if (done.Status != SiteStatus.Complete)
            {
                // What the team was up to when it stalled, to see why.
                VillagerSystem.LogFailures = true;
                for (int tick = 0; tick < 300; tick++) { foreach (Entity v in team) FeedAndRest(v); Tick(); }
                VillagerSystem.LogFailures = false;
                foreach (Entity v in team)
                    UnityEngine.Debug.Log($"[Stalled] {_em.GetComponentData<Hearth.Village.Villager>(v).Name} at {_em.GetComponentData<VillagerBody>(v).Feet}: {_em.GetComponentData<VillagerTask>(v).Kind} step {_em.GetComponentData<VillagerTask>(v).Step} target {_em.GetComponentData<VillagerTask>(v).Target}, status {_em.GetComponentData<VillagerStatus>(v).Text}");
            }
            Assert.AreEqual(SiteStatus.Complete, done.Status, done.Describe() + " at " + done.ReasonVoxel);
            Assert.IsTrue(sawScaffold, "the roof needed scaffolding");
            Assert.AreEqual(0, _em.GetBuffer<ScaffoldTower>(site).Length);
        }

        [Test]
        public void StoppingBuildingForEveryone_PausesTheSite_AndResumingFinishesIt()
        {
            Stock(Item.Log, 200);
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

        [TestCase(WorkKind.Mine)]
        [TestCase(WorkKind.Chop)]
        public void JobBoxes_SharedWork_RespectsPersonalChoicesAndVillageSuspension(WorkKind work)
        {
            var specialist = new Villager { Profession = Profession.Carpenter, CanHaul = true, CanBuild = true };
            var worker = new Villager { Profession = Profession.Worker, CanHaul = true, CanBuild = true };
            var rules = new ColonyRules();
            Assert.IsTrue(WorkRules.Allowed(specialist, rules, work), "specialists can take shared work");
            Assert.IsTrue(WorkRules.Allowed(worker, rules, work), "workers can take shared work");
            Assert.IsNull(WorkRules.CannotBecause(worker, work));
            Assert.IsNotNull(WorkRules.CannotBecause(worker, WorkKind.Trade), "a worker has no trade of their own");
            Assert.IsTrue(WorkRules.Allowed(specialist, rules, WorkKind.Trade), "the carpenter can work at their trade");
            WorkRules.SetOwn(ref worker, work, false);
            Assert.IsFalse(WorkRules.Allowed(worker, rules, work), "the worker opted out");
            Assert.IsTrue(WorkRules.Allowed(specialist, rules, work), "the choice applies to one villager");
            rules.Suspended = WorkRules.Bit(work);
            Assert.IsFalse(WorkRules.Allowed(specialist, rules, work), "suspended for everyone");
            Assert.IsTrue(WorkRules.Own(specialist, work), "the individual setting is unchanged");
            rules.Suspended = 0;
            Assert.IsTrue(WorkRules.Allowed(specialist, rules, work));
            Assert.IsFalse(WorkRules.Allowed(worker, rules, work), "resuming work keeps the worker's choice");
            Assert.IsTrue(WorkRules.Own(new Villager(), work), "a missing work mask in an old save enables shared work");
        }

        [Test]
        public void Windows_GoIntoAFinishedHouse_OpenByDay_AndShutInTheRain()
        {
            Stock(Item.Log, 300);
            Stock(Item.Stone, 150);
            var spec = RoomSpec.Cottage(new int3(26, Floor, 20));
            spec.Size = new int2(7, 7);
            // Fixture only: the window test starts with an already built, empty house.
            Entity owner = Colony.Ensure(_em);
            ColonyRules rules = _em.GetComponentData<ColonyRules>(owner);
            _em.SetComponentData(owner, new ColonyRules { VillagersDoTheWork = false });
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 4).Ok);
            for (int tick = 0; tick < 6000 && _em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; tick++)
                Tick();
            _em.SetComponentData(owner, rules);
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
            Entity v = Villager(new int3(30, Floor, 24), Profession.Tanner);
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
            Stock(Item.Log, 50);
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

        RaidSystem RaidWorld(int3 banner)
        {
            Entity colony = Colony.Ensure(_em);
            if (_em.HasComponent<ColonyBanner>(colony)) _em.SetComponentData(colony, new ColonyBanner { Cell = banner });
            else _em.AddComponentData(colony, new ColonyBanner { Cell = banner });
            return _world.CreateSystemManaged<RaidSystem>();
        }

        [Test]
        public void PatrolsDoNotMobilizeTheVillage()
        {
            var raids = RaidWorld(new int3(17, Floor, 17));
            var p = raids.Spawn(new int3(46, Floor, 30), RaiderKind.Raider);
            _em.AddComponentData(p, new OrcPatrol { Home = new int2(46, 30) });
            Assert.IsFalse(Defense.RaidersAround(_em));
            raids.Spawn(new int3(29, Floor, 25), RaiderKind.Raider);
            Assert.IsTrue(Defense.RaidersAround(_em));
        }

        [Test]
        public void OnlyAnUninterruptedChiefCanTakeTheBanner()
        {
            var b = new int3(24, Floor, 24);
            var raids = RaidWorld(b);
            var colony = Colony.Ensure(_em);
            raids.Spawn(b, RaiderKind.Raider);
            raids.Update();
            Assert.IsFalse(_em.HasComponent<ColonyDefeat>(colony));
            var chief = raids.Spawn(b, RaiderKind.Chief);
            for (int i = 0; i < Combat.BannerHoldSeconds / Dt - 1; i++) raids.Update();
            Assert.IsFalse(_em.HasComponent<ColonyDefeat>(colony));
            var r = _em.GetComponentData<Raider>(chief);
            double now = _em.GetComponentData<WorldTime>(colony).Seconds;
            r.StunnedUntil = now + 1;
            _em.SetComponentData(chief, r);
            raids.Update();
            Assert.AreEqual(0, _em.GetComponentData<Raider>(chief).CaptureSeconds);
            _em.SetComponentData(colony, new WorldTime { Seconds = now + 2 });
            for (int i = 0; i < Combat.BannerHoldSeconds / Dt; i++) raids.Update();
            Assert.IsTrue(_em.HasComponent<ColonyDefeat>(colony));
            Assert.AreEqual(0, _em.GetComponentData<ColonyClock>(colony).TimeScale);
        }

        [TestCase(WildAnimalKind.Deer, false)]
        [TestCase(WildAnimalKind.Rabbit, false)]
        [TestCase(WildAnimalKind.Deer, true)]
        [TestCase(WildAnimalKind.Rabbit, true)]
        public void HuntNeedsATrapperAndConsumesOneAnimal(WildAnimalKind kind, bool useArea)
        {
            var b = new int3(24, Floor, 24);
            RaidWorld(b);
            var c = Colony.Ensure(_em);
            var home = Regions.Of(b.xz);
            Fauna.Set(_em, c, new FaunaPopulation { Region = home, Deer = 1, Rabbits = 1 });
            var e = _em.CreateEntity(typeof(WildAnimal));
            _em.SetComponentData(e, new WildAnimal { Kind = kind, Health = 8, HomeRegion = home,
                Position = VillagerBody.Centre(b), WanderTarget = VillagerBody.Centre(b), NextDecision = 500 });
            Assert.IsFalse(Hunting.Mark(_em, e, true));
            Entity hunter = Villager(new int3(38, Floor, 24), Profession.Trapper);
            Assert.IsTrue(Hunting.Mark(_em, e, true));
            Assert.IsTrue(Hunting.Mark(_em, e, false));
            Assert.IsFalse(_em.GetComponentData<WildAnimal>(e).Marked);
            if (useArea)
                _em.AddComponentData(c, new HuntingArea { Min = b - new int3(12), Max = b + new int3(12) });
            else Assert.IsTrue(Hunting.Mark(_em, e, true));
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            for (int i = 0; _em.Exists(e) && i < 180; i++) { FeedAndRest(hunter); Tick(); sim.Update(); }
            Assert.IsFalse(_em.Exists(e));
            var pop = Fauna.Get(_em, c, home);
            Assert.AreEqual(kind == WildAnimalKind.Deer ? 0 : 1, pop.Deer);
            Assert.AreEqual(kind == WildAnimalKind.Rabbit ? 0 : 1, pop.Rabbits);
            using var q = _em.CreateEntityQuery(typeof(GroundItem));
            using var drops = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
            int hides = 0, meat = 0;
            foreach (var drop in drops)
            {
                if (drop.Item == Item.Hide) hides += drop.Count;
                if (drop.Item == Item.Meat) meat += drop.Count;
            }
            Assert.AreEqual(1, hides);
            Assert.AreEqual(kind == WildAnimalKind.Deer ? 2 : 1, meat);
        }

        [Test]
        public void NavBatchSearchesIndependentlyAndRejectsTruncatedPaths()
        {
            using var requests = new NativeArray<NavBatchRequest>(new[] {
                new NavBatchRequest { Start = new int3(24, Floor, 24), GoalCount = 1 },
                new NavBatchRequest { Start = new int3(30, Floor, 24), GoalCount = 1, GoalOffset = 1 }
            }, Allocator.TempJob);
            using var goals = new NativeArray<int3>(new[] { new int3(28, Floor, 24), new int3(42, Floor, 24) }, Allocator.TempJob);
            using var paths = new NativeArray<int3>(16, Allocator.TempJob);
            using var results = new NativeArray<NavBatchResult>(2, Allocator.TempJob);
            var reader = VoxelReader.Create(_em);
            var view = reader.ForJobs(_villagers.GetBufferLookup<VoxelCell>(true));
            NavBatch.Schedule(view, requests, goals, paths, results, 8).Complete();
            Assert.AreEqual(1, results[0].Found);
            Assert.AreEqual(goals[0], paths[results[0].PathLength - 1]);
            Assert.AreEqual(0, results[1].Found);
            Assert.AreEqual(1, results[1].Capped);
        }

        [TestCase(Difficulty.Normal, 42, 1)]
        [TestCase(Difficulty.Challenging, 36, 1)]
        public void TheFirstOrcRaidArrivesOnDayTwoWithoutASighting(Difficulty difficulty, int arrival, int attackers)
        {
            if (difficulty == Difficulty.Challenging) Stock(Item.Log, 8);
            int3 banner = new int3(25, Floor, 23);
            RaidSystem raids = RaidWorld(banner);
            Entity colony = Colony.Ensure(_em);
            Defense.SetRules(_em, new DefenseRules { Difficulty = difficulty });
            _em.AddComponentData(colony, new OrcCamp { Built = true, RequestedLoad = true, Location = new int2(42, 25) });
            double hour = WorldTime.DayLength / 24.0;
            _em.SetComponentData(colony, new WorldTime { Seconds = 21 * hour });
            raids.Update();
            Assert.IsFalse(_em.HasComponent<RaidWarning>(colony));
            Assert.IsFalse(Defense.RaidersAround(_em));
            _em.SetComponentData(colony, new WorldTime { Seconds = (arrival - Combat.WarningHours) * hour });
            raids.Update();
            Assert.AreEqual(arrival * hour, _em.GetComponentData<RaidWarning>(colony).ArriveAt);
            Assert.IsFalse(Defense.RaidersAround(_em));
            _em.SetComponentData(colony, new WorldTime { Seconds = arrival * hour });
            raids.Update();
            Assert.IsTrue(Defense.RaidersAround(_em));
            using var active = _em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<OrcPatrol>());
            Assert.AreEqual(attackers, active.CalculateEntityCount());
            Assert.IsFalse(_em.HasComponent<RaidWarning>(colony));
            Assert.AreEqual(1, _em.GetComponentData<OrcCamp>(colony).Raids);
        }

        [Test]
        public void APeacefulWorld_NeverSchedulesARaid_AndANormalOne_WarnsBeforeItComes()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Entity colony = Colony.Ensure(_em);
            Defense.SetRules(_em, new DefenseRules { Difficulty = Difficulty.Peaceful });
            for (int d = 0; d < 20; d++)
            {
                _em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.DayLength * d });
                raids.Update();
            }
            Assert.IsFalse(_em.HasComponent<OrcCamp>(colony) || _em.HasComponent<RaidWarning>(colony), "peaceful: no camp, no raid");

            Defense.SetRules(_em, new DefenseRules { Difficulty = Difficulty.Normal });
            raids.Update();
            Assert.IsTrue(_em.HasComponent<OrcCamp>(colony));
            var camp = _em.GetComponentData<OrcCamp>(colony);
            // The opening encounter already happened. Later raids require a sighting.
            camp.Raids = 1;
            _em.SetComponentData(colony, camp);
            double next = WorldTime.DayLength * 60;
            _em.SetComponentData(colony, new WorldTime { Seconds = next - WorldTime.DayLength });
            raids.Update();
            Assert.IsFalse(_em.HasComponent<RaidWarning>(colony), "time alone cannot launch a raid");
            camp.Provoked = true;
            camp.NextRaid = next;
            _em.SetComponentData(colony, camp);
            double hour = WorldTime.DayLength / 24.0;
            _em.SetComponentData(colony, new WorldTime { Seconds = next - 8 * hour });
            raids.Update();
            Assert.IsFalse(_em.HasComponent<RaidWarning>(colony), "not yet");
            _em.SetComponentData(colony, new WorldTime { Seconds = next - Combat.WarningHours * hour });
            raids.Update();
            Assert.IsTrue(_em.HasComponent<RaidWarning>(colony), "warned hours ahead");
            Assert.AreEqual(next, _em.GetComponentData<RaidWarning>(colony).ArriveAt, 1e-6, "and it comes when it said");
            // Noticed late (a loaded game, a long pause), the warning still gives the full hours.
            _em.RemoveComponent<RaidWarning>(colony);
            _em.SetComponentData(colony, new WorldTime { Seconds = next - 2 * hour });
            raids.Update();
            Assert.GreaterOrEqual(_em.GetComponentData<RaidWarning>(colony).ArriveAt - (next - 2 * hour), Combat.WarningHours * hour - 1e-6, "never less warning than promised");
            Assert.IsTrue(Defense.PayToll(_em, out _) || _em.GetComponentData<Treasury>(colony).Coins < Defense.TollCoins);
        }

        [Test]
        public void WithoutGuards_TheOrcsSteal_AndGo()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Stock(Item.Stone, 30);
            int before = InStock(Item.Stone);
            Entity raider = raids.Spawn(new int3(44, Floor, 28), RaiderKind.Raider);
            for (int i = 0; i < 2000 && _em.Exists(raider); i++) { Tick(); raids.Update(); }
            Assert.IsFalse(_em.Exists(raider), "it took its loot and left");
            Assert.Less(InStock(Item.Stone), before, "something was stolen");
        }

        [Test]
        public void Designs_FurnitureComesInTiers_AndAReinforcedDoorTakesIronAndHoldsLonger()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Bed, new int3(26, Floor, 20), 0, out Entity cot, built: false, check: false, style: PartStyles.Rough));
            ObjectBuild bill = _em.GetComponentData<ObjectBuild>(cot);
            Assert.AreEqual(Item.Bed, bill.Cost1, "even a cot is the carpenter's work");
            Assert.AreEqual(0, bill.Need2, "and nothing more");
            ObjectBuild common = ObjectCosts.For(PartKind.Bed, PartStyles.Common);
            Assert.AreEqual(Item.Bed, common.Cost1);
            Assert.AreEqual(Item.Log, common.Cost2, "the common one takes a log more to finish");
            Assert.AreEqual(PartStyles.Rough, _em.GetComponentData<MechanicalPart>(cot).OpeningStyle);
            ObjectBuild fine = ObjectCosts.For(PartKind.Chair, PartStyles.Fine);
            Assert.AreEqual(Item.Chair, fine.Cost1);
            Assert.AreEqual(Item.Cloth, fine.Cost2, "a fine piece takes cloth on top of the carpenter's");
            Assert.Less(PartCatalog.Beauty(PartKind.Bed, PartStyles.Rough), PartCatalog.Beauty(PartKind.Bed, PartStyles.Common));
            Assert.Greater(PartCatalog.Beauty(PartKind.Bed, PartStyles.Fine), PartCatalog.Beauty(PartKind.Bed, PartStyles.Common));
            Assert.AreEqual(PartCatalog.Beauty(PartKind.Rug), PartCatalog.Beauty(PartKind.Rug, 2), "only furniture has tiers");

            byte reinforced = PartStyles.Door(PartStyles.WorkedSurround, PartStyles.ReinforcedLeaf);
            Assert.AreEqual(PartStyles.WorkedSurround, PartStyles.Surround(reinforced));
            Assert.AreEqual(PartStyles.ReinforcedLeaf, PartStyles.Leaf(reinforced));
            Assert.AreEqual(2, PartStyles.Surround(2), "an old door's style is still its surround");
            Assert.AreEqual(0, PartStyles.Leaf(2));
            Assert.AreEqual(Item.IronBar, ObjectCosts.For(PartKind.Door, reinforced).Cost1);
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Door) * 2f, PartCatalog.ForceSeconds(PartKind.Door, reinforced));
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Door), PartCatalog.ForceSeconds(PartKind.Door, PartStyles.Door(1, 2)));
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Gate), PartCatalog.ForceSeconds(PartKind.Gate, reinforced));
        }

        [Test]
        public void AGate_HoldsTheOrcs_UntilTheyBreakIt_AndStaysBrokenUntilMended()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Stock(Item.Stone, 30);
            int before = InStock(Item.Stone);
            // A fence right across the hall (x = 32), with a gate at z = 24: the stock is behind it.
            for (int z = 16; z <= 31; z++)
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, z == 24 ? PartKind.Gate : PartKind.Fence, new int3(32, Floor, z), 2, out _, built: true));
            var gate = new int3(32, Floor, 24);
            var way = new List<int3>();
            var inside = new List<int3> { new int3(26, Floor, 20) };
            VoxelReader villager = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.FindPath(ref villager, new int3(38, Floor, 20), inside, way), "villagers walk through their gate");
            VoxelReader orc = VoxelReader.Create(_em);
            orc.Barred = true;
            Assert.IsFalse(Nav.FindPath(ref orc, new int3(38, Floor, 20), inside, way), "raiders do not");

            Entity raider = raids.Spawn(new int3(44, Floor, 24), RaiderKind.Raider);
            float atGate = 0f;
            bool forced = false;
            for (int i = 0; i < 6000 && _em.Exists(raider) && !forced; i++)
            {
                Tick(); raids.Update();
                if (!_em.Exists(raider)) break;
                Raider r = _em.GetComponentData<Raider>(raider);
                Assert.GreaterOrEqual(r.Position.x, 32f, "it does not pass a shut gate");
                if (r.HasGate) atGate = math.max(atGate, r.ForceTimer);
                orc = VoxelReader.Create(_em);
                orc.Barred = true;
                forced = !orc.IsBarrier(gate);
            }
            Assert.IsTrue(forced, "it forced the gate in the end");
            Assert.Greater(atGate, PartCatalog.ForceSeconds(PartKind.Gate) * 0.5f, "after a good while at it");
            Assert.AreEqual(before, InStock(Item.Stone), "nothing was taken while the gate held");
            for (int i = 0; i < 3000 && _em.Exists(raider); i++) { Tick(); raids.Update(); }
            Assert.IsFalse(_em.Exists(raider), "then it took its loot and left");
            Assert.Less(InStock(Item.Stone), before);
            // Broken: it stays open until a villager mends it, and nobody does while raiders are about.
            Entity part = _em.CreateEntityQuery(typeof(MechanicsState)).GetSingleton<MechanicsState>().Occupancy[gate];
            Assert.IsFalse(MechanicsSystem.IsBuilt(_em, part));
            Assert.IsTrue(_em.HasComponent<Broken>(part));
            Stock(Item.Log, 2);
            Entity mender = Villager(new int3(26, Floor, 22));
            Entity lingering = raids.Spawn(new int3(46, Floor, 18), RaiderKind.Raider);
            Assert.IsTrue(Wreckage.Waits(_em, part), "not with a raider about");
            _em.DestroyEntity(lingering);
            Assert.IsFalse(Wreckage.Waits(_em, part));
            for (int i = 0; i < 3000 && !MechanicsSystem.IsBuilt(_em, part); i++) { FeedAndRest(mender); Tick(); raids.Update(); }
            Assert.IsTrue(MechanicsSystem.IsBuilt(_em, part), "a villager mended it with a log");
            Assert.IsFalse(_em.HasComponent<Broken>(part));
            orc = VoxelReader.Create(_em);
            orc.Barred = true;
            Assert.IsTrue(orc.IsBarrier(gate), "and it bars the way again");
        }

        [Test]
        public void AnArcher_DoesNotShootThroughAWall()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            // A stone wall right across the hall, four high: the archer on one side, the orc on the other.
            for (int z = 16; z <= 31; z++)
            for (int y = Floor; y <= Floor + 3; y++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(33, y, z), BlockIds.Stone);
            Tick();
            Entity archer = Villager(new int3(31, Floor, 24), Profession.Archer);
            Entity orc = raids.Spawn(new int3(36, Floor, 24), RaiderKind.Raider);
            float full = _em.GetComponentData<Raider>(orc).Health;
            for (int i = 0; i < 300; i++) { FeedAndRest(archer); Tick(); raids.Update(); }
            Assert.IsTrue(_em.Exists(orc));
            Assert.AreEqual(full, _em.GetComponentData<Raider>(orc).Health, "five blocks away, well within the bow's reach, but behind the wall");
            // A gap in the wall in front of them: now the arrows land.
            for (int y = Floor; y <= Floor + 3; y++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(33, y, 24), BlockIds.Air);
            bool hurt = false;
            for (int i = 0; i < 600 && !hurt; i++)
            {
                FeedAndRest(archer); Tick(); raids.Update();
                hurt = !_em.Exists(orc) || _em.GetComponentData<Raider>(orc).Health < full;
            }
            Assert.IsTrue(hurt, "with a clear line the archer hits");
        }

        [Test]
        public void WallingInTheBanner_OnlyBuysTime_TheChiefBreaksThrough()
        {
            var banner = new int3(24, Floor, 24);
            RaidSystem raids = RaidWorld(banner);
            for (int x = 21; x <= 27; x++)
            for (int z = 21; z <= 27; z++)
            {
                if (x != 21 && x != 27 && z != 21 && z != 27) continue;
                for (int y = Floor; y <= Floor + 3; y++)
                    VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Planks);
            }
            Tick();
            VoxelReader w = VoxelReader.Create(_em);
            var path = new List<int3>();
            Assert.IsFalse(Nav.FindPath(ref w, new int3(40, Floor, 24), new List<int3> { banner }, path), "the banner is sealed in");
            Entity chief = raids.Spawn(new int3(40, Floor, 24), RaiderKind.Chief);
            bool reached = false;
            for (int i = 0; i < 30000 && !reached && _em.Exists(chief); i++)
            {
                Tick(); raids.Update();
                if (!_em.Exists(chief)) break;
                reached = math.distance(_em.GetComponentData<Raider>(chief).Position, VillagerBody.Centre(banner)) < 2f
                    || _em.HasComponent<ColonyDefeat>(Colony.Ensure(_em));
            }
            Assert.IsTrue(reached, "with nobody to stop it, the chief breaks the wall and reaches the banner");
        }

        Entity HeldOrc(RaidSystem raids, int3 at)
        {
            Entity orc = raids.Spawn(at, RaiderKind.Raider);
            Raider r = _em.GetComponentData<Raider>(orc);
            r.StunnedUntil = double.MaxValue; // stays where it is: only the engines decide what happens to it
            _em.SetComponentData(orc, r);
            return orc;
        }

        [Test]
        public void ABallista_ShootsOnlyWithItsCrewAtIt_AndTheCrewLearns()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Ballista, new int3(28, Floor, 23), 0, out Entity ballista, built: true));
            Entity orc = HeldOrc(raids, new int3(37, Floor, 24));
            float full = _em.GetComponentData<Raider>(orc).Health;
            Entity hand = Villager(new int3(22, Floor, 28));
            for (int i = 0; i < 400; i++) { FeedAndRest(hand); Tick(); raids.Update(); }
            Assert.AreEqual(full, _em.GetComponentData<Raider>(orc).Health, "nobody on the ballista: it does not shoot");
            Assert.AreEqual(0, SiegeEngines.Handling(_em, hand));

            SiegeEngines.Toggle(_em, ballista, _em.GetComponentData<Villager>(hand).Id);
            Assert.AreEqual(ballista, SiegeEngines.EngineOf(_em, _em.GetComponentData<Villager>(hand).Id, out _));
            bool hurt = false;
            for (int i = 0; i < 2000 && !hurt; i++)
            {
                FeedAndRest(hand); Tick(); raids.Update();
                hurt = !_em.Exists(orc) || _em.GetComponentData<Raider>(orc).Health < full;
            }
            Assert.IsTrue(hurt, "its crew walked to it and shot");
            Assert.Greater(SiegeEngines.Handling(_em, hand), 0, "and learned from the shot");
            EngineCrew fired = _em.GetComponentData<EngineCrew>(ballista);
            Assert.IsTrue(fired.HasShot && math.distance(fired.ShotFrom, fired.ShotTo) > 1f, "the bolt is there to be seen on its way");
            Assert.AreNotEqual(Profession.SiegeEngineer, _em.GetComponentData<Villager>(hand).Profession, "without changing trade");
        }

        [Test]
        public void InPeace_TheCrewPractisesAtTheEngine()
        {
            RaidWorld(new int3(24, Floor, 24));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Ballista, new int3(28, Floor, 23), 0, out Entity ballista, built: true));
            Entity hand = Villager(new int3(22, Floor, 28));
            SiegeEngines.Toggle(_em, ballista, _em.GetComponentData<Villager>(hand).Id);
            bool drilled = false;
            for (int i = 0; i < 8000 && SiegeEngines.Handling(_em, hand) == 0; i++)
            {
                FeedAndRest(hand);
                Tick();
                VillagerTask task = _em.GetComponentData<VillagerTask>(hand);
                drilled |= task.Kind == TaskKind.Operate && task.Index == 1;
            }
            Assert.IsTrue(drilled, "with nothing else to do they go and practise");
            Assert.Greater(SiegeEngines.Handling(_em, hand), 0, "and get better at it");
        }

        [Test]
        public void ACatapult_NeedsTwoHandsAndAMark_AndHitsEveryoneOnIt()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Catapult, new int3(26, Floor, 23), 0, out Entity catapult, built: true));
            MechanicalPart part = _em.GetComponentData<MechanicalPart>(catapult);
            var mark = new int3(38, Floor, 24);
            Assert.IsTrue(SiegeEngines.InRange(part, mark));
            Assert.IsFalse(SiegeEngines.InRange(part, part.Anchor + new int3(2, 0, 2)), "too near for a catapult");
            Entity onMark = HeldOrc(raids, mark);
            Entity beside = HeldOrc(raids, mark + new int3(1, 0, 1));
            Entity away = HeldOrc(raids, mark + new int3(6, 0, 4));
            float full = _em.GetComponentData<Raider>(away).Health;
            Entity loader = Villager(new int3(22, Floor, 28));
            Entity shooter = Villager(new int3(22, Floor, 26));
            int loaderId = _em.GetComponentData<Villager>(loader).Id, shooterId = _em.GetComponentData<Villager>(shooter).Id;
            SiegeEngines.Toggle(_em, catapult, shooterId);
            EngineCrew crew = SiegeEngines.CrewOf(_em, catapult);
            crew.Aim = mark;
            crew.HasAim = true;
            SiegeEngines.SetCrew(_em, catapult, crew);
            for (int i = 0; i < 600; i++) { FeedAndRest(loader); FeedAndRest(shooter); Tick(); raids.Update(); }
            Assert.IsTrue(_em.Exists(onMark) && _em.GetComponentData<Raider>(onMark).Health == full, "one hand is not enough for a catapult");

            SiegeEngines.Toggle(_em, catapult, loaderId);
            crew = SiegeEngines.CrewOf(_em, catapult);
            Assert.AreEqual(shooterId, crew.Shooter);
            Assert.AreEqual(loaderId, crew.Loader);
            bool hit = false;
            for (int i = 0; i < 2500 && !hit; i++)
            {
                FeedAndRest(loader); FeedAndRest(shooter); Tick(); raids.Update();
                hit = !_em.Exists(onMark) || _em.GetComponentData<Raider>(onMark).Health < full;
            }
            Assert.IsTrue(hit, "with both at it, the stone lands on the mark");
            Assert.IsTrue(!_em.Exists(beside) || _em.GetComponentData<Raider>(beside).Health < full, "and on whoever stands beside it");
            Assert.IsTrue(_em.Exists(away) && _em.GetComponentData<Raider>(away).Health == full, "but not on one well off the mark");
        }

        [Test]
        public void TwoGuards_BeatTwoOrcs_AndStandTheirGround()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Defense.SetRules(_em, new DefenseRules { Stance = Stance.Aggressive });
            Stock(Item.Stone, 30);
            Entity g1 = Villager(new int3(30, Floor, 22), Profession.Guard);
            Entity g2 = Villager(new int3(30, Floor, 26), Profession.Guard);
            Entity r1 = raids.Spawn(new int3(40, Floor, 22), RaiderKind.Raider);
            Entity r2 = raids.Spawn(new int3(40, Floor, 26), RaiderKind.Raider);
            var story = new System.Text.StringBuilder();
            for (int i = 0; i < 2000 && (_em.Exists(r1) || _em.Exists(r2)); i++)
            {
                FeedAndRest(g1); FeedAndRest(g2);
                Tick();
                raids.Update();
                if (i % 40 == 0)
                {
                    story.Append($"\n{i}:");
                    foreach (Entity g in new[] { g1, g2 })
                        story.Append($" g({_em.GetComponentData<VillagerBody>(g).Position.xz:0.0}, hp {_em.GetComponentData<VillagerNeeds>(g).Health:0.00}{(_em.HasComponent<KnockedOut>(g) ? " down" : "")}, {_em.GetComponentData<VillagerTask>(g).Kind})");
                    foreach (Entity r in new[] { r1, r2 })
                        if (_em.Exists(r)) { Raider rr = _em.GetComponentData<Raider>(r); story.Append($" o({rr.Position.xz:0.0}, hp {rr.Health:0.0}, {rr.State}, loot {rr.LootCount})"); }
                }
            }
            UnityEngine.Debug.Log("[Guards]" + story);
            Assert.IsFalse(_em.Exists(r1) || _em.Exists(r2), "both orcs were beaten off");
            Assert.IsTrue(_em.Exists(g1) && _em.Exists(g2), "the guards are all there");
            Assert.GreaterOrEqual(InStock(Item.Stone) + GroundItems(Item.Stone), 30, "nothing lost for good");
        }

        int GroundItems(Item item)
        {
            int n = 0;
            using var q = _em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToComponentDataArray<GroundItem>(Unity.Collections.Allocator.Temp);
            foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
            using var cq = _em.CreateEntityQuery(typeof(Carrying));
            using var hands = cq.ToComponentDataArray<Carrying>(Unity.Collections.Allocator.Temp);
            foreach (Carrying c in hands) if (c.Item == item) n += c.Count;
            return n;
        }

        double Now() => _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;

        void SetNow(double seconds)
        {
            Entity colony = Colony.Ensure(_em);
            WorldTime t = _em.GetComponentData<WorldTime>(colony);
            t.Seconds = seconds;
            _em.SetComponentData(colony, t);
        }

        [Test]
        public void AFallenVillager_IsTreatedWithABandageOrByTheHealer_OrDiesUntreated()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Entity v = Villager(new int3(30, Floor, 24));
            Entity friend = Villager(new int3(34, Floor, 24));
            Defense.KnockDown(_em, v, Now());
            for (int i = 0; i < 200; i++) { FeedAndRest(friend); Tick(); raids.Update(); }
            Assert.IsTrue(_em.HasComponent<KnockedOut>(v), "with no healer and no bandage, nobody can treat them");
            Assert.AreEqual(TaskKind.None, _em.GetComponentData<VillagerTask>(v).Kind, "lying there, deciding nothing");
            SetNow(_em.GetComponentData<KnockedOut>(v).DiesAt + 1);
            raids.Update();
            Assert.IsFalse(_em.Exists(v), "untreated, they died");
            Assert.IsTrue(Thoughts.Has(_em.GetBuffer<Thought>(friend), ThoughtKind.Mourning), "and the village mourns");

            // A bandage in the stockpile: a friend treats the next one, and it is used up.
            Stock(Item.Bandage, 1);
            Entity w = Villager(new int3(30, Floor, 26));
            Defense.KnockDown(_em, w, Now());
            for (int i = 0; i < 800 && _em.HasComponent<KnockedOut>(w); i++) { FeedAndRest(friend); Tick(); raids.Update(); }
            Assert.IsTrue(_em.Exists(w) && !_em.HasComponent<KnockedOut>(w), "treated with the bandage, up again");
            Assert.AreEqual(0, InStock(Item.Bandage), "the bandage was used");

            // The healer needs no bandage.
            Entity healer = Villager(new int3(36, Floor, 26), Profession.Healer);
            Defense.KnockDown(_em, w, Now());
            for (int i = 0; i < 800 && _em.HasComponent<KnockedOut>(w); i++) { FeedAndRest(friend); FeedAndRest(healer); Tick(); raids.Update(); }
            Assert.IsFalse(_em.HasComponent<KnockedOut>(w), "the healer treated them");
        }

        [Test]
        public void AnOrc_KillsAFallenVillagerNobodyDefends_ButNotOneAGuardStandsBy()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Entity v = Villager(new int3(30, Floor, 24));
            Defense.KnockDown(_em, v, Now());
            Entity orc = raids.Spawn(new int3(36, Floor, 24), RaiderKind.Raider);
            for (int i = 0; i < 800 && _em.Exists(v); i++) { Tick(); raids.Update(); }
            Assert.IsFalse(_em.Exists(v), "an orc standing over someone nobody defends kills them");

            // A guard (in armour) beside the next one: the orc never gets to finish them.
            Defense.SetRules(_em, new DefenseRules { Stance = Stance.Defensive, HasRally = true, Rally = new int3(30, Floor, 28) });
            Entity w = Villager(new int3(30, Floor, 28));
            Entity guard = Villager(new int3(31, Floor, 28), Profession.Guard);
            _em.AddComponentData(guard, new Equipment { Helmet = true, Vest = true });
            Defense.KnockDown(_em, w, Now());
            if (_em.Exists(orc)) _em.DestroyEntity(orc);
            Entity orc2 = raids.Spawn(new int3(35, Floor, 28), RaiderKind.Raider);
            for (int i = 0; i < 800 && _em.Exists(orc2); i++) { FeedAndRest(guard); Tick(); raids.Update(); }
            Assert.IsTrue(_em.Exists(w), "defended, they live");
        }

        [Test]
        public void ACaptor_CarriesAFallenVillagerOff_AndWithoutRescueTheOrcsKillThem()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Entity v = Villager(new int3(30, Floor, 24));
            Defense.KnockDown(_em, v, Now());
            Entity captor = raids.Spawn(new int3(40, Floor, 24), RaiderKind.Captor);
            bool carried = false;
            for (int i = 0; i < 2000 && _em.Exists(captor); i++)
            {
                Tick();
                raids.Update();
                carried |= _em.Exists(captor) && _em.GetComponentData<Raider>(captor).Carrying == v;
            }
            Assert.IsTrue(carried, "the captor picked them up");
            Assert.IsFalse(_em.Exists(captor), "and got away");
            Assert.IsTrue(_em.Exists(v) && _em.HasComponent<Captive>(v) && _em.GetComponentData<Captive>(v).AtCamp, "with them, to the camp");
            Assert.AreEqual(1, Defense.Captives(_em).Count);
            for (int i = 0; i < 30; i++) Tick();
            Assert.AreEqual(TaskKind.None, _em.GetComponentData<VillagerTask>(v).Kind, "a captive does nothing at home");
            SetNow(_em.GetComponentData<Captive>(v).KillAt + 1);
            raids.Update();
            Assert.IsFalse(_em.Exists(v), "nobody came for them in time");
        }

        [Test]
        public void ACaptor_KnockedDownOnTheWay_DropsTheVillager()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Entity v = Villager(new int3(30, Floor, 24));
            Defense.KnockDown(_em, v, Now());
            Entity captor = raids.Spawn(new int3(32, Floor, 24), RaiderKind.Captor);
            for (int i = 0; i < 600 && _em.Exists(captor) && _em.GetComponentData<Raider>(captor).Carrying == Entity.Null; i++) { Tick(); raids.Update(); }
            Assert.AreEqual(v, _em.GetComponentData<Raider>(captor).Carrying);
            Raider r = _em.GetComponentData<Raider>(captor);
            r.Health = 0.01f;
            _em.SetComponentData(captor, r);
            Entity guard = Villager((int3)math.floor(r.Position) + new int3(1, 0, 0), Profession.Guard);
            for (int i = 0; i < 60 && _em.Exists(captor); i++) { FeedAndRest(guard); Tick(); raids.Update(); }
            Assert.IsFalse(_em.Exists(captor), "the guard beat it");
            Assert.IsFalse(_em.HasComponent<Captive>(v), "and it let go");
            Assert.IsTrue(_em.HasComponent<KnockedOut>(v), "they are back on the ground, still to be treated");
        }

        [Test]
        public void ClearingTheCamp_RequiresAFullPartyAndStopsPatrols()
        {
            var raids = RaidWorld(new int3(24, Floor, 24));
            Entity colony = Colony.Ensure(_em);
            Defense.SetRules(_em, new DefenseRules { Difficulty = Difficulty.Normal });
            _em.AddComponentData(colony, new OrcCamp { Built = true, Location = new int2(42, 26) });
            Entity patrol = raids.Spawn(new int3(42, Floor, 25), RaiderKind.Raider);
            _em.AddComponentData(patrol, new OrcPatrol());
            Entity v = Villager(new int3(26, Floor, 25), Profession.Guard);
            Assert.IsFalse(Defense.ClearCamp(_em, out _));
            Assert.IsFalse(_em.HasComponent<Away>(v));
            Villager(new int3(27, Floor, 25), Profession.Knight);
            var travel = _world.CreateSystemManaged<TravelSystem>();
            Assert.IsTrue(Defense.ClearCamp(_em, out string why), why);
            Assert.IsFalse(Defense.ClearCamp(_em, out _));
            Assert.IsTrue(_em.HasComponent<OnJourney>(v), "the party sets off on the road");
            for (int i = 0; i < 1200 && _em.HasComponent<OnJourney>(v); i++) { FeedAndRest(v); Tick(); travel.Update(); }
            raids.Update();
            Assert.IsTrue(_em.GetComponentData<OrcCamp>(colony).Cleared);
            Assert.IsFalse(_em.HasComponent<OnJourney>(v), "and is back");
            Assert.IsFalse(_em.Exists(patrol));
            Assert.IsFalse(Defense.ClearCamp(_em, out _));
        }

        [Test]
        public void ARansom_OrARescueParty_BringsACaptiveHome()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Entity colony = Colony.Ensure(_em);
            Entity v = Villager(new int3(30, Floor, 24));
            _em.AddComponentData(v, new Captive { AtCamp = true, KillAt = Now() + Combat.CaptiveDays * WorldTime.DayLength });
            _em.SetComponentData(colony, new Treasury { Coins = Combat.RansomCoins + 10 });
            Assert.IsTrue(Defense.PayRansom(_em, v, out string why), why);
            Assert.IsFalse(_em.HasComponent<Captive>(v), "ransomed");
            Assert.AreEqual(10, _em.GetComponentData<Treasury>(colony).Coins);
            Assert.IsFalse(Defense.PayRansom(_em, v, out _), "and only once");

            Entity w = Villager(new int3(30, Floor, 26));
            _em.AddComponentData(w, new Captive { AtCamp = true, KillAt = Now() + Combat.CaptiveDays * WorldTime.DayLength });
            Entity g1 = Villager(new int3(32, Floor, 22), Profession.Guard);
            Entity g2 = Villager(new int3(32, Floor, 26), Profession.Knight);
            _em.AddComponentData(colony, new OrcCamp { Built = true, Location = new int2(44, 28), NextRaid = 1e9 });
            var travel = _world.CreateSystemManaged<TravelSystem>();
            Assert.IsTrue(Defense.SendRescue(_em, out why), why);
            Assert.IsTrue(_em.HasComponent<OnJourney>(g1) && _em.HasComponent<OnJourney>(g2), "the fighters set off together");
            Assert.IsTrue(Defense.PartyOut(_em));
            for (int i = 0; i < 1200 && (_em.HasComponent<OnJourney>(g1) || _em.HasComponent<OnJourney>(g2)); i++)
            {
                FeedAndRest(g1);
                FeedAndRest(g2);
                Tick();
                travel.Update();
            }
            Assert.IsFalse(_em.HasComponent<OnJourney>(g1) || _em.HasComponent<OnJourney>(g2), "back together");
            Assert.IsTrue(_em.Exists(w) && !_em.HasComponent<Captive>(w), "with the captive");
            Assert.IsFalse(_em.HasComponent<OnJourney>(w) || _em.HasComponent<Travelling>(w), "who walked home with them");
            Assert.Less(math.distance(_em.GetComponentData<VillagerBody>(w).Position.xz, new float2(32.5f, 22.5f)), 6f, "to where they left from");
        }

        [Test]
        public void PatrolRoute_GroupsAndNightShiftReachTheirOwnPoints()
        {
            var colony = Colony.Ensure(_em);
            _em.SetComponentData(colony,new WorldTime { Seconds = WorldTime.DayLength * 0.95 });
            var west = Villager(new int3(27,Floor,24),Profession.Guard);
            var east = Villager(new int3(33,Floor,24),Profession.Guard);
            var first = new int3(22,Floor,25);
            var second = new int3(25,Floor,21);
            var fixedPost = new int3(39,Floor,22);
            Patrols.Toggle(_em,1,first);
            Patrols.Toggle(_em,1,second);
            Patrols.Toggle(_em,2,fixedPost);
            Patrols.Assign(_em,west,1,true);
            Patrols.Assign(_em,east,2,true);
            bool reachedFirst = false, reachedSecond = false;
            for (int i = 0; i < 160; i++)
            {
                FeedAndRest(west); FeedAndRest(east); Tick();
                var feet = _em.GetComponentData<VillagerBody>(west).Feet;
                reachedFirst |= feet.Equals(first);
                reachedSecond |= reachedFirst && feet.Equals(second);
            }
            Assert.IsTrue(reachedSecond);
            Assert.AreEqual(fixedPost,_em.GetComponentData<VillagerBody>(east).Feet);
            _em.SetComponentData(colony,new WorldTime { Seconds = WorldTime.DayLength * 1.35 });
            Patrols.Assign(_em,west,1,false);
            Tick(20);
            Assert.AreNotEqual(TaskKind.Patrol,_em.GetComponentData<VillagerTask>(east).Kind);
            Assert.AreEqual(TaskKind.Patrol,_em.GetComponentData<VillagerTask>(west).Kind);
            Patrols.Assign(_em,east,0,false);
            Assert.AreEqual(0,_em.GetComponentData<Hearth.Village.Villager>(east).PatrolGroup);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NightWatch_WakesAndReengages(bool wolf)
        {
            var raids = RaidWorld(new int3(24,Floor,24));
            var colony = Colony.Ensure(_em);
            _em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.DayLength * 0.95 });
            var guard = Villager(new int3(23,Floor,23), Profession.Guard);
            Villager(new int3(36,Floor,23));
            var body = _em.GetComponentData<VillagerBody>(guard);
            body.Sleeping = true;
            _em.SetComponentData(guard,body);
            _em.SetComponentData(guard,new VillagerTask { Kind = TaskKind.Sleep, Step = 1 });
            var at = new int3(36, Floor, 25);
            var enemy = wolf ? _em.CreateEntity(typeof(WildAnimal)) : raids.Spawn(at, RaiderKind.Raider);
            if (wolf) _em.SetComponentData(enemy,new WildAnimal { Kind = WildAnimalKind.Wolf, Health = 10, Position = VillagerBody.Centre(at) });
            else _em.AddComponentData(enemy,new OrcPatrol { Home = at.xz });
            Tick(6);
            Assert.IsFalse(_em.GetComponentData<VillagerBody>(guard).Sleeping);
            Assert.AreEqual(enemy, _em.GetComponentData<VillagerTask>(guard).Entity);
            _em.DestroyEntity(enemy);
            Tick(12);
            var returning = raids.Spawn(at, RaiderKind.Raider);
            Tick(18);
            Assert.AreEqual(returning,_em.GetComponentData<VillagerTask>(guard).Entity);
        }

        [Test]
        public void ADefensiveGuard_StaysByTheRallyPoint()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Defense.SetRules(_em, new DefenseRules { Stance = Stance.Defensive, HasRally = true, Rally = new int3(22, Floor, 22) });
            Entity guard = Villager(new int3(22, Floor, 22), Profession.Guard);
            Entity far = raids.Spawn(new int3(46, Floor, 30), RaiderKind.Raider);
            _em.SetComponentData(far, _em.GetComponentData<Raider>(far)); // it stays far for a while
            float most = 0f;
            for (int i = 0; i < 200; i++)
            {
                FeedAndRest(guard);
                Tick();
                if (_em.Exists(far))
                {
                    Raider r = _em.GetComponentData<Raider>(far);
                    r.StunnedUntil = 1e9; // held where it is
                    _em.SetComponentData(far, r);
                }
                raids.Update();
                most = math.max(most, math.distance(_em.GetComponentData<VillagerBody>(guard).Position.xz, new float2(22.5f, 22.5f)));
            }
            Assert.LessOrEqual(most, VillagerSystem.HoldRadius + 1f, "a defensive guard does not chase far");
        }

        [Test]
        public void ADefensiveGuard_GoesToAnOrcThatIsOnAVillager_FarFromTheRallyPoint()
        {
            RaidSystem raids = RaidWorld(new int3(24, Floor, 24));
            Defense.SetRules(_em, new DefenseRules { Stance = Stance.Defensive, HasRally = true, Rally = new int3(22, Floor, 22) });
            Entity guard = Villager(new int3(22, Floor, 22), Profession.Guard);
            Entity worker = Villager(new int3(46, Floor, 27));
            Entity orc = raids.Spawn(new int3(46, Floor, 30), RaiderKind.Raider);
            float full = _em.GetComponentData<Raider>(orc).Health;
            bool struck = false;
            for (int i = 0; i < 1500 && !struck; i++)
            {
                FeedAndRest(guard); FeedAndRest(worker);
                _em.SetComponentData(worker, new VillagerTask()); // stays where the orc found them
                _em.SetComponentData(worker, new PathState());
                Tick();
                raids.Update();
                struck = !_em.Exists(orc) || _em.GetComponentData<Raider>(orc).Health < full;
            }
            Assert.IsTrue(struck, "the guard left the rally point to fight the orc beside the worker");
        }

        [Test]
        public void AJourney_ComesBackOnTime_WithFinds_AndTheRegionKnown()
        {
            Entity c = Villager(new int3(30, Floor, 24), Profession.Cartographer);
            Assert.IsFalse(Guides.StepDone(_em, 4));
            Assert.IsFalse(Journeys.Send(_em, Villager(new int3(32, Floor, 24)), out _), "only a cartographer goes");
            Assert.IsTrue(Journeys.Send(_em, c, out string why), why);
            Away away = _em.GetComponentData<Away>(c);
            Entity colony = Colony.Ensure(_em);
            float food = _em.GetComponentData<VillagerNeeds>(c).Food;
            for (int i = 0; i < 100; i++) Tick();
            Assert.IsTrue(_em.HasComponent<Away>(c), "still away");
            Assert.AreEqual(food, _em.GetComponentData<VillagerNeeds>(c).Food, 1e-5f, "away, they do not eat from the village");
            Assert.AreEqual(TaskKind.None, _em.GetComponentData<VillagerTask>(c).Kind, "nor work");
            WorldTime t = _em.GetComponentData<WorldTime>(colony);
            t.Seconds = away.ReturnAt + 1;
            _em.SetComponentData(colony, t);
            Tick();
            Assert.IsFalse(_em.HasComponent<Away>(c), "back at the set time");
            Assert.IsTrue(Journeys.Known(_em, colony, away.Region), "the region is on the map now");
            Assert.IsTrue(Guides.StepDone(_em, 4));
            Assert.Greater(GroundItems(Item.IronOre) + GroundItems(Item.CopperOre) + GroundItems(Item.Herbs) + GroundItems(Item.Sapling)
                           + GroundItems(Item.Mushroom) + GroundItems(Item.SilverOre), 0, "with finds");
        }

        /// <summary>The neighbouring towns are not known at first: a cartographer sent their way
        /// pushes the known land out that way, three regions a journey, and the town out there is
        /// met when it is reached (its first trader on the way); one the other way stays unknown.</summary>
        [Test]
        public void AnExpedition_ThatWay_MeetsTheTownOutThere_AndNoOther()
        {
            Entity c = Villager(new int3(30, Floor, 24), Profession.Cartographer);
            Entity colony = Colony.Ensure(_em);
            Entity MakeTown(string name, int2 at)
            {
                Entity e = _em.CreateEntity(typeof(Town));
                var t = new Town { Location = at, Relation = 0.1f, NextTrader = 1e12 };
                t.Name.CopyFromTruncated(name);
                _em.SetComponentData(e, t);
                return e;
            }
            Entity east = MakeTown("Leste", new int2(30 + 5 * Regions.Size, 24));
            Entity west = MakeTown("Oeste", new int2(30 - 5 * Regions.Size, 24));
            Assert.IsFalse(_em.GetComponentData<Town>(east).Known, "not known at first");
            int journeys = 0;
            while (!_em.GetComponentData<Town>(east).Known && journeys < 5)
            {
                Assert.IsTrue(Journeys.Send(_em, c, new int2(1, 0), out string why), why);
                journeys++;
                Away away = _em.GetComponentData<Away>(c);
                Assert.AreEqual(new int2(1, 0), away.Toward);
                WorldTime t = _em.GetComponentData<WorldTime>(colony);
                t.Seconds = away.ReturnAt + 1;
                _em.SetComponentData(colony, t);
                Tick();
                Assert.IsFalse(_em.HasComponent<Away>(c), "back");
            }
            Assert.IsTrue(_em.GetComponentData<Town>(east).Known, $"met after {journeys} journeys east");
            Assert.LessOrEqual(journeys, 2, "three regions a journey: a town five regions out takes two");
            Assert.Less(_em.GetComponentData<Town>(east).NextTrader, 1e12, "its first trader is on the way");
            Assert.IsFalse(_em.GetComponentData<Town>(west).Known, "the town the other way is still unknown");
        }

        [Test]
        public void AStatue_CostsCoins_CountsForTheTown_AndCheersWhoPassesBy()
        {
            Entity colony = Colony.Ensure(_em);
            _em.SetComponentData(colony, new Treasury { Coins = 100 });
            var at = new int3(34, Floor, 20);
            Assert.IsFalse(Spending.PlaceBought(_em, PartKind.Statue, at, 0, out _, out string why), "a statue costs more than a hundred coins");
            StringAssert.Contains("moedas", why);
            Assert.AreEqual(100, _em.GetComponentData<Treasury>(colony).Coins, "and nothing was taken");
            _em.SetComponentData(colony, new Treasury { Coins = 200 });
            Assert.IsTrue(Spending.PlaceBought(_em, PartKind.Statue, at, 0, out _, out why), why);
            Assert.AreEqual(200 - PartCatalog.CoinCost(PartKind.Statue), _em.GetComponentData<Treasury>(colony).Coins, "paid on placing");

            // Built (the villagers bring the stone): it counts for the town, and passers-by like it.
            int before = TownScore.Compute(_em).Total;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Fountain, new int3(38, Floor, 20), 0, out _, built: true));
            Assert.AreEqual(before + TownScore.PerMonument, TownScore.Compute(_em).Total, "only the built one counts");
            Entity v = Villager(new int3(37, Floor, 24));
            for (int i = 0; i < 120; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(Thoughts.Has(_em.GetBuffer<Thought>(v), ThoughtKind.LovelySquare), "a good thought by the square");
        }

        [Test]
        public void MarkedMushrooms_ArePicked_AndBecomeFood()
        {
            var clump = new int3(40, Floor, 26);
            VoxelWorldBootstrap.RequestEdit(_em, clump, BlockIds.Mushroom);
            Tick();
            _em.GetBuffer<HarvestOrder>(Colony.Ensure(_em)).Add(new HarvestOrder { Kind = HarvestKind.Bush, Voxel = clump });
            Entity v = Villager(new int3(30, Floor, 24));
            for (int i = 0; i < 600 && InStock(Item.Mushroom) < 1; i++)
            {
                FeedAndRest(v);
                Tick();
            }
            Assert.AreEqual(BlockIds.Air, Block(clump));
            Assert.AreEqual(1, InStock(Item.Mushroom));
            Assert.IsTrue(ItemCatalog.IsFood(Item.Mushroom), "and they can be eaten");
        }

        [Test]
        public void PlannedFurniture_ReservesSpaceAndOrdersOnlyAfterConfirmation()
        {
            var room = RoomSpec.Cottage(new int3(28, Floor, 19));
            room.Size = new int2(8,8);
            room.Windows = false;
            room.DoorSide = -1;
            Entity site;
            ConstructionApi.Drafting = true;
            try { Assert.IsTrue(ConstructionApi.SubmitRoom(_em, room, out site, builders: 0).Ok); }
            finally { ConstructionApi.Drafting = false; }
            var p = room.Corner + new int3(2,1,2);
            Assert.IsTrue(SiteFixture.Fits(_em, site, PartKind.Bed, p, 0));
            _em.AddBuffer<SiteFixture>(site).Add(new SiteFixture { Kind = PartKind.Bed, Anchor = p });
            Assert.IsFalse(SiteFixture.Fits(_em, site, PartKind.Chair, p + new int3(1,0,0), 0));
            Assert.IsFalse(SiteFixture.Fits(_em, site, PartKind.Bed, p + new int3(4,0,0), 0));
            Villager(new int3(20, Floor, 20));
            Tick(10);
            Assert.IsFalse(HasBedOrder());
            ConstructionApi.BuildDrafts(_em);
            Tick(10);
            Assert.IsTrue(HasBedOrder());
            bool HasBedOrder()
            {
                foreach (Entity e in ProductionApi.InOrder(_em))
                    if (_em.GetComponentData<ProductionOrder>(e).Recipe == Recipes.Making(Item.Bed)) return true;
                return false;
            }
        }

        [Test]
        public void Installation_RequiresCarpenterAndDeliversOnlyOneLamp()
        {
            Stock(Item.Log, 3);
            Stock(Item.Coal, 3);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(34, Floor, 22), 0, out _));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Lamp, new int3(38, Floor, 22), 0, out var lamp, built: false));
            WorkPriority.Mark(_em, lamp);
            var helper = Villager(new int3(28, Floor, 24));
            Tick(100);
            Assert.IsFalse(_em.GetComponentData<ObjectBuild>(lamp).Built);
            Assert.AreEqual(3, InStock(Item.Log));
            Entity maker = Villager(new int3(30, Floor, 24), Profession.Carpenter);
            for (int i = 0; i < 1500 && !_em.GetComponentData<ObjectBuild>(lamp).Built; i++)
            {
                FeedAndRest(helper);
                FeedAndRest(maker);
                Tick();
            }
            Assert.IsTrue(_em.GetComponentData<ObjectBuild>(lamp).Built);
            Tick(150);
            Assert.AreEqual(2, InStock(Item.Log));
            Assert.AreEqual(2, InStock(Item.Coal));
            Assert.IsFalse(_em.HasComponent<WorkFirst>(lamp));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void Installation_FirstWorkbenchNeedsNoWorkshop(bool kit)
        {
            Stock(kit ? Item.Workbench : Item.Log, 1);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(34, Floor, 22), 0, out var bench, built: false));
            var v = Villager(new int3(30, Floor, 24), kit ? Profession.Worker : Profession.Carpenter);
            for (int i = 0; i < 800 && !_em.GetComponentData<ObjectBuild>(bench).Built; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ObjectBuild>(bench).Built);
            Assert.AreEqual(0, InStock(kit ? Item.Workbench : Item.Log));
        }

        [Test]
        public void GuardSword_WoodToEnlistIronToUpgradeAndReturn()
        {
            Assert.AreEqual(Profession.Carpenter, Recipes.All[Recipes.Making(Item.WoodenSword)].Profession);
            Assert.AreEqual(Profession.Smith, Recipes.All[Recipes.Making(Item.Sword)].Profession);
            var v = Villager(new int3(26, Floor, 24));
            Stock(Item.Sword, 1);
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Guard, Pending = true });
            Tick(20);
            Assert.AreEqual(Profession.Worker, _em.GetComponentData<Hearth.Village.Villager>(v).Profession);
            Stock(Item.WoodenSword, 1);
            for (int i = 0; i < 600 && !_em.GetComponentData<Hearth.Village.Villager>(v).IronSword; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<Hearth.Village.Villager>(v).IronSword);
            Assert.Greater(Combat.Attack(Profession.Guard, true), Combat.Attack(Profession.Guard));
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Worker, Pending = true });
            for (int i = 0; i < 400 && InStock(Item.Sword) == 0; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Worker, _em.GetComponentData<Hearth.Village.Villager>(v).Profession);
            Assert.IsFalse(_em.GetComponentData<Hearth.Village.Villager>(v).IronSword);
            Assert.AreEqual(1, InStock(Item.Sword));
            Assert.AreEqual(1, InStock(Item.WoodenSword));
        }

        [Test]
        public void ArcherCrossbow_OnlyTheExpertTradesUp_AndGivesItBackWithTheBow()
        {
            var v = Villager(new int3(26, Floor, 24), Profession.Archer);
            Stock(Item.Crossbow, 1);
            for (int i = 0; i < 200; i++) { FeedAndRest(v); Tick(); }
            Assert.IsFalse(_em.GetComponentData<Hearth.Village.Villager>(v).IronSword, "an experienced archer keeps the bow");
            Assert.AreEqual(1, InStock(Item.Crossbow));
            var archer = _em.GetComponentData<Hearth.Village.Villager>(v);
            archer.Experience = Professions.ExpertAt;
            _em.SetComponentData(v, archer);
            for (int i = 0; i < 600 && !_em.GetComponentData<Hearth.Village.Villager>(v).IronSword; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<Hearth.Village.Villager>(v).IronSword, "the expert takes the crossbow");
            for (int i = 0; i < 400 && InStock(Item.Bow) == 0; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(1, InStock(Item.Bow), "and hands the bow back");
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Worker, Pending = true });
            for (int i = 0; i < 400 && InStock(Item.Crossbow) == 0; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Worker, _em.GetComponentData<Hearth.Village.Villager>(v).Profession);
            Assert.AreEqual(1, InStock(Item.Crossbow), "leaving the trade returns the crossbow");
        }

        [Test]
        public void DirectOrder_CartRescueChoosesNearestAvailableFighter()
        {
            var cell = new int3(34,Floor,24);
            Villager(new int3(33,Floor,24), Profession.Worker);
            Assert.AreEqual(Entity.Null, RoadFight.SendHelp(_em,cell));
            Villager(new int3(21,Floor,24), Profession.Archer);
            var guard = Villager(new int3(29,Floor,24), Profession.Guard);
            Assert.AreEqual(guard, RoadFight.SendHelp(_em,cell));
            Tick();
            var task = _em.GetComponentData<VillagerTask>(guard);
            Assert.AreEqual(TaskKind.MoveOrder,task.Kind);
            Assert.AreEqual(cell + new int3(1,0,3),task.Target, "beside the orc, clear of the cart");
        }

        [Test]
        public void Immigrant_WalksFromTheTownSideWithTheAdvertisedIdentity()
        {
            var em = _em;
            var colony = Colony.Ensure(em);
            var banner = new int3(27, Floor, 24);
            em.AddComponentData(colony, new ColonyBanner { Cell = banner });
            var town = em.CreateEntity(typeof(Town));
            em.SetComponentData(town, new Town { Name = "Porto", Location = new int2(120,24) });
            em.AddComponentData(colony, new PendingImmigrant { Active = true, Name = "Teste", FromTown = "Porto",
                Person = -1, Until = 300, Look = 123, Trait = Trait.Cheerful });
            Assert.IsTrue(Trade.AcceptImmigrant(em));
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager));
            var person = q.GetSingletonEntity();
            var v = em.GetComponentData<Hearth.Village.Villager>(person);
            Assert.GreaterOrEqual(em.GetComponentData<VillagerBody>(person).Feet.x, banner.x + 8);
            Assert.IsTrue(em.GetComponentData<PathState>(person).Active);
            for (int i = 0; i < 400 && em.GetComponentData<PathState>(person).Active; i++) Tick();
            Assert.LessOrEqual(math.distance((float2)banner.xz, (float2)em.GetComponentData<VillagerBody>(person).Feet.xz), 4f);
            Assert.AreEqual("Teste", v.Name.ToString());
            Assert.AreEqual(123u, v.Look);
            Assert.AreEqual(VillagerStats.FromLook(123), v.Stats, "the attributes shown on the card");
            Assert.AreEqual(Trait.Cheerful, v.Trait, "and the trait");
            Assert.IsFalse(em.GetComponentData<PendingImmigrant>(colony).Active, "the request is answered");
        }

        [Test]
        public void PersonalBench_MasonCanSetUpFromStoneAndSmallTableFitsOneCell()
        {
            Stock(Item.Stone, 1);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.MasonBench, new int3(34, Floor, 22), 0, out var bench, built: false));
            var mason = Villager(new int3(29, Floor, 23), Profession.Mason);
            for (int i = 0; i < 800 && !MechanicsSystem.IsBuilt(_em, bench); i++) { FeedAndRest(mason); Tick(); }
            Assert.IsTrue(MechanicsSystem.IsBuilt(_em, bench));
            Assert.AreEqual(0, InStock(Item.Stone));
            using var cells = new NativeList<int3>(Allocator.Temp);
            PartCatalog.Footprint(PartKind.SideTable, new int3(30, Floor, 24), 0, cells);
            Assert.AreEqual(1, cells.Length);
        }

        [Test]
        public void PersonalBench_OnlyOwnerCanWorkAndPrefersAssignedBench()
        {
            Stock(Item.Log, 4);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(38, Floor, 22), 0, out var far));
            var other = Villager(new int3(28, Floor, 24), Profession.Carpenter);
            Recipes.AssignStation(_em, far, 999999);
            Assert.AreEqual(Entity.Null, Recipes.StationFor(_em, PartKind.Workbench, 7));
            var order = ProductionApi.AddOrder(_em, Recipes.Making(Item.Table), OrderMode.Once, 1);
            Tick(60);
            Assert.AreEqual(0, _em.GetComponentData<ProductionOrder>(order).Assigned);
            int owner = _em.GetComponentData<Hearth.Village.Villager>(other).Id;
            Recipes.AssignStation(_em, far, owner);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(30, Floor, 22), 0, out var near));
            for (int i = 0; i < 120 && _em.GetComponentData<VillagerTask>(other).Kind != TaskKind.Craft; i++) Tick();
            Assert.AreEqual(far, _em.GetComponentData<VillagerTask>(other).Entity);
            Assert.AreEqual(far, Recipes.StationFor(_em, PartKind.Workbench, owner));
            Assert.AreEqual(near, Recipes.StationFor(_em, PartKind.Workbench, owner + 1));
            Recipes.AssignStation(_em, near, owner);
            Assert.AreEqual(near, Recipes.StationFor(_em, PartKind.Workbench, owner));
            Assert.AreEqual(0, _em.GetComponentData<MechanicalPart>(far).OwnerId);
        }

        [Test]
        public void Carpenter_FillsAnOrder_AtAWorkbench()
        {
            Stock(Item.Log, 3);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(34, Floor, 22), 0, out _));
            Entity v = Villager(new int3(30, Floor, 24), Profession.Carpenter);
            Entity order = ProductionApi.AddOrder(_em, Recipes.Making(Item.Chair), OrderMode.Once, 2); // a chair is one log
            for (int i = 0; i < 1200 && !_em.GetComponentData<ProductionOrder>(order).Finished; i++)
            {
                FeedAndRest(v);
                Tick();
            }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(order).Finished, _em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
            Tick(100);
            Assert.AreEqual(2, InStock(Item.Chair));
            Assert.AreEqual(1, InStock(Item.Log));
        }

        [Test]
        public void PausedOrder_IsNotWorked_AndGoesOnWhenResumed()
        {
            Stock(Item.Log, 3);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(34, Floor, 22), 0, out _));
            Entity v = Villager(new int3(30, Floor, 24), Profession.Carpenter);
            Entity order = ProductionApi.AddOrder(_em, Recipes.Making(Item.Chair), OrderMode.Once, 2);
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
            Stock(Item.Log, 20);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Workbench, new int3(34, Floor, 22), 0, out _));
            Entity v = Villager(new int3(30, Floor, 24), Profession.Carpenter);
            Entity chairs = ProductionApi.AddOrder(_em, Recipes.Making(Item.Chair), OrderMode.Once, 5);
            for (int i = 0; i < 1500 && _em.GetComponentData<ProductionOrder>(chairs).Made < 1; i++) { FeedAndRest(v); Tick(); }
            int madeBefore = _em.GetComponentData<ProductionOrder>(chairs).Made;
            Assert.GreaterOrEqual(madeBefore, 1);
            Entity table = ProductionApi.AddOrder(_em, Recipes.Making(Item.Table), OrderMode.Once, 1);
            ProductionApi.SetUrgent(_em, table, true);
            for (int i = 0; i < 1500 && !_em.GetComponentData<ProductionOrder>(table).Finished; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(table).Finished, "the urgent order is done");
            Assert.LessOrEqual(_em.GetComponentData<ProductionOrder>(chairs).Made, madeBefore + 1,
                "at most the chair in hand finished first: the urgent job went to the front");
            for (int i = 0; i < 3000 && !_em.GetComponentData<ProductionOrder>(chairs).Finished; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(_em.GetComponentData<ProductionOrder>(chairs).Finished, "and the chairs carry on afterwards");
        }

        [Test]
        public void Order_WithoutTheProfession_SaysWhy()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Oven, new int3(34, Floor, 22), 0, out _));
            Entity order = ProductionApi.AddOrder(_em, Recipes.Making(Item.Bread), OrderMode.Once, 1);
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
            Entity v = Villager(new int3(30, Floor, 24), Profession.Carpenter);
            Hearth.Village.Villager w = _em.GetComponentData<Hearth.Village.Villager>(v);
            w.Experience = 30;
            _em.SetComponentData(v, w);
            FeedAndRest(v);
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Farmer, Pending = true });
            for (int i = 0; i < 300 && _em.GetComponentData<Hearth.Village.Villager>(v).Profession != Profession.Farmer; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Farmer, _em.GetComponentData<Hearth.Village.Villager>(v).Profession);
            Assert.AreEqual(0, _em.GetComponentData<Hearth.Village.Villager>(v).Experience, "new to farming");
            Assert.AreEqual(30, _em.GetComponentData<TradeExperience>(v).Get(Profession.Carpenter), "the carpentry experience is kept");
            for (int i = 0; i < 600 && InStock(Item.Saw) == 0; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(1, InStock(Item.Saw), "the former carpenter returns their only saw");

            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Carpenter, Pending = true });
            for (int i = 0; i < 600 && _em.GetComponentData<Hearth.Village.Villager>(v).Profession != Profession.Carpenter; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Carpenter, _em.GetComponentData<Hearth.Village.Villager>(v).Profession);
            Assert.AreEqual(30, _em.GetComponentData<Hearth.Village.Villager>(v).Experience, "back to carpentry with 30, as before");
            _em.SetComponentData(v, new ProfessionRequest { Wanted = Profession.Worker, Pending = true });
            for (int i = 0; i < 600 && InStock(Item.Saw) == 0; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Worker, _em.GetComponentData<Hearth.Village.Villager>(v).Profession);
            Assert.AreEqual(1, InStock(Item.Saw), "workers also return the tool");

            Assert.AreEqual(1.10f, Retirement.Bonus(2), 1e-5f, "two retired carpenters: the active one works x1.10");
            Assert.AreEqual(1.30f, Retirement.Bonus(9), 1e-5f, "never more than +30%");
            var expert = new Hearth.Village.Villager { Profession = Profession.Carpenter, Experience = 600 };
            var experienced = new Hearth.Village.Villager { Profession = Profession.Carpenter, Experience = 599 };
            Assert.IsTrue(Retirement.CanRetire(expert));
            Assert.IsFalse(Retirement.CanRetire(experienced), "only a specialist retires");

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
            Stock(Item.Log, 300);
            Stock(Item.Stone, 150);
            var spec = RoomSpec.Cottage(new int3(26, Floor, 20));
            spec.Size = new int2(7, 7);
            // Fixture only: the window test starts with an already built, empty house.
            Entity owner = Colony.Ensure(_em);
            ColonyRules rules = _em.GetComponentData<ColonyRules>(owner);
            _em.SetComponentData(owner, new ColonyRules { VillagersDoTheWork = false });
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 4).Ok);
            for (int tick = 0; tick < 6000 && _em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; tick++)
                Tick();
            _em.SetComponentData(owner, rules);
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
            Assert.IsTrue(ConstructionApi.SubmitOpening(_em, house, wall, false, out Entity opening, 2).Ok);
            Assert.AreEqual(2, _em.GetBuffer<SiteOpening>(opening)[0].Style);
            Entity v = Villager(new int3(36, Floor, 26));
            for (int tick = 0; tick < 3000 && _em.Exists(opening) && _em.GetComponentData<ConstructionSite>(opening).Status != SiteStatus.Complete; tick++) { FeedAndRest(v); Tick(); }
            Tick(2);
            Assert.AreEqual(BlockIds.Air, Block(wall), "the wall is opened");
            Assert.AreEqual(windows + 1, Parts(PartKind.Window), "and a window fitted");
            Assert.AreEqual(2, _em.GetComponentData<MechanicalPart>(MechanicsApi.PartAt(_em, wall)).OpeningStyle);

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
        public void SummerDrought_FarmerWalksToWaterAndBackToDryPlants()
        {
            double summer = (WorldTime.DaysPerSeason+0.4)*WorldTime.DayLength;
            _em.SetComponentData(Colony.Ensure(_em),new WorldTime { Seconds=summer });
            var source=new int3(34,Floor-1,24);
            VoxelWorldBootstrap.RequestEdit(_em,source,BlockIds.Air);
            Tick();
            VoxelWorldBootstrap.RequestWater(_em,source,Water.Max);
            Tick(3);
            var farmer=Villager(new int3(24,Floor,24),Profession.Farmer);
            var f=_em.CreateEntity(typeof(Field),typeof(FieldCell));
            _em.SetComponentData(f,new Field { Min=new int3(24,Floor-1,24),Size=new int2(2,1) });
            for (int i=0;i<2;i++) _em.GetBuffer<FieldCell>(f).Add(new FieldCell { Stage=CropStage.Growing });
            WeatherSystem.Set(_em,WeatherKind.Drought,72);
            bool fetched=false;
            for (int i=0;i<600 && _em.GetBuffer<FieldCell>(f)[0].WaterDays<=0;i++)
            {
                FeedAndRest(farmer);
                Tick();
                if (_em.GetComponentData<VillagerTask>(farmer).Kind==TaskKind.WaterField &&
                    math.distance((float3)_em.GetComponentData<VillagerBody>(farmer).Feet,source)<2f) fetched=true;
            }
            Assert.IsTrue(fetched);
            Assert.Greater(_em.GetBuffer<FieldCell>(f)[1].WaterDays,0.9f);
            Assert.IsFalse(_em.GetBuffer<FieldCell>(f)[0].NeedsWater);
            Assert.Less(math.distance((float3)_em.GetComponentData<VillagerBody>(farmer).Feet,new int3(24,Floor,24)),4f);
        }

        [TestCase(0)]
        [TestCase(6)]
        public void SummerDrought_ForecastShowsSeveralDryDaysAndIrrigationPreservesGrowth(int extraFields)
        {
            double summer = WorldTime.DaysPerSeason * (double)WorldTime.DayLength;
            // A drought comes of dry days, not of the calendar: the forecast sees it coming.
            var weather = new Weather { Until = summer + 10 * WorldTime.DayLength, Seed = 7u, Dryness = 50f };
            var dryness = new float[3];
            Assert.AreEqual(0, WeatherSystem.ForecastDryness(weather, summer, dryness), "a dry summer day takes it over the line today");
            Assert.AreEqual(62f, dryness[0], 1e-4f);
            Assert.Greater(dryness[2], dryness[1]);

            _em.SetComponentData(Colony.Ensure(_em), new WorldTime { Seconds = summer });
            Villager(new int3(20, Floor, 20));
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

            Entity Plant(int x)
            {
                Entity field = _em.CreateEntity(typeof(Field), typeof(FieldCell));
                _em.SetComponentData(field, new Field { Min = new int3(x, Floor - 1, 24), Size = new int2(1, 1) });
                _em.GetBuffer<FieldCell>(field).Add(new FieldCell { Stage = CropStage.Growing });
                return field;
            }

            Entity irrigated = Plant(37);
            Entity dry = Plant(32);
            for (int i = 0; i < extraFields; i++) Plant(25 + i);
            WeatherSystem.Set(_em, WeatherKind.Drought, 72);
            Tick(50);
            float reference = _em.GetBuffer<FieldCell>(irrigated)[0].Growth;
            float slowed = _em.GetBuffer<FieldCell>(dry)[0].Growth;
            Assert.Greater(reference, 0f);
            Assert.AreEqual(reference * WeatherSystem.DroughtGrowth, slowed, 1e-5f);

            var nearbyWater = new int3(38, Floor - 1, 24);
            VoxelReader terrain = VoxelReader.Create(_em);
            Assert.GreaterOrEqual(terrain.Water(nearbyWater), Water.Max / 2);
            VoxelWorldBootstrap.RequestUnload(_em, VoxelMath.WorldToSubchunk(nearbyWater, terrain.Config.SubchunkSize));
            Tick(20);
            terrain = VoxelReader.Create(_em);
            Assert.IsFalse(terrain.IsLoaded(nearbyWater));
            float remote = _em.GetBuffer<FieldCell>(irrigated)[0].Growth - reference;
            float dryRemote = _em.GetBuffer<FieldCell>(dry)[0].Growth - slowed;
            Assert.Greater(remote, 0f);
            Assert.AreEqual(remote * WeatherSystem.DroughtGrowth, dryRemote, 1e-5f);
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
                if (Produced(Item.Carrot) >= 3) break;
            }
            Assert.GreaterOrEqual(Produced(Item.Carrot), 3, "three cells, one carrot each (carrots are food: some may be in a lunch bag)");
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
            Villager skilled = _em.GetComponentData<Villager>(novice);
            skilled.Experience = 199;
            _em.SetComponentData(novice, skilled);
            for (int i = 0; i < 200; i++) { FeedAndRest(novice); Tick(); }
            Assert.IsFalse(_em.HasBuffer<PlantedTree>(colony) && _em.GetBuffer<PlantedTree>(colony).Length > 0, "a beginner does not plant trees");
            Assert.AreEqual(1, InStock(Item.Sapling));
            Assert.AreEqual(1, _em.GetBuffer<TreePlantOrder>(colony).Length);

            skilled = _em.GetComponentData<Villager>(novice);
            skilled.Experience = 200;
            _em.SetComponentData(novice, skilled);
            for (int i = 0; i < 800 && !(_em.HasBuffer<PlantedTree>(colony) && _em.GetBuffer<PlantedTree>(colony).Length > 0); i++) { FeedAndRest(novice); Tick(); }
            Assert.IsTrue(_em.HasBuffer<PlantedTree>(colony), "the experienced farmer completed the planting order");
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
            Entity cutter = Villager(new int3(30, Floor, 22));
            for (int i = 0; i < 800 && Block(spot) == BlockIds.Log; i++) { FeedAndRest(cutter); FeedAndRest(novice); Tick(); }
            Assert.AreNotEqual(BlockIds.Log, Block(spot), "felled");
            for (int i = 0; i < 800 && InStock(Item.Log) < 3; i++) { FeedAndRest(cutter); FeedAndRest(novice); Tick(); }
            Assert.AreEqual(3, InStock(Item.Log), "a medium tree's logs");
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
            for (int i = 0; i < 800 && InStock(Item.Grain) < 6; i++)
            {
                FeedAndRest(v);
                Tick();
            }
            Assert.AreEqual(6, InStock(Item.Grain), "one grain per cell, carried to the stockpile");
        }
    }
}
