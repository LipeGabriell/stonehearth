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
            MedidaDeTempo.Conferir("a capital de 24 e duas cidades", average, cpu / frames, 10.0, slow, 8, frames);
        }

        /// <summary>
        /// H3-5, aceite 12: a capital de 24 e três cidades de 12 (com o caminho Expansão cabem quatro
        /// postos), estoque variado, três dias de movimento em cada lugar, cargas no chão, obras, pedidos e
        /// cercados: o recálculo da hora da aba Travando e as contas da aba Estoque, em milissegundos.
        /// </summary>
        [Test]
        public void TheHourlyPanel_WithACapitalAndThreeCities_StaysUnderTwoMilliseconds()
        {
            using var w = new StreamWorld("CityPanel");
            EntityManager em = w.Em;
            w.World.CreateSystemManaged<OutpostSystem>();
            StreamAnchors.SetCamera(em, w.Column(w.Banner.xz), 4);
            Entity pile = ColonySetup.StartColony(em, w.Banner, 9, villagers: 24);
            Entity colony = Colony.Ensure(em);
            TownPaths.Set(em, new ColonyPaths { Chosen = 1 << (int)TownPath.Expansion });
            WorldTime clock = em.GetComponentData<WorldTime>(colony);
            clock.Seconds = 6.5 * WorldTime.DayLength;
            em.SetComponentData(colony, clock);
            Item[] goods = { Item.Log, Item.Stone, Item.Coal, Item.Clay, Item.Grain, Item.Bread, Item.Hide, Item.Wool, Item.IronBar, Item.HerbalTea, Item.Berries, Item.Meat };
            void Fill(Entity p) { foreach (Item g in goods) StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(p), g, 40); }
            Fill(pile);
            var places = new System.Collections.Generic.List<Entity> { colony };
            foreach (int2 at in new[] { w.Far, w.OpenLandAway(300, 250f), w.OpenLandAway(260, 200f) })
            {
                int y = TerrainGenerator.SurfaceHeight(at.x, at.y, w.Context) + 1;
                bool far = true;
                foreach (Entity other in places) far &= math.distance((float2)em.GetComponentData<Settlement>(other).Centre.xz, at) >= OutpostRules.MinDistance;
                Entity post = Outposts.FoundForTests(em, new int3(far ? at.x : at.x - 170, y, at.y), null);
                Assert.AreNotEqual(Entity.Null, post, "a cidade " + places.Count);
                Outpost o = em.GetComponentData<Outpost>(post);
                Entity place = o.Place;
                Entity cityPile = StockpileOps.Create(em, o.Site + new int3(2, 0, 2), new int2(5, 5));
                Fill(cityPile);
                Entity mayor = Entity.Null;
                for (int i = 0; i < PorCidade; i++)
                {
                    Entity v = ColonySetup.SpawnVillager(em, "Cidade", o.Site + new int3(-3 + i % 6, 0, 4 + i / 6), Profession.Worker, (uint)(40 + places.Count * 20 + i));
                    Settlements.SetHome(em, v, place);
                    if (mayor == Entity.Null) mayor = v;
                }
                Cities.CharterForTests(em, post, mayor);
                places.Add(place);
            }
            for (int i = 0; i < 20; i++) w.Tick();
            foreach (Entity place in places)
            {
                int3 at = em.GetComponentData<Settlement>(place).Centre;
                for (int day = 5; day <= 7; day++)
                    foreach (Item g in goods)
                        foreach (FlowCause cause in new[] { FlowCause.Gathered, FlowCause.Recipe, FlowCause.Works, FlowCause.Moved, FlowCause.Eaten })
                            em.GetBuffer<StockFlow>(place).Add(new StockFlow { Day = day, Item = g, Cause = cause, In = 5, Out = 4 });
                for (int i = 0; i < 25; i++) StockpileOps.Drop(em, goods[i % goods.Length], 3, at + new int3(i % 5, 0, 6 + i / 5));
                for (int i = 0; i < 4; i++) ProductionApi.AddOrder(em, i, OrderMode.Once, 2, settlement: place);
                Pens.Create(em, at + new int3(-9, 0, -9), new int2(6, 6), AnimalKind.Sheep);
                for (int i = 0; i < 3; i++) MechanicsApi.TryPlace(em, PartKind.Chair, at + new int3(i * 2, 0, -6), 0, out _, built: false, check: false);
            }
            for (int i = 0; i < 10; i++) w.Tick();

            var stuck = new Bottlenecks();
            var takes = new System.Collections.Generic.List<double>();
            var stock = new System.Collections.Generic.List<double>();
            double first = 0;
            for (int i = 0; i < 200; i++)
            {
                var one = System.Diagnostics.Stopwatch.StartNew();
                stuck.Refresh(em, force: true);
                double ms = one.Elapsed.TotalMilliseconds;
                if (i == 0) first = ms; // o primeiro compila o código (só no editor)
                else takes.Add(ms);
                one.Restart();
                foreach (Entity place in places) StockFlows.Summaries(em, place);
                if (i > 0) stock.Add(one.Elapsed.TotalMilliseconds);
            }
            takes.Sort();
            stock.Sort();
            Debug.Log($"[Stress] aba Travando com a capital e três cidades ({stuck.Lines.Count} linhas): mediana {takes[takes.Count / 2]:0.00} ms, p95 {takes[takes.Count * 95 / 100]:0.00} ms, pior {takes[takes.Count - 1]:0.00} ms, o primeiro {first:0.0} ms; "
                      + $"contas do estoque: mediana {stock[stock.Count / 2]:0.00} ms, pior {stock[stock.Count - 1]:0.00} ms");
            // No jogo a conta da hora sai em fatias, uma por chamada: as mesmas linhas, e pouco em cada quadro.
            stuck.Refresh(em, force: true);
            string whole = string.Join("|", stuck.Lines.ConvertAll(l => l.Key));
            // Um passo por chamada, 60 vezes: a mediana de cada passo (um pico isolado é do computador, não da conta).
            stuck.SliceMs = 0.0;
            var steps = new System.Collections.Generic.List<System.Collections.Generic.List<double>>();
            for (int hour = 0; hour < 60; hour++)
            {
                clock = em.GetComponentData<WorldTime>(colony);
                clock.Seconds += BottleneckRules.EveryHours * WorldTime.DayLength / 24.0;
                em.SetComponentData(colony, clock);
                int step = 0;
                do
                {
                    var one = System.Diagnostics.Stopwatch.StartNew();
                    stuck.Refresh(em);
                    if (hour > 0)
                    {
                        while (steps.Count <= step) steps.Add(new System.Collections.Generic.List<double>());
                        steps[step].Add(one.Elapsed.TotalMilliseconds);
                    }
                    step++;
                } while (stuck.Working);
                if (hour == 0) Assert.AreEqual(whole, string.Join("|", stuck.Lines.ConvertAll(l => l.Key)), "em fatias, as mesmas linhas");
            }
            double heaviest = 0;
            string each = "";
            foreach (var one in steps) { one.Sort(); heaviest = math.max(heaviest, one[one.Count / 2]); each += $" {one[one.Count / 2]:0.00}"; }
            Debug.Log($"[Stress] a conta da hora em {steps.Count} passos, o mais pesado {heaviest:0.00} ms ({each.Trim()}): até {BottleneckRules.SliceMs + heaviest:0.00} ms num quadro");
            Assert.Less(BottleneckRules.SliceMs + heaviest + stock[stock.Count / 2], 2.0, "abaixo de 2 ms no quadro em que roda");
        }
    }
}
