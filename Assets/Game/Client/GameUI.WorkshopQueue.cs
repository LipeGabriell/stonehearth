using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A fila da oficina: a coluna da direita das receitas (oficios-auto) e a fila inteira
    /// (oficios-fila), com arrastar para mudar a prioridade, pausar, cancelar e, ao lado, o pedido
    /// escolhido: a fase do trabalho, quem faz, a melhor peça que há no estoque, a urgência e a
    /// quantidade. O que se mostra sai do estado do pedido e da tarefa de quem o faz, nunca de frase.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>O pedido escolhido na fila.</summary>
        Entity _queueSelected;
        /// <summary>Só os pedidos parados (o painel Travando abre a fila assim).</summary>
        bool _ordersBlocked;

        enum CraftPhase { Fetching, Heating, Shaping, Quenching, Making }

        /// <summary>Um pedido nas mãos de alguém agora: quem, em que fase, quanto do lote já foi.</summary>
        struct InHand
        {
            public Entity Who;
            public CraftPhase Phase;
            public float Done;
            public int Others;
        }

        static string PhaseName(CraftPhase p) => p switch
        {
            CraftPhase.Heating => "Aquecendo",
            CraftPhase.Shaping => "Moldando",
            CraftPhase.Quenching => "Temperando",
            CraftPhase.Making => "Fazendo",
            _ => "Buscando material",
        };

        /// <summary>Quem está com cada pedido nas mãos (pela tarefa: os passos de VillagerSystem.DoCraft).</summary>
        static Dictionary<Entity, InHand> OrdersInHand(EntityManager em)
        {
            var hands = new Dictionary<Entity, InHand>();
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerTask), typeof(CraftBag));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                VillagerTask task = em.GetComponentData<VillagerTask>(v);
                Entity order = em.GetComponentData<CraftBag>(v).Order;
                if (task.Kind != TaskKind.Craft || order == Entity.Null) continue;
                if (hands.TryGetValue(order, out InHand held)) { held.Others++; hands[order] = held; continue; }
                RecipeDef r = Recipes.All[task.Index];
                var h = new InHand { Who = v };
                float Part(float share) => 1f - Mathf.Clamp01(task.Timer / Mathf.Max(0.01f, r.Seconds * share));
                switch (task.Step)
                {
                    case 5 when r.Forged:
                        h.Phase = CraftPhase.Shaping;
                        h.Done = Smithing.HeatShare + Smithing.ShapeShare * Part(Smithing.ShapeShare);
                        break;
                    case 5:
                        h.Phase = CraftPhase.Making;
                        h.Done = Part(1f);
                        break;
                    case 6:
                        h.Phase = CraftPhase.Heating;
                        h.Done = Smithing.HeatShare * Part(Smithing.HeatShare);
                        break;
                    case 7:
                        h.Phase = CraftPhase.Quenching;
                        h.Done = Smithing.HeatShare + Smithing.ShapeShare + Smithing.QuenchShare * Part(Smithing.QuenchShare);
                        break;
                    default:
                        h.Phase = task.Step == 4 ? (r.Forged ? CraftPhase.Heating : CraftPhase.Making) : CraftPhase.Fetching;
                        break;
                }
                hands[order] = h;
            }
            return hands;
        }

        /// <summary>O primeiro aldeão com um lote deste pedido na fila dele (null: ninguém).</summary>
        static string QueuedWith(EntityManager em, Entity order)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(QueuedCraft));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
                foreach (QueuedCraft job in em.GetBuffer<QueuedCraft>(v, true))
                    if (job.Order == order) return em.GetComponentData<Villager>(v).Name.ToString();
            return null;
        }

        /// <summary>Está parado por um motivo (não por ter sido pausado).</summary>
        static bool OrderStuck(in ProductionOrder o) => !o.Finished && !o.Paused && o.Blocked.Length > 0;

        /// <summary>O estado de um pedido em poucas palavras, e a cor.</summary>
        (string Text, Color Colour) OrderState(EntityManager em, Entity order, in ProductionOrder o, Dictionary<Entity, InHand> hands)
        {
            if (o.Finished) return ("Pronto", Cozy.Ganho);
            if (hands.TryGetValue(order, out InHand h))
                return ($"{PhaseName(h.Phase)} · {em.GetComponentData<Villager>(h.Who).Name}" + (h.Others > 0 ? $" e mais {h.Others}" : ""), Cozy.Ganho);
            if (o.Paused) return ("Pausado", Cozy.CremeSuave);
            Entity place = OrderArtisans.PlaceOf(em, o);
            if (o.Blocked.Length > 0)
            {
                // Com gente e oficina, o que para é o material: diz o que falta. No resto, o motivo do pedido.
                if (OrderArtisans.Unavailable(em, o, place, Settlements.Ordered(em).Count <= 1) == null && Recipes.Missing(em, o.Recipe) == null)
                    foreach ((Item item, int have, int need) in OrderArtisans.Inputs(em, order))
                        if (have < need) return ("Falta " + ItemCatalog.Name(item).ToLowerInvariant(), Cozy.Falta);
                return (Capital(o.Blocked.ToString()), Cozy.Falta);
            }
            if (o.Mode == OrderMode.KeepStock && o.Assigned == 0 && !o.Wants(Settlements.Stock(em, place))) return ("Estoque completo", Cozy.CremeSuave);
            string with = o.ArtisanId != 0 ? o.ArtisanName.ToString() : o.Assigned > 0 ? QueuedWith(em, order) : null;
            if (with != null) return ("Na fila de " + with, Cozy.CremeSuave);
            return ("Na fila", Cozy.CremeSuave);
        }

        static string OrderCount(in ProductionOrder o) => o.Mode switch
        {
            OrderMode.Once => $"{o.Made} / {o.Amount}",
            OrderMode.KeepStock => $"Manter {o.Amount}",
            _ => "Repetir",
        };

        /// <summary>Os pedidos desta oficina, na ordem da fila (os automáticos prontos somem sozinhos).</summary>
        List<Entity> WorkshopOrders(EntityManager em)
        {
            List<Entity> orders = ProductionApi.InOrder(em);
            orders.RemoveAll(e =>
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                return (o.Finished && o.Automatic) || !InWorkshop(Recipes.All[o.Recipe]);
            });
            return orders;
        }

        // ------------------------------------------------------------------ a coluna da direita

        VisualElement QueueCard(EntityManager em)
        {
            var card = Cozy.Cartao(14f);
            card.name = "oficina-fila";
            List<Entity> orders = WorkshopOrders(em);
            Dictionary<Entity, InHand> hands = OrdersInHand(em);
            int open = 0, busy = 0;
            foreach (Entity e in orders)
            {
                if (!em.GetComponentData<ProductionOrder>(e).Finished) open++;
                if (hands.ContainsKey(e)) busy++;
            }
            var head = Cozy.Row(0);
            head.style.marginBottom = 4;
            head.style.flexShrink = 0;
            Label title = Cozy.Heading("Fila de produção", 23f);
            title.style.flexGrow = 1;
            head.Add(title);
            head.Add(Cozy.Txt(open == 0 ? "" : open == 1 ? "1 pedido" : $"{open} pedidos", 16f));
            card.Add(head);
            ScrollView list = InnerScroll("rolagem-fila");
            card.Add(list);
            foreach (Entity e in orders)
            {
                Entity order = e;
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                RecipeDef r = Recipes.All[o.Recipe];
                (string state, Color colour) = OrderState(em, e, o, hands);
                VisualElement line = Cozy.LinhaGuia(Cozy.ItemIcon(r.Out, 42f), r.Name, state, colour, Cozy.Txt(OrderCount(o), 16f));
                line.name = "fila-" + order.Index;
                line.tooltip = state;
                line.pickingMode = PickingMode.Position;
                line.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); OpenQueue(order); });
                list.Add(line);
            }
            if (orders.Count == 0)
            {
                Label none = Cozy.Txt("Nenhum pedido.", 16f, Cozy.CremeSuave);
                none.name = "fila-vazia";
                list.Add(none);
            }
            var foot = Cozy.Row(0);
            foot.style.marginBottom = 0;
            foot.style.marginTop = 8;
            foot.style.flexShrink = 0;
            foot.Add(Cozy.Txt(busy > 0 ? $"{busy} em produção" : "", 15f, Cozy.CremeSuave));
            foot.Add(Cozy.Grow());
            Button manage = Cozy.BotaoGuia("Gerenciar fila", () => OpenQueue(Entity.Null));
            manage.name = "gerenciar-fila";
            foot.Add(manage);
            card.Add(foot);
            return card;
        }

        void OpenQueue(Entity order)
        {
            if (order != Entity.Null) _queueSelected = order;
            _ordersBlocked = false;
            _windowTab = QueueView;
            RenderWindow();
        }

        // ------------------------------------------------------------------ a fila inteira

        void QueueTab()
        {
            EntityManager em = Em;
            List<Entity> orders = WorkshopOrders(em);
            Dictionary<Entity, InHand> hands = OrdersInHand(em);
            float taken = 0f;
            if (!_craftFilter.HasValue && !_stationFilter.HasValue)
            {
                // De todas as oficinas (vinda do painel Travando): uma aba para cada uma com pedido.
                var trades = new List<Profession>();
                foreach (Entity e in orders)
                {
                    Profession p = Recipes.All[em.GetComponentData<ProductionOrder>(e).Recipe].Profession;
                    if (!trades.Contains(p)) trades.Add(p);
                }
                var tabs = Cozy.Row(0);
                tabs.name = "oficinas-abas";
                tabs.style.marginBottom = 8;
                foreach (Profession p in trades)
                {
                    Profession trade = p;
                    VisualElement tab = Cozy.Aba(WorkshopName(p), null, false, () => { _craftFilter = trade; RenderWindow(); });
                    VisualElement icon = Cozy.ProfessionIcon(p, 28f);
                    icon.style.marginRight = 7;
                    tab.Insert(0, icon);
                    tabs.Add(tab);
                }
                if (trades.Count > 0) { Add(tabs); taken = 52f; }
            }
            int stuck = 0;
            foreach (Entity e in orders) if (OrderStuck(em.GetComponentData<ProductionOrder>(e))) stuck++;
            if (_ordersBlocked) orders.RemoveAll(e => !OrderStuck(em.GetComponentData<ProductionOrder>(e)));
            if (!orders.Contains(_queueSelected)) _queueSelected = orders.Count > 0 ? orders[0] : Entity.Null;

            var columns = Cozy.Row(0);
            columns.name = "oficina-colunas";
            columns.style.marginBottom = 0;
            columns.style.alignItems = Align.Stretch;
            columns.style.height = WorkshopHeight(taken);
            VisualElement left = QueueList(em, orders, hands, stuck);
            left.style.flexGrow = 1.52f;
            left.style.flexShrink = 1;
            left.style.flexBasis = 0;
            left.style.minWidth = 0;
            left.style.marginRight = 14;
            columns.Add(left);
            VisualElement right = QueueDetail(em, hands, columns);
            right.style.flexGrow = 1;
            right.style.flexShrink = 1;
            right.style.flexBasis = 0;
            right.style.minWidth = 0;
            columns.Add(right);
            Add(columns);

            VisualElement hint = null;
            if (orders.Count > 1)
            {
                hint = Cozy.Row(0);
                hint.style.marginBottom = 0;
                VisualElement grip = Cozy.Simbolo(Cozy.Sinal.Pegador, Cozy.Rotulo, 16f);
                grip.style.marginRight = 11;
                hint.Add(grip);
                hint.Add(Cozy.Txt("Arraste para mudar a prioridade", 15f, Cozy.Rotulo));
            }
            Add(WorkshopFoot(hint, "Voltar às receitas", "voltar-receitas", () =>
            {
                if (!_craftFilter.HasValue && !_stationFilter.HasValue && _queueSelected != Entity.Null && Em.Exists(_queueSelected))
                    SelectOrderRecipe(Em.GetComponentData<ProductionOrder>(_queueSelected).Recipe);
                _windowTab = RecipesView;
                RenderWindow();
            }));
        }

        VisualElement QueueList(EntityManager em, List<Entity> orders, Dictionary<Entity, InHand> hands, int stuck)
        {
            var card = Cozy.Cartao(14f);
            card.name = "fila-lista";
            var head = Cozy.Row(0);
            head.style.marginBottom = 8;
            head.style.flexShrink = 0;
            Label title = Cozy.Heading("Fila de produção", 23f);
            title.style.flexGrow = 1;
            head.Add(title);
            VisualElement filter = Cozy.Seletor(new[] { "Todos", stuck > 0 ? $"Parados {stuck}" : "Parados" }, _ordersBlocked ? 1 : 0, i => { _ordersBlocked = i == 1; RenderWindow(); });
            filter[0].name = "fila-todos";
            filter[1].name = "fila-parados";
            filter.style.marginRight = 10;
            head.Add(filter);
            bool running = orders.Exists(e => { ProductionOrder o = em.GetComponentData<ProductionOrder>(e); return !o.Finished && !o.Paused; });
            bool any = orders.Exists(e => !em.GetComponentData<ProductionOrder>(e).Finished);
            Button hold = Cozy.BotaoGuia(running || !any ? "Pausar fila" : "Retomar fila", () =>
            {
                foreach (Entity e in orders) if (Em.Exists(e) && !Em.GetComponentData<ProductionOrder>(e).Finished) ProductionApi.SetPaused(Em, e, running);
                RenderWindow();
            }, antes: running || !any ? Cozy.Sinal.Pausa : Cozy.Sinal.Seguir, altura: 40f, ligado: any);
            hold.name = "fila-pausar";
            head.Add(hold);
            card.Add(head);

            ScrollView scroll = InnerScroll("rolagem-fila-inteira");
            card.Add(scroll);
            var rows = new List<(Entity Order, VisualElement Row)>();
            var mark = new VisualElement { name = "fila-marca", pickingMode = PickingMode.Ignore };
            mark.style.position = Position.Absolute;
            mark.style.left = mark.style.right = 0;
            mark.style.height = 4;
            mark.style.backgroundColor = Cozy.Selecao;
            mark.style.display = DisplayStyle.None;
            foreach (Entity e in orders)
            {
                Entity order = e;
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                VisualElement row = QueueRow(em, order, o, hands, order == _queueSelected);
                rows.Add((order, row));
                scroll.Add(row);
                VisualElement grip = row.Q("fila-pegador");
                if (grip != null && orders.Count > 1) DragOrder(grip, row, order, rows, mark);
            }
            if (orders.Count == 0)
            {
                Label none = Cozy.Txt(_ordersBlocked ? "Nenhum pedido parado." : "Nenhum pedido.", 16f, Cozy.CremeSuave);
                none.name = "fila-vazia";
                scroll.Add(none);
            }
            scroll.Add(mark);
            return card;
        }

        VisualElement QueueRow(EntityManager em, Entity order, in ProductionOrder o, Dictionary<Entity, InHand> hands, bool chosen)
        {
            RecipeDef r = Recipes.All[o.Recipe];
            (string state, Color colour) = OrderState(em, order, o, hands);
            Entity place = OrderArtisans.PlaceOf(em, o);
            if (place != Settlements.Village(em)) state += " · " + Settlements.Name(em, place);
            var right = Cozy.Row(0);
            right.style.marginBottom = 0;
            if (o.Urgent)
            {
                VisualElement hurry = Cozy.Icon("icons/urgente", Color.white, 22f);
                hurry.name = "fila-urgente";
                hurry.style.marginRight = 10;
                right.Add(hurry);
            }
            Label count = Cozy.Txt(OrderCount(o), 17f);
            count.style.width = 110;
            right.Add(count);
            if (!o.Finished)
            {
                bool paused = o.Paused;
                Button hold = Cozy.BotaoGuia("", () => { ProductionApi.SetPaused(Em, order, !paused); RenderWindow(); }, antes: paused ? Cozy.Sinal.Seguir : Cozy.Sinal.Pausa, altura: 38f);
                hold.name = "pedido-pausar-" + order.Index;
                hold.tooltip = paused ? "Retomar" : "Pausar";
                hold.style.marginRight = 7;
                right.Add(hold);
            }
            Button drop = Cozy.BotaoGuia("", () => { if (Em.Exists(order)) Em.DestroyEntity(order); RenderWindow(); }, antes: Cozy.Sinal.Fechar, altura: 38f);
            drop.name = "pedido-cancelar-" + order.Index;
            drop.tooltip = o.Finished ? "Tirar da lista" : "Cancelar o pedido";
            right.Add(drop);

            VisualElement row = Cozy.LinhaGuia(Cozy.ItemIcon(r.Out, 46f), r.Name, state, colour, right, 9f);
            row.name = "pedido-" + order.Index;
            row.tooltip = state;
            row.style.paddingLeft = row.style.paddingRight = 8;
            row.pickingMode = PickingMode.Position;
            if (!o.Finished)
            {
                var grip = new VisualElement { name = "fila-pegador", pickingMode = PickingMode.Position };
                grip.style.width = 30;
                grip.style.height = 46;
                grip.style.flexShrink = 0;
                grip.style.justifyContent = Justify.Center;
                grip.Add(Cozy.Simbolo(Cozy.Sinal.Pegador, Cozy.CremeSuave, 16f));
                row.Insert(0, grip);
            }
            else row.Insert(0, Cozy.Space(30f));
            if (chosen)
            {
                row.style.backgroundColor = Cozy.CelulaEscolhida;
                Cozy.Border(row, Cozy.Selecao, 2f);
                Cozy.BrilhoInterno(row, Cozy.CelulaBrilho);
            }
            row.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target is Button || (e.target as VisualElement)?.GetFirstAncestorOfType<Button>() != null) return;
                _queueSelected = order;
                RenderWindow();
            });
            return row;
        }

        /// <summary>Arrastar pelo pegador: a marca mostra onde o pedido vai cair.</summary>
        void DragOrder(VisualElement grip, VisualElement row, Entity order, List<(Entity Order, VisualElement Row)> rows, VisualElement mark)
        {
            int drop = -1; // antes desta linha; rows.Count: no fim
            bool held = false;
            void Stop(int pointer)
            {
                held = false;
                row.style.opacity = 1f;
                mark.style.display = DisplayStyle.None;
                if (grip.HasPointerCapture(pointer)) grip.ReleasePointer(pointer);
            }
            grip.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                held = true;
                drop = -1;
                row.style.opacity = 0.55f;
                grip.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            grip.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!held) return;
                drop = rows.Count;
                for (int i = 0; i < rows.Count; i++)
                    if (e.position.y < rows[i].Row.worldBound.center.y) { drop = i; break; }
                mark.style.top = (drop < rows.Count ? rows[drop].Row.layout.yMin : rows[rows.Count - 1].Row.layout.yMax) - 2f;
                mark.style.display = DisplayStyle.Flex;
            });
            grip.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!held) return;
                Stop(e.pointerId);
                if (drop >= 0) DropOrder(order, rows.ConvertAll(x => x.Order), drop);
            });
            grip.RegisterCallback<PointerCaptureOutEvent>(e => { if (held) Stop(e.pointerId); });
        }

        /// <summary>Solta um pedido antes da linha <paramref name="at"/> da lista mostrada (no fim: depois da última).</summary>
        void DropOrder(Entity order, List<Entity> shown, int at)
        {
            if (at < shown.Count) ProductionApi.Place(Em, order, shown[at], after: false);
            else ProductionApi.Place(Em, order, shown[shown.Count - 1], after: true);
            _queueSelected = order;
            RenderWindow();
        }

        /// <summary>O pedido escolhido na fila.</summary>
        VisualElement QueueDetail(EntityManager em, Dictionary<Entity, InHand> hands, VisualElement root)
        {
            var card = Cozy.Cartao(14f);
            card.name = "fila-pedido";
            Entity order = _queueSelected;
            if (order == Entity.Null || !em.Exists(order)) return card;
            ProductionOrder o = em.GetComponentData<ProductionOrder>(order);
            RecipeDef r = Recipes.All[o.Recipe];
            Entity place = OrderArtisans.PlaceOf(em, o);

            ScrollView top = InnerScroll("rolagem-fila-pedido");
            card.Add(top);
            var head = Cozy.Row(0);
            head.style.marginBottom = 8;
            VisualElement picture = Cozy.Vitrine(r.Out, 82f);
            picture.style.marginRight = 13;
            head.Add(picture);
            var about = Cozy.Column();
            about.style.flexGrow = 1;
            about.style.flexShrink = 1;
            about.style.flexBasis = 0;
            about.style.minWidth = 0;
            Label name = Cozy.Curto(Cozy.Heading(r.Name, 23f));
            name.tooltip = r.Name;
            about.Add(name);
            bool single = r.OutCount == 1;
            string turn = o.Finished ? $"{o.Made} de {o.Amount}"
                : o.Mode == OrderMode.Once ? (single ? $"{Mathf.Min(o.Made + 1, o.Amount)}ª peça de {o.Amount}" : $"{Mathf.Min(o.Made + 1, o.Amount)}º lote de {o.Amount}")
                : o.Mode == OrderMode.KeepStock ? $"{Settlements.Stock(em, place).Get(r.Out)} de {o.Amount} no estoque"
                : single ? (o.Made == 1 ? "1 peça feita" : $"{o.Made} peças feitas") : o.Made == 1 ? "1 lote feito" : $"{o.Made} lotes feitos";
            about.Add(Cozy.Txt(turn, 16f));
            if (o.Automatic) about.Add(Cozy.Txt("Pedido pela vila", 14f, Cozy.CremeSuave));
            head.Add(about);
            top.Add(head);

            if (hands.TryGetValue(order, out InHand h)) top.Add(CraftProgress(r, h));
            else if (!o.Finished)
            {
                // Ainda não começou: o material de um lote, com o que falta.
                List<(Item item, int have, int need)> inputs = OrderArtisans.Inputs(em, order);
                foreach ((Item item, int have, int need) in inputs)
                    top.Add(Cozy.LinhaIngrediente(item, null, need, have, compacta: true));
            }
            if (BestPiece(em, place, r.Out, out Piece best)) top.Add(PieceLine(best));
            if (o.Finished) return card;

            VisualElement maker = ArtisanBox(em, r, place, o.ArtisanId, root, (id, who) => OrderArtisans.Reserve(Em, order, id, who), o.ArtisanName.ToString());
            maker.style.marginBottom = 10;
            card.Add(maker);

            var last = Cozy.Row(0);
            last.style.marginBottom = 0;
            last.style.flexShrink = 0;
            if (o.Mode != OrderMode.Repeat)
            {
                Label amount = Cozy.Txt("Quantidade", 17f);
                amount.style.marginRight = 11;
                last.Add(amount);
                Button less = Cozy.BotaoGuia("−", () => { ProductionApi.SetAmount(Em, order, Em.GetComponentData<ProductionOrder>(order).Amount - 1); RenderWindow(); },
                    ligado: o.Amount > ProductionApi.LeastAmount(o), tamanho: 20f);
                less.name = "pedido-menos";
                last.Add(less);
                Label n = Cozy.Txt(o.Amount.ToString(), 18f);
                n.name = "pedido-quantidade";
                n.style.minWidth = 42;
                n.style.unityTextAlign = TextAnchor.MiddleCenter;
                last.Add(n);
                Button more = Cozy.BotaoGuia("+", () => { ProductionApi.SetAmount(Em, order, Em.GetComponentData<ProductionOrder>(order).Amount + 1); RenderWindow(); },
                    ligado: o.Amount < 99, tamanho: 20f);
                more.name = "pedido-mais";
                last.Add(more);
            }
            last.Add(Cozy.Grow());
            Button first = Cozy.BotaoGuia("", () => { ProductionApi.Move(Em, order, int.MinValue); RenderWindow(); }, antes: Cozy.Sinal.Topo);
            first.name = "pedido-topo";
            first.tooltip = "Para o começo da fila";
            first.style.marginRight = 7;
            last.Add(first);
            Button urgent = Cozy.BotaoGuia("Urgente", () => { ProductionApi.SetUrgent(Em, order, !Em.GetComponentData<ProductionOrder>(order).Urgent); RenderWindow(); },
                o.Urgent ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal);
            urgent.name = "pedido-urgente";
            urgent.tooltip = "Passa na frente do que os artesãos já têm para fazer.";
            last.Add(urgent);
            card.Add(last);
            return card;
        }

        /// <summary>A fase do lote nas mãos do artesão: quanto já foi e os passos (na forja, aquecer, moldar e temperar).</summary>
        static VisualElement CraftProgress(in RecipeDef r, in InHand h)
        {
            var box = Cozy.Poco(11f);
            box.name = "fila-progresso";
            box.style.marginBottom = 8;
            var line = Cozy.Row(0);
            line.style.marginBottom = 0;
            Label phase = Cozy.Txt(PhaseName(h.Phase), 17f);
            phase.style.flexGrow = 1;
            line.Add(phase);
            line.Add(Cozy.Txt($"{Mathf.RoundToInt(h.Done * 100f)}%", 17f));
            box.Add(line);
            var bar = new VisualElement();
            bar.style.height = 11;
            bar.style.marginTop = bar.style.marginBottom = 6;
            bar.style.backgroundColor = Cozy.BarraFundo;
            var fill = new VisualElement();
            fill.style.height = Length.Percent(100);
            fill.style.width = Length.Percent(Mathf.Clamp01(h.Done) * 100f);
            fill.style.backgroundColor = Cozy.Hex(0xAFCB77);
            bar.Add(fill);
            box.Add(bar);
            CraftPhase[] steps = r.Forged ? new[] { CraftPhase.Fetching, CraftPhase.Heating, CraftPhase.Shaping, CraftPhase.Quenching } : new[] { CraftPhase.Fetching, CraftPhase.Making };
            int now = System.Array.IndexOf(steps, h.Phase);
            var names = Cozy.Row(0);
            names.style.marginBottom = 0;
            names.style.justifyContent = Justify.SpaceBetween;
            for (int i = 0; i < steps.Length; i++)
            {
                string what = steps[i] switch { CraftPhase.Heating => "Aquecer", CraftPhase.Shaping => "Moldar", CraftPhase.Quenching => "Temperar", CraftPhase.Making => "Fazer", _ => "Buscar" };
                var step = Cozy.Row(0);
                step.style.marginBottom = 0;
                step.Add(Cozy.Txt(what, 14f, i < now ? Cozy.Ganho : i == now ? Cozy.Creme : Cozy.CremeSuave));
                if (i < now)
                {
                    VisualElement done = Cozy.Simbolo(Cozy.Sinal.Certo, Cozy.Ganho, 10f);
                    done.style.marginLeft = 5;
                    step.Add(done);
                }
                names.Add(step);
            }
            box.Add(names);
            return box;
        }

        /// <summary>A melhor peça deste item guardada no lugar (com autoria).</summary>
        static bool BestPiece(EntityManager em, Entity place, Item item, out Piece best)
        {
            best = default;
            bool any = false;
            foreach (Piece p in Pieces.Of(em, place))
                if (p.Item == item && (!any || p.Quality > best.Quality)) { best = p; any = true; }
            return any;
        }

        /// <summary>A qualidade na cor dela e quem fez a peça.</summary>
        static VisualElement PieceLine(in Piece p)
        {
            string by = p.MakerName.Length > 0 ? $"Feita por {p.MakerName}, {Professions.Name(p.MakerTrade).ToLowerInvariant()} {TradeLevels.Name(p.MakerLevel)}" : null;
            VisualElement line = Cozy.LinhaGuia(Cozy.ItemIcon(p.Item, 40f), "Melhor no estoque", by, Cozy.CremeSuave, null, 5f);
            var quality = Cozy.Row(0);
            quality.name = "peca-qualidade";
            quality.style.marginBottom = 0;
            var square = new VisualElement();
            square.style.width = square.style.height = 9;
            square.style.marginRight = 7;
            square.style.backgroundColor = Cozy.CorQualidade(p.Quality);
            quality.Add(square);
            quality.Add(Cozy.Txt(Cozy.NomeQualidade(p.Quality) + (p.Signed != 0 ? ", assinada" : ""), 16f, Cozy.CorQualidade(p.Quality)));
            line.Add(quality);
            return line;
        }
    }
}
