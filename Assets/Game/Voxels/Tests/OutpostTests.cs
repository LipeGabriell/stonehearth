using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class OutpostTests
    {
        [TestCase(1, 0, 0, true)]
        [TestCase(1, 1, 0, true)]
        [TestCase(0, -1, 1, true)]
        [TestCase(1, 2, 0, false)]
        [TestCase(1, -2, 0, false)]
        [TestCase(1, 0, 1, false)]
        public void CartRequiresAdjacentColumnsWithAtMostOneVoxelOfClimb(int x, int y, int z, bool valid)
        {
            int3 from = new int3(15, 24, 15);
            Assert.AreEqual(valid, Outposts.CanCartStep(from, from + new int3(x, y, z)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Ambush_VisitingEscortHoldsUntilHelpOrLoss(bool rescue)
        {
            using var world = new World("Inbound escort");
            var em = world.EntityManager;
            VoxelWorldBootstrap.CreateWorld(em,VoxelWorldBootstrap.ConfigForTest(42,WorldSizes.LegacySmallColumns));
            world.CreateSystem<BlockRegistrySystem>();
            world.CreateSystem<SubchunkStreamingSystem>();
            var colony = Colony.Ensure(em);
            int3 cart = new int3(50,4,50);
            em.AddComponentData(colony,new ColonyBanner { Cell=cart + new int3(30,0,0) });
            em.AddComponentData(colony,new OrcCamp { Location=cart.xz, Built=true });
            Entity town = em.CreateEntity(typeof(Town),typeof(OutpostRoad),typeof(VisitingStep));
            em.GetBuffer<VisitingStep>(town).Add(new VisitingStep { Step=new OutpostRoad { Cell=cart } });
            em.GetBuffer<OutpostRoad>(town).Add(new OutpostRoad { Cell=cart });
            em.SetComponentData(town,new Town { Name="Porto", Known=true, NextDay=5000, RouteReady=true,
                RequestCount=4, RequestUntil=5000, RequestReward=20,
                Visitor=new VisitingCart { Active=true, Guard=1, Cell=cart } });
            var system=world.CreateSystemManaged<TownSystem>();
            Town Step(double time)
            {
                em.SetComponentData(colony,new WorldTime { Seconds=time });
                system.Update();
                return em.GetComponentData<Town>(town);
            }
            var first=Step(100);
            Assert.Greater(first.Visitor.AmbushUntil,100);
            for (int i=1;i<=8;i++) Step(100+i);
            var held=em.GetComponentData<Town>(town).Visitor;
            Assert.AreEqual(0,held.Guard);
            Assert.AreEqual(2,held.Fight.Health);
            if (rescue) ColonySetup.SpawnVillager(em,"Dora",cart+new int3(0,0,3),Profession.Guard,42);
            for (int i=109;i<=115;i++) Step(i);
            var result=Step(first.Visitor.AmbushUntil+1);
            Assert.AreEqual(rescue,result.Visitor.Active);
            Assert.AreEqual(rescue,result.Visitor.Passed);
            Assert.AreEqual(0,result.Visitor.AmbushUntil);
            Assert.AreEqual(4,result.RequestCount);
            Assert.AreEqual(20,result.RequestReward);
            if (!rescue) Assert.Greater(result.NextTrader,first.Visitor.AmbushUntil);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TradeCart_CrossesTerrainAndDeliversOnce(bool ambush)
        {
            using var world = new World("Trade road");
            var em = world.EntityManager;
            VoxelWorldBootstrap.CreateWorld(em, VoxelWorldBootstrap.ConfigForTest(42, WorldSizes.LegacySmallColumns));
            world.CreateSystem<BlockRegistrySystem>();
            world.CreateSystem<SubchunkStreamingSystem>();
            var terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            int3 start = default;
            for (int z = 32; z < 160 && start.Equals(default); z += 4)
            for (int x = 32; x < 160 && start.Equals(default); x += 4)
            {
                var first = TerrainGenerator.Column(x,z,terrain);
                if (first.HasWater) continue;
                bool dry = true;
                for (int k=1; k<=10; k++)
                {
                    var sample = TerrainGenerator.Column(x+k,z,terrain);
                    if (sample.HasWater || sample.Surface != first.Surface) dry = false;
                }
                if (dry) start = new int3(x,first.Surface+1,z);
            }
            Assert.AreNotEqual(default(int3), start);
            var colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = start });
            em.SetComponentData(colony, new Treasury { Coins = 10 });
            em.SetComponentData(colony, new WorldTime { Seconds = 100 });
            var pile = StockpileOps.Create(em, start, new int2(2,2));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Bread, 5);
            var town = em.CreateEntity(typeof(Town),typeof(OutpostRoad));
            em.SetComponentData(town, new Town { Name = "Porto", Known = true, Location = start.xz + new int2(10,0),
                NextTrader = 5000, NextDay = 5000, RequestItem = Item.Bread, RequestCount = 4, RequestUntil = 110, RequestReward = 20 });
            var system = world.CreateSystemManaged<TownSystem>();
            system.Update();
            Assert.AreEqual(1,system.RouteSearches);
            Assert.IsTrue(Trade.FulfilRequest(em,town));
            Assert.Greater(em.GetBuffer<OutpostRoad>(town).Length, 1);
            em.SetComponentData(colony, new WorldTime { Seconds = 101 });
            system.Update();
            var moving = em.GetComponentData<Town>(town);
            Assert.AreNotEqual(start, moving.CartCell);
            Assert.IsTrue(moving.OnRoad);
            Assert.AreEqual(10, em.GetComponentData<Treasury>(colony).Coins);
            if (ambush)
            {
                em.AddComponentData(colony, new OrcCamp { Location = moving.CartCell.xz, Built = true, NextRaid = 5000 });
                em.SetComponentData(colony, new WorldTime { Seconds = 102 });
                system.Update();
                Assert.Greater(em.GetComponentData<Town>(town).AmbushUntil, 0);
                em.SetComponentData(colony, new WorldTime { Seconds = 165 });
                system.Update();
                Assert.AreEqual(moving.CartCell, em.GetComponentData<Town>(town).CartCell);
                Assert.AreEqual(2, em.GetComponentData<Town>(town).RequestCount);
                Assert.AreEqual(10, em.GetComponentData<Treasury>(colony).Coins);
            }
            em.SetComponentData(colony, new WorldTime { Seconds = 180 });
            system.Update();
            Assert.IsFalse(em.GetComponentData<Town>(town).OnRoad);
            Assert.AreEqual(ambush ? 20 : 30, em.GetComponentData<Treasury>(colony).Coins);
            Assert.IsFalse(Trade.SettleDelivery(em,town,181));
            Assert.AreEqual(1,system.RouteSearches);
            var edits = world.CreateSystem<VoxelEditSystem>();
            VoxelWorldBootstrap.RequestEdit(em,start + new int3(0,0,12),BlockIds.Planks);
            edits.Update(world.Unmanaged);
            system.Update();
            Assert.AreEqual(1,system.RouteSearches);
            for (int y=0;y<3;y++)
                VoxelWorldBootstrap.RequestEdit(em,start + new int3(5,y,0),BlockIds.Planks);
            edits.Update(world.Unmanaged);
            system.Update();
            Assert.AreEqual(2,system.RouteSearches);
            Assert.IsTrue(em.GetComponentData<Town>(town).RouteReady);
            foreach (var step in em.GetBuffer<OutpostRoad>(town))
                Assert.AreNotEqual(start.xz + new int2(5,0),step.Cell.xz);
            if (ambush) return;
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile),Item.Bread,4);
            var next = em.GetComponentData<Town>(town);
            next.RequestCount = 4;
            next.RequestItem = Item.Bread;
            next.RequestReward = 20;
            next.RequestUntil = 190;
            em.SetComponentData(town,next);
            Assert.IsTrue(Trade.FulfilRequest(em,town));
            em.SetComponentData(colony,new WorldTime { Seconds = 220 });
            system.Update();
            Assert.AreEqual(2,system.RouteSearches);
            Assert.AreEqual(50,em.GetComponentData<Treasury>(colony).Coins);
        }

        /// <summary>The neighbours stand where the game puts them, a third of the world away: the
        /// cart has to get there over real hills and round real water, not only across a meadow.</summary>
        // Test worlds (no plan, BASE-4): the widths the small, medium and large worlds had before.
        [TestCase(42, WorldSizes.LegacySmallColumns)]
        [TestCase(12345, 32)]
        [TestCase(7, 32)]
        [TestCase(42, WorldSizes.LegacyLargeColumns)]
        public void TradeCart_ReachesTheNeighboursWhereTheWorldPutsThem(int seed, int columns)
        {
            using var world = new World("Far road");
            var em = world.EntityManager;
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigForTest((ulong)seed, columns);
            VoxelWorldBootstrap.CreateWorld(em, config);
            world.CreateSystem<BlockRegistrySystem>();
            world.CreateSystem<SubchunkStreamingSystem>();
            var terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 land = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int3 start = default;
            for (int r = 0; r < land.x / 4 && start.Equals(default); r += 4)
            for (int k = 0; k < 8 && start.Equals(default); k++)
            {
                int2 at = land / 2 + (int2)math.round(new float2(math.cos(k * math.PI / 4), math.sin(k * math.PI / 4)) * r);
                var column = TerrainGenerator.Column(at.x, at.y, terrain);
                if (!column.HasWater) start = new int3(at.x, column.Surface + 1, at.y);
            }
            Assert.AreNotEqual(default(int3), start);
            var colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = start });
            em.SetComponentData(colony, new Treasury { Coins = 0 });
            em.SetComponentData(colony, new WorldTime { Seconds = 100 });
            var pile = StockpileOps.Create(em, start, new int2(3, 3));
            int count = WorldSizes.Towns(config);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Bread, 4 * count);
            var towns = new List<Entity>();
            for (int k = 0; k < count; k++)
            {
                Entity town = em.CreateEntity(typeof(Town));
                em.SetComponentData(town, new Town { Name = "Vizinho " + k, Known = true,
                    Location = TownSystem.TownSite(start.xz, land, k, count, config.Seed),
                    NextTrader = 1e9, NextDay = 1e9, RequestItem = Item.Bread, RequestCount = 4, RequestUntil = 110, RequestReward = 20 });
                Assert.IsTrue(Trade.FulfilRequest(em, town));
                towns.Add(town);
            }
            var system = world.CreateSystemManaged<TownSystem>();
            for (int second = 101; second <= 1300; second++)
            {
                em.SetComponentData(colony, new WorldTime { Seconds = second });
                system.Update();
                if (towns.TrueForAll(e => { var t = em.GetComponentData<Town>(e); return !t.OnRoad || t.RoadBlocked; })) break;
            }
            // Trade crews can hoist over natural terraces but still need dry land.
            int arrived = 0;
            foreach (Entity town in towns)
            {
                Town t = em.GetComponentData<Town>(town);
                string where = $"{t.Name} at {t.Location} from {start}: cart at {t.CartCell}, blocked {t.RoadBlocked}";
                UnityEngine.Debug.Log(where);
                Assert.AreNotEqual(start, t.CartCell, where);
                if (!t.OnRoad) { arrived++; Assert.AreEqual(0, t.RequestCount, where); continue; }
                Assert.IsTrue(t.RoadBlocked, where);
                Assert.AreEqual(4, t.RequestCount, where);
            }
            Assert.AreEqual(count, arrived, "reference routes should reach every neighbour");
            Assert.AreEqual(20 * arrived, em.GetComponentData<Treasury>(colony).Coins);
            UnityEngine.Debug.Log($"far road {seed} {columns} columns: {arrived} of {count} arrived, {system.RouteSearches} searches, {system.SearchMilliseconds:F1} ms");
        }

        [Test]
        public void ResidentsAndInTransitCargoRoundTripWithNewEntityIdentities()
        {
            using var world = new World("Outpost save");
            EntityManager em = world.EntityManager;
            Entity first = ColonySetup.SpawnVillager(em, "Dora", new int3(10, 1, 10), Profession.Worker, 42);
            int personId = em.GetComponentData<Villager>(first).Id;
            var site = new int3(65, 3, 12);
            var dto = new OutpostSave
            {
                site = new GameSave.V3(site), gate = new GameSave.V3(new int3(12, 1, 8)),
                cartCell = new GameSave.V3(new int3(33, 2, 8)), satellite = true, mayor = personId,
                food = 8, tools = 1, cargoFood = 5, trip = 1, progress = 1.4f, miningCursor = 21,
                crew = new List<int> { personId },
                goods = new List<OutpostSave.Goods> { new OutpostSave.Goods { item = (int)Item.IronOre, stored = 4, cargo = 2 } },
                road = new List<GameSave.V3> { new GameSave.V3(new int3(33, 2, 8)), new GameSave.V3(new int3(34, 3, 8)) }
            };
            Outposts.Restore(em, new List<OutpostSave> { dto });
            var saved = Outposts.Capture(em);
            Entity formerPost = Outposts.AtRegion(em, Regions.Of(site.xz));
            em.DestroyEntity(first);
            Entity next = ColonySetup.SpawnVillager(em, "Dora", new int3(10, 1, 10), Profession.Worker, 42);
            Villager villager = em.GetComponentData<Villager>(next);
            villager.Id = personId;
            em.SetComponentData(next, villager);

            Outposts.Restore(em, saved);
            Entity restored = Outposts.AtRegion(em, Regions.Of(site.xz));
            Assert.AreNotEqual(formerPost, restored);
            Assert.AreEqual(next, em.GetBuffer<OutpostCrew>(restored)[0].Villager);
            Assert.AreEqual(restored, em.GetComponentData<OutpostResident>(next).Settlement);
            Assert.IsTrue(em.HasComponent<Away>(next));
            Outpost state = em.GetComponentData<Outpost>(restored);
            Assert.AreEqual(next, state.Mayor);
            Assert.AreEqual(5, state.CargoFood);
            Assert.AreEqual(21, state.MiningCursor);
            Assert.AreEqual(2, em.GetBuffer<OutpostGoods>(restored)[0].Cargo);
            Assert.AreEqual(2, em.GetBuffer<OutpostRoad>(restored).Length);
            Assert.AreEqual(1, Outposts.SatelliteCount(em));
            state.RouteBlocked = true;
            em.SetComponentData(restored, state);
            Assert.AreEqual(0, Outposts.SatelliteCount(em));
        }

        [TestCase("escort")]
        [TestCase("aid")]
        [TestCase("loss")]
        [TestCase("peace")]
        public void Ambush_ResolvesOnceAndPreservesCargoAcrossLoad(string outcome)
        {
            using var world = new World("Road patrol");
            var em = world.EntityManager;
            VoxelWorldBootstrap.CreateWorld(em, VoxelWorldBootstrap.ConfigForTest(42, WorldSizes.LegacySmallColumns));
            world.CreateSystem<BlockRegistrySystem>();
            world.CreateSystem<SubchunkStreamingSystem>();
            var cart = new int3(50,4,50);
            var site = cart + new int3(50,0,0);
            var colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = cart });
            em.AddComponentData(colony, new OrcCamp { Location = cart.xz, Built = true });
            if (outcome == "peace") em.AddComponentData(colony, new DefenseRules { Difficulty = Difficulty.Peaceful });
            Outposts.Restore(em, new List<OutpostSave> { new OutpostSave
            {
                site = new GameSave.V3(site), cartCell = new GameSave.V3(cart), gate = new GameSave.V3(cart),
                nextRoute = 5000, nextWork = 5000,
                goods = new List<OutpostSave.Goods> { new OutpostSave.Goods { item = (int)Item.IronOre, cargo = 5 } }
            } });
            var system = world.CreateSystemManaged<OutpostSystem>();
            Entity post = Outposts.AtRegion(em, Regions.Of(site.xz));
            Entity guard = Entity.Null;
            if (outcome == "escort")
            {
                guard = ColonySetup.SpawnVillager(em, "Dora", site, Profession.Guard, 42);
                Assert.IsTrue(Outposts.Assign(em, post, guard));
                Assert.IsTrue(Outposts.SetEscort(em, post, guard));
            }
            var data = em.GetComponentData<Outpost>(post);
            data.Trip = 2;
            em.SetComponentData(post, data);
            void Step(double now)
            {
                em.SetComponentData(colony, new WorldTime { Seconds = now });
                system.Update();
            }
            Step(500);
            data = em.GetComponentData<Outpost>(post);
            Assert.AreEqual(outcome != "peace", data.AmbushUntil > 0);
            Outposts.Restore(em, Outposts.Capture(em));
            post = Outposts.AtRegion(em, Regions.Of(site.xz));
            if (outcome == "escort")
            {
                Assert.AreEqual(guard, em.GetComponentData<Outpost>(post).Escort);
                Assert.IsFalse(Outposts.Recall(em, post, guard));
            }
            if (outcome == "aid") ColonySetup.SpawnVillager(em, "Lia", cart, Profession.Archer, 43);
            Step(501);
            if (outcome == "escort" || outcome == "aid")
            {
                var fighting = em.GetComponentData<Outpost>(post);
                Assert.Greater(fighting.Fight.Health, 0);
                Assert.Less(fighting.Fight.Health, Combat.AmbushHealth);
                if (outcome == "escort") Assert.Less(em.GetComponentData<VillagerNeeds>(guard).Health, 1);
            }
            for (int second=502; second<=510; second++) Step(second);
            Assert.AreEqual(5, em.GetBuffer<OutpostGoods>(post)[0].Cargo);
            Step(561);
            Step(700);
            data = em.GetComponentData<Outpost>(post);
            Assert.AreEqual(0, data.AmbushUntil);
            Assert.AreEqual(outcome == "loss" ? 3 : 0, data.LostCargo);
            Assert.AreEqual(5 - data.LostCargo, em.GetBuffer<OutpostGoods>(post)[0].Cargo);
        }

        [Test]
        public void OutpostDispatchConsumesRealFoodAndTransfersItExactlyOnce()
        {
            using var world = new World("Outpost dispatch");
            EntityManager em = world.EntityManager;
            VoxelWorldConfig cfg = VoxelWorldBootstrap.ConfigForTest(42, WorldSizes.LegacySmallColumns);
            VoxelWorldBootstrap.CreateWorld(em, cfg);
            world.CreateSystem<BlockRegistrySystem>();
            world.CreateSystem<SubchunkStreamingSystem>();
            TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            int3 site = default;
            for (int z = 32; z < 160 && site.Equals(default); z += 8)
            for (int x = 32; x < 160 && site.Equals(default); x += 8)
            {
                TerrainColumn c = TerrainGenerator.Column(x, z, terrain);
                if (!c.HasWater) site = new int3(x, c.Surface + 1, z);
            }
            Assert.IsFalse(site.Equals(default), "The test needs a dry cart stop.");
            Entity colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = site });
            Entity resident = ColonySetup.SpawnVillager(em, "Dora", site, Profession.Worker, 42);
            int id = em.GetComponentData<Villager>(resident).Id;
            Entity pile = StockpileOps.Create(em, site + new int3(2, 0, 0), new int2(2, 1));
            var slots = em.GetBuffer<StockpileSlot>(pile);
            StockpileOps.Deposit(slots, Item.Bread, 7);
            StockpileOps.Deposit(slots, Item.Pickaxe, 1);
            Outposts.Restore(em, new List<OutpostSave> { new OutpostSave
            {
                site = new GameSave.V3(site), gate = new GameSave.V3(site), cartCell = new GameSave.V3(site),
                nextWork = WorldTime.DayLength, crew = new List<int> { id }
            } });
            var system = world.CreateSystemManaged<OutpostSystem>();
            system.Update();
            Entity post = Outposts.AtRegion(em, Regions.Of(site.xz));
            Outpost sent = em.GetComponentData<Outpost>(post);
            Assert.AreEqual(1, sent.Trip, "The route job should return one point for colocated stops.");
            Assert.AreEqual(3, sent.CargoFood);
            Assert.AreEqual(1, sent.CargoTools);
            Assert.AreEqual(4, StockpileOps.Count(em.GetBuffer<StockpileSlot>(pile), Item.Bread));
            Assert.AreEqual(0, StockpileOps.Count(em.GetBuffer<StockpileSlot>(pile), Item.Pickaxe));
            em.GetBuffer<OutpostGoods>(post).Add(new OutpostGoods { Item = Item.CopperOre, Stored = 2 });

            em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.StartOfGame.Seconds + 1 });
            system.Update();
            Outpost unloading = em.GetComponentData<Outpost>(post);
            Assert.AreEqual(2, unloading.Trip);
            Assert.AreEqual(3, unloading.Food);
            Assert.AreEqual(1, unloading.Tools);
            Assert.AreEqual(0, unloading.CargoFood);
            Assert.AreEqual(0, unloading.CargoTools);
            Assert.AreEqual(0, em.GetBuffer<OutpostGoods>(post)[0].Stored);
            Assert.AreEqual(2, em.GetBuffer<OutpostGoods>(post)[0].Cargo);

            em.AddComponentData(colony, new OrcCamp { Location = site.xz });
            em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.StartOfGame.Seconds + 2 });
            system.Update();
            Assert.IsTrue(em.GetComponentData<Outpost>(post).Contested);
            Assert.AreEqual(2, em.GetBuffer<OutpostGoods>(post)[0].Cargo);
            em.SetComponentData(colony, new OrcCamp { Location = site.xz, Cleared = true });
            for (int t = 3; t < 6; t++)
            {
                em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.StartOfGame.Seconds + t });
                system.Update();
            }
            Assert.IsFalse(em.GetComponentData<Outpost>(post).Contested);
            Assert.AreEqual(1, em.GetComponentData<Outpost>(post).Deliveries);
            Assert.AreEqual(0, em.GetBuffer<OutpostGoods>(post)[0].Cargo);
            using var groundQuery = em.CreateEntityQuery(typeof(GroundItem));
            using var ground = groundQuery.ToComponentDataArray<GroundItem>(Allocator.Temp);
            Assert.AreEqual(1, ground.Length);
            Assert.AreEqual(Item.CopperOre, ground[0].Item);
            Assert.AreEqual(2, ground[0].Count);
        }
    }
}
