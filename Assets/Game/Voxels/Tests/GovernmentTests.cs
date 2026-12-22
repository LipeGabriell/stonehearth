using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H3-3 · postura, caminhos e governo (um teste por aceite). As regras de corpo inteiro
    /// (proclamação, assembleia, treino, Mutirão) num salão cavado na rocha, como os da milícia; o
    /// tributo no mundo de viagem de BASE-2; a feira com as vilas da vila de teste; as oficinas do
    /// Conselho com a cidade de H3-1.
    /// </summary>
    public class GovernmentTests
    {
        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        static readonly int3 Banner = new int3(24, Floor, 24);
        const float Dt = 0.25f;

        sealed class Hall : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            readonly VillagerSystem _villagers;
            readonly MechanicsSystem _mechanics;
            readonly GovernmentSystem _government;
            public Entity Pile;

            public Hall(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                _villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                _government = World.CreateSystemManaged<GovernmentSystem>();
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(4, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                Em.AddComponentData(colony, new ColonyBanner { Cell = Banner });
                Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Peaceful });
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, -8, 1));
                Tick();
                for (int x = HallMin.x; x <= HallMax.x; x++)
                for (int y = HallMin.y; y <= HallMax.y; y++)
                for (int z = HallMin.z; z <= HallMax.z; z++)
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                Tick();
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                SetNow(2 * (double)WorldTime.DayLength + 10f * WorldTime.DayLength / 24f);
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _construction.Update();
                    _stock.Update();
                    _villagers.Update();
                    _edit.Update(World.Unmanaged);
                    _mechanics.Update();
                    _government.Update();
                }
            }

            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);
            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public void SetNow(double seconds)
            {
                Entity colony = Colony.Ensure(Em);
                WorldTime t = Em.GetComponentData<WorldTime>(colony);
                t.Seconds = seconds;
                Em.SetComponentData(colony, t);
            }

            public Entity Villager(int3 feet, Profession p = Profession.Worker, uint look = 7)
            {
                Entity v = ColonySetup.SpawnVillager(Em, "Teste", feet, p, look);
                Rest(v);
                return v;
            }

            public void Rest(Entity v)
            {
                if (!Em.Exists(v)) return;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            public void RestAll()
            {
                using var q = Em.CreateEntityQuery(typeof(Villager));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity v in all) Rest(v);
            }

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        // ------------------------------------------------------------------ ajudas

        static double Day => WorldTime.DayLength;

        static double NowOf(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;

        static void SetNow(EntityManager em, double seconds)
        {
            Entity colony = Colony.Ensure(em);
            WorldTime t = em.GetComponentData<WorldTime>(colony);
            t.Seconds = seconds;
            em.SetComponentData(colony, t);
        }

        static void Rank(EntityManager em, int rank)
        {
            Entity colony = Colony.Ensure(em);
            var r = new ColonyRank { Rank = rank };
            if (em.HasComponent<ColonyRank>(colony)) em.SetComponentData(colony, r);
            else em.AddComponentData(colony, r);
        }

        /// <summary>A vila na Cidade com esse governo.</summary>
        static void Govern(EntityManager em, TownGovernment g)
        {
            Rank(em, TownRanks.City);
            Assert.IsTrue(TownGovernments.Choose(em, g), "o governo na Cidade");
        }

        static void Stance(EntityManager em, TownStance s)
        {
            ColonyPaths paths = TownPaths.Of(em);
            paths.Stance = s;
            TownPaths.Set(em, paths);
        }

        static int ThoughtValue(EntityManager em, Entity v, ThoughtKind kind)
        {
            foreach (Thought t in em.GetBuffer<Thought>(v)) if (t.Kind == kind) return t.Value;
            return 0;
        }

        static Entity Town(EntityManager em, string name, int2 at, float relation)
        {
            Entity town = em.CreateEntity(typeof(Town), typeof(OutpostRoad), typeof(TownResident));
            em.SetComponentData(town, new Town { Name = name, Known = true, Location = at, Relation = relation, Wants1 = Item.Bread, Wants2 = Item.Log,
                NextTrader = 1e9, NextDay = 1e9, VillageLots = -1 });
            TownDiplomacy d = Diplomacy.Of(em, town);
            d.Temper = Temperament.Cautious; // sem multiplicador de temperamento
            Diplomacy.Set(em, town, d);
            return town;
        }

        // ================================================================== 1 · Pacífica: tributo

        /// <summary>
        /// Aceite 1: o emissário leva de carroça 30 de comida ao acampamento descoberto; entregue, o
        /// Alerta cai 20 (e o Suprimento sobe 30); outra tentativa antes de 6 dias é recusada com o
        /// motivo. No caminho os orcs não o atacam (não há encontro com um grupo orc).
        /// </summary>
        [Test]
        public void Peaceful_ATributeOfThirtyFood_LowersTheAlertByTwenty_AndASecondBeforeSixDaysIsRefused()
        {
            using var w = new TravelWorld("Governo · tributo");
            CartSystem carts = w.World.CreateSystemManaged<CartSystem>();
            EntityManager em = w.Em;
            w.Village();
            int3 at = w.Along(180f); // o acampamento no fim de 180 blocos da estrada de teste
            Entity colony = Colony.Ensure(em);
            OrcCamp camp = OrcCamps.Founded(at.xz, w.Now);
            camp.Center = at;
            camp.Built = true;
            camp.Alert = 60f;
            camp.Supply = 40f;
            em.AddComponentData(colony, camp);
            Stance(em, TownStance.Peaceful);
            Assert.AreEqual("acampamento não descoberto", StanceActions.CannotTribute(em));
            camp.SeenAt = w.Now;
            em.SetComponentData(colony, camp);

            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(StockpileOps.Create(em, w.Banner + new int3(-3, 0, 2), new int2(2, 2))), Item.Bread, 40);
            Entity cart = Hearth.Village.Carts.Make(em, Hearth.Village.Carts.ParkingSpot(em));
            Entity envoy = w.Villager(w.Banner + new int3(2, 0, 0), Profession.Worker, 81);
            for (int i = 0; i < 4; i++) { w.Tick(); carts.Update(); }
            Assert.IsNull(StanceActions.CannotTribute(em));
            Assert.IsTrue(StanceActions.SendTribute(em, envoy, out string why), why);
            Assert.IsTrue(em.HasComponent<OnJourney>(envoy), "o emissário vai com a carroça");
            Assert.AreEqual(30, Hearth.Village.Carts.Count(em, cart, Item.Bread), "30 de comida na carroça");
            StringAssert.StartsWith("novo tributo em 6 dias", StanceActions.CannotTribute(em), "outra tentativa já: recusada com o motivo");

            for (int i = 0; i < 8000 && em.GetComponentData<OrcCamp>(colony).Alert > 59f; i++)
            {
                w.Rested(envoy);
                w.Tick();
                carts.Update();
            }
            Assert.AreEqual(40f, em.GetComponentData<OrcCamp>(colony).Alert, 1e-3f, "o Alerta caiu 20");
            Assert.AreEqual(70f, em.GetComponentData<OrcCamp>(colony).Supply, 1e-3f, "o Suprimento subiu 30");
            Assert.AreEqual(0, Hearth.Village.Carts.Count(em, cart, Item.Bread), "a comida ficou com os orcs");
            StringAssert.StartsWith("novo tributo em", StanceActions.CannotTribute(em), "antes de 6 dias, recusado com o motivo");
            w.SetNow(em.GetComponentData<ColonyGovernment>(colony).TributeAt + GovernmentRules.TributeEveryDays * Day + 1);
            string later = StanceActions.CannotTribute(em);
            Assert.IsTrue(later == null || !later.StartsWith("novo tributo"), "6 dias depois, o prazo passou: " + later);

            // Os orcs deixam passar a carroça do tributo; uma entrega comum eles atacam.
            var tribute = new TravelGroup { Faction = TravelFaction.Village, Errand = TravelErrand.Tribute };
            var deliver = new TravelGroup { Faction = TravelFaction.Village, Errand = TravelErrand.Deliver };
            var orcs = new TravelGroup { Faction = TravelFaction.Orcs, Errand = TravelErrand.Ambush };
            Assert.IsFalse(TravelRules.Fight(tribute, orcs));
            Assert.IsFalse(TravelRules.Fight(orcs, tribute));
            Assert.IsTrue(TravelRules.Fight(deliver, orcs));
        }

        // ================================================================== 2 · Mercante: feira

        /// <summary>Aceite 2: marcada a feira, os mascates das vilas cordiais chegam no mesmo dia (e cada uma dá +0,03).</summary>
        [Test]
        public void Merchant_AFairIsMarked_TheCordialTownsTradersArriveTheSameDay()
        {
            using var world = new Unity.Entities.World("Governo · feira");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var construction = world.CreateSystemManaged<ConstructionSystem>();
            var stock = world.CreateSystemManaged<StockSystem>();
            var villagers = world.CreateSystemManaged<VillagerSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            var towns = world.CreateSystemManaged<TownSystem>();
            var government = world.CreateSystemManaged<GovernmentSystem>();
            void Tick()
            {
                streaming.Update(world.Unmanaged);
                construction.Update();
                stock.Update();
                villagers.Update();
                edit.Update(world.Unmanaged);
                towns.Update();
                government.Update();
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
            using NativeArray<Entity> all = townQuery.ToEntityArray(Allocator.Temp);
            Assert.AreEqual(2, all.Length, "duas vilas vizinhas");
            var before = new float[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                Town t = em.GetComponentData<Town>(all[i]);
                t.Known = true;
                t.Relation = 0.1f;
                t.NextTrader = 1e9;
                t.NextDay = 1e9; // sem o dia da vila (a relação volta para 0 sozinha)
                em.SetComponentData(all[i], t);
                TownDiplomacy d = Diplomacy.Of(em, all[i]);
                d.Temper = Temperament.Cautious;
                Diplomacy.Set(em, all[i], d);
                Assert.AreEqual(TownBand.Cordial, Diplomacy.Band(em, all[i]));
                before[i] = t.Relation;
            }
            // Marcada às 6 h: a feira é daqui a 2 dias, às 6 h.
            SetNow(em, 3 * Day + 6.0 / 24.0 * Day);
            Assert.AreEqual("só na postura Mercante", StanceActions.CannotFair(em));
            Stance(em, TownStance.Merchant);
            Assert.IsTrue(StanceActions.MarkFair(em, out string why), why);
            StringAssert.StartsWith("feira em", StanceActions.CannotFair(em));
            double fairAt = Governance.Of(em).FairAt;
            Assert.AreEqual(NowOf(em) + GovernmentRules.FairInDays * Day, fairAt, 1e-3);
            for (int i = 0; i < 20; i++) Tick();
            foreach (Entity e in all) Assert.IsFalse(Trade.TraderPresent(em, e), "ninguém antes do dia");

            SetNow(em, fairAt);
            var arrived = new double[all.Length];
            for (int n = 0; n < 4000; n++)
            {
                Tick();
                bool every = true;
                for (int i = 0; i < all.Length; i++)
                {
                    if (arrived[i] <= 0 && Trade.TraderPresent(em, all[i])) arrived[i] = NowOf(em);
                    every &= arrived[i] > 0;
                }
                if (every) break;
            }
            for (int i = 0; i < all.Length; i++) Assert.Greater(arrived[i], 0.0, $"o mascate de {em.GetComponentData<Town>(all[i]).Name} veio à feira");
            int day = (int)(fairAt / Day);
            for (int i = 0; i < all.Length; i++) Assert.AreEqual(day, (int)(arrived[i] / Day), "no mesmo dia da feira");
            for (int i = 0; i < 6; i++) Tick();
            for (int i = 0; i < all.Length; i++)
                Assert.GreaterOrEqual(em.GetComponentData<Town>(all[i]).Relation, before[i] + GovernmentRules.FairRelation - 1e-3f, "+0,03 com cada vila que veio");
            Assert.IsTrue(StanceActions.FairDay(em));
        }

        // ================================================================== 3 · Fortaleza: treino

        /// <summary>Aceite 3: com o treino ligado por 5 dias, o miliciano tem mais experiência de Guarda guardada, sem ter lutado.</summary>
        [Test]
        public void Stronghold_FiveDaysOfTraining_BankGuardExperience_WithoutAFight()
        {
            using var hall = new Hall("Governo · treino");
            EntityManager em = hall.Em;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.WeaponRack, new int3(36, Floor, 20), 0, out Entity rack, built: true));
            Entity man = hall.Villager(new int3(30, Floor, 26));
            Assert.IsTrue(Militia.Mark(em, man, true, out string why), why);
            Stance(em, TownStance.Stronghold);
            Assert.IsTrue(StanceActions.SetTraining(em, true, out why), why);
            int start = Militia.GuardExperience(em, man);
            for (int day = 0; day < 5; day++)
            {
                hall.SetNow((3 + day) * Day + 9.0 / 24.0 * Day);
                int before = Militia.GuardExperience(em, man);
                for (int i = 0; i < 2000 && Militia.GuardExperience(em, man) == before; i++)
                {
                    hall.RestAll();
                    hall.Tick();
                }
                Assert.Greater(Militia.GuardExperience(em, man), before, $"treinou no dia {day + 1}");
                Assert.LessOrEqual(math.distance(em.GetComponentData<VillagerBody>(man).Position, (float3)em.GetComponentData<MechanicalPart>(rack).Anchor), 3f, "junto ao suporte");
            }
            Assert.AreEqual(start + 5 * (int)GovernmentRules.TrainFightSeconds, Militia.GuardExperience(em, man), "30 s de luta por dia");
            Assert.IsFalse(em.HasComponent<MilitiaCall>(Colony.Ensure(em)), "sem convocação nem luta");
        }

        // ================================================================== 4 · cinco caminhos, três escolhidos

        /// <summary>Aceite 4: há cinco caminhos e a vila termina com três; os dois não escolhidos não têm efeito.</summary>
        [Test]
        public void FivePaths_TheVillageEndsWithThree_AndTheTwoLeftOutDoNothing()
        {
            Assert.AreEqual(5, TownPaths.Count);
            using var world = new Unity.Entities.World("Governo · caminhos");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            em.SetComponentData(colony, new Treasury { Coins = 1000 });
            // A vila chega à Cidade: três títulos, três escolhas.
            Entity shrine = em.CreateEntity(typeof(MechanicalPart));
            em.SetComponentData(shrine, new MechanicalPart { Kind = PartKind.Shrine });
            int houses = TownRanks.From[TownRanks.City] / TownScore.PerHouse + 1;
            for (int i = 0; i < houses; i++)
            {
                Entity site = em.CreateEntity(typeof(ConstructionSite));
                em.SetComponentData(site, new ConstructionSite { Status = SiteStatus.Complete, Total = 60 });
            }
            TownRanks.Update(em);
            Assert.AreEqual(TownRanks.City, TownRanks.Of(em).Rank);
            Assert.AreEqual(GovernmentRules.MostPaths, TownPaths.Of(em).Pending, "um caminho por título: três");
            Assert.IsTrue(TownPaths.Choose(em, TownPath.Cozy));
            Assert.IsTrue(TownPaths.Choose(em, TownPath.Bastion));
            Assert.IsTrue(TownPaths.Choose(em, TownPath.Expansion));
            Assert.IsFalse(TownPaths.Choose(em, TownPath.Craft), "três de cinco");
            Assert.AreEqual(3, TownPaths.ChosenCount(em));
            Assert.AreEqual(0, TownPaths.Left(em));
            // O título seguinte não traz quarta escolha.
            ColonyRank r = TownRanks.Of(em);
            r.Rank = TownRanks.City - 1;
            em.SetComponentData(colony, r);
            TownRanks.Update(em);
            Assert.AreEqual(0, TownPaths.Of(em).Pending, "sem quarta escolha");

            // Os escolhidos valem.
            Assert.AreEqual(GovernmentRules.BastionVigilHours, TownPaths.VigilHours(em));
            Assert.AreEqual(GovernmentRules.BastionWarnHours, TownPaths.ExtraWarningHours(em));
            Assert.AreEqual(GovernmentRules.BastionForceFactor, TownPaths.ForceFactor(em));
            Assert.AreEqual(GovernmentRules.ExpansionPosts, TownPaths.MostOutposts(em));
            Assert.AreEqual(GovernmentRules.ExpansionCharterDays, TownPaths.CharterAgeDays(em));
            Assert.AreEqual(GovernmentRules.ExpansionWorkFactor, TownPaths.DriverWorkFactor(em));
            Assert.AreEqual(Spending.FestivalCoins / 2, Spending.FestivalPrice(em), "Aconchego: festa pela metade");
            // Os dois de fora não: Ofício (juros) e Comércio (bônus dos pedidos).
            int coins = em.GetComponentData<Treasury>(colony).Coins;
            TownPaths.PayInterest(em);
            Assert.AreEqual(coins, em.GetComponentData<Treasury>(colony).Coins, "sem Ofício, sem juros");
            Assert.IsFalse(TownPaths.Has(em, TownPath.Craft));
            Assert.IsFalse(TownPaths.Has(em, TownPath.Commerce));

            // Outra vila, com os três antigos: Bastião e Expansão não valem.
            TownPaths.Set(em, new ColonyPaths { Chosen = (1 << (int)TownPath.Cozy) | (1 << (int)TownPath.Craft) | (1 << (int)TownPath.Commerce) });
            Assert.AreEqual(MilitiaRules.VigilHours, TownPaths.VigilHours(em));
            Assert.AreEqual(0f, TownPaths.ExtraWarningHours(em));
            Assert.AreEqual(1f, TownPaths.ForceFactor(em));
            Assert.AreEqual(OutpostRules.MostPosts, TownPaths.MostOutposts(em));
            Assert.AreEqual(CityRules.CharterAgeDays, TownPaths.CharterAgeDays(em));
            Assert.AreEqual(1f, TownPaths.DriverWorkFactor(em));
        }

        // ================================================================== 5 · governo na Cidade

        /// <summary>Aceite 5: o governo é oferecido ao chegar a Cidade, não ao Centro Regional.</summary>
        [Test]
        public void TheGovernmentIsOfferedOnReachingCity_NotTheRegionalCentre()
        {
            using var world = new Unity.Entities.World("Governo · Cidade");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Rank(em, TownRanks.City - 1);
            Assert.IsFalse(TownGovernments.CanChoose(em), "na Vila, ainda não");
            Assert.IsFalse(TownGovernments.Choose(em, TownGovernment.Kingdom));
            Rank(em, TownRanks.City);
            Assert.IsTrue(TownGovernments.CanChoose(em), "na Cidade, sim");
            Assert.IsTrue(TownGovernments.Choose(em, TownGovernment.Republic));
            Assert.AreEqual(TownGovernment.Republic, TownGovernments.Of(em));
            Assert.IsFalse(TownGovernments.CanChoose(em), "uma vez; depois, só a reforma");
            ColonyGovernment g = Governance.Of(em);
            Assert.AreEqual(NowOf(em), g.ChosenAt, 1e-6);
            Assert.Greater(g.NextAssemblyAt, NowOf(em), "a assembleia marcada");
        }

        // ================================================================== 6 · Reinado: Mutirão

        /// <summary>
        /// Aceite 6: o Mutirão é proclamado pelo governante no estandarte e põe na obra os adultos que
        /// não lutam (mesmo quem não constrói) por 2 dias; o próximo decreto só 5 dias depois.
        /// </summary>
        [Test]
        public void Kingdom_AWorkPartyProclaimedAtTheBanner_PutsCiviliansOnTheSiteForTwoDays_AndTheNextDecreeWaitsFive()
        {
            using var hall = new Hall("Governo · Mutirão");
            EntityManager em = hall.Em;
            hall.Stock(Item.Log, 40);
            Entity king = hall.Villager(new int3(28, Floor, 27), Profession.Worker, 11);
            Entity carpenter = hall.Villager(new int3(32, Floor, 27), Profession.Carpenter, 12);
            foreach (Entity v in new[] { king, carpenter })
            {
                Villager who = em.GetComponentData<Villager>(v);
                who.CanBuild = false; // nenhum dos dois constrói por conta própria
                em.SetComponentData(v, who);
            }
            Mayors.Appoint(em, em.GetComponentData<Villager>(king).Id);
            Govern(em, TownGovernment.Kingdom);
            var a = new int3(36, Floor, 22);
            Assert.IsTrue(ConstructionApi.SubmitWall(em, a, a + new int3(5, 0, 0), 3, BlockIds.Planks, out Entity site).Ok);
            for (int i = 0; i < 300; i++)
            {
                hall.RestAll();
                hall.Tick();
                Assert.AreNotEqual(TaskKind.Build, em.GetComponentData<VillagerTask>(carpenter).Kind, "sem o decreto, o carpinteiro não vai à obra");
            }

            Assert.IsNull(Governance.CannotDecree(em, Decree.WorkParty));
            Assert.IsTrue(Governance.Order(em, Decree.WorkParty, out string why), why);
            Assert.AreEqual(Decree.None, Governance.ActiveDecree(Governance.Of(em), hall.Now), "só vale depois de proclamado");
            float atBanner = float.MaxValue;
            for (int i = 0; i < 2000 && Governance.ActiveDecree(Governance.Of(em), hall.Now) == Decree.None; i++)
            {
                hall.RestAll();
                hall.Tick();
                atBanner = math.distance(em.GetComponentData<VillagerBody>(king).Position, VillagerBody.Centre(Banner));
            }
            ColonyGovernment g = Governance.Of(em);
            Assert.AreEqual(Decree.WorkParty, Governance.ActiveDecree(g, hall.Now), "proclamado");
            Assert.LessOrEqual(atBanner, GovernmentRules.ProclaimReach + 1f, "no estandarte");
            Assert.AreEqual(hall.Now + GovernmentRules.DecreeDays * Day, g.DecreeUntil, 30.0, "por 2 dias");
            Assert.AreEqual(GovernmentRules.WorkPartyMood, ThoughtValue(em, carpenter, ThoughtKind.HardDecree), "humor −5");

            bool building = false;
            for (int i = 0; i < 2000 && !building; i++)
            {
                hall.RestAll();
                hall.Tick();
                building = em.GetComponentData<VillagerTask>(carpenter).Kind == TaskKind.Build;
            }
            Assert.IsTrue(building, "o carpinteiro foi à obra");

            // Passados os 2 dias, o decreto acaba; outro só 5 dias depois.
            hall.SetNow(g.DecreeUntil + 1);
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(Decree.None, Governance.ActiveDecree(Governance.Of(em), hall.Now));
            StringAssert.StartsWith("novo decreto em 5 dias", Governance.CannotDecree(em, Decree.Rationing));
            hall.SetNow(Governance.Of(em).DecreeEndedAt + GovernmentRules.DecreeGapDays * Day - Day / 2);
            StringAssert.StartsWith("novo decreto em", Governance.CannotDecree(em, Decree.Rationing), "4 dias e meio depois, ainda não");
            hall.SetNow(Governance.Of(em).DecreeEndedAt + GovernmentRules.DecreeGapDays * Day + 1);
            Assert.IsNull(Governance.CannotDecree(em, Decree.Rationing), "5 dias depois, pode");
        }

        // ================================================================== 7 · República: assembleia e promessa

        /// <summary>
        /// Aceite 7: os adultos se juntam no estandarte; a assembleia oferece duas promessas não
        /// cumpridas; cumprida no prazo dá +8, não cumprida −8.
        /// </summary>
        [Test]
        public void Republic_TheAssemblyOffersTwoUnkeptPromises_KeptGivesPlusEight_BrokenMinusEight()
        {
            using var hall = new Hall("Governo · assembleia");
            EntityManager em = hall.Em;
            var people = new[]
            {
                hall.Villager(new int3(40, Floor, 28), Profession.Worker, 21),
                hall.Villager(new int3(42, Floor, 20), Profession.Worker, 22),
                hall.Villager(new int3(44, Floor, 26), Profession.Worker, 23),
            };
            Mayors.Appoint(em, em.GetComponentData<Villager>(people[0]).Id);
            Govern(em, TownGovernment.Republic);
            ColonyGovernment g = Governance.Of(em);
            g.NextAssemblyAt = hall.Now;
            Governance.Set(em, g);
            bool started = false, gathered = false;
            for (int i = 0; i < 2400; i++)
            {
                hall.RestAll();
                hall.Tick();
                g = Governance.Of(em);
                if (g.AssemblyOn)
                {
                    started = true;
                    int near = 0;
                    foreach (Entity v in people)
                        if (math.distance(em.GetComponentData<VillagerBody>(v).Position, VillagerBody.Centre(Banner)) <= GovernmentRules.AssemblyReach) near++;
                    gathered |= near == people.Length;
                }
                else if (started) break;
            }
            Assert.IsTrue(started, "a assembleia começou");
            Assert.IsFalse(g.AssemblyOn, "e acabou");
            Assert.IsTrue(gathered, "os adultos se juntaram no estandarte");
            Assert.GreaterOrEqual(g.AssemblyHeld, GovernmentRules.AssemblySeconds, "30 s juntos");
            Assert.AreNotEqual(Pledge.None, g.OfferA);
            Assert.AreNotEqual(Pledge.None, g.OfferB);
            Assert.AreNotEqual(g.OfferA, g.OfferB);
            Assert.IsFalse(Governance.Kept(em, g.OfferA, g), "não cumprida na hora");
            Assert.IsFalse(Governance.Kept(em, g.OfferB, g), "não cumprida na hora");
            Assert.AreEqual(Pledge.Beds, g.OfferA, "o que mais pesa: ninguém tem cama");

            // Prometida a festa, feita no prazo: +8.
            g.OfferB = Pledge.Party;
            Governance.Set(em, g);
            Assert.IsTrue(Governance.Promise(em, Pledge.Party, out string why), why);
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(Pledge.Party, Governance.Of(em).Promise, "ainda não cumprida");
            Governance.OnFestival(em, hall.Now + 1);
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(Pledge.None, Governance.Of(em).Promise);
            Assert.IsTrue(Governance.Of(em).LastKept);
            Assert.AreEqual(GovernmentRules.PromiseMood, ThoughtValue(em, people[1], ThoughtKind.PromiseKept), "+8");

            // Prometidas as camas e passados os 10 dias sem elas: −8.
            g = Governance.Of(em);
            g.OfferA = Pledge.Beds;
            Governance.Set(em, g);
            Assert.IsTrue(Governance.Promise(em, Pledge.Beds, out why), why);
            hall.SetNow(Governance.Of(em).PromiseUntil + 1);
            Governance.Tick(em, hall.Now, 1f);
            Assert.IsFalse(Governance.Of(em).LastKept);
            Assert.AreEqual(-GovernmentRules.PromiseMood, ThoughtValue(em, people[2], ThoughtKind.PromiseBroken), "−8");
        }

        // ================================================================== 8 · Federação: contrato

        /// <summary>Aceite 8: o contrato de 5 entregas paga o preço travado com +30%; uma entrega perdida o rompe com −0,10.</summary>
        [Test]
        public void Federation_AContractPaysTheLockedPricePlusThirty_AMissedDeliveryBreaksItWithMinusTenHundredths()
        {
            using var world = new Unity.Entities.World("Governo · contrato");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            em.SetComponentData(colony, new Treasury { Coins = 0 });
            Entity ruler = ColonySetup.SpawnVillager(em, "Regente", default, Profession.Worker, 31);
            Mayors.Appoint(em, em.GetComponentData<Villager>(ruler).Id);
            Entity town = Town(em, "Vau Claro", new int2(300, 300), 0.1f);
            Entity other = Town(em, "Pedra Alta", new int2(-300, 300), 0.1f);
            double now = NowOf(em);
            Assert.AreEqual("só na Federação Comercial", Contracts.Refusal(em, town, now));
            Govern(em, TownGovernment.Federation);
            Assert.IsNull(Contracts.CannotPropose(em, town));
            int expected = (int)math.round(Trade.SellPrice(em, em.GetComponentData<Town>(town), Item.Bread) * GovernmentRules.ContractPremium);
            Assert.IsTrue(Envoys.Resolve(em, town, Proposal.Contract, now), "a vila cordial aceita");
            Assert.IsTrue(Contracts.With(em, town, out TradeContract c));
            Assert.AreEqual(Item.Bread, c.Item);
            Assert.That(c.Count, Is.InRange(GovernmentRules.ContractLeast, GovernmentRules.ContractMost));
            Assert.AreEqual(expected, c.Price, "o preço do dia +30%");
            Assert.AreEqual("já há contrato", Contracts.Refusal(em, town, now));

            // Cinco entregas no prazo: o preço travado, mesmo que o do dia mude; no fim, +50 e +0,10.
            ColonyPaths paths = TownPaths.Of(em);
            paths.Stance = TownStance.Merchant; // o preço do dia sobe; o do contrato, não
            TownPaths.Set(em, paths);
            for (int k = 1; k <= GovernmentRules.ContractDeliveries; k++)
            {
                SetNow(em, c.Signed + (k - 0.5) * GovernmentRules.ContractEveryDays * Day);
                Contracts.Tick(em, NowOf(em));
                Entity cart = Hearth.Village.Carts.Make(em, int3.zero);
                Hearth.Village.Carts.Put(em, cart, Item.Bread, c.Count);
                int coins = em.GetComponentData<Treasury>(colony).Coins;
                float relation = em.GetComponentData<Town>(town).Relation;
                Contracts.Arrived(em, town, cart, NowOf(em));
                int paid = em.GetComponentData<Treasury>(colony).Coins - coins;
                if (k < GovernmentRules.ContractDeliveries)
                {
                    Assert.AreEqual(c.Count * c.Price, paid, $"entrega {k} pelo preço travado");
                    Assert.IsTrue(Contracts.With(em, town, out TradeContract now_c));
                    Assert.AreEqual(k, now_c.Done);
                }
                else
                {
                    Assert.AreEqual(c.Count * c.Price + GovernmentRules.ContractBonus, paid, "a última, com o bônus de 50");
                    Assert.IsFalse(Contracts.With(em, town, out _), "cumprido");
                    Assert.Greater(em.GetComponentData<Town>(town).Relation, relation + GovernmentRules.ContractKept - 1e-3f, "+0,10");
                }
            }

            // Com a outra vila: a primeira entrega não chega no prazo: rompido, −0,10, e 10 dias sem contrato novo.
            now = NowOf(em);
            Assert.IsTrue(Envoys.Resolve(em, other, Proposal.Contract, now));
            Assert.IsTrue(Contracts.With(em, other, out TradeContract d));
            float was = em.GetComponentData<Town>(other).Relation;
            SetNow(em, d.Due + 1);
            Contracts.Tick(em, NowOf(em));
            Assert.IsFalse(Contracts.With(em, other, out _), "rompido");
            Assert.AreEqual(was - GovernmentRules.ContractBroken, em.GetComponentData<Town>(other).Relation, 1e-4f, "−0,10");
            StringAssert.StartsWith("contrato rompido", Contracts.Refusal(em, other, NowOf(em)));
            SetNow(em, NowOf(em) + GovernmentRules.ContractPauseDays * Day + 1);
            Contracts.Tick(em, NowOf(em));
            Assert.IsNull(Contracts.Refusal(em, other, NowOf(em)), "10 dias depois, pode de novo");
        }

        // ================================================================== 9 · Conselho: oficina no lote

        /// <summary>Uma cidade de 4 (um carpinteiro, sem oficina), um lote de oficina, e um despacho: a oficina foi planejada?</summary>
        static bool CouncilPlansAWorkshop(TownGovernment government, out PartKind planned)
        {
            planned = default;
            string oldFolder = Blueprints.Folder;
            Blueprints.Folder = System.IO.Path.Combine(Application.temporaryCachePath, "plantas-governo-" + System.Guid.NewGuid().ToString("N"));
            var w = new TravelWorld("Governo · Conselho " + government);
            try
            {
                EntityManager em = w.Em;
                var posts = w.World.CreateSystemManaged<OutpostSystem>();
                var cities = w.World.CreateSystemManaged<CitySystem>();
                void Tick(int frames = 1)
                {
                    for (int i = 0; i < frames; i++) { w.Tick(); posts.Update(); cities.Update(); }
                }
                int3 AtPost(int across, int back) => new int3(w.Banner.x + across, w.Banner.y, w.Far.y + back);
                w.Village();
                Hearth.Village.Carts.Make(em, Hearth.Village.Carts.ParkingSpot(em));
                Rank(em, CityRules.CharterVillageRank);
                Entity post = Outposts.FoundForTests(em, w.FarFeet, null);
                Assert.AreNotEqual(Entity.Null, post);
                Tick(160);
                Entity place = em.GetComponentData<Outpost>(post).Place;
                var people = new List<Entity>();
                Profession[] trades = { Profession.Worker, Profession.Carpenter, Profession.Worker, Profession.Worker };
                for (int i = 0; i < trades.Length; i++)
                {
                    Entity v = w.Villager(AtPost(2 + i % 3, 4 + i / 3), trades[i], (uint)(41 + i));
                    Settlements.SetHome(em, v, place);
                    people.Add(v);
                }
                Villager mayor = em.GetComponentData<Villager>(people[0]);
                mayor.Stats.Mind = 6;
                em.SetComponentData(people[0], mayor);
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.MayorDesk, AtPost(3, 12), 0, out _, built: true, check: false));
                Outposts.SetRule(em, post, Item.Log, 0, true);
                Outposts.SetRule(em, post, Item.Stone, 0, true);
                Cities.CharterForTests(em, post, people[0]);
                Tick(2);
                Assert.IsTrue(Cities.IsCity(em, post));
                ColonyPaths paths = TownPaths.Of(em);
                paths.Government = government;
                TownPaths.Set(em, paths);

                var room = new RoomSpec
                {
                    Corner = int3.zero, Size = new int2(6, 6), WallHeight = 4, Floor = BlockIds.Planks, Wall = BlockIds.Planks, Roof = BlockIds.Planks,
                    Foundation = BlockIds.Stone, RoofStyle = RoofStyle.Flat, DoorSide = 0, Windows = false,
                };
                Blueprint bp = Blueprints.FromRooms("Oficina do teste", new[] { room });
                Blueprints.Write(bp);
                Entity pile = StockpileOps.Create(em, AtPost(2, 1), new int2(3, 3));
                StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Log, 200);
                StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Bread, 60);
                Entity lot = Cities.AddLot(em, AtPost(-4, 30), bp, 0, out string why);
                Assert.AreNotEqual(Entity.Null, lot, why);
                Cities.SetLotWorkshop(em, lot, true);
                Tick(4);

                double day = (int)(w.Now / Day) + 1;
                w.SetNow(day * Day + CityRules.MorningHour / 24.0 * Day);
                int turn = Cities.Turn(em.GetComponentData<WorldTime>(Colony.Ensure(em)));
                for (int i = 0; i < 3000 && em.GetComponentData<City>(post).LastTurn < turn; i++)
                {
                    foreach (Entity v in people) w.Rested(v);
                    Tick();
                }
                Assert.AreEqual(turn, em.GetComponentData<City>(post).LastTurn, "o prefeito despachou: " + Cities.DispatchProblem(em, post));
                DynamicBuffer<CityLotSite> sites = em.GetBuffer<CityLotSite>(lot);
                if (sites.Length == 0) return false;
                foreach (CityLotSite s in sites)
                    if (em.Exists(s.Site) && em.HasBuffer<SiteFixture>(s.Site))
                        foreach (SiteFixture f in em.GetBuffer<SiteFixture>(s.Site)) planned = f.Kind;
                return true;
            }
            finally
            {
                w.Dispose();
                try { if (System.IO.Directory.Exists(Blueprints.Folder)) System.IO.Directory.Delete(Blueprints.Folder, true); } catch (System.Exception) { }
                Blueprints.Folder = oldFolder;
            }
        }

        /// <summary>Um posto sem carta, com a mesa do prefeito pronta: no despacho da manhã, alguém despacha nele?</summary>
        static bool APostDispatches(TownGovernment government, out string decision)
        {
            decision = null;
            var w = new TravelWorld("Governo · posto que despacha " + government);
            try
            {
                EntityManager em = w.Em;
                var posts = w.World.CreateSystemManaged<OutpostSystem>();
                var cities = w.World.CreateSystemManaged<CitySystem>();
                void Tick(int frames = 1)
                {
                    for (int i = 0; i < frames; i++) { w.Tick(); posts.Update(); cities.Update(); }
                }
                int3 AtPost(int across, int back) => new int3(w.Banner.x + across, w.Banner.y, w.Far.y + back);
                w.Village();
                Hearth.Village.Carts.Make(em, Hearth.Village.Carts.ParkingSpot(em));
                Entity post = Outposts.FoundForTests(em, w.FarFeet, null);
                Assert.AreNotEqual(Entity.Null, post);
                Tick(160);
                Entity place = em.GetComponentData<Outpost>(post).Place;
                var people = new List<Entity>();
                for (int i = 0; i < 3; i++)
                {
                    Entity v = w.Villager(AtPost(2 + i, 4), Profession.Worker, (uint)(71 + i));
                    Settlements.SetHome(em, v, place);
                    people.Add(v);
                }
                Villager sharp = em.GetComponentData<Villager>(people[1]);
                sharp.Stats.Mind = 8;
                em.SetComponentData(people[1], sharp);
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.MayorDesk, AtPost(3, 12), 0, out _, built: true, check: false));
                ColonyPaths paths = TownPaths.Of(em);
                paths.Government = government;
                TownPaths.Set(em, paths);
                Cities.KeepPostDesks(em);
                Tick(2);
                Assert.IsFalse(Cities.IsCity(em, post), "o posto não vira cidade");
                if (!Cities.Dispatches(em, post)) return false;
                Assert.AreEqual(em.GetComponentData<Villager>(people[1]).Id, Cities.Get(em, post).MayorId, "quem despacha: o de maior Mente");
                double day = (int)(w.Now / Day) + 1;
                w.SetNow(day * Day + CityRules.MorningHour / 24.0 * Day);
                int turn = Cities.Turn(em.GetComponentData<WorldTime>(Colony.Ensure(em)));
                for (int i = 0; i < 3000 && Cities.Get(em, post).LastTurn < turn; i++)
                {
                    foreach (Entity v in people) w.Rested(v);
                    Tick();
                }
                Assert.AreEqual(turn, Cities.Get(em, post).LastTurn, "despachou: " + Cities.DispatchProblem(em, post));
                if (em.HasBuffer<CityDecision>(post))
                    foreach (CityDecision d in em.GetBuffer<CityDecision>(post)) decision = d.Text.ToString();
                return true;
            }
            finally { w.Dispose(); }
        }

        /// <summary>Conselho: o posto com mesa do prefeito também despacha (decisões 1 a 5, sem diretriz); com outro governo, não.</summary>
        [Test]
        public void Council_APostWithAMayorsDeskDispatchesToo_UnderAnotherGovernmentItDoesNot()
        {
            Assert.IsTrue(APostDispatches(TownGovernment.FrontierCouncil, out string decision), "no Conselho, o posto despacha");
            Assert.IsNotNull(decision, "e decide alguma coisa (a comida do posto)");
            Assert.IsFalse(APostDispatches(TownGovernment.Republic, out _), "na República, não");
        }

        /// <summary>Aceite 9: no Conselho de Fronteira o prefeito da cidade planeja uma oficina num lote; com outro governo, não.</summary>
        [Test]
        public void Council_TheCityMayorPlansAWorkshopOnALot_UnderAnotherGovernmentHeDoesNot()
        {
            Assert.IsTrue(Cities.StationOf(Profession.Carpenter, out PartKind station));
            Assert.IsTrue(CouncilPlansAWorkshop(TownGovernment.FrontierCouncil, out PartKind planned), "com o Conselho, a oficina no lote");
            Assert.AreEqual(station, planned, "a oficina do carpinteiro");
            Assert.IsFalse(CouncilPlansAWorkshop(TownGovernment.Kingdom, out _), "no Reinado, não");
        }

        // ================================================================== 10 · reforma

        /// <summary>Aceite 10: a reforma custa 3 dias de "Tempos incertos" e só vem 30 dias depois da última escolha.</summary>
        [Test]
        public void AReform_CostsThreeUncertainDays_AndWaitsThirtyDays()
        {
            using var world = new Unity.Entities.World("Governo · reforma");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity king = ColonySetup.SpawnVillager(em, "Rei", default, Profession.Worker, 51);
            Entity folk = ColonySetup.SpawnVillager(em, "Povo", default, Profession.Farmer, 52);
            Mayors.Appoint(em, em.GetComponentData<Villager>(king).Id);
            Govern(em, TownGovernment.Kingdom);
            double chosen = NowOf(em);
            StringAssert.StartsWith("reforma em 30 dias", Governance.CannotReform(em, TownGovernment.Republic));
            SetNow(em, chosen + 29 * Day);
            StringAssert.StartsWith("reforma em 1 dias", Governance.CannotReform(em, TownGovernment.Republic));
            // Um decreto em vigor na hora da reforma acaba na hora.
            Assert.IsTrue(Governance.Order(em, Decree.Rationing, out string why), why);
            Assert.IsTrue(Governance.Proclaimed(em, NowOf(em)));
            SetNow(em, chosen + GovernmentRules.ReformAfterDays * Day);
            Assert.IsNull(Governance.CannotReform(em, TownGovernment.Republic));
            Assert.IsTrue(Governance.Reform(em, TownGovernment.Republic, out why), why);
            Assert.AreEqual(TownGovernment.Republic, TownGovernments.Of(em));
            ColonyGovernment g = Governance.Of(em);
            Assert.AreEqual(NowOf(em) + GovernmentRules.ReformUnrestDays * Day, g.UnrestUntil, 1e-3, "3 dias de tempos incertos");
            Assert.AreEqual(Decree.None, g.Active, "o decreto acabou na hora");
            Assert.AreEqual(0, ThoughtValue(em, folk, ThoughtKind.HardDecree), "e o humor dele também");
            Assert.AreEqual(GovernmentRules.UnrestMood, ThoughtValue(em, folk, ThoughtKind.UncertainTimes), "humor −8");
            StringAssert.StartsWith("tempos incertos", Governance.ActionProblem(em), "sem ação de governo");
            Assert.IsNotNull(Governance.CannotReform(em, TownGovernment.Federation), "nem outra reforma");
            SetNow(em, g.UnrestUntil + 1);
            Assert.IsNull(Governance.ActionProblem(em), "passados os 3 dias, a ação volta");
            StringAssert.StartsWith("reforma em", Governance.CannotReform(em, TownGovernment.Federation), "a próxima reforma, 30 dias depois desta");
        }

        // ================================================================== lacunas X-001 e X-002

        /// <summary>
        /// X-001 e X-002: no Reinado, com o rei vivo, a ficha não nomeia outro nem deixa o cargo vago
        /// (o motivo vem de Mayors.AppointProblem); depois de salvar e carregar, o mesmo. Morto o rei,
        /// sem herdeiro, o jogador volta a nomear; fora do Reinado nomear e deixar o cargo seguem livres.
        /// </summary>
        [Test]
        public void AKingdom_TheSheetCannotAppointAnotherNorResign_WhileTheRulerLives_AlsoAfterASave()
        {
            using var hall = new Hall("Governo · cargo vitalício");
            EntityManager em = hall.Em;
            Entity king = hall.Villager(new int3(28, Floor, 27), Profession.Worker, 71);
            Entity folk = hall.Villager(new int3(32, Floor, 27), Profession.Farmer, 72);
            int kingId = em.GetComponentData<Villager>(king).Id, folkId = em.GetComponentData<Villager>(folk).Id;
            Mayors.Appoint(em, kingId);
            Assert.IsNull(Mayors.AppointProblem(em, folkId), "sem governo, troca-se o prefeito à vontade");
            Assert.IsNull(Mayors.AppointProblem(em, 0), "e deixa-se o cargo");
            Govern(em, TownGovernment.Kingdom);
            Assert.AreEqual(Mayors.LifeRulerReason, Mayors.AppointProblem(em, folkId), "X-001: outro não é nomeado, e o motivo é dito");
            Assert.AreEqual(Mayors.LifeRulerReason, Mayors.AppointProblem(em, 0), "X-002: o rei não abdica");
            Assert.IsNull(Mayors.AppointProblem(em, kingId), "o próprio rei segue rei");

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(em)));
            using var back = new Hall("Governo · cargo vitalício · volta");
            EntityManager r = back.Em;
            GameSave.RestoreColony(r, dto);
            Assert.AreEqual(kingId, Mayors.MayorId(r), "o rei voltou com o save");
            Assert.AreEqual(Mayors.LifeRulerReason, Mayors.AppointProblem(r, folkId), "carregado, outro ainda não é nomeado");
            Assert.AreEqual(Mayors.LifeRulerReason, Mayors.AppointProblem(r, 0), "nem o rei abdica");

            // Morto o rei sem filho: o cargo vaga e o jogador nomeia.
            em.DestroyEntity(king);
            Mayors.Appoint(em, 0);
            Assert.IsNull(Mayors.AppointProblem(em, folkId), "sem rei vivo, nomear vale de novo");
        }

        // ================================================================== 11 · save

        /// <summary>Aceite 11: ida e volta no save com o decreto ativo, a promessa em curso, o contrato na terceira entrega, a feira marcada e a reforma no meio.</summary>
        [Test]
        public void TheSave_KeepsTheDecree_ThePromise_TheContractAtItsThirdDelivery_TheFair_AndTheReformUnderWay()
        {
            using var w = new TravelWorld("Governo · save");
            EntityManager em = w.Em;
            w.Village();
            Entity v = w.Villager(w.Banner + new int3(2, 0, 0), Profession.Worker, 61);
            Entity town = Town(em, "Vau Claro", w.Banner.xz + new int2(200, 0), 0.2f);
            Mayors.Appoint(em, em.GetComponentData<Villager>(v).Id);
            double now = w.Now;
            TownPaths.Set(em, new ColonyPaths
            {
                Chosen = (1 << (int)TownPath.Cozy) | (1 << (int)TownPath.Bastion) | (1 << (int)TownPath.Expansion),
                Stance = TownStance.Merchant, Government = TownGovernment.Federation,
            });
            var g = new ColonyGovernment
            {
                ChosenAt = now - 1, UnrestUntil = now + 1.5 * Day, RulerId = em.GetComponentData<Villager>(v).Id,
                Active = Decree.WorkParty, DecreeUntil = now + Day, DecreeEndedAt = now - 9 * Day,
                Promise = Pledge.Table, PromiseFrom = now - Day, PromiseUntil = now + 9 * Day, PromiseBase = 2, LastPromise = Pledge.Party, LastKept = true,
                NextAssemblyAt = now + 4 * Day, NextElectionAt = now + 20 * Day, FestivalAt = now - 3 * Day,
                TributeAt = now - 2 * Day, FairAt = now + 1.5 * Day, FairMarkedAt = now - 0.5 * Day, Training = true,
                OfferA = Pledge.Beds, OfferB = Pledge.Gear,
            };
            Governance.Set(em, g);
            Entity colony = Colony.Ensure(em);
            em.AddBuffer<TradeContract>(colony).Add(new TradeContract { Town = town, Item = Item.Bread, Count = 12, Price = 9, Done = 2, Signed = now - 11 * Day, Due = now + 4 * Day });
            em.AddBuffer<ContractBan>(colony).Add(new ContractBan { Town = town, Until = now + 3 * Day });
            em.AddComponentData(v, new DecreeFatigue { Until = now + 0.5 * Day });
            em.AddComponent<DecreeCalled>(v);
            Thoughts.AddFor(em, v, ThoughtKind.UncertainTimes, GovernmentRules.UnrestMood, g.UnrestUntil);

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(em)));
            using var restored = new TravelWorld("Governo · save · volta");
            EntityManager r = restored.Em;
            GameSave.RestoreColony(r, dto);

            ColonyPaths p = TownPaths.Of(r);
            Assert.AreEqual(TownStance.Merchant, p.Stance);
            Assert.AreEqual(TownGovernment.Federation, p.Government);
            Assert.IsTrue(TownPaths.Has(r, TownPath.Bastion) && TownPaths.Has(r, TownPath.Expansion) && TownPaths.Has(r, TownPath.Cozy), "os caminhos escolhidos");
            ColonyGovernment back = Governance.Of(r);
            Assert.AreEqual(g.ChosenAt, back.ChosenAt, 1e-6);
            Assert.AreEqual(g.UnrestUntil, back.UnrestUntil, 1e-6, "a reforma no meio");
            Assert.AreEqual(Decree.WorkParty, back.Active, "o decreto ativo");
            Assert.AreEqual(g.DecreeUntil, back.DecreeUntil, 1e-6);
            Assert.AreEqual(g.DecreeEndedAt, back.DecreeEndedAt, 1e-6);
            Assert.AreEqual(Pledge.Table, back.Promise, "a promessa em curso");
            Assert.AreEqual(g.PromiseUntil, back.PromiseUntil, 1e-6, "e o prazo");
            Assert.AreEqual(2, back.PromiseBase);
            Assert.AreEqual(Pledge.Party, back.LastPromise);
            Assert.IsTrue(back.LastKept, "e o resultado da última");
            Assert.AreEqual(Pledge.Beds, back.OfferA);
            Assert.AreEqual(Pledge.Gear, back.OfferB);
            Assert.AreEqual(g.NextAssemblyAt, back.NextAssemblyAt, 1e-6);
            Assert.AreEqual(g.NextElectionAt, back.NextElectionAt, 1e-6);
            Assert.AreEqual(g.FairAt, back.FairAt, 1e-6, "a feira marcada");
            Assert.AreEqual(g.FairMarkedAt, back.FairMarkedAt, 1e-6);
            Assert.AreEqual(g.TributeAt, back.TributeAt, 1e-6);
            Assert.IsTrue(back.Training, "a ordem de treino");
            Assert.AreEqual(g.RulerId, back.RulerId);

            List<TradeContract> contracts = Contracts.All(r);
            Assert.AreEqual(1, contracts.Count, "o contrato aberto");
            TradeContract c = contracts[0];
            Assert.AreEqual("Vau Claro", r.GetComponentData<Town>(c.Town).Name.ToString());
            Assert.AreEqual(Item.Bread, c.Item);
            Assert.AreEqual(12, c.Count);
            Assert.AreEqual(9, c.Price);
            Assert.AreEqual(2, c.Done, "na terceira entrega");
            Assert.AreEqual(now + 4 * Day, c.Due, 1e-6, "com o prazo da próxima");
            Assert.AreEqual(now + 3 * Day, Contracts.BannedUntil(r, c.Town), 1e-6);

            Entity again = Lives.Find(r, em.GetComponentData<Villager>(v).Id);
            Assert.AreNotEqual(Entity.Null, again);
            Assert.IsTrue(r.HasComponent<DecreeCalled>(again), "convocado no Recrutamento");
            Assert.AreEqual(now + 0.5 * Day, r.GetComponentData<DecreeFatigue>(again).Until, 1e-6, "e o cansaço");
            Assert.AreEqual(GovernmentRules.UnrestMood, ThoughtValue(r, again, ThoughtKind.UncertainTimes), "os tempos incertos no humor");
        }

        /// <summary>H3+H4: a promessa "Roupa e ferramenta" conta o casaco de pele (H4-3): um adulto no frio
        /// de base sem casaco a deixa por cumprir; vestido o casaco, cumprida.</summary>
        [Test]
        public void TheClothesPromise_CountsAdultsInTheColdWithoutACoat()
        {
            using var hall = new Hall("PromessaRoupa");
            EntityManager em = hall.Em;
            Entity low = hall.Villager(new int3(30, Floor, 24));
            int coldHere = Governance.WithoutCoat(em);
            Entity high = hall.Villager(new int3(32, FrostRules.SnowLine, 24)); // acima da neve eterna
            Assert.AreEqual(coldHere + 1, Governance.WithoutCoat(em), "no frio sem casaco conta");
            Assert.Greater(Governance.Weight(em, Pledge.Gear), 0, "e pesa na escolha das promessas");
            ColonyGovernment g = Governance.Of(em);
            Assert.IsFalse(Governance.Kept(em, Pledge.Gear, g), "não cumprida com alguém no frio sem casaco");
            foreach (Entity v in new[] { low, high })
                if (em.HasComponent<Equipment>(v)) em.SetComponentData(v, new Equipment { Coat = true }); else em.AddComponentData(v, new Equipment { Coat = true });
            Assert.AreEqual(0, Governance.WithoutCoat(em), "de casaco não conta");
            Assert.IsTrue(Governance.Kept(em, Pledge.Gear, g), "com casaco e sem ofício esperando ferramenta: cumprida");
        }
    }
}
