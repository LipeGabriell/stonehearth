using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H3-1 (o teste de carga de BASE-1 com cidades): a capital com 24 moradores sob a câmera e duas
    /// cidades cheias (12 cada) a 300 blocos, vivas como dados, com prefeito, mesa e o dia da cidade.
    /// </summary>
    [Category("Stress"), Category("Slow")]
    public class CityLoadTests
    {
        /// <summary>Moradores por cidade nesta medida: fixo, para a série não mudar com o teto (de teste) da cidade.</summary>
        const int PorCidade = 12;

        [Test]
        public void ACapitalAndTwoFullCities_StayWithinTheFrameBudget()
        {
            using var w = new StreamWorld("CityLoad");
            EntityManager em = w.Em;
            OutpostSystem posts = w.World.CreateSystemManaged<OutpostSystem>();
            CitySystem cities = w.World.CreateSystemManaged<CitySystem>();
            StreamAnchors.SetCamera(em, w.Column(w.Banner.xz), 6);
            Entity pile = ColonySetup.StartColony(em, w.Banner, 9, villagers: 24);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Grain, 60);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Log, 60);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Bread, 60);
            ColonySetup.MarkNearbyTrees(em, w.Banner, 20);
            Carts.Make(em, Carts.ParkingSpot(em));
            int2 second = w.OpenLandAway(300, 250f);
            var places = new[] { w.Far, second };
            var made = new Entity[2];
            for (int c = 0; c < 2; c++)
            {
                int y = TerrainGenerator.SurfaceHeight(places[c].x, places[c].y, w.Context) + 1;
                made[c] = Outposts.FoundForTests(em, new int3(places[c].x, y, places[c].y), null);
                Assert.AreNotEqual(Entity.Null, made[c], "a cidade " + c);
            }
            for (int i = 0; i < 260; i++) { w.Tick(); posts.Update(); }
            for (int c = 0; c < 2; c++)
            {
                Entity post = made[c];
                Entity place = em.GetComponentData<Outpost>(post).Place;
                int y = TerrainGenerator.SurfaceHeight(places[c].x, places[c].y, w.Context) + 1;
                VoxelReader reader = VoxelReader.Create(em);
                Assert.IsTrue(Nav.TryStandNear(ref reader, places[c], y, 8, out int3 pileAt));
                Entity cityPile = StockpileOps.Create(em, pileAt, new int2(4, 3));
                StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(cityPile), Item.Grain, 60);
                StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(cityPile), Item.Bread, 60);
                StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(cityPile), Item.Log, 40);
                reader = VoxelReader.Create(em);
                Entity mayor = Entity.Null;
                int placed = 0;
                for (int i = 0; i < 40 && placed < PorCidade; i++)
                {
                    if (!Nav.TryStandNear(ref reader, places[c] + new int2(-5 + i % 6 * 2, 3 + i / 6 * 2), y, 6, out int3 feet)) continue;
                    Entity v = ColonySetup.SpawnVillager(em, "Cidade", feet, Profession.Worker, (uint)(40 + c * 20 + i));
                    Settlements.SetHome(em, v, place);
                    if (mayor == Entity.Null) mayor = v;
                    placed++;
                }
                Assert.AreEqual(PorCidade, placed, "a gente da cidade");
                if (Nav.TryStandNear(ref reader, places[c] + new int2(6, -4), y, 6, out int3 deskAt))
                    MechanicsApi.TryPlace(em, PartKind.MayorDesk, deskAt, 0, out _, built: true, check: false);
                Cities.CharterForTests(em, post, mayor);
                Cities.SetDirective(em, post, CityDirective.Grow);
                Cities.OnCartArrived(em, post, true, 0, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds);
                ColonySetup.MarkNearbyTrees(em, pileAt, 20);
            }
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 1f / 30f, TimeScale = 1f });

            for (int i = 0; i < 90; i++) { w.Tick(); posts.Update(); cities.Update(); }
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
                cities.Update();
                watch.Stop();
                cpu += MedidaDeTempo.ProcessadorMs() - cpuBefore;
                double ms = (watch.ElapsedTicks - before) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                worst = System.Math.Max(worst, ms);
                if (ms > 16.0) slow++;
            }
            double average = watch.Elapsed.TotalMilliseconds / frames;
            Debug.Log($"[Stress] a capital de 24 e duas cidades de 12 a 300 blocos: {average:0.00} ms a frame on average, worst {worst:0.0} ms, {slow} frames over 16 ms; "
                      + $"cidades ligadas {Cities.LinkedCount(em)}");
            foreach (Entity post in made) Assert.IsTrue(Cities.IsCity(em, post), "as duas seguem cidades");
            // H3-5, aceite 12: o recálculo da hora da aba Travando (com o movimento do estoque).
            var stuck = new Bottlenecks();
            var takes = new System.Collections.Generic.List<double>();
            for (int i = 0; i < 40; i++)
            {
                var one = System.Diagnostics.Stopwatch.StartNew();
                stuck.Refresh(em, force: true);
                takes.Add(one.Elapsed.TotalMilliseconds);
            }
            takes.Sort();
            Debug.Log($"[Stress] o recálculo da aba Travando com a capital e duas cidades: mediana {takes[20]:0.00} ms, pior {takes[39]:0.00} ms, {stuck.Lines.Count} linhas");
            Assert.Less(takes[20], 2.0, "abaixo de 2 ms no quadro em que roda");
            MedidaDeTempo.Conferir("a capital de 24 e duas cidades", average, cpu / frames, 10.0, slow, 8, frames);
        }
    }
}
