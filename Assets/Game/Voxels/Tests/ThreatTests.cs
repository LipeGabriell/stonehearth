using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-11, lote 4: a notoriedade, as seis fases e a agenda de ameaças (aceites 5 e 6).</summary>
    public class ThreatTests
    {
        const float Day = WorldTime.DayLength;
        World _world;
        EntityManager Em => _world.EntityManager;

        [SetUp]
        public void SetUp()
        {
            _world = new World("ThreatTests");
            Colony.Ensure(Em);
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        /// <summary>Aceite 5: as seis vilas de exemplo dão a notoriedade e a fase da tabela.</summary>
        [TestCase(6, 300, 0, 0, 0, 0, 0, 0, 4f, 1)]
        [TestCase(12, 900, 0, 0, 2, 0, 0, 2, 13f, 2)]
        [TestCase(25, 2400, 1, 0, 4, 4, 1, 6, 37f, 3)]
        [TestCase(35, 3300, 2, 0, 6, 6, 1, 8, 53f, 4)]
        [TestCase(45, 4500, 2, 0, 8, 8, 2, 11, 69.5f, 5)]
        [TestCase(60, 6000, 2, 1, 10, 10, 3, 17, 94f, 6)]
        public void TheExampleVillages_HaveTheNotorietyAndPhaseOfTheTable(int people, int value, int posts, int cities, int fighters, int militia, int engines, int wins, float sum, int phase)
        {
            NotorietyParts parts = NotorietyParts.Of(people, value, posts, cities, fighters, militia, engines, wins);
            Assert.AreEqual(sum, parts.Sum, 1e-3f);
            Assert.AreEqual(phase, NotorietyRules.PhaseFor(parts.Sum));
        }

        [Test]
        public void ThePhase_RisesOneAtATime_FiveDaysApart_AndDropsAfterThreeDaysWellBelow()
        {
            var n = new Notoriety { Phase = 1, PhaseAt = 0 };
            double last = 0;
            for (int day = 1; day <= 40; day++)
            {
                int was = n.Phase;
                Fame.Step(ref n, 95f, day * Day);
                if (n.Phase == was) continue;
                Assert.AreEqual(was + 1, n.Phase, "uma por vez");
                Assert.GreaterOrEqual(day * Day - last, NotorietyRules.DaysBetween * Day);
                last = day * Day;
            }
            Assert.AreEqual(6, n.Phase);
            // Quatro pontos abaixo do começo dela ainda seguram; seis, por três dias, não.
            for (int day = 41; day <= 50; day++) Fame.Step(ref n, NotorietyRules.StartOf(6) - 4f, day * Day);
            Assert.AreEqual(6, n.Phase);
            Fame.Step(ref n, NotorietyRules.StartOf(6) - 6f, 51 * Day);
            Fame.Step(ref n, NotorietyRules.StartOf(6) - 6f, 52 * Day);
            Assert.AreEqual(6, n.Phase, "dois dias ainda não");
            Fame.Step(ref n, NotorietyRules.StartOf(6) - 6f, 53 * Day);
            Assert.AreEqual(5, n.Phase);
        }

        [Test]
        public void TheBand_FollowsThePhase_AndNeverMoreThanTheCampHas()
        {
            for (int raids = 0; raids < 12; raids++)
                Assert.AreEqual(Combat.Strength(raids, Difficulty.Normal), ThreatRules.BandSize(2, raids, Difficulty.Normal, 20, false), "fases 1 e 2: a conta de sempre");
            Assert.AreEqual(8, ThreatRules.BandSize(3, 0, Difficulty.Normal, 20, false));
            Assert.AreEqual(5, ThreatRules.BandSize(3, 0, Difficulty.Normal, 20, true), "o chefe custa 4 dos 9");
            Assert.AreEqual(12, ThreatRules.BandSize(4, 0, Difficulty.Normal, 20, false));
            Assert.AreEqual(24, ThreatRules.BandSize(6, 0, Difficulty.Normal, 99, false));
            Assert.AreEqual(30, ThreatRules.BandSize(6, 0, Difficulty.Challenging, 99, false));
            Assert.AreEqual(3, ThreatRules.BandSize(6, 0, Difficulty.Normal, 3, false), "o menor entre a fase e o que há lá");
            for (int i = 0; i < 6; i++) Assert.AreEqual(RaiderKind.Raider, ThreatRules.Role(1, i));
            for (int phase = 3; phase <= 6; phase++)
            {
                bool digger = false;
                for (int i = 0; i < 9; i++) digger |= ThreatRules.Role(phase, i) == RaiderKind.Digger;
                Assert.IsTrue(digger, "com nove, um abre muralha");
            }
            int since = 0, longest = 0;
            for (uint i = 0; i < 400; i++)
            {
                bool banner = ThreatRules.BannerBand(since, math.hash(new uint2(7u, i)));
                Assert.IsFalse(banner && since == 0, "nunca dois seguidos");
                since = banner ? 0 : since + 1;
                longest = math.max(longest, since);
            }
            Assert.Less(longest, ThreatRules.BannerAtLeastEvery, "e um a cada quatro, no mínimo");
        }

        Entity Camp(ClanId clan, int2 at, bool far)
        {
            OrcCamp c = OrcCamps.Founded(at, 0);
            c.Clan = clan;
            c.Far = far;
            c.Built = true;
            c.Warriors = 8;
            c.Center = new int3(at.x, 10, at.y);
            return OrcCamps.Put(Em, c);
        }

        void Phase(int phase) => Fame.Set(Em, new Notoriety { Phase = phase, Day = 1, Forced = true });

        /// <summary>Aceite 6: em 200 dias, com cinco clãs e uma vila em guerra, na fase 6: nunca dois ataques grandes ao
        /// mesmo tempo, nunca mais de dois pequenos, e o descanso é respeitado.</summary>
        [Test]
        public void In200DaysWithFiveClansAndAWar_OneBigAttackAtATime_AtMostTwoSmall_AndTheRestIsKept()
        {
            Phase(6);
            Em.AddComponentData(Colony.Ensure(Em), new ColonyBanner { Cell = new int3(500, 10, 500) });
            var camps = new List<Entity>();
            for (int i = 0; i < 5; i++) camps.Add(Camp((ClanId)(1 + i), new int2(300 + i * 90, 400), i > 0));
            Entity soldier = Entity.Null;
            var ends = new double[5];
            double soldierEnds = 0, warAt = 6 * Day, lastBigEnd = -100 * Day, hour = Day / 24;
            bool bigBefore = false;
            int bands = 0, wars = 0;
            var went = new HashSet<int>();
            for (double now = 0; now < 200 * Day; now += hour)
            {
                WorldTime t = Em.GetComponentData<WorldTime>(Colony.Ensure(Em));
                t.Seconds = now;
                Em.SetComponentData(Colony.Ensure(Em), t);
                if (soldier != Entity.Null && now >= soldierEnds) { Em.DestroyEntity(soldier); soldier = Entity.Null; }
                for (int i = 0; i < 5; i++)
                {
                    OrcCamp c = Em.GetComponentData<OrcCamp>(camps[i]);
                    if (c.Band != BandPhase.None && now >= ends[i]) { c.Band = BandPhase.None; Em.SetComponentData(camps[i], c); }
                }
                Threats.Watch(Em, now);
                bool big = Threats.BigNow(Em);
                if (bigBefore && !big) lastBigEnd = now;
                bigBefore = big;
                // A guerra vizinha pede a vaga na hora dela; sem vaga, espera pronta.
                if (soldier == Entity.Null && now >= warAt && Threats.BigFree(Em, now))
                {
                    Assert.GreaterOrEqual(now - lastBigEnd, ThreatRules.RestDays(6, Difficulty.Normal) * Day - hour, "o descanso");
                    soldier = Em.CreateEntity(typeof(Raider), typeof(NeighbourSoldier));
                    soldierEnds = now + 10 * hour;
                    warAt = now + 8 * Day;
                    wars++;
                }
                for (int i = 0; i < 5; i++)
                {
                    OrcCamp c = Em.GetComponentData<OrcCamp>(camps[i]);
                    c.Alert = math.min(100f, c.Alert + 15f / 24f);
                    c.Supply = 80f;
                    Em.SetComponentData(camps[i], c);
                    if (c.Band != BandPhase.None || !OrcCamps.Ready(c) || !OrcCamps.MayGather(Em, c)) continue;
                    Assert.GreaterOrEqual(now - lastBigEnd, ThreatRules.RestDays(6, Difficulty.Normal) * Day - hour, "o descanso");
                    c.Band = BandPhase.Gathering;
                    c.BigAt = now;
                    c.Alert -= CampRules.AlertPerBand;
                    Em.SetComponentData(camps[i], c);
                    ends[i] = now + 20 * hour;
                    bands++;
                    went.Add(i);
                }
                int bigs = soldier != Entity.Null ? 1 : 0;
                foreach (Entity e in camps) if (Em.GetComponentData<OrcCamp>(e).Band != BandPhase.None) bigs++;
                Assert.LessOrEqual(bigs, 1, $"dia {now / Day:0.0}");
            }
            Assert.Greater(bands, 20);
            Assert.Greater(wars, 5, "a vila em guerra também tem a vez dela");
            Assert.Greater(went.Count, 2, "e mais de um clã ataca");
        }

        [TestCase(1)]
        [TestCase(2)]
        public void EarlyRoadAndPostBands_ShareOneSlot(int phase)
        {
            Phase(phase);
            Entity home = Camp(ClanId.CrimsonFang, new int2(100, 100), false);
            OrcCamp camp = Em.GetComponentData<OrcCamp>(home);
            Entity colony = Colony.Ensure(Em);
            Assert.IsTrue(Threats.SmallFree(Em, camp));
            Em.AddComponentData(colony, new PostBand { CampId = camp.CampId });
            Assert.IsFalse(Threats.SmallFree(Em, camp));
            Em.RemoveComponent<PostBand>(colony);
            Entity road = Em.CreateEntity(typeof(Raider), typeof(RoadBand));
            Em.SetComponentData(road, new Raider { CampId = camp.CampId });
            Assert.IsFalse(OrcCamps.MayGather(Em, camp, big: false));
            Em.DestroyEntity(road);
            Assert.IsTrue(OrcCamps.MayGather(Em, camp, big: false));
        }

        /// <summary>Da fase 3 em diante, dois ataques pequenos ao mesmo tempo, um por clã, mesmo com um grande em curso.</summary>
        [Test]
        public void SmallAttacks_TwoAtMost_OnePerClan()
        {
            Phase(3);
            Entity a = Camp(ClanId.CrimsonFang, new int2(100, 100), false), b = Camp(ClanId.WhiteWolf, new int2(400, 100), true), c = Camp(ClanId.BlackTide, new int2(100, 400), true);
            OrcCamp A() => Em.GetComponentData<OrcCamp>(a);
            OrcCamp B() => Em.GetComponentData<OrcCamp>(b);
            OrcCamp C() => Em.GetComponentData<OrcCamp>(c);
            OrcCamp big = A();
            big.Band = BandPhase.Out;
            Em.SetComponentData(a, big);
            Assert.IsTrue(OrcCamps.MayGather(Em, B(), big: false), "com um grande em curso, um pequeno ainda pode");
            Assert.IsFalse(OrcCamps.MayGather(Em, B()), "outro grande, não");
            Em.AddComponentData(Colony.Ensure(Em), new PostBand { CampId = B().CampId });
            Assert.IsFalse(OrcCamps.MayGather(Em, B(), big: false), "um por clã");
            Assert.IsTrue(OrcCamps.MayGather(Em, C(), big: false));
            Entity orc = Em.CreateEntity(typeof(Raider), typeof(RoadBand));
            Em.SetComponentData(orc, new Raider { CampId = C().CampId });
            Assert.IsFalse(OrcCamps.MayGather(Em, A(), big: false), "dois no máximo");
            Phase(2);
            Assert.IsFalse(OrcCamps.MayGather(Em, C(), big: false), "nas fases 1 e 2, um bando fora por vez");
        }

        /// <summary>O acampamento longe só ataca a vila da fase 3 em diante, perto; da 5, de onde estiver.</summary>
        [Test]
        public void AFarCamp_AttacksTheVillageFromPhaseThree()
        {
            Em.AddComponentData(Colony.Ensure(Em), new ColonyBanner { Cell = new int3(100, 10, 100) });
            Entity near = Camp(ClanId.WhiteWolf, new int2(600, 100), true), far = Camp(ClanId.BlackTide, new int2(900, 100), true);
            Phase(2);
            Assert.IsFalse(Threats.FarMay(Em, Em.GetComponentData<OrcCamp>(near)));
            Phase(3);
            Assert.IsTrue(Threats.FarMay(Em, Em.GetComponentData<OrcCamp>(near)));
            Assert.IsFalse(Threats.FarMay(Em, Em.GetComponentData<OrcCamp>(far)));
            Phase(5);
            Assert.IsTrue(Threats.FarMay(Em, Em.GetComponentData<OrcCamp>(far)));
        }

        [Test]
        public void TheTollRisesWithThePhase_AndIsRefusedAtTheEnd()
        {
            Entity camp = Camp(ClanId.CrimsonFang, new int2(100, 100), false);
            Entity colony = Colony.Ensure(Em);
            Em.AddComponentData(colony, new RaidWarning { CampId = Em.GetComponentData<OrcCamp>(camp).CampId, Strength = 3 });
            Phase(4);
            Assert.AreEqual(120, Defense.Toll(Em));
            Em.SetComponentData(colony, new Treasury { Coins = 100 });
            Assert.IsFalse(Defense.PayToll(Em, out string why));
            StringAssert.Contains("120", why);
            Phase(6);
            Em.SetComponentData(colony, new Treasury { Coins = 9999 });
            Assert.IsFalse(Defense.PayToll(Em, out _), "na fase 6 não aceitam");
            Phase(5);
            Assert.IsTrue(Defense.PayToll(Em, out why), why);
            Assert.AreEqual(9999 - 200, Em.GetComponentData<Treasury>(colony).Coins);
        }

        [Test]
        public void NotorietyAndAgenda_GoIntoTheSaveAndBack()
        {
            Fame.Set(Em, new Notoriety { Phase = 4, PhaseAt = 12, Day = 9, BelowDays = 2, WinPoints = 7f, Parts = NotorietyParts.Of(30, 900, 1, 0, 3, 2, 0, 7) });
            Threats.Set(Em, new ThreatAgenda { BigOut = true, FreeAt = 321 });
            string json = JsonUtility.ToJson(ThreatSave.Capture(Em));
            using var back = new World("ThreatBack");
            Colony.Ensure(back.EntityManager);
            ThreatSave.Restore(back.EntityManager, JsonUtility.FromJson<ThreatSave>(json));
            Notoriety a = Fame.Of(Em), b = Fame.Of(back.EntityManager);
            Assert.AreEqual(a.Phase, b.Phase);
            Assert.AreEqual(a.PhaseAt, b.PhaseAt);
            Assert.AreEqual(a.BelowDays, b.BelowDays);
            Assert.AreEqual(a.WinPoints, b.WinPoints);
            Assert.AreEqual(a.Parts.Sum, b.Parts.Sum, 1e-4f);
            Assert.IsTrue(Threats.Of(back.EntityManager).BigOut);
            Assert.AreEqual(321, Threats.Of(back.EntityManager).FreeAt);
        }
    }
}
