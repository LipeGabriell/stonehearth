using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// As vilas vizinhas (interface lote 3; pranchas vizinhos-lista e vizinhos-tratado): a lista das
    /// conhecidas à esquerda e a escolhida à direita, com o que produz, o que procura, o pedido dela, as
    /// encomendas e o mercador que está na vila; em "Diplomacia", a relação, as propostas e quem as leva.
    /// O mapa é outra tela.
    /// </summary>
    public partial class GameUI
    {
        Entity _townChosen;
        bool _townDiplomacy, _townTrading;

        void TownsTab()
        {
            EntityManager em = Em;
            _windowTabs.Clear();
            _windowTabs.Add(NamedTab("Vilas conhecidas", !_townDiplomacy, "vizinhos-vilas", () => { _townDiplomacy = false; RenderWindow(); }));
            _windowTabs.Add(NamedTab("Diplomacia", _townDiplomacy, "vizinhos-diplomacia", () => { _townDiplomacy = true; RenderWindow(); }));
            _windowTabs.Add(NamedTab("Mapa", false, "vizinhos-mapa", () => SelectTab("Mapa"), last: true));

            var known = new List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Town)))
            using (var towns = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in towns) if (em.GetComponentData<Town>(e).Known) known.Add(e);
            if (known.Count == 0)
            {
                VisualElement empty = Cozy.Cartao(15f);
                empty.name = "vizinhos-vazio";
                var line = Cozy.Row(0);
                line.style.marginBottom = 0;
                var text = Cozy.Column();
                text.style.flexGrow = 1;
                text.Add(Cozy.Txt("Nenhuma vila conhecida", 18f));
                text.Add(Cozy.Txt("Quem descobre é o cartógrafo.", 15f, Cozy.CremeSuave));
                line.Add(text);
                line.Add(Cozy.BotaoGuia("Ver o mapa", () => SelectTab("Mapa")));
                empty.Add(line);
                Add(empty);
                return;
            }
            if (!known.Contains(_townChosen)) { _townChosen = known[0]; _townTrading = _townAnimals = false; }

            var columns = Cozy.Row(0);
            columns.style.marginBottom = 0;
            columns.style.alignItems = Align.FlexStart;
            var left = Cozy.Column();
            left.style.width = 332; // o nome de vila mais comprido, ao lado dos dois avisos
            left.style.flexShrink = 0;
            left.style.marginRight = 12;
            int2 banner = em.GetComponentData<ColonyBanner>(Colony.Ensure(em)).Cell.xz;
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            foreach (Entity e in known) left.Add(TownCard(em, e, banner, now));
            string fame = TownStances.Reputation(TownStances.Of(em));
            if (!string.IsNullOrEmpty(fame))
            {
                Label f = Cozy.Txt(fame, 14f, Cozy.CremeSuave, wrap: true);
                f.style.marginTop = 4;
                left.Add(f);
            }
            columns.Add(left);
            var right = Cozy.Column();
            right.name = "vizinho";
            right.style.flexGrow = 1;
            right.style.flexShrink = 1;
            right.style.flexBasis = 0;
            right.style.minWidth = 0;
            if (_townDiplomacy) DiplomacyDetail(_townChosen, right);
            else if (_townAnimals) TownAnimals(_townChosen, right); // EXTRA-7
            else if (_townTrading && Trade.TraderPresent(em, _townChosen)) TownMarket(_townChosen, right);
            else TownDetail(_townChosen, right);
            foreach (VisualElement card in right.Children()) card.style.marginBottom = 11;
            columns.Add(right);
            Add(columns);
        }

        /// <summary>Uma vila na lista: o que ela faz (o ícone), o nome, a relação e a direção.</summary>
        VisualElement TownCard(EntityManager em, Entity town, int2 banner, double now)
        {
            Town t = em.GetComponentData<Town>(town);
            bool on = town == _townChosen;
            var card = Cozy.Row(0);
            card.name = "vila-" + town.Index;
            card.style.marginBottom = 8;
            card.style.paddingLeft = card.style.paddingRight = 12;
            card.style.paddingTop = card.style.paddingBottom = 9;
            Color rest = on ? Cozy.Hex(0x654531) : Cozy.Hex(0x473325);
            card.style.backgroundColor = rest;
            Cozy.Border(card, on ? Cozy.Selecao : Cozy.Hex(0x281F17), 3f);
            VisualElement icon = Cozy.ItemIcon(t.Produces1, 40f);
            icon.style.marginRight = 12;
            card.Add(icon);
            var text = Cozy.Column();
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            text.style.minWidth = 0;
            text.Add(Cozy.Curto(Cozy.Txt(t.Name.ToString(), 17f)));
            string band = Diplomacy.BandShort(Diplomacy.Band(t, Diplomacy.Of(em, town), now));
            text.Add(Cozy.Curto(Cozy.Txt($"{band} · {DirectionName(t.Location - banner)}", 14f, Cozy.CremeSuave)));
            card.Add(text);
            if (t.RequestCount > 0) card.Add(Tagged(Cozy.Icone("notepad", 24f), "Fizeram um pedido"));
            if (Trade.TraderPresent(em, town)) card.Add(Tagged(Cozy.Icone("coins", 24f), "O mercador está na vila"));
            card.RegisterCallback<PointerEnterEvent>(_ => card.style.backgroundColor = Color.Lerp(rest, Color.white, 0.07f));
            card.RegisterCallback<PointerLeaveEvent>(_ => card.style.backgroundColor = rest);
            card.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); _townChosen = town; _townTrading = _townAnimals = false; RenderWindow(); });
            card.pickingMode = PickingMode.Position;
            return card;
        }

        static VisualElement Tagged(VisualElement icon, string tip)
        {
            icon.style.marginLeft = 6;
            icon.tooltip = tip;
            icon.pickingMode = PickingMode.Position;
            return icon;
        }

        static VisualElement TwoItems(Item a, Item b)
        {
            string text = $"{Capital(ItemCatalog.Plural(a))} e {ItemCatalog.Plural(b)}";
            return Cozy.Txt(text, 16f);
        }

        void TownDetail(Entity town, VisualElement into)
        {
            EntityManager em = Em;
            Town t = em.GetComponentData<Town>(town);
            ColonyStock stock = Colony.Stock(em);
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            int2 banner = em.GetComponentData<ColonyBanner>(colony).Cell.xz;
            int distance = Mathf.RoundToInt(math.distance((float2)Regions.Of(banner), (float2)Regions.Of(t.Location)));

            VisualElement about = Cozy.Quadro(t.Name.ToString(), Cozy.Familia.Vizinhos, $"{t.Population} moradores");
            about.name = "vila-ficha";
            about.Add(Cozy.Entrada(Cozy.Icone("tower", 32f), Capital(t.Description.ToString()), $"{Capital(DirectionName(t.Location - banner))}, a {distance} {(distance == 1 ? "região" : "regiões")}",
                Cozy.Txt(Capital(Trade.Mood(t)), 16f, t.Relation >= 0 ? Cozy.Ganho : Cozy.Falta)));
            VisualElement bar = Cozy.Medida((t.Relation + 1f) * 0.5f, t.Relation >= 0 ? Cozy.MedidaMel : Cozy.Falta);
            bar.style.marginTop = bar.style.marginBottom = 5;
            bar.tooltip = "Sobe com negócios e pedidos atendidos; cai um pouco quando um pedido fica sem resposta.";
            bar.pickingMode = PickingMode.Position;
            about.Add(bar);
            about.Add(Cozy.Entrada(Cozy.ItemIcon(t.Produces1, 32f), "Produzem", null, TwoItems(t.Produces1, t.Produces2), espaco: 3f));
            about.Add(Cozy.Entrada(Cozy.ItemIcon(t.Wants1, 32f), "Procuram", null, TwoItems(t.Wants1, t.Wants2), espaco: 3f));
            int buyPct = Mathf.RoundToInt((1.1f - 0.2f * t.Relation - 1f) * 100f);
            int sellPct = Mathf.RoundToInt((0.9f + 0.2f * t.Relation - 1f) * 100f);
            about.Add(Cozy.Entrada(Cozy.Icone("coins", 32f), "Mercador", $"A cada {Trade.VisitInterval(t).ToString("0.#", PtBr)} dias",
                Cozy.Txt($"Compra {buyPct:+0;−0;0}% · venda {sellPct:+0;−0;0}%", 16f), espaco: 3f));
            if (em.HasBuffer<TownResident>(town))
            {
                var who = new List<string>();
                foreach (TownResident r in em.GetBuffer<TownResident>(town))
                    if (r.Visits > 0) who.Add($"{r.Name}, {r.Visits} {(r.Visits == 1 ? "visita" : "visitas")}{(r.Friendship >= TownResident.AskFrom ? ", amigo" : "")}");
                if (who.Count > 0) about.Add(Cozy.Entrada(Cozy.Icone("people", 32f), "Quem já veio", string.Join(" · ", who), null, espaco: 3f));
            }
            if (t.Treaty)
            {
                double daysLeft = System.Math.Max(0, (t.TreatyDue - now) / WorldTime.DayLength);
                about.Add(Cozy.Entrada(Cozy.Icone("notepad", 32f), "Tratado de comércio", null, Cozy.Txt($"Próximo pedido em {daysLeft.ToString("0.#", PtBr)} dias", 16f, Cozy.Ganho), espaco: 3f));
            }
            if (t.Visitor.Active) TownCaravan(town, t, about);
            if (t.OnRoad) TownDelivery(town, t, about);
            else if (t.RequestCount > 0) TownRequest(town, t, about, stock, now);
            AnimalsEntry(town, about); // EXTRA-7
            if (t.Relation >= Spending.RareOrderFriendship)
            {
                int offered = 0, coins = em.GetComponentData<Treasury>(colony).Coins;
                foreach (Item r in Spending.Rare)
                {
                    if (r == t.Produces1 || r == t.Produces2 || offered++ >= Spending.RareOffers) continue;
                    Item wanted = r;
                    int price = Spending.RareOrderPrice(wanted);
                    Button order = Cozy.BotaoGuia($"{price} moedas", () =>
                    {
                        if (!Spending.OrderRare(Em, town, wanted, out string why)) Say("Não deu para encomendar: " + why);
                        RenderWindow();
                    }, altura: 34f, tamanho: 15f, ligado: coins >= price);
                    order.name = "encomendar-" + wanted;
                    about.Add(Cozy.Entrada(Cozy.ItemIcon(wanted, 32f), "Encomenda: " + ItemCatalog.Name(wanted).ToLowerInvariant(), $"Chega em {Spending.RareOrderDays:0} dias", order, espaco: 3f));
                }
            }
            if (Trade.TraderPresent(em, town))
            {
                var foot = Cozy.Row(0);
                foot.style.marginBottom = 0;
                foot.style.marginTop = 9;
                foot.Add(Cozy.Txt("O mercador está na vila", 15f, Cozy.CremeSuave));
                foot.Add(Cozy.Grow());
                Button trade = Cozy.BotaoGuia("Negociar", () => { _townTrading = true; RenderWindow(); }, Cozy.BotaoTipo.Escolhido, altura: 38f);
                trade.name = "vizinhos-negociar";
                foot.Add(trade);
                about.Add(foot);
            }
            into.Add(about);
        }

        /// <summary>H2-3: a caravana que vem é um grupo (mercador e guardas); em encontro, mandar ajuda.</summary>
        void TownCaravan(Entity town, in Town t, VisualElement about)
        {
            EntityManager em = Em;
            int3 cell = t.Visitor.Cell;
            Entity caravan = NeighbourCaravans.GroupOf(em, town);
            Entity met = caravan != Entity.Null ? em.GetComponentData<TravelGroup>(caravan).Meeting : Entity.Null;
            bool attack = met != Entity.Null && em.Exists(met) && em.HasComponent<TravelMeeting>(met);
            int guards = 0;
            if (caravan != Entity.Null)
                foreach (TravelMember x in em.GetBuffer<TravelMember>(caravan, true))
                    if (em.Exists(x.Member) && em.HasComponent<NeighbourFolk>(x.Member) && em.GetComponentData<NeighbourFolk>(x.Member).Guard) guards++;
            about.Add(Cozy.Entrada(Cozy.Icone("coins", 32f), attack ? "Caravana emboscada" : "Caravana a caminho da vila", guards == 1 ? "1 guarda" : $"{guards} guardas",
                Cozy.BotaoGuia("Ver", () => ShowOutpostLocation(cell), altura: 34f, tamanho: 15f), attack ? Cozy.Falta : (Color?)null, 3f));
            if (attack) about.Add(HelpRow(em.GetComponentData<TravelMeeting>(met).Cell));
        }

        /// <summary>H2-2: a carroça da entrega anda com um condutor; o estado é o do grupo dela.</summary>
        void TownDelivery(Entity town, in Town t, VisualElement about)
        {
            EntityManager em = Em;
            Entity cart = Entity.Null;
            foreach (Entity c in Carts.All(em)) if (em.GetComponentData<Cart>(c).Owner == town) cart = c;
            Entity ambush = Ambushes.MeetingOf(em, cart);
            string state = ambush != Entity.Null ? "Orcs na estrada" : t.RoadBlocked ? "Caminho bloqueado: espera e volta em até 1 dia" : AnimalTrade.OnlyFetching(em, cart) ? "Paga na chegada" : $"{t.RequestReward} moedas na chegada";
            string fetching = FetchText(em, cart); // EXTRA-7
            int3 cell = t.CartCell;
            var buttons = Cozy.Row(0);
            buttons.style.marginBottom = 0;
            Button see = Cozy.BotaoGuia("Ver", () => ShowOutpostLocation(cell), altura: 34f, tamanho: 15f);
            see.style.marginRight = 7;
            buttons.Add(see);
            // EXTRA-4: chamar de volta é na ficha do grupo, com o que se perde e o caminho da volta.
            Entity group = cart != Entity.Null ? em.GetComponentData<Cart>(cart).Group : Entity.Null;
            if (group != Entity.Null && em.Exists(group))
            {
                RecallBlock block = Recalls.Blocked(em, group);
                Button back = Cozy.BotaoGuia("Chamar de volta", () => { CloseWindow(); AbrirGrupo(group, chamar: true); }, altura: 34f, ligado: block == RecallBlock.None, tamanho: 15f);
                if (block != RecallBlock.None) back.tooltip = Capital(Recalls.Why(block));
                buttons.Add(back);
            }
            bool goods = t.RequestCount > 0 && !AnimalTrade.OnlyFetching(em, cart);
            string load = goods ? $"A caminho: {ItemCatalog.CountName(t.RequestItem, t.RequestCount)}" + (fetching.Length > 0 ? " · " + fetching.ToLowerInvariant() : "") : fetching.Length > 0 ? fetching : "Carroça na estrada";
            about.Add(Cozy.Entrada(goods || fetching.Length == 0 ? Cozy.ItemIcon(t.RequestItem, 32f) : Cozy.Icone("pasto", 32f), load, state, buttons,
                ambush != Entity.Null || t.RoadBlocked ? Cozy.Falta : Cozy.Ganho, 3f));
            if (ambush != Entity.Null) about.Add(HelpRow(em.GetComponentData<TravelMeeting>(ambush).Cell));
        }

        void TownRequest(Entity town, in Town t, VisualElement about, in ColonyStock stock, double now)
        {
            EntityManager em = Em;
            int have = stock.Get(t.RequestItem);
            Button send = Cozy.BotaoGuia("Enviar", () => { Trade.FulfilRequest(Em, town); RenderWindow(); }, Cozy.BotaoTipo.Confirmar, altura: 34f, tamanho: 15f, ligado: have >= t.RequestCount && now <= t.RequestUntil);
            send.name = "vizinhos-enviar";
            send.tooltip = "Vai de carroça. O pagamento é na chegada; o prazo vale para a saída.";
            var right = Cozy.Row(0);
            right.style.marginBottom = 0;
            Label count = Cozy.Parcial(t.RequestCount, have, 16f);
            count.style.marginRight = 12;
            right.Add(count);
            right.Add(send);
            about.Add(Cozy.Entrada(Cozy.ItemIcon(t.RequestItem, 32f), "Pedido: " + ItemCatalog.CountName(t.RequestItem, t.RequestCount), $"{t.RequestReward} moedas", right, espaco: 3f));
            // O caminho guardado da linha com esta vila (EXTRA-2) e a escolta da carroça que vai levar (H2-3).
            var road = Cozy.Row(0);
            road.style.marginBottom = 0;
            road.style.marginTop = 6;
            road.style.flexWrap = Wrap.Wrap;
            road.Add(WayButton("vila:" + t.Name, t.Name.ToString(), Carts.ParkingSpot(em), Trade.TownGate(em, t), true, RenderWindow, line: town));
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyBanner>(colony))
            {
                Entity free = Carts.Free(em, em.GetComponentData<ColonyBanner>(colony).Cell);
                if (free != Entity.Null) road.Add(EscortRow(free));
            }
            about.Add(road);
        }

        /// <summary>Negociar com o mercador que está no estandarte.</summary>
        void TownMarket(Entity town, VisualElement into)
        {
            EntityManager em = Em;
            Town t = em.GetComponentData<Town>(town);
            ColonyStock stock = Colony.Stock(em);
            int coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
            VisualElement market = Cozy.Quadro("Mercador de " + t.Name, Cozy.Familia.Vizinhos, $"{coins} moedas");
            market.name = "vizinhos-mercado";
            foreach (Item item in new[] { t.Produces1, t.Produces2, Item.Bread, Item.Log, Item.Bed, Item.Ladle })
            {
                Item it = item;
                string chosen = $"quantidade:{town.Index}:{town.Version}:{it}";
                int quantity = Kept(chosen, 1);
                int buyPrice = Trade.BuyPrice(em, town, t, it); // H3-2: com o desconto do artesão amigo
                int sellPrice = Trade.SellPrice(em, t, it);
                var right = Cozy.Row(0);
                right.style.marginBottom = 0;
                var count = new TypeBox(quantity.ToString(), 2) { name = "trade-amount-" + it };
                count.tooltip = "Quantidade";
                count.style.width = 48;
                count.style.height = 34;
                count.style.marginRight = 8;
                Button buy = Cozy.BotaoGuia("Comprar", () => { Trade.Buy(Em, town, it, quantity); RenderWindow(); }, altura: 34f, tamanho: 15f);
                Button sell = Cozy.BotaoGuia("Vender", () => { Trade.Sell(Em, town, it, quantity); RenderWindow(); }, altura: 34f, tamanho: 15f);
                buy.name = "trade-buy-" + it;
                sell.name = "trade-sell-" + it;
                buy.style.width = sell.style.width = 146;
                buy.style.marginRight = 7;
                Label buyText = buy.Q<Label>(), sellText = sell.Q<Label>();
                void Quote()
                {
                    buyText.text = $"Comprar · {quantity * buyPrice}";
                    sellText.text = $"Vender · {quantity * sellPrice}";
                    buy.SetEnabled(coins >= quantity * buyPrice);
                    sell.SetEnabled(stock.Get(it) >= quantity);
                    buy.style.opacity = buy.enabledSelf ? 1f : 0.5f;
                    sell.style.opacity = sell.enabledSelf ? 1f : 0.5f;
                }
                count.Changed += text =>
                {
                    if (int.TryParse(text, out int value)) quantity = Mathf.Clamp(value, 1, 99);
                    Keep(chosen, quantity);
                    Quote();
                };
                count.RegisterCallback<FocusOutEvent>(_ => count.value = quantity.ToString());
                Quote();
                right.Add(count);
                right.Add(buy);
                right.Add(sell);
                int maker = Residents.ArtisanOf(em, town, it); // H3-2: quem fez
                string made = maker >= 0 ? $" · de {em.GetBuffer<TownResident>(town)[maker].Name}" : "";
                market.Add(Cozy.Entrada(Cozy.ItemIcon(it, 32f), ItemCatalog.Name(it), $"{stock.Get(it)} no estoque{made}", right, espaco: 4f));
            }
            var foot = Cozy.Row(0);
            foot.style.marginBottom = 0;
            foot.style.marginTop = 9;
            foot.Add(Cozy.Grow());
            foot.Add(Cozy.BotaoGuia("Voltar", () => { _townTrading = false; RenderWindow(); }, antes: Cozy.Sinal.Esquerda, altura: 38f));
            market.Add(foot);
            into.Add(market);
        }
    }
}
