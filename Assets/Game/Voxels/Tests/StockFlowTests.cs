using System.Collections.Generic;
using System.Linq;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H3-5 B e C, a parte de regra: o movimento do estoque (StockFlow), "dura" e "Acabando", a carga que
    /// espera (WaitingSince) e o que a aba Travando guarda no save.
    /// </summary>
    public class StockFlowTests
    {
        TravelWorld _w;
        EntityManager Em => _w.Em;
        Entity Home => Colony.Ensure(Em);

        [SetUp]
        public void SetUp()
        {
            _w = new TravelWorld("StockFlowTests");
            _w.Village();
        }

        [TearDown]
        public void TearDown() => _w?.Dispose();

        static double Day => WorldTime.DayLength;
        static double Hour => WorldTime.DayLength / 24.0;

        /// <summary>O instante de uma hora de um dia (o primeiro dia é 1).</summary>
        static double At(int day, double hour) => (day - 1) * Day + hour * Hour;

        Entity Pile(int3 min, int2 size, params (Item item, int count)[] goods)
        {
            Entity pile = StockpileOps.Create(Em, min, size);
            foreach ((Item item, int count) in goods) StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), item, count);
            return pile;
        }

        void Fed()
        {
            using var q = Em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all) _w.Rested(v);
        }

        int Rows(Item item, FlowCause cause, bool into)
        {
            int n = 0;
            foreach (StockFlow r in Em.GetBuffer<StockFlow>(Home, true)) if (r.Item == item && r.Cause == cause) n += into ? r.In : r.Out;
            return n;
        }

        /// <summary>
        /// H3-5, aceite 4: em quase três dias de vida da vila (comer, fazer, construir, guardar, vender,
        /// estragar), para cada item, final = inicial + entradas − saídas; e tudo com a causa dita.
        /// </summary>
        [Test]
        public void TheFlow_Closes_ForEveryItem_AfterThreeDaysOfVillageLife()
        {
            Pile(_w.Banner + new int3(-3, 0, 3), new int2(3, 3), (Item.Log, 60), (Item.Bread, 40), (Item.Stone, 20), (Item.Fish, 6));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, PartKind.Workbench, _w.Banner + new int3(3, 0, -8), 0, out _, built: true));
            var people = new List<Entity>
            {
                _w.Villager(_w.Banner + new int3(1, 0, -2), Profession.Carpenter, 11),
                _w.Villager(_w.Banner + new int3(2, 0, -2), Profession.Worker, 12),
                _w.Villager(_w.Banner + new int3(3, 0, -2), Profession.Worker, 13),
            };
            _w.SetNow(At(3, 0.1));
            _w.Tick(2);
            ColonyStock start = Colony.Stock(Em);
            Assert.IsTrue(Em.HasComponent<StockLedger>(Home), "o registro começou");
            Em.GetBuffer<StockFlow>(Home).Clear();
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f, CalendarRate = 4f });

            ProductionApi.AddOrder(Em, Recipes.Making(Item.Hoe), OrderMode.Once, 4);
            Assert.IsTrue(ConstructionApi.SubmitWall(Em, _w.Banner + new int3(-2, 0, -12), _w.Banner + new int3(2, 0, -12), 2, BlockIds.Planks, out _).Ok);
            StockpileOps.Drop(Em, Item.Stone, 7, _w.Banner + new int3(0, 0, -5));
            StockpileOps.Drop(Em, Item.Berries, 5, _w.Banner + new int3(1, 0, -6), FlowCause.Bought);
            bool sold = false;
            double end = At(5, 23.5);
            for (int i = 0; i < 6000 && _w.Now < end; i++)
            {
                // Comem quando têm fome; o sono não é o assunto.
                foreach (Entity v in people) { VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v); n.Energy = 1f; Em.SetComponentData(v, n); }
                _w.Tick();
                if (!sold && _w.Now > At(4, 12)) sold = Trade.TakeFromStock(Em, Item.Log, 3);
            }
            Assert.GreaterOrEqual(_w.Now, end);
            ColonyStock now = Colony.Stock(Em);
            var into = new int[ColonyStock.ItemCount];
            var outOf = new int[ColonyStock.ItemCount];
            foreach (StockFlow r in Em.GetBuffer<StockFlow>(Home, true))
            {
                into[(int)r.Item] += r.In;
                outOf[(int)r.Item] += r.Out;
                Debug.Log($"[Fluxo] dia {r.Day} · {r.Item} · {r.Cause}: +{r.In} −{r.Out}");
            }
            for (int k = 0; k < ColonyStock.ItemCount; k++)
                Assert.AreEqual(start.Get((Item)k) + into[k] - outOf[k], now.Get((Item)k), $"{(Item)k}: inicial + entradas − saídas");
            Assert.Greater(Rows(Item.Bread, FlowCause.Eaten, false) + Rows(Item.Fish, FlowCause.Eaten, false) + Rows(Item.Berries, FlowCause.Eaten, false), 0, "comido");
            Assert.GreaterOrEqual(Rows(Item.Log, FlowCause.Recipe, false), 8, "usado em receita: 2 toras por enxada");
            Assert.AreEqual(4, Rows(Item.Hoe, FlowCause.Crafted, true), "feito em oficina");
            Assert.Greater(Rows(Item.Log, FlowCause.Works, false), 0, "usado em obra");
            Assert.AreEqual(3, Rows(Item.Log, FlowCause.Sold, false), "vendido");
            Assert.AreEqual(7, Rows(Item.Stone, FlowCause.Gathered, true), "guardado do chão");
            Assert.AreEqual(5, Rows(Item.Berries, FlowCause.Bought, true), "comprado");
            foreach (StockFlow r in Em.GetBuffer<StockFlow>(Home, true))
                Assert.AreNotEqual(FlowCause.Other, r.Cause, $"{r.Item} mudou sem causa dita (+{r.In} −{r.Out})");
        }

        /// <summary>Gasta tanto de um item da pilha numa hora de cada dia.</summary>
        void Spend(Entity pile, Item item, int count, FlowCause cause)
        {
            Assert.AreEqual(count, StockpileOps.Withdraw(Em.GetBuffer<StockpileSlot>(pile), item, count));
            StockFlows.TakeFrom(Em, pile, item, cause, count);
        }

        /// <summary>
        /// H3-5, aceite 5: com saída de 10 por dia e 15 em estoque, dura 1,5 dia e está "Acabando", com a
        /// linha na aba Travando. O que saiu e voltou não conta; comida, móvel e o que se gastou num dia só
        /// não viram linha; com menos de 6 horas de registro não há conta.
        /// </summary>
        [Test]
        public void TenADayWithFifteenLeft_LastsADayAndAHalf_AndIsRunningOut()
        {
            Entity pile = Pile(_w.Banner + new int3(-3, 0, 3), new int2(4, 4), (Item.Coal, 45), (Item.Clay, 30), (Item.Bread, 60), (Item.Hide, 9));
            _w.Villager(_w.Banner + new int3(1, 0, -2), Profession.Worker, 21);
            // Um registro novo, começado à meia-noite do dia 5.
            Em.RemoveComponent<StockLedger>(Home);
            Em.GetBuffer<StockFlow>(Home).Clear();
            StockSystem stock = _w.World.GetExistingSystemManaged<StockSystem>();
            void Clock(double seconds) { _w.SetNow(seconds - TravelWorld.Dt); stock.Update(); }
            Clock(At(5, 0));
            Clock(At(5, 5));
            Assert.AreEqual(0, StockFlows.Summaries(Em, Home).Count, "menos de 6 horas: sem conta");
            for (int day = 5; day <= 7; day++)
            {
                Clock(At(day, 8));
                Spend(pile, Item.Coal, 10, day == 6 ? FlowCause.Works : FlowCause.Recipe);
                Spend(pile, Item.Bread, 19, FlowCause.Eaten);
                Clock(At(day, 9));
                if (day != 6) continue;
                Spend(pile, Item.Hide, 9, FlowCause.Recipe); // num dia só
                Spend(pile, Item.Clay, 9, FlowCause.Works); // levou 9, trouxe 9 de volta
                StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Clay, 9);
                StockFlows.Put(Em, Home, Item.Clay, FlowCause.Moved, 9);
            }
            Clock(At(8, 0) - 1);
            Dictionary<Item, FlowSummary> all = StockFlows.Summaries(Em, Home);
            FlowSummary coal = all[Item.Coal];
            Assert.AreEqual(15, Colony.Stock(Em).Get(Item.Coal));
            Assert.AreEqual(10f, coal.UsedPerDay, 0.05f, "10 por dia");
            Assert.AreEqual(-10f, coal.PerDay, 0.05f, "entrada menos saída");
            Assert.AreEqual(1.5f, coal.Lasts(15), 0.01f, "dura 1,5 dia");
            Assert.IsTrue(coal.RunningOut(15), "Acabando");
            Assert.IsFalse(coal.RunningOut(21), "com 2 dias ou mais, não");
            Assert.AreEqual(0f, all[Item.Clay].UsedPerDay, 1e-4f, "o que voltou não foi gasto");
            Assert.IsTrue(float.IsPositiveInfinity(all[Item.Clay].Lasts(30)), "sem gasto, sem prazo");

            var stuck = new Bottlenecks();
            stuck.Refresh(Em, force: true);
            List<Bottleneck> lines = stuck.Lines.FindAll(l => l.Kind == BottleneckKind.RunningOut);
            Assert.AreEqual(1, lines.Count, "só o carvão: " + string.Join(", ", lines.Select(l => l.Item.ToString())));
            Assert.AreEqual(Item.Coal, lines[0].Item);
            StringAssert.EndsWith("1,5 dia", lines[0].Detail);

            // No quarto dia, o primeiro já saiu da conta.
            Clock(At(8, 8));
            Spend(pile, Item.Coal, 3, FlowCause.Recipe);
            foreach (StockFlow r in Em.GetBuffer<StockFlow>(Home, true)) Assert.Greater(r.Day, 5, "só os 3 últimos dias");
        }

        /// <summary>O que muda na pilha sem ninguém dizer por quê entra como "outro", e a conta continua fechando.</summary>
        [Test]
        public void AChangeNobodyExplains_IsCountedAsOther()
        {
            Entity pile = Pile(_w.Banner + new int3(-3, 0, 3), new int2(3, 3), (Item.Coal, 20));
            _w.Tick(2);
            Em.GetBuffer<StockFlow>(Home).Clear();
            StockpileOps.Withdraw(Em.GetBuffer<StockpileSlot>(pile), Item.Coal, 6);
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Clay, 4);
            _w.Tick(2);
            Assert.AreEqual(6, Rows(Item.Coal, FlowCause.Other, false));
            Assert.AreEqual(4, Rows(Item.Clay, FlowCause.Other, true));
        }

        // ------------------------------------------------------------------ carga esperando

        Bottleneck? Line(Bottlenecks stuck, BottleneckKind kind)
        {
            stuck.Refresh(Em, force: true);
            foreach (Bottleneck b in stuck.Lines) if (b.Kind == kind) return b;
            return null;
        }

        /// <summary>
        /// A carga no chão espera desde que caiu: com 12 horas vira a linha "Carga esperando", com o lugar
        /// dela e, sem ninguém que carregue, isso dito. Guardada, a linha sai. A peça marcada com o material
        /// no estoque também espera.
        /// </summary>
        [Test]
        public void ALoadOnTheGround_IsALineAfterTwelveHours_AndGoesWhenItIsPutAway()
        {
            Entity worker = _w.Villager(_w.Banner + new int3(1, 0, -2), Profession.Worker, 31);
            Villager who = Em.GetComponentData<Villager>(worker);
            who.CanHaul = false;
            Em.SetComponentData(worker, who);
            double dropped = At(4, 6);
            _w.SetNow(dropped);
            int3 at = _w.Banner + new int3(0, 0, -5);
            Entity load = StockpileOps.Drop(Em, Item.Stone, 3, at);
            Assert.AreEqual(dropped, Em.GetComponentData<GroundItem>(load).WaitingSince, 1e-6);
            _w.SetNow(dropped + 4 * Hour);
            Assert.AreEqual(load, StockpileOps.Drop(Em, Item.Stone, 2, at), "a mesma pilha");
            Assert.AreEqual(dropped, Em.GetComponentData<GroundItem>(load).WaitingSince, 1e-6, "que espera desde a primeira");

            var stuck = new Bottlenecks();
            _w.SetNow(dropped + 11.9 * Hour);
            Assert.IsNull(Line(stuck, BottleneckKind.WaitingLoad), "antes de 12 horas, não");
            _w.SetNow(dropped + 13.5 * Hour);
            Bottleneck? line = Line(stuck, BottleneckKind.WaitingLoad);
            Assert.IsNotNull(line);
            Assert.AreEqual("Carga esperando há 13 horas", line.Value.Title);
            StringAssert.Contains(ItemCatalog.CountName(Item.Stone, 5), line.Value.Detail);
            StringAssert.EndsWith("ninguém carrega", line.Value.Detail);
            Assert.AreEqual(at, line.Value.Spot, "o clique leva até ela");
            // A ordem da tabela: a carga antes do item sem lugar.
            int place = stuck.Lines.FindIndex(l => l.Kind == BottleneckKind.WaitingLoad);
            for (int i = 0; i < place; i++) Assert.Less((int)stuck.Lines[i].Kind, (int)BottleneckKind.NoPlace);

            // Alguém passa a carregar: guardada, a linha sai.
            who = Em.GetComponentData<Villager>(worker);
            who.CanHaul = true;
            Em.SetComponentData(worker, who);
            for (int i = 0; i < 2000 && Em.Exists(load); i++) { Fed(); _w.Tick(); }
            for (int i = 0; i < 400 && Em.GetComponentData<Carrying>(worker).Count > 0; i++) { Fed(); _w.Tick(); }
            Assert.IsNull(Line(stuck, BottleneckKind.WaitingLoad), "guardada");
        }

        [Test]
        public void APieceWhoseMaterialNobodyBrings_WaitsToo_AndAMissingItemDoesNot()
        {
            Entity worker = _w.Villager(_w.Banner + new int3(1, 0, -2), Profession.Worker, 32);
            Villager who = Em.GetComponentData<Villager>(worker);
            who.CanBuild = who.CanHaul = false; // ninguém leva o material
            Em.SetComponentData(worker, who);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, PartKind.Workbench, _w.Banner + new int3(3, 0, -8), 0, out Entity bench, built: false));
            ObjectBuild b = Em.GetComponentData<ObjectBuild>(bench);
            Assert.Greater(b.Need1, 0);
            _w.SetNow(At(4, 6));
            var stuck = new Bottlenecks();
            ColonyStock had = Colony.Stock(Em);
            Colony.SetStock(Em, default);
            Assert.IsNull(Line(stuck, BottleneckKind.WaitingLoad));
            _w.SetNow(At(4, 20));
            Assert.IsNull(Line(stuck, BottleneckKind.WaitingLoad), "sem o item no estoque, falta o item, não quem carregue");
            had.Set(b.Cost1, 10);
            Colony.SetStock(Em, had);
            Assert.IsNull(Line(stuck, BottleneckKind.WaitingLoad), "a espera começa agora");
            _w.SetNow(At(5, 9));
            Bottleneck? line = Line(stuck, BottleneckKind.WaitingLoad);
            Assert.IsNotNull(line, "13 horas com o material no estoque");
            Assert.AreEqual(b.Cost1, line.Value.Item);
        }

        // ------------------------------------------------------------------ save

        /// <summary>
        /// H3-5, aceite 13 (a parte sem tela): o movimento dos 3 dias, a carga que espera, o tempo das
        /// coisas paradas e as linhas silenciadas vão no save e voltam iguais, sem contar de novo o estoque.
        /// </summary>
        [Test]
        public void TheSave_KeepsTheFlow_TheWaitingLoads_TheTimes_AndTheSilencedLines()
        {
            Entity pile = Pile(_w.Banner + new int3(-3, 0, 3), new int2(4, 4), (Item.Coal, 45));
            Entity worker = _w.Villager(_w.Banner + new int3(1, 0, -2), Profession.Worker, 41);
            Villager who = Em.GetComponentData<Villager>(worker);
            who.CanHaul = false;
            Em.SetComponentData(worker, who);
            _w.SetNow(At(4, 6));
            _w.Tick(2);
            Em.GetBuffer<StockFlow>(Home).Clear(); // sem a entrada da pilha montada pelo teste
            Spend(pile, Item.Coal, 10, FlowCause.Recipe);
            Entity load = StockpileOps.Drop(Em, Item.Clay, 3, _w.Banner + new int3(0, 0, -5), FlowCause.Bought);
            double dropped = Em.GetComponentData<GroundItem>(load).WaitingSince;
            Entity order = ProductionApi.AddOrder(Em, Recipes.Making(Item.Hoe), OrderMode.Once, 1);
            ProductionOrder o = Em.GetComponentData<ProductionOrder>(order);
            o.Blocked = "falta bancada";
            Em.SetComponentData(order, o);
            var stuck = new Bottlenecks();
            stuck.Refresh(Em, force: true);
            Bottleneck bed = stuck.Lines.Find(l => l.Kind == BottleneckKind.NoBed);
            stuck.Silence(bed.Key);
            _w.SetNow(At(4, 9));

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            using var back = new TravelWorld("StockFlowTests.Volta");
            EntityManager r = back.Em;
            GameSave.RestoreColony(r, dto);
            Entity home = Colony.Ensure(r);
            Assert.AreEqual(Em.GetComponentData<StockLedger>(Home).Since, r.GetComponentData<StockLedger>(home).Since, 1e-6, "desde quando se registra");
            Assert.AreEqual(Em.GetBuffer<StockFlow>(Home).Length, r.GetBuffer<StockFlow>(home).Length);
            back.World.GetExistingSystemManaged<StockSystem>().Update();
            int used = 0;
            foreach (StockFlow f in r.GetBuffer<StockFlow>(home, true))
            {
                if (f.Item == Item.Coal && f.Cause == FlowCause.Recipe) used += f.Out;
                Assert.IsFalse(f.Cause == FlowCause.Other && f.Item == Item.Coal, "carregar não é movimento");
            }
            Assert.AreEqual(10, used, "o que se gastou antes");

            GroundItem kept = default;
            using (var q = r.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp)) foreach (GroundItem g in all) if (g.Item == Item.Clay) kept = g;
            Assert.AreEqual(dropped, kept.WaitingSince, 1e-6, "a carga espera desde a mesma hora");
            Assert.AreEqual(FlowCause.Bought, kept.From, "e sabe de onde veio");

            var again = new Bottlenecks();
            again.Refresh(r, force: true);
            Assert.IsTrue(again.Lines.Exists(l => l.Key == bed.Key), "a mesma linha, com a mesma chave");
            Assert.IsTrue(again.IsSilenced(bed.Key), "e continua silenciada");
            Assert.IsFalse(again.Lines.Exists(l => l.Kind == BottleneckKind.OrdersStopped), "o pedido parado há 3 horas: ainda não");
            back.SetNow(At(4, 12.2));
            again.Refresh(r, force: true);
            Assert.IsTrue(again.Lines.Exists(l => l.Kind == BottleneckKind.OrdersStopped), "6 horas somadas antes e depois do save");
            back.SetNow(At(7, 7));
            again.Refresh(r, force: true);
            Assert.IsFalse(again.IsSilenced(bed.Key), "3 dias depois de silenciada, volta");
        }

        // ------------------------------------------------------------------ T-025 · aceites 1, 2 e 6

        /// <summary>A conta da hora até o fim (no jogo ela sai em fatias, uma por chamada).</summary>
        void TheHour(Bottlenecks stuck) { do stuck.Refresh(Em); while (stuck.Working); }

        /// <summary>
        /// Aceite 1: tirada toda a comida de um posto, a linha dele aparece no recálculo da hora seguinte.
        /// Aceite 6: o que está no chão sem pilha que aceite vira linha depois de 6 horas.
        /// </summary>
        [Test]
        public void APostWithoutFood_IsALineWithinTheHour_AndAThingWithNoPlaceAfterSix()
        {
            Entity post = Settlements.Found(Em, _w.FarFeet);
            _w.Tick(160);
            int3 AtPost(int across, int along) => new int3(_w.Banner.x + across, _w.Banner.y, _w.Far.y + along);
            for (int i = 0; i < 2; i++) Settlements.SetHome(Em, _w.Villager(AtPost(i, 2), Profession.Worker, (uint)(51 + i)), post);
            Entity pile = Pile(AtPost(-3, 4), new int2(2, 2), (Item.Bread, 40));
            _w.SetNow(At(4, 6));
            _w.Tick(2);
            var stuck = new Bottlenecks();
            TheHour(stuck);
            Assert.IsFalse(stuck.Lines.Exists(l => l.Kind == BottleneckKind.NoFood && l.Place == post), "com pão, não");
            StockpileOps.Withdraw(Em.GetBuffer<StockpileSlot>(pile), Item.Bread, 40);
            Stockpile only = Em.GetComponentData<Stockpile>(pile);
            only.Allowed = 1ul << (int)Item.Bread; // a pilha do posto só aceita pão
            Em.SetComponentData(pile, only);
            StockpileOps.Drop(Em, Item.Stone, 4, AtPost(2, 6));
            _w.Tick(2);
            TheHour(stuck);
            Assert.IsFalse(stuck.Lines.Exists(l => l.Kind == BottleneckKind.NoFood && l.Place == post), "a lista é da última hora");
            _w.SetNow(At(4, 7.1));
            TheHour(stuck); // sem forçar: o recálculo da hora
            Assert.IsTrue(stuck.Lines.Exists(l => l.Kind == BottleneckKind.NoFood && l.Place == post), "em até 1 hora, a falta de comida do posto");
            Assert.IsFalse(stuck.Lines.Exists(l => l.Kind == BottleneckKind.NoPlace));
            _w.SetNow(At(4, 12.5));
            TheHour(stuck);
            Assert.IsFalse(stuck.Lines.Exists(l => l.Kind == BottleneckKind.NoPlace), "5 horas e meia sem lugar: ainda não");
            _w.SetNow(At(4, 13.6));
            TheHour(stuck);
            Bottleneck line = stuck.Lines.Find(l => l.Kind == BottleneckKind.NoPlace);
            Assert.AreEqual(post, line.Place, "depois de 6 horas, a linha do posto");
            Assert.AreEqual(Item.Stone, line.Item);
            Assert.IsFalse(stuck.Lines.Exists(l => l.Kind == BottleneckKind.WaitingLoad && l.Place == post), "o que não tem lugar não é carga esperando");
        }

        /// <summary>Aceite 2: cinco pedidos parados pelo mesmo motivo são uma linha só, com a contagem e o motivo, depois de 6 horas.</summary>
        [Test]
        public void FiveOrdersStoppedForTheSameReason_AreOneLine_WithTheCountAndTheReason()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, PartKind.Workbench, _w.Banner + new int3(3, 0, -8), 0, out _, built: true));
            _w.Villager(_w.Banner + new int3(1, 0, -2), Profession.Carpenter, 61);
            using (var q = Em.CreateEntityQuery(typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles) StockpileOps.Withdraw(Em.GetBuffer<StockpileSlot>(p), Item.Log, 9999);
            var orders = new List<Entity>();
            for (int i = 0; i < 5; i++) orders.Add(ProductionApi.AddOrder(Em, Recipes.Making(Item.Hoe), OrderMode.Once, 1));
            _w.SetNow(At(4, 8));
            for (int i = 0; i < 400 && orders.Exists(e => Em.GetComponentData<ProductionOrder>(e).Blocked.Length == 0); i++) { Fed(); _w.Tick(); }
            string why = Em.GetComponentData<ProductionOrder>(orders[0]).Blocked.ToString();
            foreach (Entity e in orders) Assert.AreEqual(why, Em.GetComponentData<ProductionOrder>(e).Blocked.ToString(), "todos pelo mesmo motivo");
            Assert.IsNotEmpty(why);
            var stuck = new Bottlenecks();
            double from = _w.Now;
            Assert.IsNull(Line(stuck, BottleneckKind.OrdersStopped));
            _w.SetNow(from + 5.9 * Hour);
            Assert.IsNull(Line(stuck, BottleneckKind.OrdersStopped), "antes de 6 horas, não");
            _w.SetNow(from + 6.1 * Hour);
            Line(stuck, BottleneckKind.OrdersStopped);
            List<Bottleneck> lines = stuck.Lines.FindAll(l => l.Kind == BottleneckKind.OrdersStopped);
            Assert.AreEqual(1, lines.Count, "uma linha só");
            Assert.AreEqual("5 pedidos parados", lines[0].Title);
            Assert.AreEqual(why, lines[0].Detail, "com o motivo");
        }

        /// <summary>
        /// H3-5 B, as marcas: "Encalhado" com mais de 40 e nenhuma saída em 5 dias; "Parou de entrar" no fim do
        /// dia em que nada entrou, tendo entrado nos dois antes; "Sem lugar". Os dias parados vão no save.
        /// </summary>
        [Test]
        public void TheMarks_StuckAfterFiveDays_StoppedComingAtTheEndOfTheDay_NoRoom()
        {
            Entity pile = Pile(_w.Banner + new int3(-3, 0, 3), new int2(4, 4), (Item.Clay, 50), (Item.Coal, 50), (Item.Hide, 30));
            Em.RemoveComponent<StockLedger>(Home);
            Em.GetBuffer<StockFlow>(Home).Clear();
            Em.GetBuffer<StockLastOut>(Home).Clear();
            StockSystem stock = _w.World.GetExistingSystemManaged<StockSystem>();
            void Clock(double seconds) { _w.SetNow(seconds - TravelWorld.Dt); stock.Update(); }
            void Comes(int n)
            {
                StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Hide, n);
                StockFlows.Put(Em, Home, Item.Hide, FlowCause.Gathered, n);
            }
            StockMark Of(Item item, double hour) =>
                StockFlows.Marks(StockFlows.Summaries(Em, Home).TryGetValue(item, out FlowSummary s) ? s : default, Colony.Stock(Em).Get(item), false, (float)hour);
            Clock(At(5, 1));
            Clock(At(7, 8));
            Spend(pile, Item.Coal, 5, FlowCause.Recipe);
            Clock(At(8, 8)); Comes(3);
            Clock(At(9, 8)); Comes(3);
            Clock(At(9, 19));
            Assert.AreEqual(StockMark.None, Of(Item.Clay, 19), "4 dias parado: ainda não");
            Clock(At(10, 10));
            Assert.AreEqual(StockMark.Stuck, Of(Item.Clay, 10), "50 de barro sem sair há 5 dias");
            Assert.AreEqual(StockMark.None, Of(Item.Coal, 10), "o carvão saiu há 3 dias");
            Assert.AreEqual(StockMark.None, Of(Item.Hide, 10), "de manhã ainda pode entrar");
            Clock(At(10, 19));
            Assert.AreEqual(StockMark.StoppedComing, Of(Item.Hide, 19), "entrou nos dois dias antes e hoje não");
            Assert.AreEqual("Parou de entrar", StockFlows.MarkName(StockMark.StoppedComing));
            Assert.AreEqual("Sem lugar", StockFlows.MarkName(StockFlows.Marks(default, 5, true, 10f) | StockMark.Stuck), "a mais grave");

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            using var back = new TravelWorld("StockFlowTests.Marcas");
            GameSave.RestoreColony(back.Em, dto);
            Assert.AreEqual(5, StockFlows.Summaries(back.Em, Colony.Ensure(back.Em))[Item.Clay].StillDays, "os dias parados voltam com o save");
        }
    }
}
