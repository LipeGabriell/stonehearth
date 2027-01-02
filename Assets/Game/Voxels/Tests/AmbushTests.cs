using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H2-3: a emboscada como combate de verdade. O acampamento ao lado da ponta da estrada de
    /// teste (300 blocos da vila); o trecho conhecido a 40 blocos dele; a carroça sai da vila pela
    /// estrada e passa por ali. A patrulha e o batedor ficam em casa (o que se testa é o bando).
    /// </summary>
    public class AmbushTests
    {
        TravelWorld _w;
        EntityManager Em => _w.Em;
        Entity Home => Colony.Ensure(Em);
        OrcCamp CampNow => OrcCamps.FrontCamp(Em);

        [SetUp]
        public void SetUp() => _w = new TravelWorld("AmbushTests");

        [TearDown]
        public void TearDown() => _w?.Dispose();

        // ------------------------------------------------------------------ o mundo

        int2 CampSpot()
        {
            int side = TravelWorld.RoadHalfWidth + CampRules.CampRadius + 1;
            foreach (int2 offset in new[] { new int2(side, 0), new int2(-side, 0), new int2(side, 6), new int2(-side, 6), new int2(side + 4, 0), new int2(-side - 4, 0) })
            {
                int2 at = _w.Far + offset;
                if (!TerrainGenerator.Column(at.x, at.y, _w.Context).HasWater) return _w.Yard(at); // F-001: ligado à estrada sem escalar
            }
            Assert.Fail("no dry ground beside the road's end");
            return default;
        }

        /// <summary>A vila e o acampamento de pé, com tantos guerreiros; patrulha e batedor em casa.</summary>
        void Camp(int warriors = 4, float supply = 40f)
        {
            _w.Village();
            OrcCamps.Put(Em, OrcCamps.Founded(CampSpot(), _w.Now));
            OrcCamp c = CampNow;
            c.Alert = 0f;
            c.Warriors = warriors;
            c.Supply = supply;
            OrcCamps.SetFront(Em, c);
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            for (int i = 0; i < 600 && !(CampNow.Built && OrcPatrols.Party(Em, out _, out _)); i++) _w.Tick();
            Assert.IsTrue(CampNow.Built, "the camp stands");
            Quiet();
            _w.Tick(warriors * 4 + 20);
        }

        /// <summary>Sem patrulha nem batedor saindo (hoje, e por muito tempo).</summary>
        void Quiet()
        {
            if (!OrcPatrols.Party(Em, out Entity pe, out PatrolParty p)) return;
            p.NextOutAt = 1e12;
            p.FormAt = 1e12;
            p.ScoutDay = Em.GetComponentData<WorldTime>(Home).Day;
            Em.SetComponentData(pe, p);
        }

        void Alert(float alert)
        {
            OrcCamp c = CampNow;
            c.Alert = alert;
            OrcCamps.SetFront(Em, c);
        }

        void Tick(int n = 1)
        {
            for (int i = 0; i < n; i++)
            {
                Quiet();
                _w.Tick();
            }
        }

        int3 Spot => _w.Along(262);

        List<Entity> Band()
        {
            var list = new List<Entity>();
            using var q = Em.CreateEntityQuery(typeof(RoadBand), typeof(Raider));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(e);
            return list;
        }

        Entity BandGroup()
        {
            using var q = Em.CreateEntityQuery(typeof(RoadAmbush), typeof(TravelGroup));
            return q.IsEmpty ? Entity.Null : q.GetSingletonEntity();
        }

        /// <summary>O trecho conhecido, o Alerta 60, e o bando de tocaia no ponto (esperando).</summary>
        Entity Waiting(int warriors = 4)
        {
            Camp(warriors);
            Ambushes.Know(Em, Spot, _w.Now);
            Alert(60f);
            Entity g = Entity.Null;
            for (int i = 0; i < 2000; i++)
            {
                Tick();
                g = BandGroup();
                if (g != Entity.Null && Em.GetComponentData<RoadAmbush>(g).WaitSince > 0) break;
            }
            Assert.AreNotEqual(Entity.Null, g, "the road band left the camp");
            Assert.Greater(Em.GetComponentData<RoadAmbush>(g).WaitSince, 0.0, "and waits at the stretch: " + Describe());
            return g;
        }

        /// <summary>Uma carroça carregada saindo da vila pela estrada, com o condutor e a escolta dada.</summary>
        Entity CartOut(out Entity driver, int piles = 3, params Profession[] escort)
        {
            VoxelReader reader = VoxelReader.Create(Em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, _w.Along(30).xz, _w.Along(30).y, 3, out int3 from));
            Entity cart = Hearth.Village.Carts.Make(Em, from);
            Hearth.Village.Carts.Put(Em, cart, Item.Bread, piles * OutpostRules.StackSize);
            driver = _w.Villager(from, Profession.Worker, 61);
            Villager d = Em.GetComponentData<Villager>(driver);
            d.Stats.Spirit = 1; // Coragem baixa: não luta
            d.Stats.CourageBonus = 0;
            Em.SetComponentData(driver, d);
            uint look = 70;
            foreach (Profession p in escort)
            {
                Entity guard = _w.Villager(from, p, look++);
                Assert.IsTrue(Ambushes.SetEscort(Em, cart, guard, true), "on the escort");
            }
            Assert.IsTrue(Hearth.Village.Carts.Go(Em, cart, _w.Along(292), new List<Entity> { driver }, Entity.Null, TravelErrand.None, "a ponta", out Entity g, out string why), why);
            Assert.AreEqual(1 + escort.Length, Em.GetBuffer<TravelMember>(g).Length, "the driver and the escort");
            return cart;
        }

        void Rest(Entity v)
        {
            if (!Em.Exists(v)) return;
            VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
            n.Food = math.max(n.Food, 0.8f);
            n.Energy = math.max(n.Energy, 0.8f);
            Em.SetComponentData(v, n);
        }

        /// <summary>Para as mensagens de falha: os grupos na estrada, o bando e os encontros.</summary>
        string Describe()
        {
            var b = new System.Text.StringBuilder();
            b.Append($"t={_w.Now:0} ");
            using (var q = Em.CreateEntityQuery(typeof(TravelGroup)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity g in all)
                {
                    TravelGroup t = Em.GetComponentData<TravelGroup>(g);
                    b.Append($"[{t.Faction}/{t.Errand} {t.State} {t.Progress:0.0}/{Em.GetBuffer<TravelStep>(g).Length - 1} arr {t.Arrive} home {t.Homeward} blk {t.Blocked} meet {t.Meeting != Entity.Null} rejoin {t.Rejoin}:");
                    foreach (TravelMember m in Em.GetBuffer<TravelMember>(g))
                        b.Append($" {m.Stage}{(Em.Exists(m.Member) ? "" : "(gone)")}");
                    b.Append("] ");
                }
            using (var q = Em.CreateEntityQuery(typeof(RoadBand), typeof(Raider)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity o in all)
                {
                    Raider r = Em.GetComponentData<Raider>(o);
                    b.Append($"(orc {Em.GetComponentData<RoadBand>(o).Role} {r.State} hp {r.Health:0} at {r.Feet} loot {r.LootCount} trav {Em.HasComponent<Travelling>(o)} jour {Em.HasComponent<OnJourney>(o)} path {r.HasPath}) ");
                }
            using (var q = Em.CreateEntityQuery(typeof(TravelMeeting)))
            using (var all = q.ToComponentDataArray<TravelMeeting>(Allocator.Temp))
                foreach (TravelMeeting m in all) b.Append($"<meeting {m.Cell} ready {m.Ready} quiet {m.QuietSince:0}> ");
            using (var q = Em.CreateEntityQuery(typeof(NeighbourFolk), typeof(VillagerBody)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                    b.Append($"{{vz {Em.GetComponentData<Villager>(v).Profession} at {Em.GetComponentData<VillagerBody>(v).Position} task {Em.GetComponentData<VillagerTask>(v).Kind} " +
                        $"'{Em.GetComponentData<VillagerStatus>(v).Text}' hp {Em.GetComponentData<VillagerNeeds>(v).Health:0.00} path {Em.GetComponentData<PathState>(v).Active} trav {Em.HasComponent<Travelling>(v)}}} ");
            VoxelReader reader = VoxelReader.Create(Em);
            reader.Barred = true;
            using (var q = Em.CreateEntityQuery(typeof(NeighbourFolk), typeof(VillagerBody)))
            using (var vz = q.ToEntityArray(Allocator.Temp))
            using (var oq = Em.CreateEntityQuery(typeof(RoadBand), typeof(Raider)))
            using (var orcs = oq.ToEntityArray(Allocator.Temp))
                foreach (Entity v in vz)
                    foreach (Entity o in orcs)
                    {
                        float3 a = Em.GetComponentData<VillagerBody>(v).Position, c = Em.GetComponentData<Raider>(o).Position;
                        Raider r = Em.GetComponentData<Raider>(o);
                        b.Append($"<d {math.distance(a, c):0.00} sees {Combat.Sees(ref reader, a, c)} orc {c} max {r.MaxHealth} stun {r.StunnedUntil - _w.Now:0} kind {r.Kind}> ");
                    }
            return b.ToString();
        }

        int MeetingCount()
        {
            using var q = Em.CreateEntityQuery(typeof(TravelMeeting));
            return q.CalculateEntityCount();
        }

        // ------------------------------------------------------------------ os testes

        /// <summary>
        /// Aceite 1 e 2: sem nenhuma patrulha ter visto carroça, nenhuma emboscada acontece, com
        /// qualquer Alerta; um trecho conhecido longe demais do acampamento também não; depois de
        /// visto (perto), com Alerta 60, um bando de 3 orcs reais (6 guerreiros) fica de tocaia no
        /// trecho, e os Guerreiros do acampamento contam com eles fora.
        /// </summary>
        [Test]
        public void WithoutACartSeen_NoAmbush_ThenARoadBandWaitsAtTheStretch()
        {
            Camp(warriors: 6);
            Alert(60f);
            Tick(80);
            Assert.AreEqual(0, Band().Count, "no stretch known: no band");
            Alert(70f);
            Tick(20);
            Assert.AreEqual(0, Band().Count, "with any alert");
            Ambushes.Know(Em, _w.Along(120), _w.Now); // mais de 80 blocos do acampamento
            Tick(20);
            Assert.AreEqual(0, Band().Count, "a stretch too far from the camp: no band");

            Alert(70f);
            Assert.IsTrue(Ambushes.SawCart(Em, Spot, _w.Now), "the patrol saw a cart there");
            Assert.AreEqual(73f, CampNow.Alert, 0.01f, "alert +3");
            Assert.IsFalse(Ambushes.SawCart(Em, Spot + new int3(2, 0, 0), _w.Now), "the same stretch counts once");
            Alert(60f);
            int warriors = CampNow.Warriors;
            Entity g = Entity.Null;
            for (int i = 0; i < 1500; i++)
            {
                Tick();
                g = BandGroup();
                if (g != Entity.Null && Em.GetComponentData<RoadAmbush>(g).WaitSince > 0) break;
            }
            Assert.AreNotEqual(Entity.Null, g, "a road band left");
            Assert.AreEqual(3, Band().Count, "three orcs with six warriors");
            Assert.AreEqual(warriors, CampNow.Warriors, "the warriors count them while they are out");
            TravelGroup t = Em.GetComponentData<TravelGroup>(g);
            Assert.AreEqual(TravelState.Stopped, t.State, "waiting");
            Assert.AreEqual(TravelFaction.Orcs, t.Faction);
            DynamicBuffer<TravelStep> route = Em.GetBuffer<TravelStep>(g);
            Assert.Less(math.distance((float3)route[route.Length - 1].Cell, (float3)Spot), 3f, "at the stretch");
            foreach (Entity orc in Band()) Assert.IsTrue(Em.HasComponent<Travelling>(orc), "on the road: no ground loaded for them");
            // Os da casa mais os de fora são os guerreiros (ninguém novo nasce para tomar o lugar deles).
            Tick(40);
            int home = 0;
            using (var q = Em.CreateEntityQuery(typeof(AtCamp), typeof(Raider)))
            using (var all = q.ToComponentDataArray<Raider>(Allocator.Temp))
                foreach (Raider r in all) if (r.Kind != RaiderKind.Chief) home++;
            Assert.AreEqual(warriors, home + Band().Count, "nobody new at the camp for them");

            // Um dia sem carroça: volta, e o trecho deixa de ser conhecido.
            _w.SetNow(Em.GetComponentData<RoadAmbush>(g).WaitSince + CampRules.RoadBandWaitDays * WorldTime.DayLength + 1);
            Tick(8);
            Assert.IsFalse(Ambushes.KnownNear(Em, Spot, 4f, out _), "the stretch is forgotten");
            Assert.IsTrue(Em.GetComponentData<TravelGroup>(g).Homeward, "the band goes home");
            for (int i = 0; i < 2000 && Band().Count > 0; i++) Tick();
            Assert.AreEqual(0, Band().Count, "home, at the camp again");
        }

        /// <summary>
        /// Regra 1: uma patrulha que vê (14 blocos, linha livre) uma carroça em viagem marca aquele
        /// trecho como conhecido, soma Alerta +3 e o diário avisa.
        /// </summary>
        [Test]
        public void APatrolThatSeesACartOnTheRoad_MarksTheStretch()
        {
            Camp();
            Assert.IsTrue(OrcPatrols.Party(Em, out Entity pe, out PatrolParty p));
            p.NextOutAt = _w.Now;
            p.FormAt = 0;
            Em.SetComponentData(pe, p);
            for (int i = 0; i < 40 && !OrcPatrols.Out(Em); i++) _w.Tick();
            Assert.IsTrue(OrcPatrols.Out(Em), "the patrol is out");
            Quiet();
            // A patrulha está na estrada, e uma carroça passa a 8 blocos dela.
            int3 stand = _w.Along(270);
            foreach (Entity orc in OrcPatrols.Members(Em))
            {
                Raider r = Em.GetComponentData<Raider>(orc);
                r.Position = VillagerBody.Centre(stand);
                r.HasPath = false;
                Em.SetComponentData(orc, r);
            }
            int3 from = _w.Along(262);
            Entity cart = Hearth.Village.Carts.Make(Em, from);
            Entity driver = _w.Villager(from, Profession.Worker, 64);
            Assert.IsTrue(Hearth.Village.Carts.Go(Em, cart, _w.Along(230), new List<Entity> { driver }, Entity.Null, TravelErrand.None, "ali", out _, out string why), why);
            float alert = CampNow.Alert;
            for (int i = 0; i < 40 && !Ambushes.KnownNear(Em, from, 12f, out _); i++) { Rest(driver); _w.Tick(); }
            Assert.IsTrue(Ambushes.KnownNear(Em, from, 12f, out _), "the stretch where it saw the cart is known");
            Assert.AreEqual(alert + CampRules.AlertPerCartSeen, CampNow.Alert, 0.5f, "alert +3");
            bool told = false;
            foreach (ColonyMessage m in Em.GetBuffer<ColonyMessage>(Home)) told |= m.Text.ToString().Contains("viu nossa carroça");
            Assert.IsTrue(told, "and the log says so");
        }

        /// <summary>Na dificuldade Pacífica não há emboscada (o acampamento não age).</summary>
        [Test]
        public void InPeace_NoRoadBand()
        {
            Camp();
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Peaceful });
            Ambushes.Know(Em, Spot, _w.Now);
            Alert(60f);
            Tick(120);
            Assert.AreEqual(0, Band().Count);
        }

        /// <summary>
        /// Aceite 3: carroça sem escolta e condutor que não luta: o condutor foge para a vila, os
        /// orcs levam 1 pilha cada, e o Suprimento do acampamento sobe 10 por pilha quando chegam.
        /// </summary>
        [Test]
        public void ACartWithoutEscort_TheDriverRuns_AndEachOrcTakesAPileHome()
        {
            Entity band = Waiting();
            Assert.AreEqual(2, Band().Count);
            var orcs = Band();
            Entity cart = CartOut(out Entity driver, piles: 3);
            // Ofícios: mais pães raros do que cabem na pilha que fica: os que sobram vão com o saque.
            var cook = new Villager { Id = 903, Profession = Profession.Cook };
            cook.Name = "Lia";
            Piece loaf = Pieces.Made(cook, Item.Bread, CraftQuality.Rare);
            loaf.Count = OutpostRules.StackSize + 5;
            Pieces.Add(Em, cart, loaf);
            float supply = CampNow.Supply;
            bool met = false, ran = false;
            for (int i = 0; i < 6000; i++)
            {
                Rest(driver);
                Tick();
                met |= MeetingCount() > 0;
                if (met && Em.Exists(driver) && Em.HasComponent<OnJourney>(driver) && Em.GetComponentData<OnJourney>(driver).Group != Em.GetComponentData<Cart>(cart).Group) ran = true;
                bool home = true;
                foreach (Entity o in orcs) home &= Em.Exists(o) && Em.HasComponent<AtCamp>(o);
                if (home && met) break;
            }
            Assert.IsTrue(met, "the cart met the band: an encounter");
            Assert.IsTrue(ran, "the driver ran for the village");
            Assert.AreEqual(1, Ambushes.Piles(Em, cart), "two of three piles were taken");
            foreach (Entity o in orcs) Assert.IsTrue(Em.Exists(o) && Em.HasComponent<AtCamp>(o) && !Em.HasComponent<RoadBand>(o), "each orc is home");
            Assert.AreEqual(supply + 2 * CampRules.SupplyPerPile, CampNow.Supply, 0.5f, "10 of supply for each pile that got there");
            Assert.AreEqual(2 * OutpostRules.StackSize, OrcCamps.LootOf(Em, Item.Bread), "the bread is in the depot");
            Assert.AreEqual(OutpostRules.StackSize, Pieces.Count(Em, cart, Item.Bread), "a pilha que ficou, com as peças que cabem nela");
            Assert.AreEqual(5, Pieces.Count(Em, Pieces.Orcs(Em), Item.Bread), "as outras foram com o saque até o depósito");
            Assert.AreEqual("Lia", Pieces.Of(Em, Pieces.Orcs(Em))[0].MakerName.ToString());
            Assert.IsFalse(Em.Exists(band), "the band's group is over");
        }

        /// <summary>EXTRA-7, aceite 5: sem carga a pegar, o orc livre leva a ovelha que vinha com a carroça, e o
        /// acampamento ganha 10 de Suprimento quando ele chega.</summary>
        [Test]
        public void ACartWithABoughtSheep_LosesItToAFreeOrc_AndTheCampGainsItsSupply()
        {
            Waiting();
            List<Entity> orcs = Band();
            Entity cart = CartOut(out Entity driver, piles: 0);
            Em.AddComponentData(cart, new CartFetch { Pace = 1f });
            Entity sheep = AnimalRoad.Make(Em, AnimalKind.Sheep, true, 0, VillagerBody.Centre(Em.GetComponentData<Cart>(cart).Cell), new AnimalDelivery { Stage = DeliveryStage.Cart, With = cart });
            float supply = CampNow.Supply;
            bool carried = false;
            for (int i = 0; i < 6000; i++)
            {
                Rest(driver);
                Tick();
                bool home = true;
                foreach (Entity o in orcs)
                {
                    carried |= Em.Exists(o) && Em.HasComponent<StolenAnimal>(o);
                    home &= Em.Exists(o) && Em.HasComponent<AtCamp>(o);
                }
                if (home && carried) break;
            }
            Assert.IsTrue(carried, "um orc saiu com ela: " + Describe());
            Assert.IsFalse(Em.Exists(sheep), "a ovelha foi");
            Assert.AreEqual(supply + AnimalSheets.Of(AnimalKind.Sheep).StolenSupply, CampNow.Supply, 0.5f, "10 de Suprimento, uma vez só");
            foreach (Entity o in orcs) Assert.IsFalse(Em.HasComponent<StolenAnimal>(o));
        }

        /// <summary>
        /// Aceite 4 e 5: carroça com 2 guardas de escolta contra 2 orcs: há luta pelas regras da vila,
        /// orc morto baixa Guerreiros, e um lutador ferido pode cair (não há piso de 20% de vida).
        /// </summary>
        [Test]
        public void TwoGuardsOfEscort_FightTwoOrcs_AndAFighterCanFall()
        {
            Waiting();
            var orcs = Band();
            int warriors = CampNow.Warriors;
            Entity cart = CartOut(out Entity driver, 3, Profession.Guard, Profession.Guard);
            List<Entity> escort = Ambushes.Escort(Em, cart);
            Assert.AreEqual(2, escort.Count);
            bool met = false, fought = false;
            for (int i = 0; i < 6000; i++)
            {
                foreach (Entity v in escort) Rest(v);
                Rest(driver);
                Tick();
                met |= MeetingCount() > 0;
                foreach (Entity o in orcs) if (Em.Exists(o) && Em.GetComponentData<Raider>(o).Health < Em.GetComponentData<Raider>(o).MaxHealth) fought = true;
                bool dead = false;
                foreach (Entity o in orcs) dead |= !Em.Exists(o);
                if (met && dead) break;
            }
            Assert.IsTrue(met, "an encounter");
            Assert.IsTrue(fought, "the escort fought the orcs");
            int fallen = 0;
            foreach (Entity o in orcs) if (!Em.Exists(o)) fallen++;
            Assert.Greater(fallen, 0, "an orc fell");
            Assert.AreEqual(warriors - fallen, CampNow.Warriors, "and the camp has fewer warriors");
        }

        /// <summary>Aceite 5: lutador ferido na emboscada pode cair; não existe piso de 20% de vida.</summary>
        [Test]
        public void AWoundedEscort_CanFall_ThereIsNoFloor()
        {
            Waiting();
            Entity cart = CartOut(out Entity driver, 3, Profession.Guard);
            Entity guard = Ambushes.Escort(Em, cart)[0];
            VillagerNeeds hurt = Em.GetComponentData<VillagerNeeds>(guard);
            hurt.Health = 0.3f;
            Em.SetComponentData(guard, hurt);
            bool met = false, below = false;
            for (int i = 0; i < 6000 && !below; i++)
            {
                Rest(guard);
                Rest(driver);
                Tick();
                met |= MeetingCount() > 0;
                if (Em.Exists(guard) && (Em.GetComponentData<VillagerNeeds>(guard).Health < 0.2f || Em.HasComponent<KnockedOut>(guard))) below = true;
            }
            Assert.IsTrue(met, "an encounter");
            Assert.IsTrue(below, "the wounded guard went below a fifth of their health: " + Describe());
        }

        /// <summary>Aceite 6: ajuda mandada da vila chega no tempo de viagem e entra na luta.</summary>
        [Test]
        public void HelpSentFromTheVillage_ArrivesInWalkingTime_AndJoinsTheFight()
        {
            Waiting();
            var orcs = Band();
            foreach (Entity o in orcs)
            {
                Raider r = Em.GetComponentData<Raider>(o);
                r.Health = r.MaxHealth = 2000f; // dura até a ajuda chegar
                Em.SetComponentData(o, r);
            }
            Entity cart = CartOut(out Entity driver, 3, Profession.Guard);
            Entity escort = Ambushes.Escort(Em, cart)[0];
            for (int i = 0; i < 6000 && MeetingCount() == 0; i++) { Rest(driver); Rest(escort); Tick(); }
            Assert.AreEqual(1, MeetingCount(), "the encounter");
            Entity meeting;
            using (var q = Em.CreateEntityQuery(typeof(TravelMeeting))) meeting = q.GetSingletonEntity();
            int3 spot = Em.GetComponentData<TravelMeeting>(meeting).Cell;
            VoxelReader reader = VoxelReader.Create(Em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, _w.Banner.xz + new int2(2, -3), _w.Banner.y, 4, out int3 home));
            var helpers = new List<Entity> { _w.Villager(home, Profession.Guard, 91), _w.Villager(home, Profession.Guard, 92) };
            Assert.IsTrue(Ambushes.SendHelp(Em, spot, helpers, out string why), why);
            double sent = _w.Now;
            double arrived = -1;
            bool struck = false;
            for (int i = 0; i < 8000; i++)
            {
                foreach (Entity v in helpers) Rest(v);
                Rest(driver);
                Rest(escort);
                // A escolta aguenta até a ajuda chegar (o que se testa é a chegada).
                if (Em.Exists(escort) && !Em.HasComponent<KnockedOut>(escort))
                {
                    VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(escort);
                    n.Health = 1f;
                    Em.SetComponentData(escort, n);
                }
                Tick();
                if (arrived < 0 && Em.Exists(helpers[0]) && Em.HasComponent<AmbushHelp>(helpers[0]) && Em.GetComponentData<AmbushHelp>(helpers[0]).Since > 0) arrived = _w.Now;
                if (arrived > 0)
                    foreach (Entity h in helpers)
                        foreach (Entity o in orcs)
                            if (Em.Exists(h) && Em.Exists(o) && !Em.HasComponent<OnJourney>(h)
                                && math.distance(Em.GetComponentData<VillagerBody>(h).Position, Em.GetComponentData<Raider>(o).Position) <= Combat.MeleeReach + 0.5f)
                                struck = true;
                if (struck) break;
            }
            Assert.Greater(arrived, 0, "the help got there");
            var road = new List<int3>();
            Assert.IsTrue(_w.Travel.RouteOnFoot(home, spot, road));
            double walk = Hearth.Village.Travel.Length(road) / VillagerRules.WalkSpeed;
            Assert.AreEqual(walk, arrived - sent, walk * 0.25, "in the time of the walk");
            Assert.IsTrue(struck, "and went into the fight there");
        }

        /// <summary>
        /// Aceite 7: a caravana vizinha com 2 guardas vence 2 orcs sem o jogador (chega, e a visita
        /// acontece); com 1 guarda contra 3, perde, e a visita é cancelada (a próxima em 1 dia).
        /// </summary>
        [TestCase(2)]
        [TestCase(1)]
        public void ANeighbourCaravan_WinsWithTwoGuards_AndLosesWithOneAgainstThree(int guards)
        {
            Waiting(warriors: guards == 2 ? 4 : 6);
            Assert.AreEqual(guards == 2 ? 2 : 3, Band().Count);
            var orcs = Band();
            TownSystem towns = _w.World.CreateSystemManaged<TownSystem>();
            Entity town = Em.CreateEntity(typeof(Town), typeof(OutpostRoad), typeof(TownResident));
            int3 gate = _w.Along(295);
            // Como no jogo: os corpos ocupam lugar, e três orcs têm de caber em volta de um guarda.
            var bodies = _w.World.CreateSystemManaged<Hearth.Fighting.BodySpaceSystem>();
            Em.SetComponentData(town, new Town { Name = "Vau Claro", Known = true, Location = gate.xz, NextTrader = _w.Now, NextDay = 1e9,
                Population = guards == 2 ? 45 : 20, RouteReady = true, Relation = 0.2f, VillageLots = -1 });
            DynamicBuffer<OutpostRoad> road = Em.GetBuffer<OutpostRoad>(town);
            var path = new List<int3>();
            Assert.IsTrue(_w.Travel.RouteOnFoot(_w.Along(20), gate, path));
            foreach (int3 c in path) Em.GetBuffer<OutpostRoad>(town).Add(new OutpostRoad { Cell = c });
            int population = Em.GetComponentData<Town>(town).Population;
            towns.Update();
            Assert.IsTrue(Em.GetComponentData<Town>(town).Visitor.Active, "a caravan left the town");
            Entity caravan = NeighbourCaravans.GroupOf(Em, town);
            Assert.AreNotEqual(Entity.Null, caravan);
            Assert.AreEqual(1 + guards, Em.GetBuffer<TravelMember>(caravan).Length, "the merchant and the guards");
            // Guardas comuns (Corpo 3, sem sorte no vigor), para o resultado não depender do rosto sorteado.
            foreach (TravelMember m in Em.GetBuffer<TravelMember>(caravan))
            {
                Villager v = Em.GetComponentData<Villager>(m.Member);
                if (v.Profession != Profession.Guard) continue;
                v.Stats.Body = 3;
                v.Stats.StaminaBonus = 0;
                v.Stats.MuscleBonus = 0;
                Em.SetComponentData(m.Member, v);
            }
            Assert.AreEqual(TravelFaction.Neighbour, Em.GetComponentData<TravelGroup>(caravan).Faction);
            bool met = false;
            for (int i = 0; i < 5000; i++)
            {
                Tick();
                bodies.Update();
                towns.Update();
                met |= MeetingCount() > 0;
                Town t = Em.GetComponentData<Town>(town);
                if (met && !t.Visitor.Active) break;
            }
            Assert.IsTrue(met, "the band met the caravan");
            Town end = Em.GetComponentData<Town>(town);
            Assert.IsFalse(end.Visitor.Active, "the caravan's trip is over: " + Describe());
            int fallen = 0;
            foreach (Entity o in orcs) if (!Em.Exists(o)) fallen++;
            if (guards == 2)
            {
                Assert.AreNotEqual(Entity.Null, end.Trader, "it got here: the visit happens");
                Assert.Greater(fallen, 0, "an orc fell to the guards");
            }
            else
            {
                Assert.AreEqual(Entity.Null, end.Trader, "no visit: " + Describe());
                Assert.Greater(end.NextTrader, _w.Now + WorldTime.DayLength * 0.9, "the next one comes a day later");
                Assert.Less(end.Population, population, "the town lost its dead");
            }
        }

        /// <summary>
        /// Aceite 9: ida e volta no save: bando de tocaia; encontro no meio (papéis e escolta); orcs
        /// voltando com carga. O trecho conhecido e quando saiu o último bando também voltam.
        /// </summary>
        [Test, Timeout(900000)]
        public void TheRoadBand_TheEncounterAndTheOrcsGoingHome_GoThroughTheSave()
        {
            Entity band = Waiting();
            RoadAmbush waiting = Em.GetComponentData<RoadAmbush>(band);
            using (var restored = new TravelWorld("AmbushTests.Waiting"))
            {
                Restore(restored);
                using var q = restored.Em.CreateEntityQuery(typeof(RoadAmbush), typeof(TravelGroup));
                Assert.AreEqual(1, q.CalculateEntityCount(), "the band waiting on the road");
                Entity g = q.GetSingletonEntity();
                Assert.AreEqual(waiting.Spot, restored.Em.GetComponentData<RoadAmbush>(g).Spot);
                Assert.AreEqual(waiting.WaitSince, restored.Em.GetComponentData<RoadAmbush>(g).WaitSince, 1e-3);
                Assert.AreEqual(2, restored.Em.GetBuffer<TravelMember>(g).Length);
                using var bq = restored.Em.CreateEntityQuery(typeof(RoadBand));
                Assert.AreEqual(2, bq.CalculateEntityCount(), "its orcs are of the road band");
                Assert.IsTrue(Ambushes.KnownNear(restored.Em, Spot, 4f, out _), "the stretch is known");
            }

            var orcs = Band();
            // Uma carroça parada com escolta (o que se salva é a escolta dela).
            Entity parked = Hearth.Village.Carts.Make(Em, _w.Along(10));
            Entity guard = _w.Villager(_w.Along(10), Profession.Guard, 88);
            Assert.IsTrue(Ambushes.SetEscort(Em, parked, guard, true));
            Entity cart = CartOut(out Entity driver, 3);
            for (int i = 0; i < 6000; i++)
            {
                Rest(driver);
                Rest(guard);
                Tick();
                bool roles = false;
                foreach (Entity o in orcs) roles |= Em.Exists(o) && Em.GetComponentData<RoadBand>(o).Role is RoadBandRole.Fight or RoadBandRole.Loot;
                if (MeetingCount() > 0 && roles) break;
            }
            Assert.AreEqual(1, MeetingCount(), "in the encounter");
            using (var restored = new TravelWorld("AmbushTests.Meeting"))
            {
                Restore(restored);
                EntityManager em = restored.Em;
                using var q = em.CreateEntityQuery(typeof(TravelMeeting));
                Assert.AreEqual(1, q.CalculateEntityCount(), "the encounter is back");
                var roles = new List<RoadBandRole>();
                using (var bq = em.CreateEntityQuery(typeof(RoadBand)))
                using (var all = bq.ToComponentDataArray<RoadBand>(Allocator.Temp))
                    foreach (RoadBand b in all) roles.Add(b.Role);
                CollectionAssert.Contains(roles, RoadBandRole.Fight, "the one who fights");
                Entity again = Hearth.Village.Carts.ById(em, Em.GetComponentData<Cart>(cart).Id);
                Assert.AreEqual(Ambushes.Piles(Em, cart), Ambushes.Piles(em, again), "the cart's load as it was");
                Entity parkedAgain = Hearth.Village.Carts.ById(em, Em.GetComponentData<Cart>(parked).Id);
                Assert.AreEqual(1, Ambushes.Escort(em, parkedAgain).Count, "a cart's escort");
            }

            // Um orc indo embora com uma pilha.
            Entity looter = Entity.Null;
            for (int i = 0; i < 6000 && looter == Entity.Null; i++)
            {
                Rest(driver);
                Rest(guard);
                Tick();
                foreach (Entity o in orcs)
                    if (Em.Exists(o) && Em.HasComponent<RoadBand>(o) && Em.GetComponentData<Raider>(o).LootCount > 0 && Em.HasComponent<Travelling>(o)) looter = o;
            }
            Assert.AreNotEqual(Entity.Null, looter, "an orc on the road home with a pile: " + Describe());
            int loot = Em.GetComponentData<Raider>(looter).LootCount;
            using (var restored = new TravelWorld("AmbushTests.Home"))
            {
                Restore(restored);
                EntityManager em = restored.Em;
                bool found = false;
                using var bq = em.CreateEntityQuery(typeof(RoadBand), typeof(Raider));
                using var all = bq.ToEntityArray(Allocator.Temp);
                foreach (Entity o in all)
                    if (em.GetComponentData<Raider>(o).LootCount == loot && em.HasComponent<Travelling>(o)
                        && em.GetComponentData<RoadBand>(o).Role == RoadBandRole.Leave) found = true;
                Assert.IsTrue(found, "on its way home, with what it took");
            }
        }

        void Restore(TravelWorld restored)
        {
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            GameSave.RestoreColony(restored.Em, dto);
            Colony.SetClock(restored.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
        }

        /// <summary>Aceite 8: não existe mais RoadFight nem orc só desenhado.</summary>
        [Test]
        public void ThereIsNoRoadFight()
        {
            Assert.IsNull(typeof(Outpost).Assembly.GetType("Hearth.Village.RoadFight"));
            Assert.IsNull(typeof(Combat).GetField("AmbushHealth"));
        }
    }
}
