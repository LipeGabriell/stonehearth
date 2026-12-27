using System.Collections.Generic;
using Hearth.Fighting;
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
    /// H3-3, os efeitos em situação de jogo (lacunas T-002 a T-006): a reeleição e o herdeiro, os
    /// decretos que faltavam, a revenda na feira, Bastião e Expansão no portão, na vigília e nos postos,
    /// e a promessa de roupa e ferramenta do começo ao fim. O aviso mais cedo está em OrcCampTests, a
    /// carta em 10 dias em CityTests e o degrau em 13 s em CartTests, com o mundo de cada um.
    /// </summary>
    public partial class GovernmentTests
    {
        static int IdOf(EntityManager em, Entity v) => em.GetComponentData<Villager>(v).Id;

        static void Choose(EntityManager em, TownPath path)
        {
            ColonyPaths p = TownPaths.Of(em);
            p.Chosen |= 1 << (int)path;
            TownPaths.Set(em, p);
        }

        static GameSave.ColonyDto ThroughSave(EntityManager em) =>
            JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(em)));

        // ================================================================== T-002 · reeleição e herdeiro

        /// <summary>
        /// A cada 30 dias vira governante o adulto com mais amigos; empatados nos amigos, o de maior soma
        /// de laços; empatados nisso também, quem mora há mais tempo. Criança não é eleita.
        /// </summary>
        [Test]
        public void Republic_EveryThirtyDays_TheOneWithMostFriendsGoverns_ThenTheTies_ThenTheOldestResident()
        {
            using var hall = new Hall("Governo · reeleição");
            EntityManager em = hall.Em;
            Entity a = hall.Villager(new int3(28, Floor, 27), Profession.Worker, 11);
            Entity b = hall.Villager(new int3(30, Floor, 27), Profession.Worker, 12);
            Entity c = hall.Villager(new int3(32, Floor, 27), Profession.Worker, 13);
            Entity child = hall.Villager(new int3(34, Floor, 27), Profession.Worker, 14);
            em.AddComponentData(child, new Child());
            Mayors.Appoint(em, IdOf(em, a));
            Govern(em, TownGovernment.Republic);
            double first = Governance.Of(em).NextElectionAt;
            Assert.AreEqual(hall.Now + GovernmentRules.ReelectEveryDays * Day, first, 1e-3, "a primeira, 30 dias depois da escolha");

            // b tem dois amigos; a e c, um.
            Bonds.Add(em, a, b, 50, hall.Now);
            Bonds.Add(em, b, c, 50, hall.Now);
            hall.SetNow(first - 1);
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(IdOf(em, a), Mayors.MayorId(em), "antes do dia, ninguém troca");
            hall.SetNow(first + 1);
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(IdOf(em, b), Mayors.MayorId(em), "quem tem mais amigos");
            Assert.AreEqual(IdOf(em, b), Governance.Of(em).RulerId);
            Assert.AreEqual(first + GovernmentRules.ReelectEveryDays * Day, Governance.Of(em).NextElectionAt, 1e-3, "a próxima, 30 dias depois");

            // Dois amigos cada um; a e c com a maior soma de laços (110 contra 100): vence o mais antigo dos dois.
            Bonds.Add(em, a, c, 60, hall.Now);
            foreach (Entity v in new[] { a, b, c }) Assert.AreEqual(2, Bonds.Friends(em, v).Count);

            // Salvo na véspera, a eleição acontece igual no jogo carregado.
            GameSave.ColonyDto dto = ThroughSave(em);
            using (var back = new Hall("Governo · reeleição · volta"))
            {
                GameSave.RestoreColony(back.Em, dto);
                Governance.Tick(back.Em, first + GovernmentRules.ReelectEveryDays * Day + 1, 1f);
                Assert.AreEqual(IdOf(em, a), Mayors.MayorId(back.Em), "a eleição marcada voltou com o save");
            }
            hall.SetNow(first + GovernmentRules.ReelectEveryDays * Day + 1);
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(IdOf(em, a), Mayors.MayorId(em), "empate nos amigos: os laços; empate nos laços: o mais antigo");
        }

        /// <summary>
        /// Morto o rei, assume o filho adulto mais velho (não a criança, nem quem não é filho), também com
        /// o jogo salvo no meio. Morto este, sem filhos, o cargo vaga: 1 dia de Tempos incertos, e o
        /// jogador nomeia.
        /// </summary>
        [Test]
        public void Kingdom_TheKingsAdultChildInherits_AndWithoutOneThePlayerNamesAfterADayOfUncertainTimes()
        {
            using var hall = new Hall("Governo · herdeiro");
            EntityManager em = hall.Em;
            Entity stranger = hall.Villager(new int3(26, Floor, 27), Profession.Worker, 20);
            Entity king = hall.Villager(new int3(28, Floor, 27), Profession.Worker, 21);
            Entity little = hall.Villager(new int3(30, Floor, 27), Profession.Worker, 22);
            Entity elder = hall.Villager(new int3(32, Floor, 27), Profession.Worker, 23);
            Entity younger = hall.Villager(new int3(34, Floor, 27), Profession.Worker, 24);
            em.AddComponentData(little, new Child());
            int kingId = IdOf(em, king), elderId = IdOf(em, elder), youngerId = IdOf(em, younger);
            foreach (Entity son in new[] { little, elder, younger })
            {
                VillagerLife life = Lives.Life(em, son);
                if (son == younger) life.ParentB = kingId; else life.ParentA = kingId;
                Lives.SetLife(em, son, life);
            }
            Mayors.Appoint(em, kingId);
            Govern(em, TownGovernment.Kingdom);
            Defense.Die(em, king, "teste");
            Assert.AreEqual(0, Mayors.MayorId(em));

            GameSave.ColonyDto dto = ThroughSave(em); // salvo entre a morte e a sucessão
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(elderId, Mayors.MayorId(em), "o filho adulto mais velho");
            Assert.AreEqual(0, ThoughtValue(em, stranger, ThoughtKind.UncertainTimes), "com herdeiro, sem tempos incertos");
            Assert.IsNull(Governance.ActionProblem(em));
            Assert.AreEqual(Mayors.LifeRulerReason, Mayors.AppointProblem(em, youngerId), "o herdeiro também é vitalício");
            using (var back = new Hall("Governo · herdeiro · volta"))
            {
                GameSave.RestoreColony(back.Em, dto);
                Governance.Tick(back.Em, NowOf(back.Em), 1f);
                Assert.AreEqual(elderId, Mayors.MayorId(back.Em), "carregado, assume o mesmo herdeiro");
            }

            // O novo rei morre sem filhos.
            Defense.Die(em, elder, "teste");
            double now = hall.Now;
            Governance.Tick(em, now, 1f);
            ColonyGovernment g = Governance.Of(em);
            Assert.AreEqual(0, Mayors.MayorId(em), "o irmão não herda");
            Assert.IsTrue(g.NeedsRuler);
            Assert.AreEqual(now + GovernmentRules.HeirUnrestDays * Day, g.UnrestUntil, 1e-3, "1 dia de tempos incertos");
            Assert.AreEqual(GovernmentRules.UnrestMood, ThoughtValue(em, stranger, ThoughtKind.UncertainTimes), "humor −8");
            Governance.Tick(em, now + 10, 1f);
            Assert.AreEqual(g.UnrestUntil, Governance.Of(em).UnrestUntil, 1e-6, "o prazo não recomeça a cada passo");

            Assert.IsNull(Mayors.AppointProblem(em, youngerId), "o jogador nomeia");
            Mayors.Appoint(em, youngerId);
            Governance.Tick(em, now + 11, 1f);
            Assert.AreEqual(youngerId, Governance.Of(em).RulerId);
            Assert.IsFalse(Governance.Of(em).NeedsRuler);
            StringAssert.StartsWith("tempos incertos", Governance.ActionProblem(em), "nomeado, o dia ainda corre");
            hall.SetNow(g.UnrestUntil + 1);
            Assert.IsNull(Governance.ActionProblem(em), "passado o dia, a ação de governo volta");
        }

        // ================================================================== T-003 · os outros decretos

        /// <summary>
        /// A Festa do reino, proclamada no estandarte: 40 moedas e 20 de comida saem ali, e todos têm
        /// humor +10 por 2 dias. Sem moedas ou comida não é pedida; se faltarem na hora da proclamação, não
        /// vale, não cobra e não gasta o intervalo de 5 dias.
        /// </summary>
        [Test]
        public void TheRoyalFeast_CostsCoinsAndFood_WhenProclaimed_AndLiftsEveryone()
        {
            using var hall = new Hall("Governo · festa do reino");
            EntityManager em = hall.Em;
            Entity colony = Colony.Ensure(em);
            Entity king = hall.Villager(new int3(28, Floor, 27), Profession.Worker, 31);
            Entity folk = hall.Villager(new int3(32, Floor, 27), Profession.Worker, 32);
            Mayors.Appoint(em, IdOf(em, king));
            Govern(em, TownGovernment.Kingdom);
            void Coins(int n) => em.SetComponentData(colony, new Treasury { Coins = n });
            int Bread() => Colony.Stock(em).Get(Item.Bread);

            Coins(GovernmentRules.FeastCoins - 1);
            hall.Stock(Item.Bread, GovernmentRules.FeastFood - 1);
            hall.Tick(2);
            Assert.AreEqual($"faltam moedas ({GovernmentRules.FeastCoins})", Governance.CannotDecree(em, Decree.Feast));
            Coins(100);
            Assert.AreEqual($"falta comida ({GovernmentRules.FeastFood})", Governance.CannotDecree(em, Decree.Feast));
            hall.Stock(Item.Bread, 11);
            hall.Tick(2);
            Assert.AreEqual(30, Bread());

            // O dinheiro some entre o pedido e a proclamação: a festa não sai, e outro decreto pode ser pedido já.
            Assert.IsTrue(Governance.Order(em, Decree.Feast, out string why), why);
            Coins(10);
            Assert.IsFalse(Governance.Proclaimed(em, hall.Now));
            Assert.AreEqual(10, em.GetComponentData<Treasury>(colony).Coins, "não cobra");
            hall.Tick(2);
            Assert.AreEqual(30, Bread(), "nem gasta a comida");
            Assert.AreEqual(0, ThoughtValue(em, folk, ThoughtKind.RoyalFeast));
            Assert.IsNull(Governance.CannotDecree(em, Decree.Rationing), "o intervalo de 5 dias não começou");

            Coins(100);
            Assert.IsTrue(Governance.Order(em, Decree.Feast, out why), why);
            Assert.AreEqual(100, em.GetComponentData<Treasury>(colony).Coins, "paga na proclamação, não no pedido");
            for (int i = 0; i < 2000 && Governance.ActiveDecree(Governance.Of(em), hall.Now) == Decree.None; i++) { hall.RestAll(); hall.Tick(); }
            Assert.IsTrue(Governance.DecreeOn(em, Decree.Feast), "proclamada");
            hall.Tick(2);
            Assert.AreEqual(100 - GovernmentRules.FeastCoins, em.GetComponentData<Treasury>(colony).Coins);
            Assert.AreEqual(30 - GovernmentRules.FeastFood, Bread());
            Assert.AreEqual(0, VillageFires.FestivalMood(em), "sem a Lareira da praça");
            foreach (Entity v in new[] { king, folk }) Assert.AreEqual(GovernmentRules.FeastMood, ThoughtValue(em, v, ThoughtKind.RoyalFeast), "humor +10");

            hall.SetNow(Governance.Of(em).DecreeUntil + 1);
            for (int i = 0; i < 12; i++) { hall.RestAll(); hall.Tick(); }
            Assert.IsFalse(Governance.DecreeOn(em, Decree.Feast));
            Assert.AreEqual(0, ThoughtValue(em, folk, ThoughtKind.RoyalFeast), "passados os 2 dias, o humor dela também passou");
        }

        /// <summary>Quanto a mesma porção (frutas silvestres) enche quem come do estoque, com e sem o decreto.</summary>
        static float MealGain(bool rationing)
        {
            using var hall = new Hall("Governo · racionamento " + rationing);
            EntityManager em = hall.Em;
            hall.Stock(Item.Berries, 5);
            Entity king = hall.Villager(new int3(28, Floor, 27), Profession.Worker, 41);
            Entity hungry = hall.Villager(new int3(24, Floor, 20), Profession.Worker, 42);
            Mayors.Appoint(em, IdOf(em, king));
            Govern(em, TownGovernment.Kingdom);
            if (rationing)
            {
                Assert.IsTrue(Governance.Order(em, Decree.Rationing, out string why), why);
                Assert.IsTrue(Governance.Proclaimed(em, hall.Now));
                Assert.AreEqual(GovernmentRules.RationingMood, ThoughtValue(em, hungry, ThoughtKind.HardDecree), "humor −8");
            }
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(hungry);
            n.Food = 0.2f;
            em.SetComponentData(hungry, n);
            float before = 0.2f;
            for (int i = 0; i < 2000; i++)
            {
                hall.Rest(king);
                hall.Tick();
                float food = em.GetComponentData<VillagerNeeds>(hungry).Food;
                if (food > before) return food - before;
                before = food;
            }
            Assert.Fail("ninguém comeu: " + em.GetComponentData<VillagerStatus>(hungry).Text);
            return 0f;
        }

        /// <summary>Racionamento: a mesma comida do estoque rende 1/0,75 a quem come em casa (25% menos comida por refeição).</summary>
        [Test]
        public void Rationing_TheSameFoodGoesAThirdFurther_InAnOrdinaryMeal()
        {
            float plain = MealGain(false), rationed = MealGain(true);
            Assert.AreEqual(ItemCatalog.FoodValue(Item.Berries), plain, 0.005f, "uma porção, sem o decreto");
            Assert.AreEqual(1f / (1f - GovernmentRules.RationingSaving), rationed / plain, 0.02f, "com ele, 25% menos comida para o mesmo tanto");
        }

        /// <summary>Um salão com suporte de armas e um miliciano já convocado e armado.</summary>
        static Hall WithTheMilitiaCalled(string name, out Entity man, System.Action<EntityManager> before = null)
        {
            var hall = new Hall(name);
            EntityManager em = hall.Em;
            before?.Invoke(em);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.WeaponRack, new int3(36, Floor, 20), 0, out Entity rack, built: true));
            Militia.SetRack(em, rack, new WeaponRack { Spears = 1 });
            man = hall.Villager(new int3(40, Floor, 26), Profession.Worker, 51);
            Assert.IsTrue(Militia.Mark(em, man, true, out string why), why);
            Assert.IsTrue(Militia.Call(em, Colony.Ensure(em), out why), why);
            for (int i = 0; i < 1500 && !Militia.Fights(em, man); i++) { hall.RestAll(); hall.Tick(); }
            Assert.IsTrue(Militia.Fights(em, man), "armado");
            return hall;
        }

        /// <summary>Tantas horas depois da convocação: a Vigília longa pesa em quem foi convocado?</summary>
        static bool VigilAfter(Hall hall, Entity man, float hours)
        {
            EntityManager em = hall.Em;
            hall.SetNow(em.GetComponentData<MilitiaCall>(Colony.Ensure(em)).Since + hours * WorldTime.DayLength / 24.0);
            hall.RestAll();
            hall.Tick(2);
            return Thoughts.Has(em.GetBuffer<Thought>(man), ThoughtKind.LongVigil);
        }

        /// <summary>
        /// Recrutamento: a milícia convocada não tem Vigília longa e bate com +0,5 (o número da luta,
        /// não só o da ficha); acabado o decreto, quem foi convocado trabalha 20% mais devagar por 1 dia, e
        /// a vigília volta a contar.
        /// </summary>
        [Test]
        public void Recruitment_NoLongVigil_HalfAPointMoreAttack_AndATiredDayAfterwards()
        {
            using Hall hall = WithTheMilitiaCalled("Governo · recrutamento", out Entity man);
            EntityManager em = hall.Em;
            Entity king = hall.Villager(new int3(28, Floor, 27), Profession.Worker, 52);
            Mayors.Appoint(em, IdOf(em, king));
            Govern(em, TownGovernment.Kingdom);
            float plain = Militia.Attack(em, man), step = CombatVillagers.NumbersOf(em, man).AttackStep;
            Assert.IsTrue(Governance.Order(em, Decree.Recruitment, out string why), why);
            Assert.IsTrue(Governance.Proclaimed(em, hall.Now));
            Assert.AreEqual(plain + GovernmentRules.RecruitAttack, Militia.Attack(em, man), 1e-4f, "ataque +0,5");
            Assert.AreEqual(step + GovernmentRules.RecruitAttack, CombatVillagers.NumbersOf(em, man).AttackStep, 1e-4f, "também na conta da luta");
            Assert.IsFalse(VigilAfter(hall, man, MilitiaRules.VigilHours + 2f), "convocado há 6 horas, sem Vigília longa");
            for (int i = 0; i < 8; i++) { hall.RestAll(); hall.Tick(); }
            Assert.IsTrue(em.HasComponent<DecreeCalled>(man), "o jogo guardou quem foi convocado");
            Assert.IsFalse(em.HasComponent<DecreeCalled>(king));

            double until = Governance.Of(em).DecreeUntil;
            hall.SetNow(until + 1);
            for (int i = 0; i < 8; i++) { hall.RestAll(); hall.Tick(); }
            Assert.IsFalse(Governance.DecreeOn(em, Decree.Recruitment));
            Assert.AreEqual(plain, Militia.Attack(em, man), 1e-4f, "o ataque volta ao de antes");
            Assert.IsTrue(Thoughts.Has(em.GetBuffer<Thought>(man), ThoughtKind.LongVigil), "ainda convocado, a vigília volta a pesar");
            Assert.IsTrue(em.HasComponent<DecreeFatigue>(man), "o cansaço de quem foi convocado");
            Assert.IsFalse(em.HasComponent<DecreeFatigue>(king), "quem não foi não cansa");
            Assert.AreEqual(until + GovernmentRules.RecruitTiredDays * Day, em.GetComponentData<DecreeFatigue>(man).Until, 10.0, "por 1 dia");

            // No trabalho de verdade: a mesma pessoa, no mesmo instante, com e sem o cansaço.
            var sim = hall.World.GetExistingSystemManaged<VillagerSystem>();
            DecreeFatigue tired = em.GetComponentData<DecreeFatigue>(man);
            float slow = sim.WorkSpeedNow(man);
            em.SetComponentData(man, new DecreeFatigue());
            Assert.AreEqual(GovernmentRules.RecruitTiredWork, slow / sim.WorkSpeedNow(man), 1e-3f, "20% mais devagar");
            em.SetComponentData(man, tired);
            Assert.AreEqual(1f, Governance.WorkFactor(em, man, tired.Until + 1), "no dia seguinte, normal");
        }

        // ================================================================== T-004 · revenda na feira

        /// <summary>
        /// No dia da feira, com os dois mascates presentes, o jogador compra de um e vende ao outro na
        /// hora: paga um preço, recebe o outro, e nada passa pelo estoque. Fora do dia, sem um dos dois ou
        /// sem moedas, não acontece nada, com o motivo.
        /// </summary>
        [Test]
        public void TheFair_ResellsFromOneTraderToTheOther_WithoutTouchingTheStock()
        {
            using var world = new Unity.Entities.World("Governo · revenda");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            Entity from = Town(em, "Vau Claro", new int2(300, 300), 0.1f), to = Town(em, "Pedra Alta", new int2(-300, 300), 0.1f);
            Town maker = em.GetComponentData<Town>(from);
            maker.Produces1 = maker.Produces2 = Item.Bread;
            maker.Wants1 = maker.Wants2 = Item.Stone;
            em.SetComponentData(from, maker);
            foreach (Entity town in new[] { from, to })
            {
                Entity trader = em.CreateEntity(typeof(TraderVisit));
                em.SetComponentData(trader, new TraderVisit { Town = town, Arrived = true, Person = -1 });
                Town t = em.GetComponentData<Town>(town);
                t.Trader = trader;
                em.SetComponentData(town, t);
            }
            const int lot = 5;
            void Coins(int n) => em.SetComponentData(colony, new Treasury { Coins = n });
            int Purse() => em.GetComponentData<Treasury>(colony).Coins;
            Coins(1000);
            Stance(em, TownStance.Merchant);
            Assert.IsFalse(StanceActions.Resell(em, from, to, Item.Bread, lot, out string why));
            Assert.AreEqual("só no dia da feira", why);
            Assert.IsTrue(StanceActions.MarkFair(em, out why), why);
            SetNow(em, Governance.Of(em).FairAt);
            StanceActions.Tick(em, NowOf(em));
            StanceActions.Tick(em, NowOf(em));
            Assert.IsTrue(StanceActions.FairDay(em));

            StanceActions.ResellPrice(em, from, to, Item.Bread, out int buy, out int sell);
            Assert.Greater(sell, buy, "de quem faz para quem quer: dá lucro");
            Coins(buy * lot - 1);
            Assert.IsFalse(StanceActions.Resell(em, from, to, Item.Bread, lot, out why));
            Assert.AreEqual($"faltam moedas ({buy * lot})", why, "precisa ter o dinheiro da compra");
            Assert.AreEqual(buy * lot - 1, Purse(), "nada foi pago");

            Coins(buy * lot);
            float richFrom = em.GetComponentData<Town>(from).Prosperity, richTo = em.GetComponentData<Town>(to).Prosperity;
            Assert.IsTrue(StanceActions.Resell(em, from, to, Item.Bread, lot, out why), why);
            Assert.AreEqual(sell * lot, Purse(), "pagou a compra e recebeu a venda");
            Assert.Greater(em.GetComponentData<Town>(from).Prosperity, richFrom, "o negócio enriquece as duas");
            Assert.Greater(em.GetComponentData<Town>(to).Prosperity, richTo);
            using (var q = em.CreateEntityQuery(typeof(GroundItem))) Assert.IsTrue(q.IsEmpty, "a mercadoria não passa pela vila");

            Assert.IsFalse(StanceActions.Resell(em, from, from, Item.Bread, lot, out _), "da vila para ela mesma, não");
            Entity gone = em.GetComponentData<Town>(to).Trader;
            TraderVisit visit = em.GetComponentData<TraderVisit>(gone);
            visit.Leaving = true;
            em.SetComponentData(gone, visit);
            Assert.IsFalse(StanceActions.Resell(em, from, to, Item.Bread, lot, out why));
            Assert.AreEqual("os dois mascates precisam estar na feira", why);
            visit.Leaving = false;
            em.SetComponentData(gone, visit);
            SetNow(em, Governance.Of(em).FairAt + WorldTime.DayLength + 1);
            StanceActions.Tick(em, NowOf(em));
            Assert.IsFalse(StanceActions.Resell(em, from, to, Item.Bread, lot, out why), "acabado o dia, acabou");
            Assert.AreEqual(sell * lot, Purse());
        }

        // ================================================================== T-005 · Bastião e Expansão

        /// <summary>Bastião: convocada, a milícia só sente a Vigília longa depois de 8 horas, não de 4.</summary>
        [Test]
        public void Bastion_TheLongVigilComesAfterEightHours()
        {
            using Hall hall = WithTheMilitiaCalled("Governo · vigília do Bastião", out Entity man, em => Choose(em, TownPath.Bastion));
            Assert.IsFalse(VigilAfter(hall, man, MilitiaRules.VigilHours + 0.2f), "4 horas: ainda não");
            Assert.IsFalse(VigilAfter(hall, man, GovernmentRules.BastionVigilHours - 0.2f), "quase 8: ainda não");
            Assert.IsTrue(VigilAfter(hall, man, GovernmentRules.BastionVigilHours + 0.2f), "passadas as 8, sim");
        }

        /// <summary>Quantos segundos um orc gasta num portão fechado até ele quebrar.</summary>
        static float SecondsAtTheGate(bool bastion)
        {
            using var hall = new Hall("Governo · portão " + bastion);
            EntityManager em = hall.Em;
            var raids = hall.World.CreateSystemManaged<RaidSystem>();
            if (bastion) Choose(em, TownPath.Bastion);
            hall.Stock(Item.Stone, 30);
            for (int z = HallMin.z; z <= HallMax.z; z++)
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, z == 24 ? PartKind.Gate : PartKind.Fence, new int3(32, Floor, z), 2, out _, built: true));
            Entity gate = MechanicsApi.PartAt(em, new int3(32, Floor, 24));
            Assert.AreNotEqual(Entity.Null, gate);
            Entity orc = raids.Spawn(new int3(38, Floor, 24), RaiderKind.Raider);
            float worked = 0f;
            for (int i = 0; i < 6000 && MechanicsSystem.IsBuilt(em, gate); i++)
            {
                hall.Tick();
                raids.Update();
                Assert.IsTrue(em.Exists(orc));
                worked = math.max(worked, em.GetComponentData<Raider>(orc).ForceTimer);
            }
            Assert.IsFalse(MechanicsSystem.IsBuilt(em, gate), "o portão cedeu");
            return worked;
        }

        /// <summary>Bastião: o mesmo orc leva 25% mais tempo para arrombar o mesmo portão.</summary>
        [Test]
        public void Bastion_AnOrcTakesAQuarterLongerToForceTheGate()
        {
            float plain = SecondsAtTheGate(false), bastion = SecondsAtTheGate(true);
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Gate), plain, 0.6f);
            Assert.AreEqual(PartCatalog.ForceSeconds(PartKind.Gate) * GovernmentRules.BastionForceFactor, bastion, 0.6f);
        }

        /// <summary>
        /// Expansão: com três postos de pé o quarto é recusado; escolhido o caminho, ele pode ser fundado na
        /// hora, com a área dele viva, e o quinto é recusado.
        /// </summary>
        [Test]
        public void Expansion_AFourthPostCanBeFoundedAtOnce_AndAFifthCannot()
        {
            using var w = new TravelWorld("Governo · quarto posto");
            EntityManager em = w.Em;
            w.World.CreateSystemManaged<OutpostSystem>();
            w.Village();
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<KnownRegion> known = em.HasBuffer<KnownRegion>(colony) ? em.GetBuffer<KnownRegion>(colony) : em.AddBuffer<KnownRegion>(colony);
            known.Add(new KnownRegion { Region = Regions.Of(w.Far) });
            Assert.IsTrue(Outposts.CanPlace(em, w.FarFeet, out string why), why);
            foreach (int2 at in new[] { new int2(400, 368), new int2(430, 200), new int2(40, 200) })
                Assert.AreNotEqual(Entity.Null, Outposts.FoundForTests(em, w.Feet(at), null));
            Assert.IsFalse(Outposts.CanPlace(em, w.FarFeet, out why));
            Assert.AreEqual($"já há {OutpostRules.MostPosts} postos", why);
            Assert.AreEqual(Entity.Null, Outposts.FoundForTests(em, w.FarFeet, null));

            Choose(em, TownPath.Expansion);
            Assert.IsTrue(Outposts.CanPlace(em, w.FarFeet, out why), why);
            Assert.AreNotEqual(Entity.Null, Outposts.FoundForTests(em, w.FarFeet, null), "o quarto");
            Assert.AreEqual(GovernmentRules.ExpansionPosts, Outposts.StandingCount(em));
            Assert.AreEqual(GovernmentRules.ExpansionPosts, w.CountAnchors(AnchorKind.Outpost), "cada um com a sua área viva");
            Assert.IsFalse(Outposts.CanPlace(em, w.Along(150), out why));
            Assert.AreEqual($"já há {GovernmentRules.ExpansionPosts} postos", why);
        }

        // ================================================================== T-006 · roupa e ferramenta

        /// <summary>
        /// A promessa do começo ao fim: com um adulto no frio sem casaco não se cumpre (criança e quem
        /// está com os orcs não contam); vestido o casaco, cumpre-se e dá +8. Prometida de novo com um ofício à
        /// espera da ferramenta, não cumprida em 10 dias, dá −8.
        /// </summary>
        [Test]
        public void TheClothesAndToolsPromise_IsKeptWithTheCoat_AndBrokenByATradeWaitingForItsTool()
        {
            using var hall = new Hall("Governo · roupa e ferramenta");
            EntityManager em = hall.Em;
            Entity ruler = hall.Villager(new int3(28, Floor, 27), Profession.Worker, 61);
            Entity cold = hall.Villager(new int3(32, FrostRules.SnowLine, 24), Profession.Worker, 62);
            Entity child = hall.Villager(new int3(33, FrostRules.SnowLine, 24), Profession.Worker, 63);
            Entity held = hall.Villager(new int3(34, FrostRules.SnowLine, 24), Profession.Worker, 64);
            em.AddComponentData(child, new Child());
            em.AddComponent<Captive>(held);
            Coat(em, ruler); // o salão pode cair em região fria
            Mayors.Appoint(em, IdOf(em, ruler));
            Govern(em, TownGovernment.Republic);
            Assert.AreEqual(1, Governance.WithoutCoat(em), "só o adulto livre conta");

            void Offer()
            {
                ColonyGovernment g = Governance.Of(em);
                g.OfferA = Pledge.Gear;
                Governance.Set(em, g);
                Assert.IsTrue(Governance.Promise(em, Pledge.Gear, out string why), why);
            }
            Offer();
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(Pledge.Gear, Governance.Of(em).Promise, "ainda em curso");
            Coat(em, cold);
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(Pledge.None, Governance.Of(em).Promise, "vestido, a promessa se cumpre na hora");
            Assert.IsTrue(Governance.Of(em).LastKept);
            Assert.AreEqual(GovernmentRules.PromiseMood, ThoughtValue(em, ruler, ThoughtKind.PromiseKept));

            // Um ofício pedido, sem a ferramenta no estoque.
            Assert.IsTrue(Professions.Tool(Profession.Carpenter, out Item tool));
            em.SetComponentData(cold, new ProfessionRequest { Wanted = Profession.Carpenter, Pending = true });
            Assert.Greater(Governance.Weight(em, Pledge.Gear), 0);
            Offer();
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(Pledge.Gear, Governance.Of(em).Promise, "sem a ferramenta, não se cumpre");
            hall.SetNow(Governance.Of(em).PromiseUntil + 1);
            Governance.Tick(em, hall.Now, 1f);
            Assert.AreEqual(Pledge.None, Governance.Of(em).Promise);
            Assert.IsFalse(Governance.Of(em).LastKept, "passados os 10 dias, quebrada");
            Assert.AreEqual(-GovernmentRules.PromiseMood, ThoughtValue(em, ruler, ThoughtKind.PromiseBroken));

            Entity village = Settlements.Village(em);
            Settlements.AddToStock(em, village, tool, 1);
            Assert.IsTrue(Governance.Kept(em, Pledge.Gear, Governance.Of(em)), "com a ferramenta no estoque, nada falta");
        }

        static void Coat(EntityManager em, Entity v)
        {
            if (em.HasComponent<Equipment>(v)) em.SetComponentData(v, new Equipment { Coat = true });
            else em.AddComponentData(v, new Equipment { Coat = true });
        }

        /// <summary>O frio de base também é o do bioma Frio, em qualquer altura: ali o adulto sem casaco conta, e no temperado não.</summary>
        [Test]
        public void TheClothesPromise_CountsTheColdBiomeBelowTheSnowLine_AndNotTheTemperateOne()
        {
            for (int seed = 1; seed <= 12; seed++)
            {
                using var world = new Unity.Entities.World("Governo · bioma frio " + seed);
                EntityManager em = world.EntityManager;
                world.CreateSystem<BlockRegistrySystem>();
                VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig((uint)seed);
                VoxelWorldBootstrap.CreateWorld(em, config);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
                int3? coldAt = null, mildAt = null;
                for (int z = 8; z < size.y && (coldAt == null || mildAt == null); z += 16)
                for (int x = 8; x < size.x; x += 16)
                {
                    Biome biome = TerrainGenerator.Column(x, z, ctx).Biome;
                    int y = TerrainGenerator.SurfaceHeight(x, z, ctx) + 1;
                    if (y >= FrostRules.SnowLine) continue;
                    if (biome == Biome.Cold) coldAt ??= new int3(x, y, z);
                    else if (biome == Biome.Temperate) mildAt ??= new int3(x, y, z);
                }
                if (coldAt == null || mildAt == null) continue;
                Colony.Ensure(em);
                ColonySetup.SpawnVillager(em, "Ameno", mildAt.Value, Profession.Worker, 71);
                Assert.AreEqual(0, Governance.WithoutCoat(em), "no temperado, ninguém precisa de casaco");
                Entity v = ColonySetup.SpawnVillager(em, "Frio", coldAt.Value, Profession.Worker, 72);
                Assert.AreEqual(1, Governance.WithoutCoat(em), "no bioma Frio, sim");
                Coat(em, v);
                Assert.AreEqual(0, Governance.WithoutCoat(em));
                return;
            }
            Assert.Fail("nenhuma das 12 sementes tem bioma Frio e temperado abaixo da neve eterna");
        }
    }
}
