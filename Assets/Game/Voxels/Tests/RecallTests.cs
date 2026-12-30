using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-4, chamar de volta: um teste curto para cada tarefa que MapTests não cobre (o tributo, o socorro, a
    /// frente de obra, a mudança, a ajuda e a fundação; o imposto da cidade está em CityTests).</summary>
    public class RecallTests
    {
        TravelWorld _w;
        CartSystem _carts;
        OutpostSystem _posts;
        EntityManager Em => _w.Em;

        [SetUp]
        public void SetUp()
        {
            _w = new TravelWorld("RecallTests");
            _carts = _w.World.CreateSystemManaged<CartSystem>();
            _posts = null;
            _w.Village();
        }

        [TearDown]
        public void TearDown() => _w?.Dispose();

        void Tick()
        {
            using (var q = Em.CreateEntityQuery(typeof(Villager), typeof(VillagerNeeds)))
            using (var all = q.ToEntityArray(Allocator.Temp)) foreach (Entity v in all) _w.Rested(v);
            _w.Tick();
            _carts.Update();
            _posts?.Update();
        }

        void Until(System.Func<bool> done, int most, string what)
        {
            for (int i = 0; i < most && !done(); i++) Tick();
            Assert.IsTrue(done(), what);
        }

        Entity GroupOf(Entity v) => Em.GetComponentData<OnJourney>(v).Group;

        /// <summary>Sai, anda um pouco, é chamado, e volta para casa.</summary>
        void CallBack(Entity who, RecallLoss loss)
        {
            Entity g = GroupOf(who);
            float left = Em.GetComponentData<TravelGroup>(g).Progress;
            Until(() => Em.HasComponent<Travelling>(who) && Em.GetComponentData<TravelGroup>(g).Progress > left + 30f, 6000, "on the way");
            Assert.AreEqual(loss, Recalls.Loss(Em, g, out _), "what is lost");
            Assert.IsTrue(Recalls.Order(Em, g));
            Until(() => !Em.HasComponent<OnJourney>(who), 8000, "home");
            Assert.Less(math.distance(Em.GetComponentData<VillagerBody>(who).Position, (float3)_w.Banner), 80f);
        }

        void Pile(params (Item Item, int Count)[] what)
        {
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-4, 0, 2), new int2(4, 3));
            foreach (var (item, count) in what) StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), item, count);
        }

        [Test]
        public void ATributeCalledBack_BringsTheFoodHome_AndTheSixDaysDoNotCount()
        {
            Entity colony = Colony.Ensure(Em);
            int3 at = _w.Along(180f);
            OrcCamp camp = OrcCamps.Founded(at.xz, _w.Now);
            camp.Center = at;
            camp.Built = true;
            camp.Alert = 60f;
            camp.SeenAt = _w.Now;
            Em.AddComponentData(colony, camp);
            ColonyPaths paths = TownPaths.Of(Em);
            paths.Stance = TownStance.Peaceful;
            TownPaths.Set(Em, paths);
            Pile((Item.Bread, 40));
            Entity cart = Carts.Make(Em, Carts.ParkingSpot(Em));
            Entity envoy = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 81);
            for (int i = 0; i < 4; i++) Tick();
            Assert.IsTrue(StanceActions.SendTribute(Em, envoy, out string why), why);
            CallBack(envoy, RecallLoss.Tribute);
            Assert.AreEqual(60f, Em.GetComponentData<OrcCamp>(colony).Alert, 2f, "the camp got nothing");
            Assert.AreEqual(0, Carts.Count(Em, cart, Item.Bread), "the food is out of the cart, at home");
            Until(() => StanceActions.CannotTribute(Em) == null, 3000, "another may leave today: " + StanceActions.CannotTribute(Em));
        }

        [Test]
        public void HelpToANeighbourCalledBack_CountsAsIgnored_Once()
        {
            Entity town = Em.CreateEntity(typeof(Town), typeof(OutpostRoad), typeof(TownResident), typeof(Piece));
            Em.SetComponentData(town, new Town { Name = "Vau Claro", Known = true, Location = _w.Along(250).xz, NextTrader = 1e9, NextDay = 1e9, Relation = 0.4f, VillageLots = -1 });
            Entity raid = Em.CreateEntity(typeof(TownRaid));
            Em.SetComponentData(raid, new TownRaid { Town = town, Orcs = 3, ArriveAt = 1e9, HelpSent = true });
            Entity guard = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Guard, 82);
            Tick();
            // Como em TownRaids.SendHelp, mas pela estrada dos testes: a entrada de verdade da vizinha é o chão gerado, que aqui fica noutro nível.
            Assert.IsTrue(Travel.Send(Em, new List<Entity> { guard }, _w.Along(250), TravelFaction.Village, "Vau Claro", TravelErrand.Rescue, out _, out string why), why);
            Em.AddComponentData(guard, new TownRescue { Town = town });
            CallBack(guard, RecallLoss.Ignored);
            Assert.AreEqual(0.4f - DiplomacyRules.HelpIgnored, Em.GetComponentData<Town>(town).Relation, 1e-4f);
            Assert.IsFalse(Em.HasComponent<TownRescue>(guard));
            Assert.IsFalse(Em.GetComponentData<TownRaid>(raid).HelpSent, "the end of the raid does not charge it again");
        }

        [Test]
        public void HelpToAnAmbushCalledBack_ComesHome()
        {
            Entity guard = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Guard, 83);
            Tick();
            Assert.IsTrue(Ambushes.SendHelp(Em, _w.Along(220), new List<Entity> { guard }, out string why), why);
            CallBack(guard, RecallLoss.CartAsIs);
            Assert.IsFalse(Em.HasComponent<AmbushHelp>(guard));
        }

        [Test]
        public void SomeoneMovingToAPostCalledBack_StillLivesInTheVillage()
        {
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
            Entity resident = _w.Villager(_w.FarFeet, Profession.Worker, 40);
            Entity post = Outposts.FoundForTests(Em, _w.FarFeet, new List<Entity> { resident });
            Entity v = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 84);
            Tick();
            Assert.IsTrue(Outposts.Send(Em, post, v, out string why), why);
            CallBack(v, RecallLoss.Stays);
            Assert.AreEqual(Settlements.Village(Em), Settlements.HomeOf(Em, v));
            for (int i = 0; i < 20; i++) Tick();
            foreach (OutpostTraveller t in Em.GetBuffer<OutpostTraveller>(post)) Assert.AreNotEqual(v, t.Villager, "the post does not wait for them");
        }

        [Test, Timeout(600000)]
        public void AFoundingCalledBack_IsCancelled_AndTheLoadComesHome()
        {
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
            Pile((Item.Log, 20), (Item.Bread, 30));
            Entity colony = Colony.Ensure(Em);
            (Em.HasBuffer<KnownRegion>(colony) ? Em.GetBuffer<KnownRegion>(colony) : Em.AddBuffer<KnownRegion>(colony)).Add(new KnownRegion { Region = Regions.Of(_w.Far) });
            Carts.Make(Em, Carts.ParkingSpot(Em));
            var group = new List<Entity> { _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 85), _w.Villager(_w.Banner + new int3(3, 0, 0), Profession.Worker, 86) };
            for (int i = 0; i < 4; i++) Tick();
            int logs = Colony.Stock(Em).Get(Item.Log);
            Assert.IsTrue(Outposts.Plan(Em, _w.FarFeet, group, new List<(Item, int)> { (Item.Log, OutpostRules.FoundingLogs), (Item.Bread, OutpostRules.FoundingFoodPerPerson * 2) }, out Entity post, out string why), why);
            Until(() => Em.GetComponentData<Outpost>(post).Phase == OutpostPhase.Travelling && Em.HasComponent<OnJourney>(group[0]), 6000, "the group set off");
            CallBack(group[0], RecallLoss.Founding);
            Until(() => !Em.Exists(post) || Em.GetComponentData<Outpost>(post).Phase is OutpostPhase.Lost, 4000, "no post");
            Until(() => Colony.Stock(Em).Get(Item.Log) == logs, 6000, "the logs are back in the stock");
        }

        /// <summary>A frente de obra: volta com o material, a obra fica marcada e só sai outra no dia seguinte.</summary>
        [Test, Timeout(600000)]
        public void AWorkCrewCalledBack_BringsTheMaterialHome_AndTheWorkWaitsADay()
        {
            Pile((Item.Stone, 40), (Item.Bread, 20));
            Entity cart = Carts.Make(Em, Carts.ParkingSpot(Em));
            var crew = new List<Entity> { _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 87), _w.Villager(_w.Banner + new int3(3, 0, 0), Profession.Worker, 88) };
            for (int i = 0; i < 4; i++) Tick();
            int stone = Colony.Stock(Em).Get(Item.Stone);
            int3 at = _w.Along(200);
            var cells = new List<PlannedVoxel>();
            for (int i = 0; i < 6; i++) cells.Add(new PlannedVoxel { Voxel = at + new int3(0, -1, -i), Block = BlockIds.Road });
            Assert.IsTrue(RoadWorks.Mark(Em, RoadWorkKind.Road, at, at + new int3(0, 0, -5), cells, at, out Entity work, out string why), why);
            Until(() => Em.HasComponent<OnJourney>(crew[0]), 3000, "the crew leaves");
            CallBack(crew[0], RecallLoss.Material);
            Assert.IsFalse(Em.GetComponentData<RoadWork>(work).Done);
            Assert.Greater(Em.GetComponentData<RoadWork>(work).WaitUntil, _w.Now, "not again today");
            Until(() => Colony.Stock(Em).Get(Item.Stone) == stone, 6000, "the stone is back in the stock");
            Assert.IsFalse(Carts.InUse(Em, cart), "and the cart is free");
        }
    }
}
