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
    /// EXTRA-11, lote 2: o acampamento do clã que migrou é um acampamento comum. Longe de todos é uma
    /// conta por hora; para mandar um bando, acorda, e o bando sai, volta e dorme como o de H1. O clã de
    /// passagem saqueia o posto perto do caminho.
    /// </summary>
    public class OrcCampFarTests
    {
        const float Day = WorldTime.DayLength;
        TravelWorld _w;
        EntityManager Em => _w.Em;
        int _id;

        [SetUp]
        public void SetUp() => _w = new TravelWorld("OrcCampFarTests");

        [TearDown]
        public void TearDown() => _w?.Dispose();

        OrcCamp Camp
        {
            get
            {
                Assert.IsTrue(OrcCamps.Of(Em, _id, out _, out OrcCamp c), "o acampamento está de pé");
                return c;
            }
            set
            {
                Assert.IsTrue(OrcCamps.Of(Em, _id, out Entity e, out _));
                Em.SetComponentData(e, value);
            }
        }

        /// <summary>A vila, sem acampamento de frente (um destruído há muito), e o do clã no fim da estrada.</summary>
        void Setup()
        {
            _w.Village();
            OrcCamp gone = OrcCamps.Founded(new int2(60, 60), _w.Now);
            gone.Cleared = true;
            gone.ReturnAt = double.MaxValue;
            OrcCamps.Put(Em, gone);
            int side = TravelWorld.RoadHalfWidth + CampRules.CampRadius + 1;
            int2 at = _w.Far + new int2(side, 0);
            if (TerrainGenerator.Column(at.x, at.y, _w.Context).HasWater) at = _w.Far - new int2(side, 0);
            _w.Yard(at);
            OrcCamp camp = OrcCamps.Founded(at, _w.Now);
            camp.Clan = ClanId.HollowMoon;
            camp.Far = camp.Built = true;
            camp.Center = new int3(at.x, _w.Banner.y, at.y);
            camp.Warriors = 6;
            camp.Alert = 0f;
            camp.LastAt = _w.Now;
            camp.GrowAt = _w.Now + 100 * Day;
            _id = Em.GetComponentData<OrcCamp>(OrcCamps.Put(Em, camp)).CampId;
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            _w.Tick(4);
        }

        int Orcs()
        {
            using var q = Em.CreateEntityQuery(ComponentType.ReadOnly<Raider>());
            using var all = q.ToComponentDataArray<Raider>(Allocator.Temp);
            int n = 0;
            foreach (Raider r in all) if (r.CampId == _id) n++;
            return n;
        }

        /// <summary>Quem dele está no mundo e fazendo o quê (para a mensagem de um teste que falha).</summary>
        string Who()
        {
            var said = new System.Text.StringBuilder();
            using var q = Em.CreateEntityQuery(ComponentType.ReadOnly<Raider>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
                if (Em.GetComponentData<Raider>(e).CampId == _id)
                    said.Append($"{Em.GetComponentData<Raider>(e).Kind} casa {Em.HasComponent<AtCamp>(e)} bando {Em.HasComponent<Warband>(e)} patrulha {Em.HasComponent<OrcPatrol>(e)} batedor {Em.HasComponent<OrcScout>(e)} estrada {Em.HasComponent<OnJourney>(e)}; ");
            return said.ToString();
        }

        [Test]
        public void FarFromEveryone_ItIsASumEachHour_WithNothingLoaded()
        {
            Setup();
            float supply = Camp.Supply;
            Assert.AreEqual(0, _w.CountAnchors(AnchorKind.OrcCamp), "nada carregado por ele");
            Assert.AreEqual(0, Orcs(), "ninguém no mundo");
            _w.SetNow(_w.Now + Day);
            _w.Tick(2);
            Assert.AreEqual(CampRules.AlertPerDay, Camp.Alert, 0.5f, "o alerta de um dia");
            Assert.AreEqual(supply + CampRules.SupplyPerHunt, Camp.Supply, 0.5f, "e a caça de um dia");
            Assert.AreEqual(0, _w.CountAnchors(AnchorKind.OrcCamp));
        }

        [Test, Timeout(900000)]
        public void ReadyForABand_ItWakes_SendsItsOwn_TakesThemHome_AndSleepsAgain()
        {
            Setup();
            OrcCamp c = Camp;
            c.Alert = 80f;
            c.Raids = 4;
            Camp = c;
            _w.SetNow(_w.Now + CampRules.LedgerHours * Day / 24.0 + 1.0);
            _w.Tick(2);
            Assert.IsTrue(Camp.Awake, "acorda para mandar o bando");
            for (int i = 0; i < 1500 && Camp.Band != BandPhase.Gathering; i++) _w.Tick();
            Assert.AreEqual(BandPhase.Gathering, Camp.Band);
            Assert.AreEqual(1, _w.CountAnchors(AnchorKind.OrcCamp), "com o chão carregado");
            // As colunas em volta carregam uma por quadro: o que não coube no começo é posto quando o chão dele vem.
            for (int i = 0; i < 80; i++) _w.Tick();
            VoxelReader world = VoxelReader.Create(Em);
            foreach (CampStructureKind kind in new[] { CampStructureKind.Totem, CampStructureKind.Fire, CampStructureKind.Depot, CampStructureKind.Cage })
                Assert.IsTrue(OrcCamps.Structure(Em, kind, out _, _id), $"{kind} dele (totem {Camp.Center}, chão carregado em volta: {world.IsLoaded(Camp.Center + new int3(-4, 0, -4))} {world.IsLoaded(Camp.Center + new int3(4, 0, -4))} {world.IsLoaded(Camp.Center + new int3(-4, 0, 4))} {world.IsLoaded(Camp.Center + new int3(4, 0, 4))})");
            RaidWarning w = Em.GetComponentData<RaidWarning>(Colony.Ensure(Em));
            Assert.AreEqual(_id, w.CampId, "o aviso diz de quem é");
            Assert.AreEqual(3, w.Strength, "o tamanho de sempre (Combat.Strength), com a gente toda reunida");

            _w.SetNow(Camp.DepartAt + 1);
            for (int i = 0; i < 200 && Camp.Band != BandPhase.Out; i++) _w.Tick();
            Assert.AreEqual(BandPhase.Out, Camp.Band);
            List<Entity> band = OrcCamps.BandOut(Em, _id);
            Assert.AreEqual(3 + (w.Chief ? 1 : 0), band.Count);
            for (int i = 0; i < 3000 && !Camp.BandArrived; i++) _w.Tick();
            Assert.IsTrue(Camp.BandArrived, "chegou à vila");

            // Um leva uma pilha; todos fogem para o acampamento DELES, a pé.
            foreach (Entity e in band)
            {
                if (!Em.Exists(e)) continue;
                Raider r = Em.GetComponentData<Raider>(e);
                r.State = RaiderState.Flee;
                r.HasPath = false;
                if (e == band[0]) { r.Loot = Item.Log; r.LootCount = 6; }
                Em.SetComponentData(e, r);
            }
            for (int i = 0; i < 4000 && Camp.Band != BandPhase.None; i++) _w.Tick();
            Assert.AreEqual(BandPhase.None, Camp.Band, "todos em casa");
            Assert.AreEqual(6, OrcCamps.LootOf(Em, Item.Log, _id), "a pilha no depósito dele");
            Assert.AreEqual(6, Camp.Warriors, "ninguém sumiu");
            for (int i = 0; i < 200 && Camp.Awake; i++) _w.Tick();
            Assert.IsFalse(Camp.Awake, "volta a dormir");
            _w.Tick(60);
            _w.SetNow(_w.Now + CampRules.LedgerHours * Day / 24.0 + 1.0);
            _w.Tick(4);
            Assert.AreEqual(0, Orcs(), "e a gente dele volta a ser número; sobrou: " + Who());
            Assert.AreEqual(6, Camp.Warriors);
        }

        [Test]
        public void Destroyed_ItIsGone_AndWithNoCampLeftAnotherBandComesInTime()
        {
            Setup();
            Entity front = OrcCamps.FrontEntity(Em);
            OrcCamp main = Em.GetComponentData<OrcCamp>(front);
            main.ReturnAt = 0;
            Em.SetComponentData(front, main);
            CampAssaults.Destroy(Em, _w.Now, _id);
            Assert.IsFalse(OrcCamps.Stands(Em, _id));
            Assert.IsFalse(Migration.ClanCampStands(Em));
            double days = (Em.GetComponentData<OrcCamp>(front).ReturnAt - _w.Now) / Day;
            Assert.That(days, Is.InRange(CampRules.ReturnMinDays - 0.01, CampRules.ReturnMaxDays + 0.01), "a regra de H1-3");
        }

        /// <summary>M-060: o clã de passagem sai do caminho para o posto a até 40 blocos, cada um leva uma pilha,
        /// e o saque chega com eles ao acampamento novo.</summary>
        [Test, Timeout(900000)]
        public void AClanPassing_SacksThePostByTheRoad_AndTakesTheLootToItsCamp()
        {
            _w.Village();
            OutpostSystem posts = _w.World.CreateSystemManaged<OutpostSystem>();
            Entity colony = Colony.Ensure(Em);
            DynamicBuffer<KnownRegion> known = Em.HasBuffer<KnownRegion>(colony) ? Em.GetBuffer<KnownRegion>(colony) : Em.AddBuffer<KnownRegion>(colony);
            int3 site = _w.Along(200f);
            known.Add(new KnownRegion { Region = Regions.Of(site.xz) });
            Entity post = Outposts.FoundForTests(Em, site, null);
            Assert.AreNotEqual(Entity.Null, post);
            for (int i = 0; i < 160; i++) { _w.Tick(); posts.Update(); }
            Entity pile = StockpileOps.Create(Em, site + new int3(2, 0, 3), new int2(2, 2));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Log, 60);
            _w.Tick(4);
            int before = PostRaids.Stacks(Em, post);
            Assert.Greater(before, 0);

            var route = new List<int3>();
            foreach (int3 cell in _w.Path) if (_w.Banner.z - cell.z >= 90) route.Add(cell);
            DynamicBuffer<ClanRoute> way = Migration.Route(Em);
            way.Clear();
            foreach (int3 cell in route) way.Add(new ClanRoute { Cell = cell });
            var orcs = new List<Entity>();
            for (int i = 0; i < 5; i++)
            {
                Entity o = _w.Raids.Spawn(route[0], RaiderKind.Raider);
                Em.AddComponentData(o, new EventOrc { Kind = EventOrcKind.Clan, Clan = 7 });
                orcs.Add(o);
            }
            Entity group = _w.Travel.SendClan(orcs, route, 3f);
            Assert.AreNotEqual(Entity.Null, group);
            Migration.Set(Em, new MigrationState
            {
                Clan = 7, Who = ClanId.BlackTide, Start = 5, Group = group, Departed = true, Planned = true, Speed = 3f, Days = 1f, DepartAt = _w.Now,
                Length = Travel.Length(route), Edge = route[0].xz, Destination = route[route.Count - 1].xz,
            });
            bool sacked = false;
            for (int i = 0; i < 8000 && !Migration.Of(Em).Arrived; i++)
            {
                _w.Tick();
                posts.Update();
                if (i % 4 == 0) Migration.During(Em, _w.Now);
                sacked |= !Migration.Of(Em).Post.Equals(int3.zero);
            }
            Assert.IsTrue(sacked, "parou para saquear o posto");
            Assert.IsTrue(Migration.Of(Em).Arrived, "e seguiu até o lugar dele");
            Assert.IsTrue(Migration.ClanCamp(Em, out OrcCamp camp));
            Assert.AreEqual(ClanId.BlackTide, camp.Clan);
            Assert.AreEqual(5, camp.Warriors);
            Assert.Greater(OrcCamps.LootOf(Em, Item.Log, camp.CampId), 0, "com o que levou do posto no depósito");
            Assert.Greater(camp.Supply, CampRules.StartSupply);
        }

        [Test, Timeout(900000)]
        public void TheTribute_GoesToTheCampChosen()
        {
            Setup();
            CartSystem carts = _w.World.CreateSystemManaged<CartSystem>();
            OrcCamp c = Camp;
            c.Alert = 60f;
            c.Supply = 40f;
            Camp = c;
            ColonyPaths paths = TownPaths.Of(Em);
            paths.Stance = TownStance.Peaceful;
            TownPaths.Set(Em, paths);
            Assert.AreEqual("sem acampamento orc", StanceActions.CannotTribute(Em), "o de frente não está de pé");
            Assert.AreEqual("acampamento não descoberto", StanceActions.CannotTribute(Em, _id));
            c.SeenAt = _w.Now;
            Camp = c;
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(2, 2))), Item.Bread, 40);
            Carts.Make(Em, Carts.ParkingSpot(Em));
            Entity envoy = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 81);
            for (int i = 0; i < 4; i++) { _w.Tick(); carts.Update(); }
            Assert.IsTrue(StanceActions.SendTribute(Em, envoy, out string why, _id), why);
            Assert.AreEqual(_id, Governance.Of(Em).TributeCamp);
            for (int i = 0; i < 8000 && Camp.Alert > 55f; i++)
            {
                _w.Rested(envoy);
                _w.Tick();
                carts.Update();
            }
            Assert.Less(Camp.Alert, 55f, "o alerta deste caiu 20");
            Assert.GreaterOrEqual(Camp.Supply, 40f + GovernmentRules.TributeSupply - 0.01f, "e o suprimento subiu 30");
        }
    }

    /// <summary>EXTRA-11, 16: o custo de 9 acampamentos no mundo contra 1 (grupo medidas).</summary>
    public class OrcCampFarMeasures
    {
        [Test, Timeout(900000)]
        public void Measure_NineCamps()
        {
            using var w = new TravelWorld("OrcCampFarMeasures");
            w.Village();
            EntityManager em = w.Em;
            int2 near = w.Banner.xz + new int2(24, -40);
            OrcCamp front = OrcCamps.Founded(w.Yard(near), w.Now);
            front.Alert = 0f;
            OrcCamps.Put(em, front);
            Defense.SetRules(em, new DefenseRules { Difficulty = Difficulty.Normal });
            w.Tick(600);
            double one = Cost(w, out double worstOne);
            for (int i = 0; i < 8; i++)
            {
                OrcCamp far = OrcCamps.Founded(new int2(700 + i * 40, 700), w.Now);
                far.Clan = (ClanId)(1 + i % 7);
                far.Far = far.Built = true;
                far.Center = new int3(far.Location.x, w.Banner.y, far.Location.y);
                far.LastAt = w.Now;
                far.Alert = 0f;
                OrcCamps.Put(em, far);
            }
            double nine = Cost(w, out double worstNine);
            Debug.Log($"[MedidaClãs] RaidSystem com 1 acampamento {one:0.000} ms por quadro (pior {worstOne:0.0}); com 9, {nine:0.000} ms (pior {worstNine:0.0}): {(nine - one) / 8.0 * 1000.0:0.0} µs por acampamento longe");
            Assert.Less((nine - one) / 8.0, 0.02, "a meta da EXTRA-11: 0,02 ms por acampamento");
        }

        static double Cost(TravelWorld w, out double worst)
        {
            const int Frames = 2000;
            var clock = new System.Diagnostics.Stopwatch();
            worst = 0;
            double all = 0;
            for (int i = 0; i < Frames; i++)
            {
                w.SetNow(w.Now + TravelWorld.Dt);
                clock.Restart();
                w.Raids.Update();
                double ms = clock.Elapsed.TotalMilliseconds;
                all += ms;
                worst = math.max(worst, ms);
            }
            return all / Frames;
        }
    }
}
