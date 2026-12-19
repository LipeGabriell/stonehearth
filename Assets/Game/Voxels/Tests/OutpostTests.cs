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

        // H2-2: a carroça de entrega com condutor, por terreno de verdade, está em CartTests (e as rotas até as vilas, em CartMeasures).

        /// <summary>
        /// The outpost's cart on its way home with a load passes the orc camp (H2-1 keeps the
        /// ambush on the road and the escort): one encounter, resolved once, and the load and the
        /// fight survive a save. Lost: half the load, from the cart's own goods.
        /// </summary>
        [TestCase("escort")]
        [TestCase("aid")]
        [TestCase("loss")]
        [TestCase("peace")]
        public void Ambush_ResolvesOnceAndPreservesCargoAcrossASave(string outcome)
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
            Entity place = Settlements.Found(em, site);
            var settlements = new List<Entity> { colony, place };
            OutpostSave Dto() => new OutpostSave
            {
                site = new GameSave.V3(site), cartCell = new GameSave.V3(cart), gate = new GameSave.V3(cart - new int3(3, 0, 0)),
                phase = (int)OutpostPhase.Founded, leg = (int)CartLeg.Going, cartAt = (int)CartEnd.Village, trip = 2, place = 1,
                nextRoute = 5000, lastTravel = 500,
                road = new List<GameSave.V3> { new GameSave.V3(cart), new GameSave.V3(cart - new int3(1, 0, 0)), new GameSave.V3(cart - new int3(2, 0, 0)) },
                cargo = new List<OutpostSave.Goods> { new OutpostSave.Goods { item = (int)Item.IronOre, count = 5 } },
                cart = 1, // H2-2: a carroça da linha, parada na estrada
            };
            Carts.Make(em, cart);
            Outposts.Restore(em, new List<OutpostSave> { Dto() }, settlements);
            var system = world.CreateSystemManaged<OutpostSystem>();
            Entity post = Outposts.All(em)[0];
            Entity guard = Entity.Null;
            if (outcome == "escort")
            {
                guard = ColonySetup.SpawnVillager(em, "Dora", site, Profession.Guard, 42);
                Settlements.SetHome(em, guard, place);
                Outpost parked = em.GetComponentData<Outpost>(post);
                parked.Leg = CartLeg.Parked;
                em.SetComponentData(post, parked);
                Assert.IsTrue(Outposts.SetEscort(em, post, guard));
                parked.Leg = CartLeg.Going;
                parked.Escort = guard;
                em.SetComponentData(post, parked);
            }
            void Step(double now)
            {
                em.SetComponentData(colony, new WorldTime { Seconds = now });
                system.Update();
            }
            int Cargo() { int n = 0; foreach (OutpostCargo c in em.GetBuffer<OutpostCargo>(post)) n += c.Count; return n; }
            Step(500);
            var data = em.GetComponentData<Outpost>(post);
            Assert.AreEqual(outcome != "peace", data.AmbushUntil > 0);
            Outposts.Restore(em, Outposts.Capture(em, settlements), settlements);
            post = Outposts.All(em)[0];
            Assert.AreEqual(5, Cargo(), "the load, through the save");
            if (outcome == "escort")
            {
                Assert.AreEqual(guard, em.GetComponentData<Outpost>(post).Escort);
                Assert.IsNotNull(Outposts.RecallBlocked(em, post, guard), "escorting the cart: not called back");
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
            for (int second = 502; second <= 510; second++) Step(second);
            Assert.AreEqual(5, Cargo());
            Step(561);
            Step(700);
            data = em.GetComponentData<Outpost>(post);
            Assert.AreEqual(0, data.AmbushUntil);
            Assert.AreEqual(outcome == "loss" ? 3 : 0, data.LostCargo);
            Assert.AreEqual(5 - data.LostCargo, Cargo());
        }
    }
}
