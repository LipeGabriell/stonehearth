using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Comprar animais (EXTRA-7), na janela do vizinho: o preço, quantos a vila tem, o que há no cercado e o que vem, a
    /// chance de ter casal com a quantidade escolhida, Encomendar ao mascate e Buscar com a carroça. O motivo de não dar
    /// fica escrito embaixo do botão.
    /// </summary>
    public partial class GameUI
    {
        bool _townAnimals;

        /// <summary>A janela do vizinho aberta nos animais dele (da ficha do cercado e do Travando).</summary>
        public void OpenAnimalMarket(Entity town)
        {
            OpenWindow("cidade", "Vizinhos"); // (abrir zera a escolha de antes)
            _townChosen = town;
            _townDiplomacy = _townTrading = false;
            _townAnimals = true;
            RenderWindow();
        }

        /// <summary>A linha da ficha da vila que leva aos animais, quando ela vende algum.</summary>
        void AnimalsEntry(Entity town, VisualElement about)
        {
            List<AnimalSpecies> sold = AnimalTrade.SoldBy(Em, town);
            if (sold.Count == 0) return;
            var names = new List<string>();
            foreach (AnimalSpecies s in sold) names.Add($"{s.Noun.Many}, {Quantos(AnimalTrade.Price(Em, town, s.Kind), "moeda", "moedas")}");
            Button go = Cozy.BotaoGuia("Comprar", () => { _townAnimals = true; RenderWindow(); }, altura: 34f, tamanho: 15f);
            go.name = "vizinhos-animais";
            about.Add(Cozy.Entrada(Cozy.Icone(sold[0].Drawing, 32f), "Vendem animais", Capital(string.Join(" · ", names)), go, espaco: 3f));
        }

        void TownAnimals(Entity town, VisualElement into)
        {
            EntityManager em = Em;
            Town t = em.GetComponentData<Town>(town);
            int coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
            VisualElement page = Cozy.Quadro("Animais de " + t.Name, Cozy.Familia.Vizinhos, Quantos(coins, "moeda", "moedas"));
            page.name = "vizinhos-animais-lista";
            foreach (AnimalSpecies s in AnimalTrade.SoldBy(em, town)) page.Add(AnimalOffer(town, s));
            // O que já foi pago e ainda vem.
            if (em.HasBuffer<AnimalOrder>(town))
                foreach (AnimalOrder o in em.GetBuffer<AnimalOrder>(town, true))
                {
                    AnimalSpecies s = AnimalSheets.Of(o.Kind);
                    page.Add(Cozy.Entrada(Cozy.Icone(s.Drawing, 32f), "Encomenda: " + s.NounOf(o.Female, true).Name.ToLowerInvariant(),
                        o.Aboard ? "Na estrada com o mascate" : "Vem numa das próximas visitas", Cozy.Txt(Quantos(o.Paid, "moeda paga", "moedas pagas"), 15f), espaco: 3f));
                }
            var foot = Cozy.Row(0);
            foot.style.marginBottom = 0;
            foot.style.marginTop = 9;
            foot.Add(Cozy.Grow());
            foot.Add(Cozy.BotaoGuia("Voltar", () => { _townAnimals = false; RenderWindow(); }, antes: Cozy.Sinal.Esquerda, altura: 38f));
            page.Add(foot);
            into.Add(page);
        }

        /// <summary>"No pasto: 2 fêmeas, sem macho", e o que já vem.</summary>
        static string OutlookText(AnimalSpecies s, in HerdOutlook o)
        {
            string has = o.Males + o.Females == 0 ? "vazio" : o.Males == 0 ? $"{Quantos(o.Females, "fêmea", "fêmeas")}, sem macho" : o.Females == 0
                ? $"{Quantos(o.Males, "macho", "machos")}, sem fêmea" : $"{Quantos(o.Females, "fêmea", "fêmeas")} e {Quantos(o.Males, "macho", "machos")}";
            return $"{s.PenName}: {has}" + (o.Coming > 0 ? $" · a caminho: {o.Coming}" : "");
        }

        VisualElement AnimalOffer(Entity town, AnimalSpecies s)
        {
            EntityManager em = Em;
            AnimalKind kind = s.Kind;
            int price = AnimalTrade.Price(em, town, kind), stock = AnimalTrade.Stock(em, town, kind, out float days);
            string chosen = $"animais:{town.Index}:{town.Version}:{kind}", withCart = "levar-pedido:" + town.Index;
            int most = math.max(1, s.TownStock), count = math.clamp(Kept(chosen, 1), 1, most);
            HerdOutlook herd = AnimalTrade.Outlook(em, Settlements.Village(em), kind);

            VisualElement card = Cozy.Cartao(11f);
            card.name = "animal-" + kind;
            card.style.marginBottom = 8;
            var steps = Cozy.Row(0);
            steps.style.marginBottom = 0;
            void Step(string sign, int by, string name)
            {
                int next = count + by;
                Button b = Cozy.BotaoGuia(sign, () => { Keep(chosen, next); RenderWindow(); }, altura: 34f, ligado: next >= 1 && next <= most);
                b.name = name + kind;
                b.style.width = 38;
                steps.Add(b);
            }
            Step("−", -1, "menos-");
            Label n = Cozy.Txt(count.ToString(), 17f);
            n.style.width = 34;
            n.style.unityTextAlign = TextAnchor.MiddleCenter;
            steps.Add(n);
            Step("+", 1, "mais-");
            int wait = math.max(1, (int)math.ceil(days));
            string left = stock > 0 ? $"tem {stock}" : $"volta em {Quantos(wait, "dia", "dias")}";
            card.Add(Cozy.Entrada(Cozy.Icone(s.Drawing, 36f), $"{s.Noun.Name} · {Quantos(price, "moeda", "moedas")}", $"{Capital(left)} · macho ou fêmea, {AnimalTradeRules.FemaleShare * 100f:0}% cada", steps, stock > 0 ? (Color?)null : Cozy.Falta, 2f));

            float chance = herd.CoupleChance(count);
            Label outlook = Cozy.Txt(OutlookText(s, herd) + (chance >= 1f ? " · já há casal" : $" · com mais {count}: {Mathf.RoundToInt(chance * 100f)}% de ter casal"), 15f, Cozy.CremeSuave, wrap: true);
            outlook.name = "animal-chance-" + kind;
            outlook.style.marginTop = 4;
            card.Add(outlook);

            var buttons = Cozy.Row(0);
            buttons.style.marginBottom = 0;
            buttons.style.marginTop = 7;
            buttons.style.alignItems = Align.FlexStart;
            void Buy(string label, string name, AnimalBlock block, float lacking, System.Action act)
            {
                var column = Cozy.Column();
                column.style.flexGrow = 1;
                column.style.flexShrink = 1;
                column.style.flexBasis = 0;
                column.style.marginRight = 8;
                Button b = Cozy.BotaoGuia($"{label} · {price * count}", act, Cozy.BotaoTipo.Confirmar, altura: 36f, tamanho: 15f, ligado: block == AnimalBlock.None);
                b.name = name + kind;
                column.Add(b);
                if (block != AnimalBlock.None)
                {
                    Label why = Cozy.Txt(Capital(AnimalTrade.Why(block, kind, lacking)), 14f, Cozy.Falta, wrap: true);
                    why.name = name + "motivo-" + kind;
                    why.style.marginTop = 3;
                    column.Add(why);
                }
                buttons.Add(column);
            }
            AnimalBlock order = AnimalTrade.CanOrder(em, town, kind, count, out float lack), fetch = AnimalTrade.CanFetch(em, town, kind, count, out float lack2);
            Buy("Encomendar", "encomendar-", order, lack, () =>
            {
                if (!AnimalTrade.Order(Em, town, kind, count, out AnimalBlock no)) Say(Capital(AnimalTrade.Why(no, kind, 0f)));
                RenderWindow();
            });
            bool deliver = AnimalTrade.CanDeliverToo(em, town) && Kept(withCart, true);
            Buy("Buscar com a carroça", "buscar-", fetch, lack2, () =>
            {
                if (!AnimalTrade.Fetch(Em, town, kind, count, deliver, out string why)) Say("A carroça não partiu: " + why);
                RenderWindow();
            });
            card.Add(buttons);
            if (fetch == AnimalBlock.None && AnimalTrade.CanDeliverToo(em, town))
            {
                Town t = em.GetComponentData<Town>(town);
                Button take = Cozy.BotaoGuia($"Levar o pedido na ida: {ItemCatalog.CountName(t.RequestItem, t.RequestCount)}", () => { Keep(withCart, !deliver); RenderWindow(); },
                    deliver ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 32f, tamanho: 14f);
                take.name = "levar-pedido-" + kind;
                take.style.marginTop = 6;
                take.style.alignSelf = Align.FlexStart;
                card.Add(take);
            }
            return card;
        }

        /// <summary>O que a carroça que está na estrada foi buscar, ou já traz ("" se não foi buscar animais).</summary>
        static string FetchText(EntityManager em, Entity cart)
        {
            if (cart == Entity.Null || !em.HasComponent<CartFetch>(cart)) return "";
            var parts = new List<string>();
            var aboard = new Dictionary<AnimalKind, int>();
            foreach (Entity e in AnimalRoad.WithCart(em, cart))
            {
                AnimalKind k = em.GetComponentData<Animal>(e).Kind;
                aboard.TryGetValue(k, out int n);
                aboard[k] = n + 1;
            }
            foreach (var pair in aboard) parts.Add(AnimalSheets.Of(pair.Key).Noun.Count(pair.Value));
            if (parts.Count > 0) return "Trazendo " + string.Join(" e ", parts);
            if (em.HasBuffer<CartWish>(cart)) foreach (CartWish w in em.GetBuffer<CartWish>(cart, true)) parts.Add(AnimalSheets.Of(w.Kind).Noun.Count(w.Count));
            return parts.Count > 0 ? "Buscando " + string.Join(" e ", parts) : "";
        }

        /// <summary>Na ficha do cercado: o que vem para ele, e onde comprar (ou por que não há onde).</summary>
        VisualElement PenArrivals(in Pen p)
        {
            EntityManager em = Em;
            AnimalKind kind = p.Kind;
            Entity home = Settlements.Of(em, p.Centre);
            HerdOutlook o = AnimalTrade.Outlook(em, home, kind);
            AnimalSpecies s = AnimalSheets.Of(kind);
            var row = Cozy.Row(8);
            row.style.marginTop = 8;
            row.style.marginBottom = 0;
            row.style.alignItems = Align.Center;
            string no = AnimalTrade.NoSeller(em, kind);
            var coming = new List<string>();
            if (o.ComingFemales > 0) coming.Add(s.Female.Count(o.ComingFemales));
            if (o.ComingMales > 0) coming.Add(s.Male.Count(o.ComingMales));
            if (o.ComingUnknown > 0) coming.Add($"{s.Noun.Count(o.ComingUnknown)} a comprar");
            Label text = Cozy.Txt(coming.Count > 0 ? "A caminho: " + string.Join(", ", coming) : no ?? "", 13f, coming.Count > 0 ? Cozy.Creme : Cozy.Falta, wrap: true);
            text.name = "cercado-a-caminho";
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            row.Add(text);
            if (no == null)
            {
                AnimalTrade.Seller(em, kind, out Entity town);
                Button buy = Cozy.BotaoGuia("Comprar", () => OpenAnimalMarket(town), altura: 34f, tamanho: 15f);
                buy.name = "cercado-comprar";
                buy.tooltip = $"{em.GetComponentData<Town>(town).Name} vende por {Quantos(AnimalTrade.Price(em, town, kind), "moeda", "moedas")}";
                row.Add(buy);
            }
            return row;
        }

        /// <summary>O estado de um animal comprado que ainda não entrou no rebanho.</summary>
        static string DeliveryState(EntityManager em, Entity animal) => em.GetComponentData<AnimalDelivery>(animal).Stage switch
        {
            DeliveryStage.Peddler => "Vem com o mascate",
            DeliveryStage.Cart => "Vem com a carroça",
            DeliveryStage.Led => "Na corda, a caminho do cercado",
            _ => AnimalRoad.PenFor(em, animal) == Entity.Null ? "Sem vaga num cercado" : "Espera quem o leve ao cercado",
        };
    }
}
