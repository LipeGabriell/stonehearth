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
    /// H1-4: the banner taken (the contested meter), carried off, dropped, staked at the orc camp,
    /// taken back, the days without it, and the defeat; in the hall of the villager tests.
    /// </summary>
    public partial class VillagerTests
    {
        static readonly int3 BannerHome = new int3(24, Floor, 24);

        /// <summary>A banner and a raid system, with no camp about (one destroyed long ago and not coming back).</summary>
        RaidSystem BannerWorld(Difficulty difficulty)
        {
            RaidSystem raids = RaidWorld(BannerHome);
            Defense.SetRules(_em, new DefenseRules { Difficulty = difficulty });
            OrcCamp gone = OrcCamps.Founded(new int2(60, 60), Now());
            gone.Cleared = true;
            gone.ReturnAt = double.MaxValue;
            _em.AddComponentData(Colony.Ensure(_em), gone);
            return raids;
        }

        void Seconds(RaidSystem raids, float seconds)
        {
            for (int i = 0; i < (int)math.round(seconds / Dt); i++) raids.Update();
        }

        bool Thinks(Entity v, ThoughtKind kind) => Thoughts.Has(_em.GetBuffer<Thought>(v), kind);

        /// <summary>Acceptance 1 and 3 (Normal): with a guard on their feet within 4 blocks the meter
        /// does not rise; with only defenders it falls 2 a second; with nobody it fills in 30 s, and the
        /// game goes on: the chief walks off with the banner.</summary>
        [Test]
        public void Banner_TheMeter_HeldByADefender_FallsWithDefenders_FillsWithNobody()
        {
            RaidSystem raids = BannerWorld(Difficulty.Normal);
            Entity colony = Colony.Ensure(_em);
            Entity guard = Villager(BannerHome + new int3(3, 0, 1), Profession.Guard);
            Banners.Set(_em, new BannerState { Capture = 10f });

            Seconds(raids, 2f);
            Assert.AreEqual(6f, Banners.Of(_em).Capture, 0.01f, "only a defender by it: it falls");

            Entity chief = raids.Spawn(BannerHome, RaiderKind.Chief);
            Seconds(raids, 10f);
            Assert.AreEqual(6f, Banners.Of(_em).Capture, 0.01f, "the chief and a guard on their feet: it holds");
            Assert.AreEqual(BannerPlace.Home, Banners.Of(_em).Place);

            _em.DestroyEntity(guard);
            int updates = 0;
            while (updates < 400 && Banners.AtHome(_em)) { raids.Update(); updates++; }
            Assert.AreEqual(24f, updates * Dt, 0.5f, "the chief alone: a second a second, up to 30");
            Assert.AreEqual(BannerPlace.Chief, Banners.Of(_em).Place, "Normal: the chief carries it off");
            Assert.IsFalse(_em.HasComponent<ColonyDefeat>(colony), "and the game goes on");
            Assert.AreEqual(RaiderState.Flee, _em.GetComponentData<Raider>(chief).State);
            Assert.IsTrue(Banners.Lost(_em));
            Assert.IsNotNull(Banners.MoveBlocked(_em), "its place cannot move while it is out");
        }

        /// <summary>Acceptance 2: the chief struck (by an archer beyond 4 blocks) keeps the meter rising.</summary>
        [Test]
        public void Banner_AHurtChief_KeepsTaking()
        {
            RaidSystem raids = BannerWorld(Difficulty.Normal);
            Villager(BannerHome + new int3(6, 0, 0), Profession.Archer);
            Entity chief = raids.Spawn(BannerHome, RaiderKind.Chief);
            Seconds(raids, 10f);
            Raider r = _em.GetComponentData<Raider>(chief);
            Assert.Less(r.Health, r.MaxHealth, "the archer hits it");
            Assert.AreEqual(10f, Banners.Of(_em).Capture, 0.3f, "and the meter does not start again");
        }

        /// <summary>Acceptance 3 (Challenging): a stunned chief does not set the meter back; full, the
        /// village falls at once, and the defeat is still there after saving and loading.</summary>
        [Test]
        public void Banner_Challenging_TheMeterFull_TheVillageFalls_AndStaysFallen()
        {
            RaidSystem raids = BannerWorld(Difficulty.Challenging);
            Entity colony = Colony.Ensure(_em);
            raids.Spawn(BannerHome, RaiderKind.Raider);
            raids.Update();
            Assert.AreEqual(0f, Banners.Of(_em).Capture, "a common orc takes nothing");
            Entity chief = raids.Spawn(BannerHome, RaiderKind.Chief);
            Seconds(raids, 20f);
            Raider r = _em.GetComponentData<Raider>(chief);
            r.StunnedUntil = Now() + 1.0;
            _em.SetComponentData(chief, r);
            raids.Update();
            Assert.Greater(Banners.Of(_em).Capture, 19f, "stunned, still at the banner: the meter stays");
            Assert.IsFalse(_em.HasComponent<ColonyDefeat>(colony));
            Seconds(raids, 11f);
            Assert.IsTrue(_em.HasComponent<ColonyDefeat>(colony));
            Assert.AreEqual(0, _em.GetComponentData<ColonyClock>(colony).TimeScale);

            using var restored = new TravelWorld("Banner.Defeat", road: false);
            GameSave.RestoreColony(restored.Em, RoundTrip());
            Assert.IsTrue(restored.Em.HasComponent<ColonyDefeat>(Colony.Ensure(restored.Em)), "the defeat is saved");
            Assert.AreEqual(0, restored.Em.GetComponentData<ColonyClock>(Colony.Ensure(restored.Em)).TimeScale);
        }

        /// <summary>Acceptance 4: the chief killed on its way drops the banner; a villager takes it home
        /// and raises it in 10 s, and the thought "A vila perdeu o estandarte" goes.</summary>
        [Test]
        public void Banner_TheChiefFallsOnTheWay_AVillagerPutsItBack()
        {
            RaidSystem raids = BannerWorld(Difficulty.Normal);
            Entity chief = raids.Spawn(BannerHome, RaiderKind.Chief);
            Raider r = _em.GetComponentData<Raider>(chief);
            r.Home = new int3(44, Floor, 29); // where it runs with it
            _em.SetComponentData(chief, r);
            Seconds(raids, Combat.BannerCaptureSeconds + 0.5f);
            Assert.AreEqual(BannerPlace.Chief, Banners.Of(_em).Place);
            Seconds(raids, 2f);
            r = _em.GetComponentData<Raider>(chief);
            Assert.Greater(math.distance(r.Position, VillagerBody.Centre(BannerHome)), 3f, "it walks off with it");
            r.Health = 0f; // brought down
            _em.SetComponentData(chief, r);
            raids.Update();
            Assert.IsFalse(_em.Exists(chief));
            BannerState s = Banners.Of(_em);
            Assert.AreEqual(BannerPlace.Ground, s.Place, "it drops where the chief fell");
            Assert.Less(math.distance((float3)s.Cell, (float3)r.Feet), 1.5f);

            Entity v = Villager(new int3(20, Floor, 26));
            FeedAndRest(v);
            Tick();
            Assert.IsTrue(Thinks(v, ThoughtKind.LostTheBanner), "everyone misses it");
            bool carried = false;
            for (int i = 0; i < 3000 && Banners.Lost(_em); i++)
            {
                FeedAndRest(v);
                Tick();
                raids.Update();
                carried |= Banners.Of(_em).Place == BannerPlace.Villager && Banners.Of(_em).Carrier == v;
            }
            Assert.IsTrue(carried, "a villager picked it up");
            Assert.IsTrue(Banners.AtHome(_em), "and raised it in its place");
            Tick();
            Assert.IsFalse(Thinks(v, ThoughtKind.LostTheBanner), "the thought is gone");
            Assert.IsNull(Banners.MoveBlocked(_em));
        }

        /// <summary>Acceptance 5 and the second manual run: the chief takes the banner to its camp;
        /// there it is staked, nobody new comes and everyone is sad; "Retomar o estandarte" may be
        /// chosen with the chief alive; the group takes it, one of them carries it home and raises it,
        /// and all that is gone.</summary>
        [Test]
        public void Banner_AtTheCamp_NoNewcomers_EveryoneSad_ThenTakenBackHome()
        {
            AssaultWorld(warriors: 0, chief: false);
            Entity chief = _assaultRaids.Spawn(AssaultBanner, RaiderKind.Chief);
            _em.AddComponent<Warband>(chief); // of the band: it walks home to the camp on the road
            var nobody = new List<Entity>();
            for (int i = 0; i < 6000 && Banners.Of(_em).Place != BannerPlace.Camp; i++) AssaultStep(nobody);
            BannerState s = Banners.Of(_em);
            Assert.AreEqual(BannerPlace.Camp, s.Place, "the chief got home with it");
            Assert.AreEqual(Now() + Combat.BannerDays * WorldTime.DayLength, s.Deadline, 60.0, "ten days from now");
            Assert.Less(math.distance((float3)s.Cell, (float3)CampTotem), 3f, "staked by the totem");

            Entity worker = Villager(new int3(22, Floor, 26));
            FeedAndRest(worker);
            Tick();
            Assert.IsTrue(Thinks(worker, ThoughtKind.LostTheBanner));
            Assert.IsFalse(ImmigrationCheck.Of(_em).BannerOk);
            Assert.IsFalse(ImmigrationCheck.Of(_em).All, "nobody new comes");
            Assert.GreaterOrEqual(_em.GetComponentData<OrcCamp>(Colony.Ensure(_em)).Alert, Combat.LostBannerAlert, "the camp stays alert");

            Assert.IsTrue(CampAssaults.ChiefAtCamp(_em));
            Assert.IsNotNull(CampAssaults.TotemBlock(_em));
            Assert.IsNull(CampAssaults.Unworkable(_em, CampObjective.Banner), "the banner may be taken with the chief alive");
            _em.DestroyEntity(chief); // (it falls in the fight: the fight is H1-3's)

            var guards = new List<Entity> { Fighter(new int3(22, Floor, 21)), Fighter(new int3(22, Floor, 23)) };
            Assert.IsTrue(CampAssaults.Send(_em, guards, CampObjective.Banner, out string why), why);
            var fed = new List<Entity>(guards) { worker };
            bool carried = false;
            for (int i = 0; i < 9000 && Banners.Lost(_em); i++)
            {
                AssaultStep(fed);
                carried |= Banners.Of(_em).Place == BannerPlace.Villager && guards.Contains(Banners.Of(_em).Carrier);
            }
            Assert.IsTrue(carried, "a guard pulled it out and carried it");
            Assert.IsTrue(Banners.AtHome(_em), "raised in its place again");
            Tick();
            Assert.IsFalse(Thinks(worker, ThoughtKind.LostTheBanner));
            Assert.IsTrue(ImmigrationCheck.Of(_em).BannerOk);
        }

        /// <summary>Acceptance 6: ten days with the banner at the camp, a line a day (a pause with 3
        /// left), then the village falls, and the defeat survives saving and loading.</summary>
        [Test]
        public void Banner_TenDaysAtTheCamp_TheVillageFalls()
        {
            AssaultWorld(warriors: 0, chief: false);
            Entity colony = Colony.Ensure(_em);
            double deadline = Now() + Combat.BannerDays * WorldTime.DayLength;
            Banners.Set(_em, new BannerState { Place = BannerPlace.Camp, Cell = Banners.CampSpot(_em), Deadline = deadline, DaysTold = (int)Combat.BannerDays });

            SetTime(deadline - 2.5 * WorldTime.DayLength);
            _assaultRaids.Update();
            Assert.AreEqual(3, Banners.Of(_em).DaysTold);
            Assert.IsTrue(MessageWith("faltam 3 dias").PauseOnArrival, "three days left: a pause");
            Assert.IsFalse(_em.HasComponent<ColonyDefeat>(colony));

            SetTime(deadline + 1.0);
            _assaultRaids.Update();
            Assert.IsTrue(_em.HasComponent<ColonyDefeat>(colony), "the time is up");

            using var restored = new TravelWorld("Banner.TenDays", road: false);
            GameSave.RestoreColony(restored.Em, RoundTrip());
            Assert.IsTrue(restored.Em.HasComponent<ColonyDefeat>(Colony.Ensure(restored.Em)));
        }

        /// <summary>Acceptance 7: the banner through the save in each of its places.</summary>
        [Test]
        public void Banner_GoesThroughTheSave_InEveryPlace()
        {
            AssaultWorld(warriors: 0, chief: false);
            double now = Now();
            Banners.Set(_em, new BannerState { Capture = 12.5f, Told = BannerTold.ChiefInVillage | BannerTold.Taking });
            BannerRoundTrip("no lugar, sendo tomado", hasChief: false);

            Entity chief = _assaultRaids.Spawn(AssaultBanner + new int3(4, 0, 0), RaiderKind.Chief);
            Banners.Set(_em, new BannerState { Place = BannerPlace.Chief, At = _em.GetComponentData<Raider>(chief).Position });
            BannerRoundTrip("com o chefe", hasChief: true);
            _em.DestroyEntity(chief);

            Banners.Set(_em, new BannerState { Place = BannerPlace.Ground, Cell = new int3(30, Floor, 20), GroundSince = now - 100.0 });
            BannerRoundTrip("no chão", hasChief: false);

            Banners.Set(_em, new BannerState { Place = BannerPlace.Camp, Cell = Banners.CampSpot(_em), Deadline = now + 3 * WorldTime.DayLength, DaysTold = 4 });
            BannerRoundTrip("no acampamento", hasChief: false);

            Entity carrier = Villager(new int3(26, Floor, 22));
            Banners.Set(_em, new BannerState { Place = BannerPlace.Villager, Carrier = carrier, At = _em.GetComponentData<VillagerBody>(carrier).Position, Raise = 4f, Deadline = now + 5 * WorldTime.DayLength });
            BannerRoundTrip("com um morador", hasChief: false);
        }

        GameSave.ColonyDto RoundTrip() => JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(_em)));

        void BannerRoundTrip(string state, bool hasChief)
        {
            BannerState was = Banners.Of(_em);
            int carrierId = was.Carrier != Entity.Null ? _em.GetComponentData<Hearth.Village.Villager>(was.Carrier).Id : 0;
            GameSave.ColonyDto dto = RoundTrip();
            using var restored = new TravelWorld("Banner.Restored", road: false);
            EntityManager em = restored.Em;
            GameSave.RestoreColony(em, dto);
            BannerState now = Banners.Of(em);
            Assert.AreEqual(was.Place, now.Place, state);
            Assert.AreEqual(was.Capture, now.Capture, 1e-4f, state + ": the meter");
            Assert.AreEqual(was.Cell, now.Cell, state + ": the cell");
            Assert.AreEqual(was.Deadline, now.Deadline, 1e-6, state + ": the days");
            Assert.AreEqual(was.GroundSince, now.GroundSince, 1e-6, state);
            Assert.AreEqual(was.Raise, now.Raise, 1e-4f, state + ": the raising");
            Assert.AreEqual(was.Told, now.Told, state);
            Assert.AreEqual(was.DaysTold, now.DaysTold, state);
            Assert.AreEqual(carrierId, now.Carrier != Entity.Null ? em.GetComponentData<Hearth.Village.Villager>(now.Carrier).Id : 0, state + ": who carries it");
            if (hasChief) Assert.AreNotEqual(Entity.Null, Banners.Chief(em), state + ": the chief carrying it");
            Assert.IsFalse(em.HasComponent<ColonyDefeat>(Colony.Ensure(em)), state);
        }

        void SetTime(double seconds)
        {
            Entity colony = Colony.Ensure(_em);
            WorldTime t = _em.GetComponentData<WorldTime>(colony);
            t.Seconds = seconds;
            _em.SetComponentData(colony, t);
        }

        ColonyMessage MessageWith(string text)
        {
            using var q = _em.CreateEntityQuery(typeof(ColonyMessage));
            DynamicBuffer<ColonyMessage> log = _em.GetBuffer<ColonyMessage>(q.GetSingletonEntity());
            for (int i = log.Length - 1; i >= 0; i--)
                if (log[i].Text.ToString().Contains(text)) return log[i];
            Assert.Fail($"no message with \"{text}\"");
            return default;
        }
    }
}
