using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class TownTests
    {
        [Test]
        public void BetterRelations_BringTradersMoreOften_AndCheaper()
        {
            var cold = new Town { Relation = 0f, Produces1 = Item.Stone, Produces2 = Item.Log, Wants1 = Item.Bread, Wants2 = Item.Grain };
            var friends = cold;
            friends.Relation = 1f;
            Assert.Less(Trade.VisitInterval(friends), Trade.VisitInterval(cold), "friends visit more often");
            Assert.Less(Trade.BuyPrice(friends, Item.Bed), Trade.BuyPrice(cold, Item.Bed), "and sell for less");
            Assert.LessOrEqual(Trade.BuyPrice(friends, Item.Log), Trade.BuyPrice(cold, Item.Log));
            Assert.GreaterOrEqual(Trade.SellPrice(friends, Item.Bread), Trade.SellPrice(cold, Item.Bread));
            var foes = cold;
            foes.Relation = -1f;
            Assert.Greater(Trade.VisitInterval(foes), Trade.VisitInterval(cold));
            Assert.AreEqual("amigos", Trade.Mood(friends));
            Assert.AreEqual("desconfiados", Trade.Mood(foes));
        }

        /// <summary>Test worlds (no plan, BASE-4) keep the neighbours their width had; the three
        /// sizes' towns are WorldPlanTests'.</summary>
        [TestCase(WorldSizes.LegacySmallColumns, 1)]
        [TestCase(32, 2)]
        [TestCase(WorldSizes.LegacyLargeColumns, 3)]
        public void TheWorldsSize_SetsHowManyNeighbours_AndWhereTheyStand(int columns, int towns)
        {
            using var world = new Unity.Entities.World("Sizes");
            EntityManager em = world.EntityManager;
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigForTest(42, columns);
            WorldSize size = WorldSizes.Of(config);
            Assert.AreEqual(WorldSize.Test, size);
            VoxelWorldBootstrap.CreateWorld(em, config);
            int2 land = config.WorldSizeInColumns * config.SubchunkSize.xz;
            Entity colony = Colony.Ensure(em);
            var banner = new int3(land.x / 3, 5, land.y / 2);
            em.AddComponentData(colony, new ColonyBanner { Cell = banner });
            world.CreateSystemManaged<TownSystem>().Update();
            using var q = em.CreateEntityQuery(typeof(Town));
            using var all = q.ToComponentDataArray<Town>(Allocator.Temp);
            Assert.AreEqual(towns, all.Length, $"a {columns}-column world has {towns} neighbour(s)");
            foreach (Town t in all)
            {
                Assert.IsTrue(math.all(t.Location >= 0) && math.all(t.Location < land), $"{t.Name} stands inside the land");
                Assert.Greater(math.distance((float2)t.Location, (float2)banner.xz), math.min(land.x, land.y) * 0.2f, $"{t.Name} is a fair way off");
            }
            for (int i = 0; i < all.Length; i++)
            for (int j = i + 1; j < all.Length; j++)
                Assert.Greater(math.distance((float2)all[i].Location, (float2)all[j].Location), 40f, "the towns are apart");

            // The size is in the world's save (its config is written with it).
            foreach (WorldSize playable in WorldSizes.Playable)
            {
                VoxelWorldConfig sized = VoxelWorldBootstrap.ConfigFor(42, playable);
                using var stream = new System.IO.MemoryStream();
                VoxelWorldSave.Write(stream, new VoxelWorldSaveData { Config = sized });
                stream.Position = 0;
                Assert.AreEqual(playable, WorldSizes.Of(VoxelWorldSave.Read(stream).Config));
            }
        }

        [Test]
        public void WildAnimals_AreCountedByRegion_UpToTheHabitatsCap_AndGrowBackSlowly()
        {
            Assert.Greater(Fauna.Cap(5).x, Fauna.Cap(1).x, "good grazing holds more rabbits than desert");
            Assert.AreEqual(int2.zero, Fauna.Cap(0), "no habitat, no animals");
            using var world = new Unity.Entities.World("Fauna");
            EntityManager em = world.EntityManager;
            VoxelWorldBootstrap.CreateWorld(em, VoxelWorldBootstrap.DefaultConfig(42));
            Entity colony = Colony.Ensure(em);
            // A region with some animals in it.
            int2 region = default;
            int rating = 0;
            for (int i = 0; i < 64 && rating < 2; i++) { region = new int2(i % 8, i / 8); rating = Fauna.RatingOf(em, region); }
            Assert.GreaterOrEqual(rating, 2, "some region has game");
            FaunaPopulation p = Fauna.Get(em, colony, region);
            int2 cap = Fauna.Cap(rating);
            Assert.AreEqual(cap.x, p.Rabbits);
            // EXTRA-1: births come from the females, with a male about; two bucks and a doe are taken.
            Assert.IsTrue(Fauna.Take(em, colony, region, false, female: false));
            Assert.IsTrue(Fauna.Take(em, colony, region, false, female: false));
            Assert.IsTrue(Fauna.Take(em, colony, region, false, female: true));
            Assert.AreEqual(cap.x - 3, Fauna.Get(em, colony, region).Rabbits);
            Fauna.Day(em, colony, 1);
            Assert.AreEqual(cap.x - 3, Fauna.Get(em, colony, region).Rabbits, "not every day");
            for (int day = 2; day <= 30; day++) Fauna.Day(em, colony, day);
            Assert.AreEqual(cap.x, Fauna.Get(em, colony, region).Rabbits, "back to the cap, never past it");
        }

        [Test]
        public void Coop_FedHens_LayEggs_StayInTheFence_AndUnfedOnesJustStop()
        {
            using var world = new Unity.Entities.World("Coop");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity coop = Pens.Create(em, new int3(10, 5, 10), new int2(4, 3), AnimalKind.Hen);
            for (uint i = 0; i < 3; i++) Pens.Add(em, coop, AnimalKind.Hen, i + 1);
            Pen p = em.GetComponentData<Pen>(coop);
            p.Feed = 3;
            em.SetComponentData(coop, p);
            Pens.Morning(em, 1);
            int Eggs()
            {
                int n = 0;
                using var q = em.CreateEntityQuery(typeof(GroundItem));
                using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem g in all) if (g.Item == Item.Egg) n += g.Count;
                return n;
            }
            Assert.AreEqual(3, Eggs(), "three fed hens, three eggs");
            Assert.AreEqual(0, em.GetComponentData<Pen>(coop).Feed, "a ration each");
            Pens.Morning(em, 2);
            Assert.AreEqual(3, Eggs(), "no grain: no eggs");
            Assert.AreEqual(3, Pens.Count(em, coop), "and nobody goes hungry to death");

            var random = new Unity.Mathematics.Random(3);
            for (int i = 0; i < 2000; i++) Pens.Wander(em, 0.1f, ref random);
            using (var q = em.CreateEntityQuery(typeof(Animal)))
            using (var all = q.ToComponentDataArray<Animal>(Allocator.Temp))
                foreach (Animal a in all)
                    Assert.IsTrue(em.GetComponentData<Pen>(coop).Contains((int3)math.floor(a.Position)), "inside the fence");
        }

        [Test]
        public void AilingFlock_GivesNothing_UntilTreated_OrFedAndRoomyTwoMorningsRunning()
        {
            using var world = new World("Ailing flock");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity pen = Pens.Create(em, new int3(0, 5, 0), new int2(6, 6), AnimalKind.Sheep); // room for four
            Entity sheep = Pens.Add(em, pen, AnimalKind.Sheep, 1);
            Pens.Add(em, pen, AnimalKind.Sheep, 2);
            Pens.Morning(em, 1);
            Assert.IsTrue(em.GetComponentData<Pen>(pen).IsSick, "leaving the whole flock without feed triggers an outbreak");
            Assert.AreEqual(PenCause.Hunger, em.GetComponentData<Pen>(pen).Cause);

            // Treated with tea (by someone who walked there): well the next morning, and giving again.
            Pens.Treated(em, pen, 1);
            Pen state = em.GetComponentData<Pen>(pen);
            state.Feed = 8;
            em.SetComponentData(pen, state);
            Pens.Morning(em, 2);
            Assert.IsFalse(em.GetComponentData<Pen>(pen).IsSick, "treated yesterday: well today");
            Pens.Morning(em, 3);
            Assert.Greater(em.GetComponentData<Animal>(sheep).Wool, 0f);

            // Untreated, it gets well only after two mornings in a row fed and within the cap.
            state = em.GetComponentData<Pen>(pen);
            state.Feed = 0;
            em.SetComponentData(pen, state);
            Pens.Morning(em, 4);
            Assert.IsTrue(em.GetComponentData<Pen>(pen).IsSick, "the feed ran out: sick again");
            state = em.GetComponentData<Pen>(pen);
            state.Feed = 20;
            em.SetComponentData(pen, state);
            Pens.Morning(em, 5);
            Assert.IsTrue(em.GetComponentData<Pen>(pen).IsSick, "one good morning is not enough");
            Pens.Morning(em, 6);
            Assert.IsFalse(em.GetComponentData<Pen>(pen).IsSick, "two are");
        }

        [Test]
        public void SurplusSheep_AreSoldToTheTrader_OrSlaughtered_AndThePastureKeepsItsCap()
        {
            using var world = new Unity.Entities.World("Pasture");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            Entity pasture = Pens.Create(em, new int3(0, 5, 0), new int2(4, 4), AnimalKind.Sheep);
            Assert.AreEqual(2, em.GetComponentData<Pen>(pasture).Cap, "sixteen cells, two sheep");
            for (uint i = 0; i < 4; i++) Pens.Add(em, pasture, AnimalKind.Sheep, i + 1);
            Assert.AreEqual(0, Surplus.Settle(em), "to sell, they wait for a trader");
            em.CreateEntity(typeof(TraderVisit));
            int coins = em.GetComponentData<Treasury>(colony).Coins;
            Assert.AreEqual(2, Surplus.Settle(em));
            Assert.AreEqual(2, Pens.Count(em, pasture), "back to the cap");
            Assert.AreEqual(coins + 2 * Surplus.Price(AnimalKind.Sheep), em.GetComponentData<Treasury>(colony).Coins, "the surplus became coins");

            Pen p = em.GetComponentData<Pen>(pasture);
            p.Policy = SurplusPolicy.Slaughter;
            em.SetComponentData(pasture, p);
            Pens.Add(em, pasture, AnimalKind.Sheep, 9u);
            Assert.AreEqual(1, Surplus.Settle(em));
            int meat = 0;
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in all) if (g.Item == Item.Meat) meat += g.Count;
            Assert.AreEqual(3, meat, "the meat goes to the stock");

            // Fed, with a ram (EXTRA-1: young only from a couple), but full: no young past the cap.
            p.Feed = 1000;
            em.SetComponentData(pasture, p);
            Pens.Add(em, pasture, AnimalKind.Sheep, 30u, female: false);
            for (int day = 1; day <= 60; day++) Pens.Morning(em, day);
            Assert.AreEqual(0, HerdCount.Of(em, pasture).Young, "no lamb in a full pasture");
            Assert.LessOrEqual(Pens.Count(em, pasture), em.GetComponentData<Pen>(pasture).Cap + 1);
        }

        [Test]
        public void Berries_Spoil_InTheOpen_ButKeepInTheGranary()
        {
            using var world = new Unity.Entities.World("Spoil");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity open = StockpileOps.Create(em, new int3(0, 5, 0), new int2(2, 2));
            Entity chest = StockpileOps.Create(em, new int3(10, 5, 0), new int2(2, 1));
            Stockpile c = em.GetComponentData<Stockpile>(chest);
            c.Protected = true;
            em.SetComponentData(chest, c);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(open), Item.Berries, 10);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(open), Item.Grain, 10);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(chest), Item.Berries, 10);
            int days = 0;
            while (StockpileOps.Count(em.GetBuffer<StockpileSlot>(open), Item.Berries) > 0 && days < 30) { Spoilage.Day(em); days++; }
            Assert.AreEqual(4, days, "25% spoilage per day with the open stockpile mouse penalty");
            Assert.AreEqual(10, StockpileOps.Count(em.GetBuffer<StockpileSlot>(chest), Item.Berries), "in the chest they are still good");
            Assert.AreEqual(10, StockpileOps.Count(em.GetBuffer<StockpileSlot>(open), Item.Grain), "grain keeps");
            int chestDays = days;
            while (StockpileOps.Count(em.GetBuffer<StockpileSlot>(chest), Item.Berries) > 0 && chestDays < 60) { Spoilage.Day(em); chestDays++; }
            Assert.AreEqual(16, chestDays, "a chest applies one quarter of the base spoilage rate");

            // The oldest stack goes first.
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(open);
            slots.Clear();
            slots.Add(new StockpileSlot { Item = Item.Bread, Count = 5, Spoil = 0.1f });
            slots.Add(new StockpileSlot { Item = Item.Bread, Count = 5, Spoil = 0.6f });
            StockpileOps.Withdraw(slots, Item.Bread, 3);
            Assert.AreEqual(2, slots[1].Count, "the older bread is eaten first");
            Assert.AreEqual(5, slots[0].Count);
        }

        [Test]
        public void Caravan_WithdrawsOnceAndPaysOnlyAfterTravel()
        {
            using var world = new Unity.Entities.World("Caravan");
            var em = world.EntityManager;
            var colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = new int3(10, 5, 10) });
            em.SetComponentData(colony, new Treasury { Coins = 10 });
            em.SetComponentData(colony, new WorldTime { Seconds = 20 });
            var pile = StockpileOps.Create(em, new int3(10, 5, 12), new int2(2, 2));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Bread, 10);
            var town = em.CreateEntity(typeof(Town));
            em.SetComponentData(town, new Town { Known = true, Name = "Porto", Location = new int2(266, 10),
                RequestItem = Item.Bread, RequestCount = 4, RequestReward = 30, RequestUntil = 21 });
            Assert.IsTrue(Trade.FulfilRequest(em, town));
            Assert.IsFalse(Trade.FulfilRequest(em, town));
            Assert.AreEqual(6, StockpileOps.Count(em.GetBuffer<StockpileSlot>(pile), Item.Bread));
            double eta = em.GetComponentData<Town>(town).DeliveryAt;
            Assert.AreEqual(20 + WorldTime.DayLength * 0.5, eta, 0.01);
            Assert.IsFalse(Trade.SettleDelivery(em, town, eta - 1));
            Assert.AreEqual(10, em.GetComponentData<Treasury>(colony).Coins);
            Assert.IsFalse(Trade.SettleDelivery(em, town, eta), "time alone cannot deliver a cart");
            var arrived = em.GetComponentData<Town>(town);
            arrived.OnRoad = false;
            em.SetComponentData(town, arrived);
            Assert.IsTrue(Trade.SettleDelivery(em, town, eta));
            Assert.IsFalse(Trade.SettleDelivery(em, town, eta));
            Assert.AreEqual(40, em.GetComponentData<Treasury>(colony).Coins);
        }

        [Test]
        public void BlockedCart_ComesHomeWithItsCargo_AndIsNotPaid()
        {
            using var world = new Unity.Entities.World("Recall");
            var em = world.EntityManager;
            var colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = new int3(10, 5, 10) });
            em.SetComponentData(colony, new Treasury { Coins = 10 });
            em.SetComponentData(colony, new WorldTime { Seconds = 20 });
            var pile = StockpileOps.Create(em, new int3(10, 5, 12), new int2(2, 2));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Bread, 10);
            var town = em.CreateEntity(typeof(Town));
            em.SetComponentData(town, new Town { Known = true, Name = "Porto", Location = new int2(266, 10),
                RequestItem = Item.Bread, RequestCount = 4, RequestReward = 30, RequestUntil = 21 + WorldTime.DayLength });
            Assert.IsTrue(Trade.FulfilRequest(em, town));
            Assert.IsFalse(Trade.RecallCart(em, town), "a cart with a way ahead keeps going");
            Town t = em.GetComponentData<Town>(town);
            t.RoadBlocked = true;
            t.AmbushUntil = 50;
            em.SetComponentData(town, t);
            Assert.IsFalse(Trade.RecallCart(em, town), "not in the middle of an ambush");
            t.AmbushUntil = 0;
            em.SetComponentData(town, t);
            Assert.IsTrue(Trade.RecallCart(em, town));
            Assert.IsFalse(Trade.RecallCart(em, town), "only once");
            t = em.GetComponentData<Town>(town);
            Assert.IsFalse(t.OnRoad);
            Assert.AreEqual(0, t.DeliveryAt);
            Assert.AreEqual(4, t.RequestCount, "the request stays open until its deadline");
            int onGround = 0;
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToComponentDataArray<GroundItem>(Unity.Collections.Allocator.Temp))
                foreach (var g in items) if (g.Item == Item.Bread) onGround += g.Count;
            Assert.AreEqual(4, onGround, "the cargo is back at the banner");
            Assert.AreEqual(10, em.GetComponentData<Treasury>(colony).Coins, "nothing is paid");
            Assert.IsFalse(Trade.SettleDelivery(em, town, 1e9));
        }

        [Test]
        public void GoldBuysAFestival_ARareOrder_AndAMaster_ButNotWithoutTheCoins()
        {
            using var world = new Unity.Entities.World("Spending");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = new int3(10, 5, 10) });
            em.SetComponentData(colony, new Treasury { Coins = 10 });
            Entity pile = StockpileOps.Create(em, new int3(10, 5, 12), new int2(2, 2));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Bread, 20);
            ColonyStock stock = Colony.Stock(em);
            stock.Add(Item.Bread, 20);
            Colony.SetStock(em, stock);

            Assert.IsFalse(Spending.HoldFestival(em, out string why), "not without the coins");
            StringAssert.Contains("moedas", why);
            Assert.IsFalse(Spending.FestivalOn(em));
            em.SetComponentData(colony, new Treasury { Coins = 1000 });
            Assert.IsTrue(Spending.HoldFestival(em, out _), "with them, the festival is on");
            Assert.IsTrue(Spending.FestivalOn(em));
            em.SetComponentData(colony, new Treasury { Coins = 1000 });

            // A rare order: only a friend takes it; it costs the coins now and arrives in two days.
            Entity town = em.CreateEntity(typeof(Town));
            var t = new Town { Relation = 0.2f, Produces1 = Item.Stone, Produces2 = Item.Log };
            t.Name.CopyFromTruncated("Pedravale");
            em.SetComponentData(town, t);
            Assert.IsFalse(Spending.OrderRare(em, town, Item.GoldOre, out _), "not a friend yet");
            t.Relation = 0.8f;
            em.SetComponentData(town, t);
            Assert.IsTrue(Spending.OrderRare(em, town, Item.GoldOre, out _));
            Assert.AreEqual(1000 - Spending.RareOrderPrice(Item.GoldOre), em.GetComponentData<Treasury>(colony).Coins, "paid up front");
            Spending.Deliver(em);
            Assert.AreEqual(1, em.GetBuffer<RareOrder>(colony).Length, "not yet");
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            time.Seconds += WorldTime.DayLength * (Spending.RareOrderDays + 0.1);
            em.SetComponentData(colony, time);
            Spending.Deliver(em);
            Assert.AreEqual(0, em.GetBuffer<RareOrder>(colony).Length, "it arrived on time");

            // A visiting master: their trade learns twice as fast for the day.
            Assert.AreEqual(1, Spending.ExperienceFor(em, Profession.Carpenter));
            Assert.IsTrue(Spending.InviteMaster(em, Profession.Carpenter, out _));
            Assert.AreEqual(2, Spending.ExperienceFor(em, Profession.Carpenter), "more than one point per piece of work");
            Assert.AreEqual(1, Spending.ExperienceFor(em, Profession.Cook));
            Assert.AreEqual(15, Thoughts.Value(ThoughtKind.Festival), "a festival lifts everyone");
        }

        [Test]
        public void TheNewcomerChecklist_FollowsTheImmigrationRule()
        {
            using var world = new Unity.Entities.World("Checklist");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            for (int i = 0; i < 4; i++)
            {
                Entity v = em.CreateEntity(typeof(Hearth.Village.Villager), typeof(VillagerNeeds));
                em.SetComponentData(v, new VillagerNeeds { Mood = 0.6f });
            }
            ColonyStock stock = Colony.Stock(em);
            stock.Add(Item.Bread, 5);
            Colony.SetStock(em, stock);
            ImmigrationCheck c = ImmigrationCheck.Of(em);
            Assert.IsTrue(c.MoodOk, "60% against 55%");
            Assert.IsFalse(c.FoodOk, "5 food for 4 people: 8 needed");
            Assert.AreEqual(8, c.FoodNeeded);
            Assert.IsFalse(c.All, "so nobody comes yet");
            stock.Add(Item.Bread, 5);
            Colony.SetStock(em, stock);
            Assert.IsTrue(ImmigrationCheck.Of(em).All, "with 10 food, the village is ready");
        }

        [Test]
        public void ATreaty_OnlyWithFriends_BetterTerms_AndLapsesWithoutIllWill()
        {
            using var world = new Unity.Entities.World("Treaty");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            Entity town = em.CreateEntity(typeof(Town));
            var t = new Town { Relation = 0.3f, Produces1 = Item.Stone, Produces2 = Item.Log, Wants1 = Item.Bread, Wants2 = Item.Chair };
            t.Name.CopyFromTruncated("Pedravale");
            em.SetComponentData(town, t);
            Assert.IsFalse(Trade.CanSignTreaty(t), "not offered below the friendship threshold");
            Assert.IsFalse(Trade.SignTreaty(em, town));
            int plainBuy = Trade.BuyPrice(t, Item.Bed), plainSell = Trade.SellPrice(t, Item.Bread);
            float plainVisits = Trade.VisitInterval(t);

            t.Relation = 0.7f;
            em.SetComponentData(town, t);
            Assert.IsTrue(Trade.SignTreaty(em, town));
            Town signed = em.GetComponentData<Town>(town);
            var compare = signed;
            compare.Treaty = false;
            Assert.Less(Trade.BuyPrice(signed, Item.Bed), Trade.BuyPrice(compare, Item.Bed), "cheaper to buy under the treaty");
            Assert.Less(Trade.VisitInterval(signed), Trade.VisitInterval(compare), "and traders come more often");

            // A week passes with no request answered: the treaty lapses, the friendship stays as it was.
            float before = signed.Relation;
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            time.Seconds += WorldTime.DayLength * (Trade.TreatyWeek + 0.5);
            em.SetComponentData(colony, time);
            Assert.IsTrue(Trade.CheckTreaty(em, town, time.Seconds));
            Town after = em.GetComponentData<Town>(town);
            Assert.IsFalse(after.Treaty, "undone");
            Assert.AreEqual(before, after.Relation, 1e-5f, "without hostility");
            bool told = false;
            foreach (ColonyMessage m in em.GetBuffer<ColonyMessage>(colony)) told |= m.Text.ToString().Contains("se desfez");
            Assert.IsTrue(told, "and said so");
        }

        /// <summary>A new colony is a camp; with six people and two finished houses it becomes a
        /// hamlet, said in the diary and paid for, and the title is never lost.</summary>
        [Test]
        public void TheVillageTitle_RisesWithPeopleAndHouses_AndIsKept()
        {
            var score = new TownScore { People = 4, Mood = 0.6f, StockValue = 200 };
            Assert.AreEqual(0, TownRanks.RankOf(score.Total), "a new colony: a camp");
            score.People = 6;
            score.Houses = 2;
            Assert.AreEqual(1, TownRanks.RankOf(score.Total), "six people and two houses: a hamlet");
            Assert.AreEqual(0, TownRanks.RankOf(new TownScore { People = 6, Mood = 0.6f, StockValue = 200 }.Total), "not without houses");

            using var world = new Unity.Entities.World("Rank");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            em.SetComponentData(colony, new Treasury { Coins = 0 });
            for (int i = 0; i < 6; i++)
            {
                Entity v = em.CreateEntity(typeof(Hearth.Village.Villager), typeof(VillagerNeeds));
                em.SetComponentData(v, new VillagerNeeds { Mood = 0.6f });
            }
            for (int h = 0; h < 2; h++)
            {
                Entity site = em.CreateEntity(typeof(ConstructionSite));
                em.SetComponentData(site, new ConstructionSite { Status = SiteStatus.Complete, Total = 120 });
            }
            TownRanks.Update(em);
            Assert.AreEqual(1, TownRanks.Of(em).Rank, "the hamlet needs no extra landmark");
            Assert.AreEqual(1, TownRanks.LandmarkLimit(em), "the next title waits for the shrine");
            Entity hearth = em.CreateEntity(typeof(Hearth.Voxels.Mechanics.MechanicalPart));
            em.SetComponentData(hearth, new Hearth.Voxels.Mechanics.MechanicalPart { Kind = Hearth.Voxels.Mechanics.PartKind.VillageHearth });
            TownRanks.Update(em);
            Assert.AreEqual(1, TownRanks.Of(em).Rank, "the village hearth built: a hamlet");
            Assert.AreEqual(TownRanks.Reward[1], em.GetComponentData<Treasury>(colony).Coins, "paid for the new title");

            Assert.AreEqual(1, TownRanks.LandmarkLimit(em), "a hearth is not a shrine");
            em.SetComponentData(hearth, new Hearth.Voxels.Mechanics.MechanicalPart { Kind = Hearth.Voxels.Mechanics.PartKind.Shrine });
            Assert.AreEqual(TownRanks.Top, TownRanks.LandmarkLimit(em), "building the shrine removes the limit");

            // The herald offers the paths: one is taken, with its lasting bonus; no second pick for one title.
            Assert.AreEqual(1, TownPaths.Of(em).Pending, "the herald waits for a choice");
            var partner = em.CreateEntity(typeof(Town));
            var busy = em.CreateEntity(typeof(Town));
            var hidden = em.CreateEntity(typeof(Town));
            em.SetComponentData(partner, new Town { Known = true, Name = "Ponte", Wants1 = Item.Grain, NextTrader = 1e9 });
            em.SetComponentData(busy, new Town { Known = true, Relation = 0.9f, RequestCount = 9 });
            em.SetComponentData(hidden, new Town { Relation = 1f });
            Assert.IsTrue(TownPaths.Choose(em, TownPath.Commerce));
            var deal = em.GetComponentData<Town>(partner);
            Assert.AreEqual(4, deal.RequestCount);
            Assert.AreEqual(Item.Grain, deal.RequestItem);
            Assert.Less(deal.NextTrader, 1e9);
            Assert.Greater(deal.RequestReward, TownPaths.Reward(Item.Grain, 4, false));
            Assert.AreEqual(9, em.GetComponentData<Town>(busy).RequestCount);
            Assert.AreEqual(0, em.GetComponentData<Town>(hidden).RequestCount);
            Assert.IsTrue(TownPaths.Has(em, TownPath.Commerce));
            Assert.IsFalse(TownPaths.Choose(em, TownPath.Cozy), "one path per new title");
            Assert.AreEqual(Spending.FestivalCoins, Spending.FestivalPrice(em), "festivals at full price without Aconchego");
            bool posted = false;
            foreach (ColonyMessage m in em.GetBuffer<ColonyMessage>(colony)) posted |= m.Kind == MessageKind.Goal && m.Text.ToString().Contains("Aldeia");
            Assert.IsTrue(posted, "the diary says so");

            using (var q = em.CreateEntityQuery(typeof(ConstructionSite))) em.DestroyEntity(q);
            TownRanks.Update(em);
            Assert.AreEqual(1, TownRanks.Of(em).Rank, "the title stays when the points dip");
        }

        /// <summary>A mayor lowers the mood a village needs to attract newcomers, and there is only one.</summary>
        [Test]
        public void AMayor_HelpsNewcomersCome_AndThereIsOnlyOne()
        {
            using var world = new Unity.Entities.World("Mayor");
            EntityManager em = world.EntityManager;
            Assert.AreEqual(0, Mayors.MayorId(em));
            Mayors.Appoint(em, 5);
            Mayors.Appoint(em, 7);
            Assert.AreEqual(7, Mayors.MayorId(em), "naming another replaces the first");
            Assert.Less(Mayors.ImmigrationMoodWithMayor, Mayors.ImmigrationMood);
            Assert.LessOrEqual(Mayors.ImmigrationMoodWithMayor, 0.52f, "with a mayor, a village at 0.52 attracts people");
            Assert.Greater(Mayors.ImmigrationMood, 0.52f, "without, it does not");
        }

        /// <summary>The immigrant who arrives is the one the card showed: same looks, attributes and trait.</summary>
        [Test]
        public void Immigrant_WaitsWhenNoRouteExists()
        {
            using var world = new Unity.Entities.World("Immigrant");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = new int3(10, 5, 10) });
            var p = new PendingImmigrant { Active = true, Until = 300, Look = 123, Trait = Trait.Cheerful };
            p.Name.CopyFromTruncated("Teste");
            em.AddComponentData(colony, p);

            Assert.IsFalse(Trade.AcceptImmigrant(em));
            Assert.IsTrue(em.GetComponentData<PendingImmigrant>(colony).Active);
        }

        [Test]
        public void Traders_Visit_AndTradeWithTheStockpile()
        {
            using var world = new Unity.Entities.World("Towns");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var construction = world.CreateSystemManaged<ConstructionSystem>();
            var stock = world.CreateSystemManaged<StockSystem>();
            var villagers = world.CreateSystemManaged<VillagerSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            var towns = world.CreateSystemManaged<TownSystem>();
            void Tick()
            {
                streaming.Update(world.Unmanaged);
                construction.Update();
                stock.Update();
                villagers.Update();
                edit.Update(world.Unmanaged);
                towns.Update();
            }

            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 3, banner.xz / 16 + 3, 1);
            Tick();
            ColonySetup.StartColony(em, banner, 7);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.5f, TimeScale = 1f });

            Tick();
            using var townQuery = em.CreateEntityQuery(typeof(Town));
            Assert.AreEqual(2, townQuery.CalculateEntityCount(), "two neighbouring towns");
            using NativeArray<Entity> all = townQuery.ToEntityArray(Allocator.Temp);
            Entity town = all[0];
            Town t = em.GetComponentData<Town>(town);
            t.NextTrader = 0;
            em.SetComponentData(town, t);

            Tick();
            var caravan = em.GetComponentData<Town>(town).Visitor;
            Assert.IsTrue(caravan.Active);
            Assert.AreEqual(1f,caravan.Guard);
            Assert.Greater(math.distance((float2)banner.xz,caravan.Cell.xz),6f);
            Assert.IsFalse(Trade.TraderPresent(em,town));
            bool arrived = false;
            for (int i = 0; i < 2000 && !arrived; i++)
            {
                Tick();
                arrived = Trade.TraderPresent(em, town);
            }
            Assert.IsTrue(arrived, "the trader walked to the banner");

            int coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
            Assert.IsTrue(Trade.Sell(em, town, Item.Log, 5), "sell logs");
            int afterSale = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
            Assert.Greater(afterSale, coins);
            Assert.IsTrue(Trade.Buy(em, town, t.Produces1, 1), "buy the town's speciality");
            Assert.Less(em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins, afterSale);
            Assert.Greater(em.GetComponentData<Town>(town).Relation, 0.1f, "trading improves relations");

            // The town's trader is a person who comes back: the next visit is the same name and face.
            Entity first = em.GetComponentData<Town>(town).Trader;
            Villager firstLooks = em.GetComponentData<Villager>(first);
            TownTrader roster = em.GetBuffer<TownTrader>(town)[0];
            Assert.Greater(roster.Friendship, 0f, "the deals made them a bit of a friend");
            em.DestroyEntity(first);
            t = em.GetComponentData<Town>(town);
            t.NextTrader = 0;
            em.SetComponentData(town, t);
            arrived = false;
            for (int i = 0; i < 2000 && !arrived; i++)
            {
                Tick();
                arrived = Trade.TraderPresent(em, town);
            }
            Assert.IsTrue(arrived, "came back");
            Villager again = em.GetComponentData<Villager>(em.GetComponentData<Town>(town).Trader);
            Assert.AreEqual(firstLooks.Name.ToString(), again.Name.ToString(), "the same name");
            Assert.AreEqual(firstLooks.Look, again.Look, "and the same face");
            Assert.AreEqual(2, em.GetBuffer<TownTrader>(town)[0].Visits);

            // A good friend, as they leave, asks to move to the village and arrives as they were.
            DynamicBuffer<TownTrader> traders = em.GetBuffer<TownTrader>(town);
            TownTrader friend = traders[0];
            friend.Friendship = 0.9f;
            friend.Visits = TownTrader.AskAfterVisits;
            traders[0] = friend;
            Entity visitor = em.GetComponentData<Town>(town).Trader;
            TraderVisit visit = em.GetComponentData<TraderVisit>(visitor);
            visit.LeaveAt = 0;
            em.SetComponentData(visitor, visit);
            em.SetComponentData(Colony.Ensure(em), new PendingImmigrant());
            for (int i = 0; i < 5 && !em.GetComponentData<PendingImmigrant>(Colony.Ensure(em)).Active; i++) Tick();
            PendingImmigrant asks = em.GetComponentData<PendingImmigrant>(Colony.Ensure(em));
            Assert.IsTrue(asks.Active, "the trader asks to live here");
            Assert.AreEqual(firstLooks.Name.ToString(), asks.Name.ToString());
            int3 before = em.GetComponentData<VillagerBody>(visitor).Feet;
            Assert.IsTrue(Trade.AcceptImmigrant(em));
            Assert.AreEqual(before, em.GetComponentData<VillagerBody>(visitor).Feet);
            Assert.IsFalse(em.HasComponent<TraderVisit>(visitor));
            bool joined = false;
            using (var vq = em.CreateEntityQuery(typeof(Villager)))
            using (var everyone = vq.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in everyone)
                    joined |= !v.IsTrader && v.Name == firstLooks.Name && v.Look == firstLooks.Look && v.Trait == firstLooks.Trait;
            Assert.IsTrue(joined, "moved in with the looks, attributes and trait they had");
            Assert.AreNotEqual(firstLooks.Name.ToString(), em.GetBuffer<TownTrader>(town)[0].Name.ToString(), "the town found someone else for the road");
        }
    }
}
