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
    /// H1-2: the camp's patrol and scout. The camp beside the far end of the travel tests' road
    /// (300 blocks from the village), its patrol sent out by hand: what it sees counts only when
    /// one of it is home, it falls back before fighters, hunts once a day, does not go out at night
    /// nor for a day after one of it fell; the scout looks at the village and brings that home.
    /// </summary>
    public class OrcPatrolTests
    {
        TravelWorld _w;
        EntityManager Em => _w.Em;
        Entity Home => Colony.Ensure(Em);
        OrcCamp CampNow => OrcCamps.FrontCamp(Em);
        void SetCamp(OrcCamp camp) => OrcCamps.SetFront(Em, camp);

        [SetUp]
        public void SetUp() => _w = new TravelWorld("OrcPatrolTests");

        [TearDown]
        public void TearDown() => _w?.Dispose();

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

        /// <summary>The village and the camp standing, its people at home; with an alert, or calm (no scout).</summary>
        void Camp(float alert = 0f)
        {
            _w.Village();
            OrcCamp founded = OrcCamps.Founded(CampSpot(), _w.Now);
            founded.Alert = alert;
            OrcCamps.Put(Em, founded);
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            for (int i = 0; i < 600 && !(CampNow.Built && Party(out _)); i++) _w.Tick();
            Assert.IsTrue(CampNow.Built && Party(out _), "the camp stands, with its patrol");
            _w.Tick(20);
        }

        bool Party(out PatrolParty p) => OrcPatrols.Party(Em, out _, out p);

        PatrolParty PartyNow
        {
            get
            {
                Assert.IsTrue(OrcPatrols.Party(Em, out _, out PatrolParty p));
                return p;
            }
        }

        void SetParty(PatrolParty p)
        {
            Assert.IsTrue(OrcPatrols.Party(Em, out Entity e, out _));
            Em.SetComponentData(e, p);
        }

        /// <summary>No scout today (the patrol is what is tested).</summary>
        void NoScout()
        {
            PatrolParty p = PartyNow;
            p.ScoutDay = Em.GetComponentData<WorldTime>(Home).Day;
            SetParty(p);
        }

        /// <summary>Its hour is now: it leaves (two of the camp's warriors), or does not.</summary>
        bool SendOut(int ticks = 10)
        {
            NoScout();
            PatrolParty p = PartyNow;
            p.NextOutAt = _w.Now;
            SetParty(p);
            for (int i = 0; i < ticks && !OrcPatrols.Out(Em); i++) _w.Tick();
            return OrcPatrols.Out(Em);
        }

        /// <summary>The patrol out of the camp's ring (inside it, it would be home at once).</summary>
        void AwayFromTheCamp()
        {
            float3 totem = VillagerBody.Centre(CampNow.Center);
            var seen = new System.Text.StringBuilder();
            PatrolState last = (PatrolState)255;
            for (int i = 0; i < 400 && OrcPatrols.Out(Em) && math.distance(Leader().xz, totem.xz) < CampRules.CampRadius + 5f; i++)
            {
                PatrolParty now = PartyNow;
                if (now.State != last) seen.Append($"{i}:{now.State}/{now.Index} at {Leader()} ({math.distance(Leader().xz, totem.xz):0.0}) night {Em.GetComponentData<WorldTime>(Home).IsNight}; ");
                last = now.State;
                _w.Tick();
            }
            Assert.IsTrue(OrcPatrols.Out(Em), $"the patrol is still out ({seen}now {PartyNow.State}/{PartyNow.Index}, totem {CampNow.Center}, scout out {OrcPatrols.ScoutOut(Em)})");
            Entity lead = Members()[0];
            Raider r = Em.GetComponentData<Raider>(lead);
            PatrolParty p = PartyNow;
            var pts = new System.Text.StringBuilder();
            foreach (OrcWaypoint w in Em.GetBuffer<OrcWaypoint>(PartyEntity())) pts.Append(w.Cell).Append(' ');
            Assert.GreaterOrEqual(math.distance(Leader().xz, totem.xz), CampRules.CampRadius + 5f,
                $"the patrol left the camp's ring (state {p.State} index {p.Index} since {_w.Now - p.Since:0} s; points {pts}; leader at {r.Position} path {r.HasPath} {r.Next}/{Em.GetBuffer<RaiderStep>(lead).Length} repath in {r.RepathAt - _w.Now:0.0}; state {r.State} duty {Em.GetComponentData<OrcPatrol>(lead).Duty}; totem {CampNow.Center})");
        }

        List<Entity> Members() => OrcPatrols.Members(Em);

        float3 Leader() => Em.GetComponentData<Raider>(Members()[0]).Position;

        /// <summary>Ground near a patrol orc, a few blocks off, that it can see.</summary>
        int3 InSight(float blocks, int3 not = default)
        {
            VoxelReader world = VoxelReader.Create(Em);
            float3 from = Leader();
            for (int i = 0; i < 16; i++)
            {
                float a = i * math.PI / 8f;
                int2 xz = (int2)math.floor(from.xz + new float2(math.cos(a), math.sin(a)) * blocks);
                if (!Nav.TryStandNear(ref world, xz, (int)math.floor(from.y), 2, out int3 feet)) continue;
                if (math.distance(VillagerBody.Centre(feet), from) > PatrolRules.SightReach - 2f) continue;
                if (math.distance((float3)feet, (float3)not) < 3f) continue;
                if (Combat.Sees(ref world, from, VillagerBody.Centre(feet))) return feet;
            }
            Assert.Fail($"no ground in sight near the patrol at {from}");
            return default;
        }

        void Kill(Entity orc)
        {
            Raider r = Em.GetComponentData<Raider>(orc);
            r.Health = 0f;
            Em.SetComponentData(orc, r);
        }

        /// <summary>Everyone of the patrol home now: it turns back and walks there. The alert it brought.</summary>
        float CallHome()
        {
            PatrolParty p = PartyNow;
            p.State = PatrolState.Returning;
            SetParty(p);
            return BroughtHome();
        }

        /// <summary>Ticks until the patrol is home; the alert that came as each of it got there
        /// (the camp's alert grows a little all the time as well).</summary>
        float BroughtHome(int ticks = 1500)
        {
            float brought = 0f;
            for (int i = 0; i < ticks && OrcPatrols.Out(Em); i++)
            {
                int before = Members().Count;
                float alert = CampNow.Alert;
                _w.Tick();
                if (Members().Count < before) brought += CampNow.Alert - alert;
                else Assert.Less(CampNow.Alert - alert, 0.5f, "nothing counts until one of it is home");
            }
            Assert.IsFalse(OrcPatrols.Out(Em), "the patrol got home");
            return brought;
        }

        bool Noticed(int3 cell)
        {
            if (!Em.HasBuffer<CampNotice>(OrcCamps.FrontEntity(Em))) return false;
            foreach (CampNotice n in Em.GetBuffer<CampNotice>(OrcCamps.FrontEntity(Em))) if (n.Cell.Equals(cell)) return true;
            return false;
        }

        Entity Work(int3 at)
        {
            Entity post = Em.CreateEntity(typeof(Outpost));
            Em.SetComponentData(post, new Outpost { Site = at });
            return post;
        }

        /// <summary>26/12: com o acampamento longe da vila, a patrulha vai em viagem até o ponto de ronda no
        /// caminho dela, anda em volta dele como andava em volta do acampamento, vê quem está sozinho perto da
        /// vila e só conta o que viu ao voltar.</summary>
        [Test, Timeout(600000)]
        public void FromAFarCamp_ThePatrolWalksItsBeatNearTheVillage_AndBringsHomeWhatItSaw()
        {
            Camp();
            OrcCamp camp = CampNow;
            camp.Beat = _w.Along(CampRules.BeatDistance);
            SetCamp(camp);
            Assert.IsTrue(CampRules.FarBeat(CampNow));
            Assert.IsTrue(SendOut(40), "sai na hora dela");
            Assert.AreEqual(PatrolState.Marching, PartyNow.State, "em viagem até a ronda");
            for (int i = 0; i < 4000 && PartyNow.State == PatrolState.Marching; i++) _w.Tick();
            Assert.AreEqual(PatrolState.Walking, PartyNow.State, "chegou e anda os pontos");
            Assert.AreEqual(PatrolRules.Size, Members().Count);
            Assert.IsTrue(OrcPatrols.Party(Em, out Entity pe, out _));
            Assert.Greater(Em.GetBuffer<OrcWaypoint>(pe).Length, 0);
            foreach (OrcWaypoint p in Em.GetBuffer<OrcWaypoint>(pe))
                Assert.LessOrEqual(math.distance((float2)p.Cell.xz, (float2)camp.Beat.xz), PatrolRules.Territory + 2f, "em volta do ponto de ronda");
            Assert.Less(math.distance(Leader().xz, (float2)_w.Banner.xz), CampRules.BeatDistance + PatrolRules.Territory, "perto da vila");
            _w.Villager(InSight(8f), Profession.Worker, 71);
            for (int i = 0; i < 80 && PartyNow.State != PatrolState.Chasing; i++) _w.Tick();
            Assert.AreEqual(PatrolState.Chasing, PartyNow.State, "um morador sozinho");
            float brought = CallHome();
            Assert.GreaterOrEqual(brought, CampRules.AlertPerSighting - 0.1f, "conta ao voltar para casa, na estrada");
            _w.Tick(2); // a saída acaba no quadro seguinte ao do último que chegou
            Assert.AreEqual(PatrolState.Home, PartyNow.State);
            Assert.AreEqual(0, _w.CountAnchors(AnchorKind.Patrol), "o chão da ronda é solto");
        }

        /// <summary>
        /// Acceptance 1 and 6, and the composition: the patrol is two of the camp's warriors; both
        /// killed, the camp has two fewer and no patrol leaves before a day has passed, then one
        /// does; at night none is out, and none leaves.
        /// </summary>
        [Test]
        public void APatrolKilled_IsNotSeenAgainForADay_AndNoneIsOutAtNight()
        {
            Camp();
            int warriors = CampNow.Warriors;
            Assert.IsTrue(SendOut(), "the patrol leaves at its hour");
            Assert.AreEqual(PatrolRules.Size, Members().Count);
            Assert.AreEqual(warriors, CampNow.Warriors, "two of the warriors: they count in the number");
            _w.Tick(20);
            foreach (Entity orc in Members()) Assert.IsFalse(Em.HasComponent<AtCamp>(orc));

            foreach (Entity orc in Members()) Kill(orc);
            _w.Tick();
            Assert.IsFalse(OrcPatrols.Out(Em), "both fell");
            Assert.AreEqual(warriors - 2, CampNow.Warriors, "the camp has two fewer");
            _w.Tick(5);
            Assert.AreEqual(PatrolState.Home, PartyNow.State);

            // Warriors enough again: still none before the day is over.
            OrcCamp camp = CampNow;
            camp.Warriors = warriors;
            SetCamp(camp);
            _w.Tick(20);
            Assert.IsFalse(SendOut(40), "no new patrol before a day");
            double formAt = PartyNow.FormAt;
            Assert.Greater(formAt, _w.Now);
            _w.SetNow(formAt + 1.0);
            _w.Tick(20);
            Assert.IsTrue(SendOut(), "a new patrol a day later");

            // Night falls: it walks home, and none leaves at night.
            WorldTime t = Em.GetComponentData<WorldTime>(Home);
            double night = math.floor(t.Seconds / WorldTime.DayLength) * WorldTime.DayLength + (WorldTime.NightStartsIn(t.Season) + 0.5f) * WorldTime.DayLength / 24.0;
            _w.SetNow(night);
            for (int i = 0; i < 1500 && OrcPatrols.Out(Em); i++) _w.Tick();
            Assert.IsTrue(Em.GetComponentData<WorldTime>(Home).IsNight);
            Assert.IsFalse(OrcPatrols.Out(Em), "no patrol out at night");
            Assert.IsFalse(SendOut(40), "and none leaves at night");
        }

        /// <summary>
        /// Acceptance 2: a work in the territory seen by the patrol is looked at, and adds its 10 of
        /// alert only when the patrol is home (and is noticed then, once); seen by a patrol killed
        /// on the way, it adds nothing (the camp grows alert only by its dead).
        /// </summary>
        [Test]
        public void AWorkSeen_CountsOnlyWhenThePatrolIsHome()
        {
            Camp();
            Assert.IsTrue(SendOut());
            AwayFromTheCamp();
            int3 site = InSight(5f);
            Work(site);
            for (int i = 0; i < 60 && PartyNow.State != PatrolState.Investigating; i++) _w.Tick();
            Assert.AreEqual(PatrolState.Investigating, PartyNow.State, "it goes to look at the work");
            Assert.AreEqual(site, PartyNow.Target);
            float alert = CampNow.Alert;
            bool seen = false;
            for (int i = 0; i < 400 && !seen; i++)
            {
                _w.Tick();
                Assert.IsTrue(OrcPatrols.Party(Em, out Entity pe, out _));
                foreach (OrcWorkSeen w in Em.GetBuffer<OrcWorkSeen>(pe)) seen |= w.Cell.Equals(site);
            }
            Assert.IsTrue(seen, "it looked at it");
            Assert.AreEqual(alert, CampNow.Alert, 2f, "nothing counts while it is out");
            Assert.IsFalse(Noticed(site));
            Assert.AreEqual(CampRules.AlertPerWork, CallHome(), 0.1f, "10 of alert as it gets home");
            Assert.IsTrue(Noticed(site), "and the work is known");

            // A second work, seen by a patrol that is killed before it is home.
            _w.Tick(5);
            Assert.IsTrue(SendOut());
            AwayFromTheCamp();
            int3 other = InSight(5f, not: site); // no pátio plano a patrulha pode parar no mesmo ponto
            Work(other);
            for (int i = 0; i < 60 && PartyNow.State != PatrolState.Investigating; i++) _w.Tick();
            Assert.AreEqual(PatrolState.Investigating, PartyNow.State);
            alert = CampNow.Alert;
            foreach (Entity orc in Members()) Kill(orc);
            _w.Tick(3);
            Assert.IsFalse(OrcPatrols.Out(Em));
            Assert.AreEqual(alert + 2 * CampRules.AlertPerOrcKilled, CampNow.Alert, 0.5f, "only its dead count");
            Assert.IsFalse(Noticed(other), "the work is not known");
        }

        /// <summary>
        /// Acceptance 3, and the villager alone: one villager who does not fight is chased (5 of
        /// alert, once an outing); fighters as many as the patrol in sight, and it falls back to the
        /// camp instead of attacking (5 more); both count as it gets home.
        /// </summary>
        [Test]
        public void AVillagerAloneIsChased_AndBeforeFightersThePatrolFallsBack()
        {
            Camp();
            Assert.IsTrue(SendOut());
            AwayFromTheCamp();
            Entity worker = _w.Villager(InSight(7f));
            for (int i = 0; i < 20 && PartyNow.State != PatrolState.Chasing; i++) _w.Tick();
            Assert.AreEqual(PatrolState.Chasing, PartyNow.State, "a villager alone is chased");
            Assert.AreEqual(worker, PartyNow.Quarry);
            Assert.AreEqual(CampRules.AlertPerSighting, PartyNow.News, 0.01f);
            float alert = CampNow.Alert;

            int3 off = InSight(10f);
            Entity g1 = _w.Villager(off, Profession.Guard, 21), g2 = _w.Villager(off, Profession.Guard, 22);
            for (int i = 0; i < 20 && PartyNow.State != PatrolState.Retreating; i++) _w.Tick();
            Assert.AreEqual(PatrolState.Retreating, PartyNow.State, "two fighters for two orcs: it falls back");
            Assert.AreEqual(CampRules.AlertPerSighting + PatrolRules.AlertPerRetreat, PartyNow.News, 0.01f);
            foreach (Entity v in new[] { worker, g1, g2 }) if (Em.Exists(v)) Em.DestroyEntity(v);
            Assert.AreEqual(CampRules.AlertPerSighting + PatrolRules.AlertPerRetreat, BroughtHome(), 0.1f, "both count at home");
        }

        /// <summary>Acceptance 4: a deer in the territory is killed (one fewer in its region) and
        /// carried home, where it is 6 of supply; once a day.</summary>
        [Test]
        public void ACatch_LeavesTheRegion_AndIsSupplyAtHome()
        {
            Camp();
            Assert.IsTrue(SendOut());
            AwayFromTheCamp();
            int3 at = InSight(6f);
            int2 region = Regions.Of(at.xz);
            Fauna.Set(Em, Home, new FaunaPopulation { Region = region, Deer = 3, Rabbits = 0 });
            Entity deer = Em.CreateEntity(typeof(WildAnimal));
            Em.SetComponentData(deer, new WildAnimal
            {
                Kind = WildAnimalKind.Deer, Health = 8f, MaxHealth = 8f, HomeRegion = region,
                Position = VillagerBody.Centre(at), WanderTarget = VillagerBody.Centre(at), NextDecision = 1e9,
            });
            float supply = CampNow.Supply;
            Entity hunter = Entity.Null;
            for (int i = 0; i < 400 && Em.Exists(deer); i++)
            {
                _w.Tick();
                foreach (Entity orc in Members())
                    if (Em.GetComponentData<OrcPatrol>(orc).Duty != PatrolDuty.With) hunter = orc;
            }
            Assert.IsFalse(Em.Exists(deer), "the deer was killed");
            Assert.AreNotEqual(Entity.Null, hunter);
            Assert.AreEqual(2, Fauna.Get(Em, Home, region).Deer, "one fewer in its region");
            Assert.AreEqual(PatrolDuty.Carrying, Em.GetComponentData<OrcPatrol>(hunter).Duty);
            Assert.IsTrue(Em.GetComponentData<OrcPatrol>(hunter).Catch);
            Assert.Greater(Em.GetComponentData<Raider>(hunter).LootCount, 0, "it carries the meat");
            Assert.AreEqual(supply, CampNow.Supply, 0.01f, "nothing until it is home");
            Assert.AreEqual(Em.GetComponentData<WorldTime>(Home).Day, PartyNow.HuntDay, "once a day");
            for (int i = 0; i < 1500 && Em.HasComponent<OrcPatrol>(hunter); i++) _w.Tick();
            Assert.IsTrue(Em.HasComponent<AtCamp>(hunter), "the hunter is home");
            Assert.AreEqual(supply + CampRules.SupplyPerHunt, CampNow.Supply, 0.01f, "6 of supply");
            Assert.AreEqual(0, Em.GetComponentData<Raider>(hunter).LootCount);
        }

        /// <summary>The scout: once a day with the camp watchful it walks the road to near the
        /// village (no raid there), looks, and is home with 15 of alert. Leaves tracks on its way.</summary>
        [Test]
        public void TheScout_LooksAtTheVillage_AndBringsItHome()
        {
            Camp(alert: 50f);
            Entity scout = Entity.Null;
            for (int i = 0; i < 20 && scout == Entity.Null; i++)
            {
                _w.Tick();
                using var q = Em.CreateEntityQuery(typeof(OrcScout));
                if (!q.IsEmpty) scout = q.GetSingletonEntity();
            }
            Assert.AreNotEqual(Entity.Null, scout, "a scout leaves");
            Assert.AreEqual(Em.GetComponentData<WorldTime>(Home).Day, PartyNow.ScoutDay);
            bool looked = false, inVillage = false;
            float jump = 0f;
            for (int i = 0; i < 4000 && Em.HasComponent<OrcScout>(scout); i++)
            {
                float alert = CampNow.Alert;
                _w.Tick();
                if (!Em.Exists(scout)) break;
                if (Em.HasComponent<OrcScout>(scout))
                {
                    OrcScout s = Em.GetComponentData<OrcScout>(scout);
                    looked |= s.Looked;
                    if (!Em.HasComponent<OnJourney>(scout) && math.distance(Em.GetComponentData<Raider>(scout).Position.xz, (float2)_w.Banner.xz) < 40f)
                    {
                        inVillage = true;
                        Assert.IsFalse(Defense.RaidersAround(Em), "a scout is no raid");
                    }
                }
                else jump = CampNow.Alert - alert;
            }
            Assert.IsTrue(inVillage, "it came near the village");
            Assert.IsTrue(looked, "and looked");
            Assert.IsTrue(Em.HasComponent<AtCamp>(scout), "it is home");
            Assert.AreEqual(PatrolRules.AlertPerScout, jump, 0.5f, "with 15 of alert");
            Assert.Greater(Tracks.Count(Em, TrackKind.Orc), 0, "it left tracks");
        }

        /// <summary>Acceptance 5, the other half: a scout killed near the village brings nothing home.</summary>
        [Test]
        public void AScoutKilled_BringsNothing()
        {
            Camp(alert: 50f);
            Entity scout = Entity.Null;
            for (int i = 0; i < 20 && scout == Entity.Null; i++)
            {
                _w.Tick();
                using var q = Em.CreateEntityQuery(typeof(OrcScout));
                if (!q.IsEmpty) scout = q.GetSingletonEntity();
            }
            Assert.AreNotEqual(Entity.Null, scout);
            for (int i = 0; i < 3000 && Em.HasComponent<OnJourney>(scout); i++) _w.Tick();
            Assert.IsFalse(Em.HasComponent<OnJourney>(scout), "it walks in the village's area");
            float alert = CampNow.Alert;
            Kill(scout);
            _w.Tick();
            Assert.IsFalse(Em.Exists(scout));
            Assert.AreEqual(alert + CampRules.AlertPerOrcKilled, CampNow.Alert, 0.5f, "only its death counts");
            for (int i = 0; i < 400; i++) _w.Tick();
            Assert.AreEqual(alert + CampRules.AlertPerOrcKilled, CampNow.Alert, 2f, "and nothing comes home");
            Assert.IsFalse(OrcPatrols.ScoutOut(Em));
        }

        /// <summary>Acceptance 7: the patrol through the save in every state (the whole of it, and
        /// each orc's errand and load), and in the world: a patrol out and a scout on the road walk
        /// on after loading.</summary>
        [Test]
        public void ThePatrolAndTheScout_GoThroughTheSave()
        {
            Camp(alert: 50f);
            Assert.IsTrue(SendOut());
            AwayFromTheCamp();
            int3 site = InSight(5f);
            Entity work = Work(site);
            for (int i = 0; i < 60 && PartyNow.State != PatrolState.Investigating; i++) _w.Tick();
            Assert.AreEqual(PatrolState.Investigating, PartyNow.State);
            Em.DestroyEntity(work); // (a bare outpost does not go through the save; what was seen of it does)

            // Each state of the whole patrol, through the save's own record.
            foreach (PatrolState state in System.Enum.GetValues(typeof(PatrolState)))
            {
                PatrolParty p = PartyNow;
                p.State = state;
                p.Index = 1;
                p.Until = _w.Now + 7;
                p.News = 5f;
                p.Sighted = true;
                p.ChaseFrom = new float3(1, 2, 3);
                SetParty(p);
                Assert.IsTrue(OrcPatrols.Party(Em, out Entity pe, out _));
                Em.GetBuffer<OrcWorkSeen>(pe).Clear();
                Em.GetBuffer<OrcWorkSeen>(pe).Add(new OrcWorkSeen { Cell = site });
                int points = Em.GetBuffer<OrcWaypoint>(pe).Length;
                var dto = JsonUtility.FromJson<OrcPatrols.PartySave>(JsonUtility.ToJson(OrcPatrols.CaptureAll(Em)[0]));
                Em.DestroyEntity(pe);
                OrcPatrols.Restore(Em, dto);
                PatrolParty back = PartyNow;
                Assert.AreEqual(state, back.State, state.ToString());
                Assert.AreEqual(1, back.Index);
                Assert.AreEqual(p.Until, back.Until, 1e-6);
                Assert.AreEqual(p.NextOutAt, back.NextOutAt, 1e-6);
                Assert.AreEqual(p.FormAt, back.FormAt, 1e-6);
                Assert.AreEqual(p.Target, back.Target);
                Assert.AreEqual(5f, back.News);
                Assert.IsTrue(back.Sighted);
                Assert.AreEqual(p.ChaseFrom, back.ChaseFrom);
                Assert.IsTrue(OrcPatrols.Party(Em, out pe, out _));
                Assert.AreEqual(points, Em.GetBuffer<OrcWaypoint>(pe).Length, "its points");
                Assert.AreEqual(1, Em.GetBuffer<OrcWorkSeen>(pe).Length, "the works it saw");
            }
            PatrolParty walking = PartyNow;
            walking.State = PatrolState.Walking;
            walking.Index = 0;
            walking.Since = _w.Now;
            SetParty(walking);

            // One carries a catch home; and the scout on the road.
            Entity carrier = Members()[0];
            OrcPatrol o = Em.GetComponentData<OrcPatrol>(carrier);
            o.Duty = PatrolDuty.Carrying;
            o.Catch = true;
            Em.SetComponentData(carrier, o);
            Raider r = Em.GetComponentData<Raider>(carrier);
            r.Loot = Item.Meat;
            r.LootCount = 2;
            Em.SetComponentData(carrier, r);
            Entity scout = Entity.Null;
            for (int i = 0; i < 200 && scout == Entity.Null; i++)
            {
                _w.Tick();
                using var q = Em.CreateEntityQuery(typeof(OrcScout), typeof(Travelling));
                if (!q.IsEmpty) scout = q.GetSingletonEntity();
            }
            Assert.AreNotEqual(Entity.Null, scout, "the scout on the road");

            PatrolParty was = PartyNow;
            GameSave.ColonyDto saved = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            using var restored = new TravelWorld("OrcPatrolTests.Restored");
            EntityManager em = restored.Em;
            GameSave.RestoreColony(em, saved);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            Assert.IsTrue(OrcPatrols.Party(em, out Entity party, out PatrolParty now));
            Assert.AreEqual(was.State, now.State);
            Assert.AreEqual(was.Index, now.Index);
            Assert.AreEqual(was.NextOutAt, now.NextOutAt, 1e-6, "the next outing's hour");
            Assert.AreEqual(was.HuntDay, now.HuntDay);
            Assert.AreEqual(was.ScoutDay, now.ScoutDay);
            Assert.AreEqual(Em.GetBuffer<OrcWaypoint>(PartyEntity()).Length, em.GetBuffer<OrcWaypoint>(party).Length);
            List<Entity> members = OrcPatrols.Members(em);
            Assert.AreEqual(PatrolRules.Size, members.Count, "both out");
            int carrying = 0;
            foreach (Entity m in members)
            {
                OrcPatrol mo = em.GetComponentData<OrcPatrol>(m);
                if (mo.Duty == PatrolDuty.Carrying && mo.Catch && em.GetComponentData<Raider>(m).LootCount == 2) carrying++;
            }
            Assert.AreEqual(1, carrying, "the one carrying its catch");
            using (var q = em.CreateEntityQuery(typeof(OrcScout), typeof(Travelling)))
                Assert.AreEqual(1, q.CalculateEntityCount(), "the scout still on the road");

            // It walks on.
            restored.Raids = restored.World.CreateSystemManaged<RaidSystem>();
            var before = new List<float3>();
            foreach (Entity m in members) before.Add(em.GetComponentData<Raider>(m).Position);
            restored.Tick(300);
            bool moved = false;
            for (int i = 0; i < members.Count; i++)
                moved |= em.Exists(members[i]) && math.distance(em.GetComponentData<Raider>(members[i]).Position, before[i]) > 1f;
            Assert.IsTrue(moved, "the patrol walks on");
        }

        Entity PartyEntity()
        {
            Assert.IsTrue(OrcPatrols.Party(Em, out Entity e, out _));
            return e;
        }
    }
}
