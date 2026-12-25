using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Load with two places alive far apart (BASE-1, acceptance 6): the village with 24 villagers
    /// under the camera, and an outpost 300 blocks away with 6 villagers and its anchor, loaded only
    /// as data. The frame budget is the one the forty-villager stress test keeps.
    /// </summary>
    [Category("Stress"), Category("Slow")]
    public class StreamLoadTests
    {
        [Test]
        public void TwentyFourAtHome_AndSixAtAnOutpost300Away_StayWithinTheFrameBudget()
        {
            using var w = new StreamWorld("StreamLoad");
            EntityManager em = w.Em;
            int2 home = w.Column(w.Banner.xz), far = w.Column(w.Far);
            StreamAnchors.SetCamera(em, home, 6); // the "Média" view
            Entity post = em.CreateEntity();
            Assert.IsTrue(StreamAnchors.Put(em, post, AnchorKind.Outpost, far));
            w.Tick(200);
            Entity pile = ColonySetup.StartColony(em, w.Banner, 9, villagers: 24);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Grain, 60);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Log, 60);
            ColonySetup.MarkNearbyTrees(em, w.Banner, 20);

            // The outpost: its own pile with food and wood, six villagers and trees to cut round it.
            VoxelReader reader = VoxelReader.Create(em);
            int y = TerrainGenerator.SurfaceHeight(w.Far.x, w.Far.y, w.Context) + 1;
            Assert.IsTrue(Nav.TryStandNear(ref reader, w.Far, y, 8, out int3 pileAt));
            Entity outpostPile = StockpileOps.Create(em, pileAt, new int2(4, 3));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(outpostPile), Item.Grain, 40);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(outpostPile), Item.Log, 20);
            reader = VoxelReader.Create(em);
            int placed = 0;
            for (int i = 0; i < 12 && placed < 6; i++)
            {
                if (!Nav.TryStandNear(ref reader, w.Far + new int2(-3 + i % 4 * 2, 3 + i / 4 * 2), y, 6, out int3 feet)) continue;
                ColonySetup.SpawnVillager(em, "Posto", feet, Profession.Worker, (uint)(20 + i));
                placed++;
            }
            Assert.AreEqual(6, placed, "six villagers at the outpost");
            ColonySetup.MarkNearbyTrees(em, pileAt, 20);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 1f / 30f, TimeScale = 1f });

            for (int i = 0; i < 90; i++) w.Tick(); // warm up
            var watch = new System.Diagnostics.Stopwatch();
            double worst = 0, cpu = 0;
            int slow = 0;
            const int frames = 1800;
            for (int i = 0; i < frames; i++)
            {
                long before = watch.ElapsedTicks;
                double cpuBefore = MedidaDeTempo.ProcessadorMs();
                watch.Start();
                w.Tick();
                watch.Stop();
                cpu += MedidaDeTempo.ProcessadorMs() - cpuBefore;
                double ms = (watch.ElapsedTicks - before) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                worst = System.Math.Max(worst, ms);
                if (ms > 16.0) slow++;
            }
            double average = watch.Elapsed.TotalMilliseconds / frames;
            w.Anchors.Counts(out int loaded, out int dataOnly, out string anchors);
            Debug.Log($"[Stress] 24 at home and 6 at an outpost 300 away: {average:0.00} ms a frame on average, worst {worst:0.0} ms, {slow} frames over 16 ms; "
                      + $"{loaded} columns loaded, {dataOnly} only data; anchors: {anchors}");
            Assert.IsTrue(w.Anchors.IsDataOnly(far), "the outpost stays only data, far from the camera");
            MedidaDeTempo.Conferir("24 na vila e 6 num posto a 300 blocos", average, cpu / frames, 10.0, slow, 8, frames);
        }

        /// <summary>H2-1, acceptance 10: the same load with the outpost founded and living (its own
        /// settlement, six residents cutting wood into its stock, the cart going to and fro).</summary>
        [Test]
        public void TwentyFourAtHome_AndAFoundedOutpostOfSixProducing_StayWithinTheFrameBudget()
        {
            using var w = new StreamWorld("StreamLoadOutpost");
            EntityManager em = w.Em;
            OutpostSystem posts = w.World.CreateSystemManaged<OutpostSystem>();
            int2 home = w.Column(w.Banner.xz), far = w.Column(w.Far);
            StreamAnchors.SetCamera(em, home, 6);
            int y = TerrainGenerator.SurfaceHeight(w.Far.x, w.Far.y, w.Context) + 1;
            Entity pile = ColonySetup.StartColony(em, w.Banner, 9, villagers: 24);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Grain, 60);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Log, 60);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Bread, 60);
            ColonySetup.MarkNearbyTrees(em, w.Banner, 20);
            Entity post = Outposts.FoundForTests(em, new int3(w.Far.x, y, w.Far.y), null);
            Assert.AreNotEqual(Entity.Null, post, "the outpost founded");
            Entity place = em.GetComponentData<Outpost>(post).Place;
            for (int i = 0; i < 200; i++) { w.Tick(); posts.Update(); }

            VoxelReader reader = VoxelReader.Create(em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, w.Far, y, 8, out int3 pileAt));
            Entity outpostPile = StockpileOps.Create(em, pileAt, new int2(4, 3));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(outpostPile), Item.Grain, 40);
            reader = VoxelReader.Create(em);
            int placed = 0;
            for (int i = 0; i < 12 && placed < 6; i++)
            {
                if (!Nav.TryStandNear(ref reader, w.Far + new int2(-3 + i % 4 * 2, 3 + i / 4 * 2), y, 6, out int3 feet)) continue;
                Settlements.SetHome(em, ColonySetup.SpawnVillager(em, "Posto", feet, Profession.Worker, (uint)(20 + i)), place);
                placed++;
            }
            Assert.AreEqual(6, placed, "six residents at the outpost");
            ColonySetup.MarkNearbyTrees(em, pileAt, 20);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 1f / 30f, TimeScale = 1f });

            for (int i = 0; i < 90; i++) { w.Tick(); posts.Update(); }
            var watch = new System.Diagnostics.Stopwatch();
            double worst = 0, cpu = 0;
            int slow = 0;
            const int frames = 1800;
            for (int i = 0; i < frames; i++)
            {
                long before = watch.ElapsedTicks;
                double cpuBefore = MedidaDeTempo.ProcessadorMs();
                watch.Start();
                w.Tick();
                posts.Update();
                watch.Stop();
                cpu += MedidaDeTempo.ProcessadorMs() - cpuBefore;
                double ms = (watch.ElapsedTicks - before) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                worst = System.Math.Max(worst, ms);
                if (ms > 16.0) slow++;
            }
            double average = watch.Elapsed.TotalMilliseconds / frames;
            Debug.Log($"[Stress] 24 at home and a founded outpost of 6 (cart {Outposts.CartStatus(em.GetComponentData<Outpost>(post))}): "
                      + $"{average:0.00} ms a frame on average, worst {worst:0.0} ms, {slow} frames over 16 ms");
            Assert.IsTrue(w.Anchors.IsDataOnly(far), "the outpost stays only data, far from the camera");
            Assert.AreEqual(OutpostPhase.Founded, em.GetComponentData<Outpost>(post).Phase, "still living");
            MedidaDeTempo.Conferir("24 na vila e um posto fundado de 6", average, cpu / frames, 10.0, slow, 8, frames);
        }
    }
}
