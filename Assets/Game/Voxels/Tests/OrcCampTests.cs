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
    /// H1-1: the orc camp as a place. The village at the banner of the travel tests' world and the
    /// camp at the far end of its old road (300 blocks), each kept loaded by its anchor: the band
    /// gathers at the totem, walks the road to the village, and whoever comes home brings the loot
    /// and the captives with them.
    /// </summary>
    public class OrcCampTests
    {
        TravelWorld _w;
        EntityManager Em => _w.Em;
        Entity Home => Colony.Ensure(Em);
        OrcCamp CampNow => Em.GetComponentData<OrcCamp>(Home);

        [SetUp]
        public void SetUp() => _w = new TravelWorld("OrcCampTests");

        [TearDown]
        public void TearDown() => _w?.Dispose();

        void SetCamp(OrcCamp camp) => Em.SetComponentData(Home, camp);

        void Scale(float timeScale) => Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = timeScale });

        /// <summary>
        /// Where the camp goes: on the natural ground beside the road's far end (the road is cut
        /// level through the hills, so its floor can be far from the ground's height the camp
        /// looks round), clear of water, in a yard level with the road (TravelWorld.Yard, F-001).
        /// </summary>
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

        /// <summary>The village, and the camp founded beside the road's far end, standing with its people.</summary>
        void Camp(Difficulty difficulty = Difficulty.Normal)
        {
            _w.Village();
            // Calm: no scout (H1-2) on the road to cross what these tests send along it.
            OrcCamp founded = OrcCamps.Founded(CampSpot(), _w.Now);
            founded.Alert = 0f;
            Em.AddComponentData(Home, founded);
            Defense.SetRules(Em, new DefenseRules { Difficulty = difficulty });
            WaitForTheCamp();
        }

        void WaitForTheCamp()
        {
            for (int i = 0; i < 600 && !Standing(); i++) _w.Tick();
            OrcCamp camp = CampNow;
            Assert.IsTrue(Standing(), $"the camp stands, with its people (built {camp.Built} at {camp.Center}, {Residents(out bool chief)} of {camp.Warriors} warriors at home, chief {chief})");
        }

        bool Standing()
        {
            OrcCamp camp = CampNow;
            return camp.Built && Residents(out bool chief) == camp.Warriors && chief == camp.ChiefAlive;
        }

        /// <summary>The warriors living at the camp (not of the band; its patrol out counts with them, H1-2), and whether the chief is there.</summary>
        int Residents(out bool chief)
        {
            chief = false;
            int n = 0;
            using (var p = Em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<OrcPatrol>())) n += p.CalculateEntityCount();
            using (var p = Em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<OrcScout>())) n += p.CalculateEntityCount();
            using var q = Em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<AtCamp>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (Em.GetComponentData<Raider>(e).Kind == RaiderKind.Chief) chief = true;
                else if (!Em.HasComponent<Warband>(e)) n++;
            }
            return n;
        }

        List<Entity> Band()
        {
            var list = new List<Entity>();
            using var q = Em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Warband>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(e);
            return list;
        }

        /// <summary>The camp made ready for a band of its strength (raids launched, warriors), and the band gathered.</summary>
        List<Entity> Gather(int raids, int warriors)
        {
            OrcCamp camp = CampNow;
            camp.Raids = raids;
            camp.Warriors = warriors;
            camp.Alert = CampRules.MostAlert;
            camp.Supply = CampRules.StartSupply;
            SetCamp(camp);
            for (int i = 0; i < 60 && CampNow.Band == BandPhase.None; i++) _w.Tick();
            Assert.AreEqual(BandPhase.Gathering, CampNow.Band, "the band gathers");
            return Band();
        }

        /// <summary>The warning's hours pass: the band leaves.</summary>
        void Leave()
        {
            OrcCamp camp = CampNow;
            camp.DepartAt = _w.Now;
            SetCamp(camp);
            for (int i = 0; i < 20 && CampNow.Band == BandPhase.Gathering; i++) _w.Tick();
            Assert.AreEqual(BandPhase.Out, CampNow.Band, "the band left");
        }

        int2 CampColumn => _w.Column(CampNow.Location);

        /// <summary>Only what the camera and the banner keep, and the camp's own area (with its
        /// patrol's, H1-2, walking its territory), may be loaded.</summary>
        void NothingLoadedOnTheWay(int tick)
        {
            int2 home = _w.Column(_w.Banner.xz);
            int nearHome = math.max(4 + StreamRules.CameraUnloadMargin, StreamRules.BannerRadius + StreamRules.VillagerRadius);
            int nearCamp = math.max(StreamRules.OrcCampRadius, (int)math.ceil(PatrolRules.Territory / _w.Config.SubchunkSize.x) + StreamRules.EncounterRadius);
            foreach (int2 c in _w.LoadedColumns())
                Assert.IsTrue(math.cmax(math.abs(c - home)) <= nearHome || math.cmax(math.abs(c - CampColumn)) <= nearCamp,
                    $"column {c} between the camp and the village was loaded (tick {tick})");
        }

        /// <summary>A vila cercada pelo relevo (aqui, uma estrada cortada nos morros): o lugar do acampamento sai
        /// com poucas buscas. Pedir a rota de cada um dos 144 lugares custava minutos (26/12).</summary>
        [Test]
        public void ACampSite_IsChosenWithFewSearches_EvenWhenNoPlaceWalksToTheVillage()
        {
            _w.Village();
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            for (int i = 0; i < 10 && !Em.HasComponent<OrcCamp>(Home); i++) _w.Tick();
            Assert.IsTrue(Em.HasComponent<OrcCamp>(Home), "um acampamento, mesmo no último caso");
            Debug.Log($"[Acampamento] {_w.Raids.SiteRoutes} rotas em {_w.Raids.SiteMs:0} ms, faltam {_w.Raids.SiteGap:0} blocos");
            Assert.LessOrEqual(_w.Raids.SiteRoutes, 12);
        }

        /// <summary>22/12, o princípio do Felipe: uma muralha a qualquer distância (aqui a uns 100 blocos do
        /// estandarte, muito além dos 48 de antes) não deixa a vila fora de alcance. O bando se reúne, vai
        /// até ela, abre e segue até o estandarte, com o plano feito fora do quadro.</summary>
        [Test]
        public void AWallFarFromTheBanner_IsReached_Opened_AndTheBandGoesOn()
        {
            Camp();
            int2 size = _w.Config.WorldSizeInColumns * _w.Config.SubchunkSize.xz;
            for (int z = -101; z <= 101; z++)
            for (int x = -101; x <= 101; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) < 100) continue;
                int2 c = _w.Banner.xz + new int2(x, z);
                if (math.any(c < 1) || math.any(c >= size - 1)) continue;
                int top = _w.Top(c);
                for (int y = 1; y <= 7; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(c.x, top + y, c.y), BlockIds.StoneBrick);
            }
            _w.Tick(4);
            List<Entity> band = Gather(4, 8);
            Leave();
            _w.Travel.PlanAtOnce = false;
            float nearest = float.MaxValue;
            double opened = 0;
            for (int i = 0; i < 6000 && nearest > 6f; i++)
            {
                _w.Tick();
                foreach (Entity e in band)
                {
                    if (!Em.Exists(e) || Em.HasComponent<Travelling>(e)) continue;
                    float d = math.distance(Em.GetComponentData<Raider>(e).Position.xz, VillagerBody.Centre(_w.Banner).xz);
                    if (opened == 0 && d < 98f) opened = _w.Now;
                    nearest = math.min(nearest, d);
                }
                if ((i & 7) == 0) System.Threading.Thread.Sleep(1); // o plano corre em segundo plano
            }
            Debug.Log($"[Cerco] muralha a 100 blocos: dentro aos {opened:0} s, mais perto {nearest:0}, planos {_w.Raids.SiegePlans}, a cópia segurou {_w.Raids.SiegeCopyMs:0.0} ms, {_w.Raids.SiegeExpanded} células no último");
            Assert.LessOrEqual(nearest, 6f, "o bando passou a muralha e chegou ao estandarte");
        }

        /// <summary>
        /// Acceptance 1 (and the peaceful world): with nobody doing anything the first band gathers
        /// between day 2 and day 4, the village warned as it does; it leaves from the totem (every
        /// orc of it starting within 6 blocks), and the camp spends alert and supply for it.
        /// </summary>
        [Test]
        public void TheFirstBand_GathersBetweenDayTwoAndFour_AndLeavesFromTheTotem()
        {
            _w.Village();
            _w.Tick(20);
            Assert.IsFalse(Em.HasComponent<OrcCamp>(Home), "a peaceful world has no camp");
            Em.AddComponentData(Home, OrcCamps.Founded(CampSpot(), WorldTime.StartOfGame.Seconds));
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            WaitForTheCamp();
            Assert.AreEqual(CampRules.StartWarriors, CampNow.Warriors);

            // A day passes in some hundred frames.
            Scale(40f);
            double gathered = -1;
            float alert = 0f, supply = 0f;
            List<Entity> band = null;
            for (int i = 0; i < 2000 && CampNow.Band != BandPhase.Out; i++)
            {
                alert = CampNow.Alert;
                supply = CampNow.Supply;
                band = Band();
                _w.Tick();
                if (gathered < 0 && CampNow.Band == BandPhase.Gathering)
                {
                    gathered = _w.Now;
                    Assert.IsTrue(Em.HasComponent<RaidWarning>(Home), "the village is warned as the band gathers");
                    Assert.Greater(Em.GetComponentData<RaidWarning>(Home).ArriveAt, CampNow.DepartAt, "it comes after it leaves");
                    Assert.AreEqual(1, Em.GetComponentData<RaidWarning>(Home).Strength, "the first band is one orc, as before");
                }
            }
            int day = (int)(gathered / WorldTime.DayLength) + 1;
            Debug.Log($"[Orcs] the first band gathered on day {day} ({gathered / WorldTime.DayLength:0.00} days)");
            Assert.Greater(gathered, 0, "a band gathered");
            Assert.That(day, Is.InRange(2, 4), "between day 2 and day 4");
            Assert.AreEqual(BandPhase.Out, CampNow.Band, "and left");
            Assert.IsNotNull(band);
            Assert.AreEqual(1, band.Count);
            float3 totem = VillagerBody.Centre(CampNow.Center);
            foreach (Entity orc in band)
            {
                Assert.IsTrue(Em.HasComponent<OnJourney>(orc), "on its way");
                Assert.IsFalse(Em.HasComponent<AtCamp>(orc));
                Assert.Less(math.distance(Em.GetComponentData<Raider>(orc).Position, totem), 6f, "from the totem");
            }
            Assert.AreEqual(1, CampNow.Raids);
            Assert.AreEqual(alert - CampRules.AlertPerBand, CampNow.Alert, 1f, "the alert falls as it leaves");
            Assert.AreEqual(supply - CampRules.SupplyPerBand, CampNow.Supply, 0.01f, "and the camp spends supply on it");
        }

        /// <summary>
        /// Acceptance 5, and the toll: no supply or too few warriors, no band even at the highest
        /// alert; enough of both and it gathers. Paid while it gathers, the toll breaks it up and
        /// calms the camp, and no supply is spent.
        /// </summary>
        [Test]
        public void NoBandGathers_WithoutSupplyOrWarriors_AndTheTollBreaksOneUp()
        {
            Camp();
            OrcCamp camp = CampNow;
            camp.Alert = CampRules.MostAlert;
            camp.Supply = CampRules.GatherSupply - 1f;
            SetCamp(camp);
            _w.Tick(10);
            Assert.AreEqual(BandPhase.None, CampNow.Band, "too little supply");
            camp = CampNow;
            camp.Supply = CampRules.StartSupply;
            camp.Warriors = CampRules.GatherWarriors - 1;
            SetCamp(camp);
            _w.Tick(10);
            Assert.AreEqual(BandPhase.None, CampNow.Band, "too few warriors");
            Assert.IsFalse(Em.HasComponent<RaidWarning>(Home));

            camp = CampNow;
            camp.Warriors = CampRules.GatherWarriors;
            camp.Supply = CampRules.GatherSupply;
            SetCamp(camp);
            _w.Tick(10);
            Assert.AreEqual(BandPhase.Gathering, CampNow.Band, "enough of both: it gathers");
            Assert.AreEqual(1, Band().Count, "the warriors less the two who stay");

            Em.SetComponentData(Home, new Treasury { Coins = Defense.TollCoins });
            float alert = CampNow.Alert, supply = CampNow.Supply;
            Assert.IsTrue(Defense.PayToll(Em, out string why), why);
            Assert.AreEqual(BandPhase.None, CampNow.Band, "the band breaks up");
            Assert.AreEqual(0, Band().Count, "and goes back to the tents");
            Assert.IsFalse(Em.HasComponent<RaidWarning>(Home));
            Assert.AreEqual(alert - CampRules.AlertPerToll, CampNow.Alert, 0.01f);
            Assert.AreEqual(supply, CampNow.Supply, "no supply spent");
        }

        /// <summary>T-005: com o caminho Bastião o mesmo bando avisa 3 horas mais cedo: 9 horas até sair, em vez de 6.</summary>
        [Test]
        public void WithTheBastionPath_TheWarningComesThreeHoursEarlier()
        {
            Camp();
            OrcCamp before = CampNow;
            double hour = WorldTime.DayLength / 24.0;
            double Warned(out double arrives)
            {
                Gather(2, 5);
                arrives = (Em.GetComponentData<RaidWarning>(Home).ArriveAt - _w.Now) / hour;
                return (CampNow.DepartAt - _w.Now) / hour;
            }
            double plain = Warned(out double plainArrives);
            Assert.AreEqual(Combat.WarningHours, plain, 0.05, "sem o caminho");
            Em.SetComponentData(Home, new Treasury { Coins = Defense.TollCoins });
            Assert.IsTrue(Defense.PayToll(Em, out string why), why);
            Assert.AreEqual(0, Band().Count);
            SetCamp(before);
            TownPaths.Set(Em, new ColonyPaths { Chosen = 1 << (int)TownPath.Bastion });
            Assert.AreEqual(plain + GovernmentRules.BastionWarnHours, Warned(out double arrives), 0.05, "com o Bastião, 3 horas a mais");
            Assert.AreEqual(plainArrives + GovernmentRules.BastionWarnHours, arrives, 0.2, "e a chegada anunciada também");
        }

        /// <summary>
        /// Acceptance 2, 3, 4 and 7: the band walks the road to the village and nothing between the
        /// two is loaded; two of them killed there leave the camp two warriors short; the captor
        /// carries a villager and a pile home: the pile is the camp's supply and the depot's loot,
        /// the villager is in the cage; and the next band is smaller.
        /// </summary>
        [Test]
        public void TheBandWalksToTheVillage_TheDeadAreMissed_AndLootAndCaptivesGoHome()
        {
            Camp();
            List<Entity> band = Gather(raids: 4, warriors: 6);
            Assert.AreEqual(3, band.Count, "its strength, with two left on guard");
            Leave();
            bool arrived = false;
            for (int tick = 0; tick < 3000 && !arrived; tick++)
            {
                _w.Tick();
                NothingLoadedOnTheWay(tick);
                arrived = CampNow.BandArrived;
            }
            Assert.IsTrue(arrived, "the band reached the village");
            Assert.IsFalse(Em.HasComponent<RaidWarning>(Home), "the warning is over");
            Assert.IsTrue(Defense.RaidersAround(Em), "a raid on the village");
            float3 banner = VillagerBody.Centre(_w.Banner);
            foreach (Entity orc in band)
                Assert.Less(math.distance(Em.GetComponentData<Raider>(orc).Position, banner), CampRules.EnterVillageReach + 4f, "in the village");

            // Two fall; the captor runs home with a villager and a pile.
            Entity captor = Entity.Null;
            float alert = CampNow.Alert;
            foreach (Entity orc in band)
            {
                Raider r = Em.GetComponentData<Raider>(orc);
                if (r.Kind == RaiderKind.Captor) { captor = orc; continue; }
                r.Health = 0f;
                Em.SetComponentData(orc, r);
            }
            Assert.AreNotEqual(Entity.Null, captor);
            Raider c = Em.GetComponentData<Raider>(captor);
            Entity held = ColonySetup.SpawnVillager(Em, "Levada", c.Feet, Profession.Worker, 9);
            Em.AddComponentData(held, new Captive { Carrier = captor });
            c.Carrying = held;
            c.Loot = Item.Log;
            c.LootCount = 6;
            c.State = RaiderState.Flee;
            c.HasPath = false;
            Em.SetComponentData(captor, c);
            _w.Tick();
            Assert.AreEqual(4, CampNow.Warriors, "two warriors less");
            Assert.AreEqual(alert + 2 * CampRules.AlertPerOrcKilled, CampNow.Alert, 0.5f, "and a camp more alert");

            float supply = CampNow.Supply;
            double home = -1;
            for (int tick = 0; tick < 3000 && home < 0; tick++)
            {
                _w.Tick();
                NothingLoadedOnTheWay(tick);
                if (Em.HasComponent<AtCamp>(captor)) home = _w.Now;
            }
            Assert.Greater(home, 0, "the captor got home");
            Assert.AreEqual(supply + CampRules.SupplyPerPile, CampNow.Supply, 0.5f, "a pile's worth of supply");
            Assert.AreEqual(6, OrcCamps.LootOf(Em, Item.Log), "and the pile kept in the depot");
            Captive caged = Em.GetComponentData<Captive>(held);
            Assert.IsTrue(caged.AtCamp, "the villager is held at the camp");
            Assert.AreEqual(home + Combat.CaptiveDays * WorldTime.DayLength, caged.KillAt, 1.0, "the time to ransom them counts from now");
            Assert.IsTrue(OrcCamps.Structure(Em, CampStructureKind.Cage, out CampStructure cage));
            Assert.Less(math.distance(Em.GetComponentData<VillagerBody>(held).Position.xz, VillagerBody.Centre(cage.Cell).xz), 1f, "in the cage");
            _w.Tick(2);
            Assert.AreEqual(BandPhase.None, CampNow.Band, "the band is over");

            Gather(raids: CampNow.Raids, warriors: CampNow.Warriors);
            Assert.Less(Em.GetComponentData<RaidWarning>(Home).Strength, band.Count, "the next band is smaller (the chief, who comes every third time, apart)");
            Assert.AreEqual(2, Em.GetComponentData<RaidWarning>(Home).Strength);
        }

        /// <summary>Acceptance 3: an orc killed on the way home (where a village group met it on the
        /// road) drops its pile on the ground, and the camp's supply does not change.</summary>
        [Test]
        public void AnOrcKilledOnTheWayHome_DropsItsPile_AndTheCampGetsNothing()
        {
            Camp();
            Entity orc = _w.Raids.Spawn(_w.Along(150), RaiderKind.Raider);
            Em.AddComponent<Warband>(orc);
            Raider r = Em.GetComponentData<Raider>(orc);
            r.Health = 8f;
            r.Loot = Item.Log;
            r.LootCount = 6;
            r.State = RaiderState.Flee;
            Em.SetComponentData(orc, r);
            _w.Tick();
            Assert.IsTrue(Em.HasComponent<OnJourney>(orc), "it takes the road home");
            Assert.AreEqual(TravelErrand.Return, Em.GetComponentData<TravelGroup>(Em.GetComponentData<OnJourney>(orc).Group).Errand);
            // Coming the other way, close by: they cross before its road can leave the old one.
            Entity g1 = _w.Villager(_w.Along(168), Profession.Guard, 21), g2 = _w.Villager(_w.Along(168), Profession.Guard, 22);
            _w.SendNow(new List<Entity> { g1, g2 }, _w.Banner, TravelFaction.Village, "a vila");
            int warriors = CampNow.Warriors;
            float supply = CampNow.Supply;
            bool met = false;
            for (int tick = 0; tick < 3000 && Em.Exists(orc) && !Em.HasComponent<AtCamp>(orc); tick++)
            {
                _w.Rested(g1);
                _w.Rested(g2);
                _w.Tick();
                using (var meetings = Em.CreateEntityQuery(typeof(TravelMeeting))) met |= !meetings.IsEmpty;
            }
            Assert.IsTrue(met, "the orc going home met the guards on the road");
            Assert.IsFalse(Em.Exists(orc), "the orc fell on the way");
            int logs = 0;
            using (var q = Em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem item in items)
                    if (item.Item == Item.Log) logs += item.Count;
            Assert.AreEqual(6, logs, "its pile lies where it fell");
            Assert.AreEqual(warriors - 1, CampNow.Warriors);
            Assert.AreEqual(supply, CampNow.Supply, 0.01f, "the camp got nothing");
            Assert.AreEqual(0, OrcCamps.LootOf(Em, Item.Log));
        }

        /// <summary>Acceptance 6: the camp and its band through the save in each phase: gathering, on
        /// the road (it walks on from where it was), in the village, and an orc on its way home.</summary>
        [Test]
        public void TheCampAndItsBand_GoThroughTheSave_InEveryPhase()
        {
            Camp();
            Gather(raids: 2, warriors: 5);
            RoundTrip("reunindo");
            Leave();
            for (int tick = 0; tick < 60 && !Band().TrueForAll(e => Em.HasComponent<Travelling>(e)); tick++) _w.Tick();
            Assert.IsTrue(Band().TrueForAll(e => Em.HasComponent<Travelling>(e)), "all on the road");
            RoundTrip("indo", walksOn: true);
            for (int tick = 0; tick < 3000 && !CampNow.BandArrived; tick++) _w.Tick();
            Assert.IsTrue(CampNow.BandArrived);
            RoundTrip("na vila");
            Entity runner = OrcCamps.BandOut(Em)[0];
            Raider r = Em.GetComponentData<Raider>(runner);
            r.Loot = Item.Bread;
            r.LootCount = 3;
            r.State = RaiderState.Flee;
            Em.SetComponentData(runner, r);
            for (int tick = 0; tick < 20 && !Em.HasComponent<Travelling>(runner); tick++) _w.Tick();
            Assert.IsTrue(Em.HasComponent<Travelling>(runner), "on the road home");
            RoundTrip("voltando", walksOn: true);
        }

        void RoundTrip(string phase, bool walksOn = false)
        {
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            OrcCamp was = CampNow;
            int structures = Count(Em, typeof(CampStructure)), atCamp = Count(Em, typeof(AtCamp)), band = Count(Em, typeof(Warband));
            int groups = Count(Em, typeof(TravelGroup));
            var errands = new List<TravelErrand>();
            using (var q = Em.CreateEntityQuery(typeof(TravelGroup)))
            using (var all = q.ToComponentDataArray<TravelGroup>(Allocator.Temp))
                foreach (TravelGroup t in all) errands.Add(t.Errand);
            int loot = 0;
            foreach (Entity e in Band()) loot += Em.GetComponentData<Raider>(e).LootCount;
            bool warned = Em.HasComponent<RaidWarning>(Home);

            using var restored = new TravelWorld("OrcCampTests.Restored");
            EntityManager em = restored.Em;
            GameSave.RestoreColony(em, dto);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            OrcCamp now = em.GetComponentData<OrcCamp>(Colony.Ensure(em));
            Assert.AreEqual(was.Band, now.Band, phase);
            Assert.AreEqual(was.Warriors, now.Warriors, phase);
            Assert.AreEqual(was.Supply, now.Supply, 1e-4f, phase);
            Assert.AreEqual(was.Alert, now.Alert, 1e-4f, phase);
            Assert.AreEqual(was.Raids, now.Raids, phase);
            Assert.AreEqual(was.Center, now.Center, phase);
            Assert.AreEqual(was.DepartAt, now.DepartAt, 1e-6, phase);
            Assert.AreEqual(was.BandArrived, now.BandArrived, phase);
            Assert.AreEqual(was.ChiefAlive, now.ChiefAlive, phase);
            Assert.AreEqual(warned, em.HasComponent<RaidWarning>(Colony.Ensure(em)), phase + ": the warning");
            Assert.AreEqual(structures, Count(em, typeof(CampStructure)), phase + ": the structures");
            Assert.AreEqual(atCamp, Count(em, typeof(AtCamp)), phase + ": the orcs at the camp");
            Assert.AreEqual(band, Count(em, typeof(Warband)), phase + ": the band");
            Assert.AreEqual(groups, Count(em, typeof(TravelGroup)), phase + ": the groups on the road");
            int lootAfter = 0;
            using (var q = em.CreateEntityQuery(typeof(Raider), typeof(Warband)))
            using (var all = q.ToComponentDataArray<Raider>(Allocator.Temp))
                foreach (Raider r in all) lootAfter += r.LootCount;
            Assert.AreEqual(loot, lootAfter, phase + ": what the band carries");
            using (var q = em.CreateEntityQuery(typeof(TravelGroup)))
            using (var all = q.ToComponentDataArray<TravelGroup>(Allocator.Temp))
                foreach (TravelGroup t in all) Assert.Contains(t.Errand, errands, phase);
            if (!walksOn) return;
            using (var q = em.CreateEntityQuery(typeof(TravelGroup)))
            {
                // A group with everyone on the road (another may still be walking to it).
                Entity g = Entity.Null;
                foreach (Entity candidate in q.ToEntityArray(Allocator.Temp))
                {
                    bool onRoad = true;
                    foreach (TravelMember m in em.GetBuffer<TravelMember>(candidate)) onRoad &= m.Stage == TravelStage.OnRoad;
                    if (onRoad) { g = candidate; break; }
                }
                Assert.AreNotEqual(Entity.Null, g, phase + ": a group on the road");
                float start = em.GetComponentData<TravelGroup>(g).Progress;
                restored.Tick(12);
                Assert.Greater(em.GetComponentData<TravelGroup>(g).Progress, start, phase + ": it walks on from where it was");
            }
        }

        static int Count(EntityManager em, System.Type type)
        {
            using var q = em.CreateEntityQuery(type);
            return q.CalculateEntityCount();
        }
    }
}
