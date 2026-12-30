using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-11, lote 5: os tamanhos do acampamento orc, o que o faz crescer e encolher, e a paliçada
    /// (aceites 8 e 9, no que não depende do lar).</summary>
    public class OrcCampTierTests
    {
        const float Day = WorldTime.DayLength;

        static OrcCamp Camp(CampTier tier, int warriors, float supply) => new OrcCamp
        {
            Started = true, ChiefAlive = true, Tier = tier, Warriors = warriors, Supply = supply, GrowAt = CampTiers.GrowEvery(tier) * Day,
        };

        /// <summary>Um acampamento que ninguém incomoda, dia a dia, até o tamanho pedido: o dia em que chega (-1: não chega).</summary>
        static int Until(ref OrcCamp c, CampTier wanted, CampTier allowed, int days, System.Action<int> each = null)
        {
            for (int hour = 1; hour <= days * 24; hour++)
            {
                double now = hour * Day / 24.0;
                OrcCamps.AddSupply(ref c, CampTiers.HuntPerDay(c.Tier) / 24f);
                CampTiers.Grow(ref c, now);
                if (hour % 24 != 0) continue;
                CampTiers.Day(ref c, allowed, now);
                Assert.LessOrEqual(c.Tier, allowed);
                Assert.LessOrEqual(c.Warriors, CampTiers.MostWarriors(c.Tier));
                each?.Invoke(hour / 24);
                if (c.Tier == wanted) return hour / 24;
            }
            return -1;
        }

        [Test]
        public void LeftAlone_ASettledCampBecomesAFortress_AndNoMore()
        {
            OrcCamp c = Camp(CampTier.Settled, 10, 75f);
            int day = Until(ref c, CampTier.Fortress, CampTier.Fortress, 120);
            Debug.Log($"[MedidaClãs] estabelecido vira fortaleza no dia {day}");
            Assert.That(day, Is.InRange(15, 35), "a conta do papel dá entre 20 e 25");
            Assert.AreEqual(-1, Until(ref c, CampTier.Citadel, CampTier.Fortress, 120), "a cidadela é do lar");
        }

        [Test]
        public void TheFrontCamp_NeverPassesTheSizeOfThePhase()
        {
            using var world = new World("OrcCampTierTests");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            var front = new OrcCamp { Front = true };
            Assert.AreEqual(CampTier.Small, CampTiers.Allowed(em, front), "num mundo de teste ninguém cresce");
            foreach (var (phase, most) in new[] { (1, CampTier.Small), (2, CampTier.Small), (3, CampTier.Settled), (4, CampTier.Settled), (5, CampTier.Fortress), (6, CampTier.Fortress) })
            {
                Fame.Set(em, new Notoriety { Phase = phase, Day = 1, Forced = true });
                Assert.AreEqual(most, CampTiers.Allowed(em, front), $"fase {phase}");
                OrcCamp c = Camp(CampTier.Small, 8, 100f);
                Until(ref c, CampTier.Citadel, most, 90);
                Assert.AreEqual(most, c.Tier, $"fase {phase}: chega lá e para");
            }
        }

        [Test]
        public void ItShrinks_AfterFiveDaysWithFewWarriors_OrWithTheDepotBurntTwice()
        {
            OrcCamp c = Camp(CampTier.Settled, 3, 100f);
            c.GrowAt = double.MaxValue;
            for (int d = 1; d <= CampTiers.LowDays - 1; d++) Assert.AreEqual(CampChange.None, CampTiers.Day(ref c, CampTier.Settled, d * Day));
            Assert.AreEqual(CampChange.Shrank, CampTiers.Day(ref c, CampTier.Settled, CampTiers.LowDays * Day));
            Assert.AreEqual(CampTier.Small, c.Tier);
            Assert.LessOrEqual(c.Supply, CampTiers.MostSupply(CampTier.Small));

            c = Camp(CampTier.Fortress, 20, 200f);
            Assert.IsFalse(CampTiers.Burnt(ref c, 1 * Day));
            Assert.IsTrue(CampTiers.Burnt(ref c, 9 * Day), "duas vezes em dez dias");
            Assert.AreEqual(CampTier.Settled, c.Tier);
            Assert.IsFalse(CampTiers.Burnt(ref c, 30 * Day));
            Assert.IsFalse(CampTiers.Burnt(ref c, 45 * Day), "longe uma da outra, não");
            Assert.AreEqual(CampTier.Settled, c.Tier);
        }

        [Test]
        public void TheSizeGoesIntoTheSaveAndBack()
        {
            using var world = new World("OrcCampTierSave");
            EntityManager em = world.EntityManager;
            OrcCamp c = Camp(CampTier.Fortress, 17, 133f);
            c.Fence = CampTier.Settled;
            c.FullFor = 2;
            c.LowFor = 1;
            c.WorkEnds = 77;
            c.BurntAt = 55;
            c.DayAt = 99;
            OrcCamps.Put(em, c);
            string json = JsonUtility.ToJson(OrcCampSave.Capture(em));
            using var back = new World("OrcCampTierBack");
            OrcCampSave.Restore(back.EntityManager, JsonUtility.FromJson<OrcCampSave>(json));
            OrcCamp b = OrcCamps.FrontCamp(back.EntityManager);
            Assert.AreEqual((c.Tier, c.Fence, c.FullFor, c.LowFor), (b.Tier, b.Fence, b.FullFor, b.LowFor));
            Assert.AreEqual((c.WorkEnds, c.BurntAt, c.DayAt), (b.WorkEnds, b.BurntAt, b.DayAt));
            Assert.AreEqual(133f, b.Supply, "o suprimento de fortaleza não é cortado no de pequeno");
        }

        /// <summary>A paliçada no mundo: toras em volta, duas aberturas de três blocos por onde se anda, e quem mora lá sai.</summary>
        [Test, Timeout(600000)]
        public void ASettledCamp_StandsBehindAPalisade_WithTwoWaysIn()
        {
            using var w = new TravelWorld("OrcCampTierWorld");
            EntityManager em = w.Em;
            w.Village();
            int2 at = w.Far + new int2(CampTiers.Radius(CampTier.Settled) + TravelWorld.RoadHalfWidth + 3, 0);
            int flat = CampTiers.Radius(CampTier.Settled) + 4;
            for (int z = -flat; z <= flat; z++)
            for (int x = -flat; x <= flat; x++)
            {
                int2 c = at + new int2(x, z);
                int surface = TerrainGenerator.SurfaceHeight(c.x, c.y, w.Context);
                for (int y = w.Banner.y; y <= math.max(surface, w.Banner.y) + 12; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(c.x, y, c.y), BlockIds.Air);
                for (int y = surface + 1; y < w.Banner.y; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(c.x, y, c.y), BlockIds.Stone);
            }
            w.Tick(2);
            Fame.Set(em, new Notoriety { Phase = 3, Day = 1, Forced = true });
            OrcCamp camp = OrcCamps.Founded(at, w.Now);
            camp.Alert = 0f;
            camp.Tier = CampTier.Settled;
            camp.Warriors = 12;
            OrcCamps.Put(em, camp);
            Defense.SetRules(em, new DefenseRules { Difficulty = Difficulty.Normal });
            for (int i = 0; i < 1200 && OrcCamps.FrontCamp(em).Fence != CampTier.Settled; i++) w.Tick();
            w.Tick(8);
            camp = OrcCamps.FrontCamp(em);
            Assert.AreEqual(CampTier.Settled, camp.Fence, "a paliçada foi posta");
            VoxelReader world = VoxelReader.Create(em);
            List<int2> ring = RaidSystem.FenceRing(camp, CampTier.Settled, w.Banner);
            Assert.AreEqual(8 * (CampTiers.Radius(CampTier.Settled) - 1) - 6, ring.Count, "o quadrado menos duas aberturas de três");
            int posts = 0;
            foreach (int2 c in ring) if (world.Block(new int3(c.x, camp.Center.y, c.y)) == CampRules.Timber && world.Block(new int3(c.x, camp.Center.y + 2, c.y)) == CampRules.Timber) posts++;
            Assert.GreaterOrEqual(posts, ring.Count * 9 / 10, "de pé quase toda");
            var outside = new int3(w.FarFeet.x, w.FarFeet.y, at.y);
            Assert.IsTrue(Nav.FindPath(ref world, camp.Center, new List<int3> { outside }, new List<int3>()), "sai-se por uma abertura");
            foreach (int2 side in new[] { new int2(1, 0), new int2(0, 1) })
                for (int k = -1; k <= 1; k++)
                    foreach (int s in new[] { -1, 1 })
                    {
                        int2 c = at + side * s * (CampTiers.Radius(CampTier.Settled) - 1) + new int2(side.y, side.x) * k;
                        if (ring.Contains(c)) continue;
                        for (int y = 0; y < 3; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(c.x, camp.Center.y + y, c.y), BlockIds.Bedrock);
                    }
            w.Tick(2);
            world = VoxelReader.Create(em);
            Assert.IsFalse(Nav.FindPath(ref world, camp.Center, new List<int3> { outside }, new List<int3>()), "tapadas as duas, a paliçada fecha");
        }
    }
}
