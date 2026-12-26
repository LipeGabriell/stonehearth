using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The town window's tabs, laid out as Stonehearth's town overview: a banner across the top
    /// (the village, its title and the way to the next), then boxes side by side, each with its
    /// title in mel; the inventory as a grid of item slots with the categories down the left and a
    /// search box; the goals as the road of titles beside the list; the neighbours as a list down
    /// the left and the one chosen on the right.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>A box of the town window: its title (and a line under it), then its rows.</summary>
        static VisualElement Section(string title, string tip = null)
        {
            VisualElement box = StripPalette(title, tip);
            box.style.marginTop = 0;
            box.style.marginBottom = 10;
            return box;
        }

        /// <summary>Two columns side by side.</summary>
        static (VisualElement row, VisualElement left, VisualElement right) Columns(float leftShare = 1f)
        {
            var row = Cozy.Row(0);
            row.style.alignItems = Align.FlexStart;
            var left = Cozy.Column();
            left.style.flexGrow = leftShare;
            left.style.flexBasis = 0;
            left.style.marginRight = 10;
            left.style.minWidth = 0;
            var right = Cozy.Column();
            right.style.flexGrow = 1;
            right.style.flexBasis = 0;
            right.style.minWidth = 0;
            row.Add(left);
            row.Add(right);
            return (row, left, right);
        }

        /// <summary>A line of a box: a label at the left, its value at the right.</summary>
        static VisualElement Line(string label, string value, Color? valueColour = null, string icon = null)
        {
            var row = Cozy.Row(6);
            row.style.alignItems = Align.Center;
            row.style.marginTop = 4;
            row.style.minHeight = 20;
            if (icon != null) row.Add(Cozy.Icon(icon, Color.white, 14f));
            Label l = Cozy.Txt(label, 12f, Cozy.CremeSuave, wrap: true);
            l.style.flexGrow = 1;
            l.style.flexShrink = 1;
            row.Add(l);
            row.Add(Cozy.Txt(value, 12f, valueColour ?? Cozy.Creme));
            return row;
        }

        /// <summary>A small square of a number: an icon, the value and what it is.</summary>
        static VisualElement StatTile(string icon, Color tint, string value, string label, string tip = null)
        {
            VisualElement tile = Cozy.Tile(92f, 64f, null, fill: Cozy.Fundo);
            tile.style.marginLeft = 6;
            var top = Cozy.Row(4);
            top.style.alignItems = Align.Center;
            top.Add(Cozy.Icon(icon, tint, 18f));
            top.Add(Cozy.Txt(value, 16f, Cozy.Creme));
            tile.Add(top);
            tile.Add(Cozy.Txt(label, 11f, Cozy.CremeSuave));
            tile.tooltip = tip;
            return tile;
        }

        // ------------------------------------------------------------------ geral

        /// <summary>Com a câmera numa cidade satélite, a janela mostra a satélite; o botão troca para a capital.</summary>
        bool _capitalView;

        /// <summary>A aba Geral de um posto ou de uma cidade satélite: o nome, os números de lá e a ficha
        /// dela (o prefeito, a diretriz, os lotes; num posto, a carta de cidade).</summary>
        void PlaceOverview(Entity place)
        {
            EntityManager em = Em;
            ColonyStock stock = Settlements.Stock(em, place);
            CountPeople(out int people, out float mood, place);
            Entity post = Outposts.OfPlace(em, place);
            bool city = post != Entity.Null && Cities.IsCity(em, post);
            var banner = Cozy.Row(0);
            banner.style.alignItems = Align.Center;
            banner.style.backgroundColor = Cozy.Moldura;
            banner.style.flexWrap = Wrap.Wrap;
            Cozy.Border(banner, Cozy.Barra, 2f, 6f);
            banner.style.paddingLeft = banner.style.paddingRight = 12;
            banner.style.paddingTop = banner.style.paddingBottom = 10;
            banner.style.marginBottom = 8;
            banner.Add(Cozy.Icon("icons/flag", Cozy.Mel, 34f));
            var who = Cozy.Column();
            who.style.marginLeft = 10;
            who.style.flexGrow = 1;
            who.Add(Cozy.Heading(Settlements.Name(em, place), 23f));
            who.Add(Cozy.Txt((city ? "Cidade de " : "Posto de ") + Settlements.Name(em, Settlements.Village(em)), 12f, Cozy.Creme));
            banner.Add(who);
            banner.Add(StatTile("icons/people", Cozy.Wood, people.ToString(), "moradores"));
            banner.Add(StatTile(MoodIcon(MoodLevels.Of(mood)), MoodColor(MoodLevels.Of(mood)), people > 0 ? MoodLevels.Name(MoodLevels.Of(mood)) : "–", "ânimo"));
            banner.Add(StatTile("icons/apple", Cozy.Terracotta, stock.Food.ToString(), "comida"));
            Add(banner);
            if (post != Entity.Null)
            {
                _outpostSelected = post;
                CityStrip(post);
            }
            var actions = Cozy.Row(8);
            actions.style.marginTop = 12;
            if (post != Entity.Null) actions.Add(Cozy.Btn("Abrir em Postos", () => { _outpostSelected = post; OpenWindow("postos"); }, Cozy.BtnKind.Secondary, "icons/flag"));
            actions.Add(Cozy.Btn("Ver " + Settlements.Name(em, Settlements.Village(em)), () => { _capitalView = true; RenderWindow(); }, Cozy.BtnKind.Secondary, "icons/church"));
            Add(actions);
        }

        void OverviewTab()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            Entity watched = Settlements.Watched(em);
            if (watched != colony && !_capitalView) { PlaceOverview(watched); return; }
            ColonyStock stock = em.GetComponentData<ColonyStock>(colony);
            CountPeople(out int people, out float mood);
            TownScore score = TownScore.Compute(em);
            ColonyRank rank = TownRanks.Of(em);

            // The banner: the village, its title, the way to the next; the numbers beside.
            var banner = Cozy.Row(0);
            banner.style.alignItems = Align.Center;
            banner.style.backgroundColor = Cozy.Moldura;
            banner.style.flexWrap = Wrap.Wrap;
            Cozy.Border(banner, Cozy.Barra, 2f, 6f);
            banner.style.paddingLeft = banner.style.paddingRight = 12;
            banner.style.paddingTop = banner.style.paddingBottom = 10;
            banner.style.marginBottom = 8;
            banner.Add(Cozy.Icon("icons/flag", Cozy.Mel, 34f));
            var who = Cozy.Column();
            who.style.marginLeft = 10;
            who.style.flexGrow = 1;
            who.Add(Cozy.Heading(VillageName.Of(em), 23f));
            who.Add(Cozy.Txt($"{TownRanks.Names[rank.Rank]} · {score.Total} pontos", 12f, Cozy.Creme));
            if (rank.Rank < TownRanks.Top)
            {
                VisualElement bar = Cozy.Bar(Cozy.Honey, 220f);
                Cozy.Fill(bar, TownRanks.Progress(rank.Rank, score.Total));
                bar.style.marginTop = 4;
                string landmark = TownRanks.NeedsLandmark(rank.Rank + 1) ? $" e {TownRanks.Landmark(rank.Rank + 1)}" : "";
                who.Add(bar);
                who.Add(Cozy.Txt($"{TownRanks.Names[rank.Rank + 1]} aos {TownRanks.From[rank.Rank + 1]} pontos{landmark}", 12f, Cozy.CremeSuave, wrap: true));
                if (rank.Rank + 1 == TownRanks.RegionalCenter && TownRanks.RegionalRequirement(em) is string regional)
                    who.Add(Cozy.Txt(regional, 12f, Cozy.CremeSuave, wrap: true));
            }
            banner.Add(who);
            banner.Add(StatTile("icons/people", Cozy.Wood, people.ToString(), "moradores"));
            banner.Add(StatTile(MoodIcon(MoodLevels.Of(mood)), MoodColor(MoodLevels.Of(mood)), people > 0 ? MoodLevels.Name(MoodLevels.Of(mood)) : "–", "ânimo"));
            banner.Add(StatTile("icons/apple", Cozy.Terracotta, stock.Food.ToString(), "comida"));
            banner.Add(StatTile("icons/coins", Cozy.Honey, em.GetComponentData<Treasury>(colony).Coins.ToString(), "moedas"));
            Add(banner);

            // Decisions waiting come first, across the window.
            ColonyPaths paths = TownPaths.Of(em);
            if (paths.Pending > 0)
            {
                VisualElement herald = Section("Escolha um rumo para a vila");
                var cards = Cozy.Row(6);
                cards.style.flexWrap = Wrap.Wrap;
                cards.style.alignItems = Align.Stretch;
                cards.style.marginTop = 6;
                for (int p = 0; p < TownPaths.Count; p++)
                {
                    var path = (TownPath)p;
                    if ((paths.Chosen & (1 << p)) != 0) continue;
                    cards.Add(ChoiceCard(TownPaths.Name(path), TownPaths.Description(path), null, () => { TownPaths.Choose(Em, path); RenderWindow(); }));
                }
                herald.Add(cards);
                Add(herald);
            }
            if (TownStances.Of(em) == TownStance.None && TownStances.CanChoose(em))
            {
                VisualElement choose = Section("Postura da vila", "Escolha definitiva");
                var cards = Cozy.Row(6);
                cards.style.flexWrap = Wrap.Wrap;
                cards.style.alignItems = Align.Stretch;
                cards.style.marginTop = 6;
                for (int s = 1; s <= TownStances.Count; s++)
                {
                    var option = (TownStance)s;
                    cards.Add(ChoiceCard(TownStances.Name(option), "+ " + TownStances.Gain(option), "- " + TownStances.Cost(option), () => { TownStances.Choose(Em, option); RenderWindow(); }));
                }
                choose.Add(cards);
                Add(choose);
            }

            var (row, left, right) = Columns();
            {
                VisualElement points = Section("Pontuação");
                points.Add(Line("Moradores", score.FromPeople.ToString(), icon: "icons/people"));
                points.Add(Line("Casas prontas", score.FromHouses.ToString(), icon: "icons/house"));
                points.Add(Line("Estoque", score.FromStock.ToString(), icon: "icons/pouch"));
                points.Add(Line("Metas", score.FromGoals.ToString(), icon: "icons/estrela"));
                points.Add(Line("Ânimo", score.FromMood.ToString(), icon: "icons/heart"));
                points.Add(Line("Praça", score.FromMonuments.ToString(), icon: "icons/church"));
                if (score.Relics > 0) points.Add(Line("Relíquias", score.FromRelics.ToString(), icon: "icons/award"));
                left.Add(points);

                ImmigrationCheck check = ImmigrationCheck.Of(em);
                VisualElement arrive = Section("Requisitos para receber moradores");
                void Need(string label, string value, bool ok) => arrive.Add(Line(label, value, ok ? Cozy.Broto : Cozy.Telha, icon: ok ? "icons/check" : "icons/x"));
                Need("Ânimo médio", $"{Mathf.RoundToInt(check.Mood * 100f)}% / {Mathf.RoundToInt(check.MoodNeeded * 100f)}%", check.MoodOk);
                Need("Comida", $"{check.Food} / {check.FoodNeeded}", check.FoodOk);
                Need("Vagas", $"{check.AtHome} / {ImmigrationCheck.MostPeople}", check.RoomOk);
                if (!check.BannerOk) Need("Estandarte", "fora do lugar", false); // H1-4
                left.Add(arrive);

                // The village's way: its stance and the paths it took.
                var taken = new List<string>();
                TownStance stance = TownStances.Of(em);
                if (stance != TownStance.None) taken.Add($"{TownStances.Name(stance)}: {TownStances.Gain(stance)}. Em troca, {TownStances.Cost(stance)}.");
                for (int p = 0; p < TownPaths.Count; p++)
                    if ((paths.Chosen & (1 << p)) != 0) taken.Add($"{TownPaths.Name((TownPath)p)}: {TownPaths.Description((TownPath)p)}");
                if (taken.Count > 0)
                {
                    VisualElement way = Section("Escolhas da vila");
                    foreach (string t in taken)
                    {
                        Label l = Cozy.Txt(t, 11f, Cozy.Creme);
                        l.style.whiteSpace = WhiteSpace.Normal;
                        l.style.marginTop = 3;
                        way.Add(l);
                    }
                    left.Add(way);
                }
            }
            {
                // The works going on: a click on one opens it.
                VisualElement works = Section("Obras");
                using var sq = em.CreateEntityQuery(typeof(ConstructionSite));
                using var sites = sq.ToEntityArray(Allocator.Temp);
                int listed = 0, digs = 0;
                foreach (Entity e in sites)
                {
                    ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                    if (s.Status == SiteStatus.Complete) continue;
                    if (s.Mining) { digs++; continue; }
                    Entity site = e;
                    string name = em.HasComponent<BuildingSpec>(e) ? $"Casa {em.GetComponentData<BuildingSpec>(e).Room.Size.x}×{em.GetComponentData<BuildingSpec>(e).Room.Size.y}" : s.Refund ? "Desmonte" : "Construção";
                    var line = Cozy.Row(6);
                    line.style.alignItems = Align.Center;
                    line.style.marginTop = 4;
                    line.Add(Cozy.Txt(name + (s.Paused ? " · pausada" : s.Draft ? " · planta" : ""), 12f, Cozy.Creme));
                    var grow = new VisualElement();
                    grow.style.flexGrow = 1;
                    line.Add(grow);
                    VisualElement bar = Cozy.Bar(s.Status == SiteStatus.Blocked ? Cozy.Terracotta : Cozy.Sage, 90f);
                    Cozy.Fill(bar, s.Total > 0 ? 1f - s.Remaining / (float)s.Total : 1f);
                    line.Add(bar);
                    line.tooltip = s.Describe();
                    line.RegisterCallback<ClickEvent>(_ => OpenSite(site));
                    works.Add(line);
                    listed++;
                }
                if (digs > 0) works.Add(Line("Escavações", digs.ToString(), icon: "icons/ore"));
                if (listed == 0 && digs == 0) works.Add(Cozy.Txt("Nenhuma obra em andamento.", 12f, Cozy.CremeSuave));
                int open = 0;
                using (var oq = em.CreateEntityQuery(typeof(ProductionOrder)))
                using (var orders = oq.ToComponentDataArray<ProductionOrder>(Allocator.Temp))
                    foreach (ProductionOrder o in orders) if (!o.Finished) open++;
                works.Add(Line("Pedidos de produção", open.ToString(), icon: "icons/hammer"));
                right.Add(works);

                // Where the gold goes.
                VisualElement spend = Section("Tesouro");
                // The festival: one line, its price, its button.
                bool festival = Spending.FestivalOn(em);
                var partyLine = Cozy.Row(6);
                partyLine.style.alignItems = Align.Center;
                partyLine.style.marginTop = 4;
                partyLine.Add(Cozy.Icon("icons/heart", Cozy.Telha, 16f));
                var partyText = Cozy.Column();
                partyText.style.flexGrow = 1;
                partyText.Add(Cozy.Txt("Festa da colheita", 12f, Cozy.Creme));
                partyText.Add(Cozy.Txt(festival ? "Em andamento" : $"{Spending.FestivalPrice(em)} moedas · {Spending.FestivalFood} de comida", 11f, Cozy.CremeSuave));
                partyLine.Add(partyText);
                Button party = Cozy.Button(festival ? "Em festa" : "Organizar", () =>
                {
                    if (!Spending.HoldFestival(Em, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu para fazer a festa: " + why + ".";
                    RenderWindow();
                }, festival ? Cozy.Honey : Cozy.CreamDark, 11f);
                party.tooltip = $"Um dia de festa: ânimo +{Spending.FestivalMood(em)} para todos.";
                party.SetEnabled(!festival);
                partyLine.Add(party);
                spend.Add(partyLine);

                // A master of a trade: the trades known, as small icon buttons.
                var mastersHead = Cozy.Row(6);
                mastersHead.style.alignItems = Align.Center;
                mastersHead.style.marginTop = 8;
                mastersHead.Add(Cozy.Icon("icons/people", Cozy.Mel, 16f));
                var mastersText = Cozy.Column();
                mastersText.Add(Cozy.Txt("Chamar um mestre", 12f, Cozy.Creme));
                mastersText.Add(Cozy.Txt($"{Spending.MasterCoins} moedas · ensina em dobro por um dia", 10f, Cozy.CremeSuave));
                mastersHead.Add(mastersText);
                spend.Add(mastersHead);
                var masters = Cozy.Row(0);
                masters.style.flexWrap = Wrap.Wrap;
                masters.style.marginTop = 4;
                for (int p = 1; p < Professions.Count; p++)
                {
                    Profession trade = (Profession)p;
                    if (!Professions.Selectable(trade) || !Deeds.Known(Em, trade)) continue;
                    VisualElement master = Cozy.Tile(40f, 40f, () =>
                    {
                        if (!Spending.InviteMaster(Em, trade, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu para chamar o mestre: " + why + ".";
                        RenderWindow();
                    }, fill: Cozy.Fundo);
                    master.style.marginRight = 4;
                    master.style.marginBottom = 4;
                    VisualElement pic = Cozy.ProfessionIcon(trade, 20f);
                    pic.pickingMode = PickingMode.Ignore;
                    master.Add(pic);
                    master.tooltip = $"Mestre {Professions.Name(trade).ToLowerInvariant()}";
                    masters.Add(master);
                }
                if (masters.childCount == 0) masters.Add(Cozy.Txt("Nenhum ofício ainda.", 10f, Cozy.CremeSuave));
                spend.Add(masters);

                if (Expedition.CanSend(em))
                {
                    Button send = Cozy.Button("Nova expedição…", () => { _expeditionPeople.Clear(); _expeditionItems.Clear(); OpenWindow("expedicao"); }, Cozy.Honey, 11f);
                    send.tooltip = "Até 3 moradores e 10 itens saem para fundar outra vila, que fica num save separado.";
                    send.style.marginTop = 6;
                    send.style.alignSelf = Align.FlexStart;
                    spend.Add(send);
                }
                right.Add(spend);

                // The village's rules.
                VisualElement rules = Section("Regras");
                rules.Add(PolicyRow());
                var trap = Cozy.Row(4);
                trap.style.alignItems = Align.Center;
                trap.style.marginTop = 4;
                trap.Add(Cozy.Txt("Caçador", 11f, Cozy.CremeSuave));
                CatchPolicy current = TrapperRules.Of(em);
                foreach ((string label, CatchPolicy policy, string tip) in new[]
                {
                    ("Soltar", CatchPolicy.Release, "O bicho é solto sem se machucar."),
                    ("Carne", CatchPolicy.Meat, "O bicho vira carne para a cozinha."),
                })
                {
                    CatchPolicy chosen = policy;
                    Button b = Cozy.Button(label, () => { TrapperRules.Set(Em, chosen); RenderWindow(); }, current == policy ? Cozy.Honey : Cozy.CreamDark, 11f);
                    b.tooltip = tip;
                    trap.Add(b);
                }
                rules.Add(trap);
                right.Add(rules);
            }
            Add(row);
            Add(RumoPanel(em)); // H3-3: a ação da postura e os cinco caminhos
            if (rank.Rank >= TownRanks.City) Add(GovernmentPanel(em)); // H3-3: o governo vem na Cidade
            Add(OutpostPanel());
        }

        /// <summary>A card to choose: its name, what it gives (and costs), and the button.</summary>
        VisualElement ChoiceCard(string name, string gain, string cost, System.Action choose)
        {
            var card = Cozy.Column();
            card.style.width = 210;
            card.style.marginRight = 6;
            card.style.marginBottom = 6;
            card.style.backgroundColor = Cozy.Fundo;
            Cozy.Border(card, Cozy.MadeiraClara, 2f);
            card.style.paddingLeft = card.style.paddingRight = 8;
            card.style.paddingTop = card.style.paddingBottom = 6;
            card.Add(Cozy.Txt(name, 13f, Cozy.Mel));
            Label g = Cozy.Txt(gain, 11f, Cozy.Broto);
            g.style.whiteSpace = WhiteSpace.Normal;
            card.Add(g);
            if (cost != null)
            {
                Label c = Cozy.Txt(cost, 11f, Cozy.Telha);
                c.style.whiteSpace = WhiteSpace.Normal;
                card.Add(c);
            }
            card.Add(Cozy.Grow()); // os cartões de uma linha têm a mesma altura, com o botão embaixo
            Button pick = Cozy.Button("Escolher", choose, Cozy.Honey, 11f);
            pick.style.marginTop = 4;
            card.Add(pick);
            return card;
        }

        // ------------------------------------------------------------------ estoque

        static readonly string[] StockCats = { "Tudo", "Comida", "Materiais", "Ferramentas", "Móveis", "Outros" };
        int _stockCat;
        string _stockSearch = "";

        static readonly HashSet<Item> MaterialItems = new HashSet<Item>
        {
            Item.Log, Item.Stone, Item.DarkStone, Item.Sandstone, Item.StoneBrick, Item.Grain, Item.Flour, Item.Flax, Item.Wool, Item.Wax, Item.Dye,
            Item.Herbs, Item.Sapling, Item.Coal, Item.CopperOre, Item.IronOre, Item.GoldOre, Item.TinOre, Item.SilverOre, Item.IronBar, Item.CopperBar, Item.BronzeBar,
        };

        static readonly HashSet<Item> ToolItems = new HashSet<Item>
        {
            Item.Axe, Item.Pickaxe, Item.Hoe, Item.Saw, Item.Ladle, Item.IronPickaxe, Item.IronAxe, Item.WoodenSword, Item.Sword, Item.Hammer, Item.Chisel,
            Item.FishingRod, Item.Crook, Item.Snare, Item.Bow, Item.Shield, Item.Helmet, Item.Vest, Item.Wheelbarrow,
            Item.BlackPickaxe, Item.BlackAxe, Item.BlackSword, Item.ObsidianArrow,
        };

        static int StockCategory(Item item) =>
            ItemCatalog.IsFood(item) ? 1 : MaterialItems.Contains(item) || ItemCatalog.Name(item).Contains("Barro") || ItemCatalog.Name(item).Contains("Tijolo") ? 2
            : ToolItems.Contains(item) ? 3 : ItemCatalog.IsFurniture(item) || item == Item.Lantern || item == Item.Candle ? 4 : 5;

        /// <summary>The inventory, as Stonehearth's: the categories down the left, a search box, the
        /// items as slots with their count; a pin puts one by the clock.</summary>
        void StockTab()
        {
            // O estoque do lugar que a janela mostra (o da satélite, com a câmera nela).
            ColonyStock stock = Settlements.Stock(Em, _capitalView ? Settlements.Village(Em) : Settlements.Watched(Em));
            var (row, left, right) = Columns(0.32f);
            for (int c = 0; c < StockCats.Length; c++)
            {
                int cat = c;
                int n = 0;
                for (int i = 0; i < ColonyStock.ItemCount; i++) if (stock.Get((Item)i) > 0 && (c == 0 || StockCategory((Item)i) == c)) n++;
                bool on = c == _stockCat;
                var tab = Cozy.Row(0);
                tab.style.height = 30;
                tab.style.paddingLeft = 8;
                tab.style.paddingRight = 8;
                tab.style.alignItems = Align.Center;
                tab.style.backgroundColor = on ? Cozy.Moldura : Color.clear;
                tab.style.borderLeftWidth = 2;
                tab.style.borderLeftColor = on ? Cozy.Mel : Color.clear;
                Label name = Cozy.Txt(StockCats[c], 12f, on ? Cozy.Mel : Cozy.CremeSuave);
                name.style.flexGrow = 1;
                name.pickingMode = PickingMode.Ignore;
                tab.Add(name);
                Label count = Cozy.Count(n, honey: on);
                count.pickingMode = PickingMode.Ignore;
                tab.Add(count);
                tab.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); _stockCat = cat; RenderWindow(); });
                left.Add(tab);
            }

            var head = Cozy.Row(6);
            head.style.alignItems = Align.Center;
            head.style.marginBottom = 6;
            var search = SearchBox(_stockSearch, "Buscar item", 220f, null);
            search.style.flexGrow = 1;
            head.Add(search);
            right.Add(head);
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            right.Add(grid);
            void Fill()
            {
                grid.Clear();
                int shown = 0;
                for (int i = 0; i < ColonyStock.ItemCount; i++)
                {
                    var item = (Item)i;
                    int n = stock.Get(item);
                    bool pinned = _pins.Contains(item);
                    if (n <= 0 && !pinned) continue;
                    if (_stockSearch.Length > 0 ? ItemCatalog.Name(item).IndexOf(_stockSearch, System.StringComparison.OrdinalIgnoreCase) < 0 : _stockCat != 0 && StockCategory(item) != _stockCat) continue;
                    shown++;
                    Item toPin = item;
                    VisualElement slot = Cozy.Tile(64f, 70f, () => TogglePin(toPin), chosen: pinned, fill: Cozy.Fundo);
                    slot.style.marginRight = 5;
                    slot.style.marginBottom = 5;
                    slot.style.paddingTop = 5;
                    VisualElement icon = Cozy.ItemIcon(item, 30f);
                    icon.pickingMode = PickingMode.Ignore;
                    icon.style.marginRight = 0;
                    slot.Add(icon);
                    Label count = Cozy.Txt(n.ToString(), 12f, n > 0 ? Cozy.Creme : Cozy.Telha);
                    count.pickingMode = PickingMode.Ignore;
                    slot.Add(count);
                    slot.tooltip = $"{ItemCatalog.Name(item)}: {n}\n" + (ToolNote(item).Length > 0 ? Capital(ToolNote(item)) + "\n" : "") + (pinned ? "Fixado ao lado do relógio · clique para tirar" : "Clique para fixar ao lado do relógio");
                    grid.Add(slot);
                }
                if (shown == 0) grid.Add(Cozy.Txt(_stockSearch.Length > 0 ? "Nenhum item encontrado." : "Nenhum item nesta categoria.", 12f, Cozy.CremeSuave));
            }
            Fill();
            search.Changed += v => { _stockSearch = v ?? ""; Fill(); };
            Add(row);
        }

        // ------------------------------------------------------------------ metas

        /// <summary>The goals, as Stonehearth's journal: the road of titles down the left, the goals
        /// as a checklist on the right, the guides read so far under them.</summary>
        void GoalsTab()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            var (row, left, right) = Columns(0.8f);

            ColonyRank rank = TownRanks.Of(em);
            int points = TownScore.Compute(em).Total;
            VisualElement titles = Section("Crescimento da vila", $"{points} pontos");
            for (int i = 0; i <= TownRanks.Top; i++)
            {
                bool reached = i <= rank.Rank;
                bool next = i == rank.Rank + 1;
                var node = Cozy.Column();
                node.style.marginTop = 6;
                node.style.paddingLeft = node.style.paddingRight = 8;
                node.style.paddingTop = node.style.paddingBottom = 5;
                node.style.backgroundColor = next ? Cozy.Fundo : new Color(0, 0, 0, 0);
                if (next) Cozy.Border(node, Cozy.Honey, 2f);
                node.style.opacity = reached || next ? 1f : 0.55f;
                var title = Cozy.Row(4);
                title.style.alignItems = Align.Center;
                title.style.marginBottom = 0;
                if (reached) title.Add(Cozy.Icon("icons/check", Color.white, 14f));
                title.Add(Cozy.Txt(TownRanks.Names[i], 13f, reached ? Cozy.Broto : next ? Cozy.Mel : Cozy.Creme));
                node.Add(title);
                if (i > 0)
                {
                    string want = $"{TownRanks.From[i]} pontos" + (TownRanks.NeedsLandmark(i) ? $" · {TownRanks.Landmark(i)}" : "") + $" · +{TownRanks.Reward[i]} moedas"
                        + (i == TownStances.FromRank ? " · postura da vila" : "")
                        + (i == TownRanks.RegionalCenter ? $" · {TownRanks.RegionalSatellites} cidades ligadas · governo regional" : "");
                    Label w = Cozy.Txt(want, 10f, Cozy.CremeSuave);
                    w.style.whiteSpace = WhiteSpace.Normal;
                    node.Add(w);
                }
                if (next)
                {
                    VisualElement bar = Cozy.Bar(Cozy.Honey, 180f);
                    Cozy.Fill(bar, TownRanks.Progress(rank.Rank, points));
                    bar.style.marginTop = 4;
                    node.Add(bar);
                }
                titles.Add(node);
            }
            left.Add(titles);

            ColonyMilestones reachedGoals = em.HasComponent<ColonyMilestones>(colony) ? em.GetComponentData<ColonyMilestones>(colony) : default;
            int done = 0;
            for (int g = 0; g < Milestones.All.Length; g++) if (reachedGoals.Has(g)) done++;
            VisualElement goals = Section("Metas", $"{done} de {Milestones.All.Length}");
            VisualElement total = Cozy.Bar(Cozy.Sage, 300f);
            Cozy.Fill(total, done / (float)Milestones.All.Length);
            total.style.marginTop = 4;
            total.style.marginBottom = 4;
            goals.Add(total);
            // The open ones first, then the ones done: a list of its own that scrolls.
            var goalList = new ScrollView(ScrollViewMode.Vertical);
            goalList.style.height = 340;
            Cozy.StyleScroll(goalList);
            goals.Add(goalList);
            for (int pass = 0; pass < 2; pass++)
                for (int g = 0; g < Milestones.All.Length; g++)
                {
                    bool ok = reachedGoals.Has(g);
                    if (ok != (pass == 1)) continue;
                    Milestones.Goal goal = Milestones.All[g];
                    bool secret = goal.Hidden && !ok;
                    var line = Cozy.Row(6);
                    line.style.alignItems = Align.FlexStart;
                    line.style.marginTop = 4;
                    line.style.opacity = ok ? 0.7f : 1f;
                    line.Add(Cozy.Icon(ok ? "ui/check_on" : "ui/check_off", Color.white, 18f));
                    var text = Cozy.Column();
                    text.style.flexGrow = 1;
                    text.style.flexShrink = 1;
                    text.Add(Cozy.Txt(secret ? "???" : goal.Name, 12f, ok ? Cozy.Broto : Cozy.Creme));
                    Label hint = Cozy.Txt(ok ? "Cumprida" : secret ? "Conquista escondida" : goal.Hint, 12f, Cozy.CremeSuave);
                    hint.style.whiteSpace = WhiteSpace.Normal;
                    text.Add(hint);
                    line.Add(text);
                    line.Add(Cozy.Txt($"+{goal.Reward} moedas", 12f, Cozy.Mel));
                    goalList.Add(line);
                }
            right.Add(goals);

            GuideState seen = Guides.Of(em);
            VisualElement guides = Section("Guias");
            var list = Cozy.Row(4);
            list.style.flexWrap = Wrap.Wrap;
            list.style.marginTop = 4;
            for (int g = 0; g < Guides.All.Length; g++)
            {
                if ((seen.Shown & (1 << g)) == 0) continue;
                Label chip = Cozy.Txt(Guides.All[g].Title, 11f, Cozy.Creme);
                chip.style.backgroundColor = Cozy.Fundo;
                chip.style.paddingLeft = chip.style.paddingRight = 6;
                chip.style.paddingTop = chip.style.paddingBottom = 2;
                chip.style.marginBottom = 4;
                chip.tooltip = Guides.All[g].Text;
                list.Add(chip);
            }
            if (list.childCount == 0) list.Add(Cozy.Txt("Nenhum ainda.", 11f, Cozy.CremeSuave));
            guides.Add(list);
            if (seen.TutorialDismissed)
                guides.Add(Cozy.Button("Mostrar o tutorial de novo", () => { GuideState s = Guides.Of(Em); s.TutorialDismissed = false; Guides.Set(Em, s); _tutorialShown = -2; RenderWindow(); }, Cozy.CreamDark, 11f));
            right.Add(guides);
            Add(row);
        }

        // ------------------------------------------------------------------ vizinhos

        Entity _townChosen;

        /// <summary>The neighbours: the towns known down the left (name and friendship), the one
        /// chosen on the right in boxes: who they are, the friendship and what it does, trade.</summary>
        void TownsTab()
        {
            EntityManager em = Em;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            var known = new List<Entity>();
            foreach (Entity e in towns) if (em.GetComponentData<Town>(e).Known) known.Add(e);
            Label fame = Cozy.Txt(TownStances.Reputation(TownStances.Of(em)), 11f, Cozy.CremeSuave);
            fame.style.whiteSpace = WhiteSpace.Normal;
            fame.style.marginBottom = 6;
            Add(fame);
            if (known.Count == 0)
            {
                VisualElement empty = Section("Nenhum povoado conhecido", "Envie um cartógrafo para conhecer os arredores.");
                Button map = Cozy.Button("Ver o mapa", () => SelectTab("Mapa"), Cozy.Sage, 11f);
                map.style.marginTop = 6;
                map.style.alignSelf = Align.FlexStart;
                empty.Add(map);
                Add(empty);
                return;
            }
            if (!known.Contains(_townChosen)) _townChosen = known[0];

            var (row, left, right) = Columns(0.45f);
            foreach (Entity e in known)
            {
                Town t = em.GetComponentData<Town>(e);
                Entity town = e;
                bool on = e == _townChosen;
                var item = Cozy.Column();
                item.style.paddingLeft = item.style.paddingRight = 8;
                item.style.paddingTop = item.style.paddingBottom = 5;
                item.style.marginBottom = 3;
                item.style.backgroundColor = on ? Cozy.Moldura : new Color(0, 0, 0, 0);
                var top = Cozy.Row(4);
                top.style.alignItems = Align.Center;
                Label n = Cozy.Heading(t.Name.ToString(), 16f, on ? Cozy.Mel : Cozy.Creme);
                n.style.flexGrow = 1;
                top.Add(n);
                if (t.RequestCount > 0) top.Add(Cozy.Icon("icons/ficha", Cozy.Mel, 14f));
                if (Trade.TraderPresent(em, e)) top.Add(Cozy.Icon("icons/coins", Cozy.Mel, 14f));
                item.Add(top);
                VisualElement bar = Cozy.Bar(t.Relation >= 0 ? Cozy.Sage : Cozy.Terracotta, 140f);
                Cozy.Fill(bar, (t.Relation + 1f) * 0.5f);
                item.Add(bar);
                item.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); _townChosen = town; RenderWindow(); });
                left.Add(item);
            }
            TownDetail(_townChosen, right);
            Add(row);
        }

        void TownDetail(Entity e, VisualElement into)
        {
            EntityManager em = Em;
            Town t = em.GetComponentData<Town>(e);
            Entity town = e;
            ColonyStock stock = em.GetComponentData<ColonyStock>(Colony.Ensure(em));
            int2 banner = em.GetComponentData<ColonyBanner>(Colony.Ensure(em)).Cell.xz;
            int distance = Mathf.RoundToInt(math.distance((float2)Regions.Of(banner), (float2)Regions.Of(t.Location)));

            VisualElement about = Section(t.Name.ToString(), $"{t.Description} · {t.Population} habitantes · {DirectionName(t.Location - banner)}, a {distance} {(distance == 1 ? "região" : "regiões")}");
            int buyPct = Mathf.RoundToInt((1.1f - 0.2f * t.Relation - 1f) * 100f);
            int sellPct = Mathf.RoundToInt((0.9f + 0.2f * t.Relation - 1f) * 100f);
            about.Add(Line("Amizade", Trade.Mood(t), t.Relation >= 0 ? Cozy.Broto : Cozy.Telha));
            VisualElement bar = Cozy.Bar(t.Relation >= 0 ? Cozy.Sage : Cozy.Terracotta, 240f);
            Cozy.Fill(bar, (t.Relation + 1f) * 0.5f);
            bar.tooltip = "A amizade sobe com negócios e pedidos atendidos, e cai um pouco quando um pedido fica sem resposta.";
            about.Add(bar);
            about.Add(Line("Preço de compra", $"{(buyPct >= 0 ? "+" : "")}{buyPct}%"));
            about.Add(Line("Preço de venda", $"{(sellPct >= 0 ? "+" : "")}{sellPct}%"));
            about.Add(Line("Visitas do mercador", $"A cada {Trade.VisitInterval(t).ToString("0.#", PtBr)} dias"));
            var goods = Cozy.Row(4);
            goods.style.alignItems = Align.Center;
            goods.style.marginTop = 4;
            goods.Add(Cozy.Txt("Produz", 11f, Cozy.CremeSuave));
            goods.Add(Cozy.ItemIcon(t.Produces1, 18f));
            goods.Add(Cozy.ItemIcon(t.Produces2, 18f));
            goods.Add(Cozy.Txt("· procura", 11f, Cozy.CremeSuave));
            goods.Add(Cozy.ItemIcon(t.Wants1, 18f));
            goods.Add(Cozy.ItemIcon(t.Wants2, 18f));
            goods.tooltip = $"Produz {ItemCatalog.Name(t.Produces1).ToLowerInvariant()} e {ItemCatalog.Name(t.Produces2).ToLowerInvariant()}; procura {ItemCatalog.Name(t.Wants1).ToLowerInvariant()} e {ItemCatalog.Name(t.Wants2).ToLowerInvariant()}.";
            about.Add(goods);
            if (Em.HasBuffer<TownResident>(e))
            {
                var who = new List<string>();
                foreach (TownResident tr in Em.GetBuffer<TownResident>(e))
                    who.Add(tr.Visits == 0 ? $"{tr.Name} (ainda não veio)" : $"{tr.Name} ({tr.Visits} {(tr.Visits == 1 ? "visita" : "visitas")}{(tr.Friendship >= TownResident.AskFrom ? ", amigo" : "")})");
                Label l = Cozy.Txt("Comerciantes: " + string.Join(" · ", who), 10f, Cozy.CremeSuave);
                l.style.whiteSpace = WhiteSpace.Normal;
                l.style.marginTop = 4;
                about.Add(l);
            }
            into.Add(about);

            // Agreements: the treaty, their request, a rare order.
            VisualElement deals = Section("Acordos");
            if (t.Treaty)
            {
                double daysLeft = (t.TreatyDue - Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds) / WorldTime.DayLength;
                deals.Add(Line("Tratado de comércio", $"próximo pedido em {System.Math.Max(0, daysLeft):0.0} d", Cozy.Broto));
            }
            // H3-2: o tratado é proposto por emissário (Propostas, GameUI.Diplomacy.cs).
            if (t.Visitor.Active)
            {
                // H2-3: a caravana é um grupo (mercador e guardas); em encontro, mandar ajuda.
                var visit = t.Visitor;
                Entity caravan = NeighbourCaravans.GroupOf(Em, town);
                Entity met = caravan != Entity.Null ? Em.GetComponentData<TravelGroup>(caravan).Meeting : Entity.Null;
                bool attack = met != Entity.Null && Em.Exists(met) && Em.HasComponent<TravelMeeting>(met);
                int guards = 0;
                if (caravan != Entity.Null)
                    foreach (TravelMember x in Em.GetBuffer<TravelMember>(caravan, true))
                        if (Em.Exists(x.Member) && Em.HasComponent<NeighbourFolk>(x.Member) && Em.GetComponentData<NeighbourFolk>(x.Member).Guard) guards++;
                deals.Add(Line("Caravana visitante", attack ? "Emboscada" : "A caminho da vila", attack ? Cozy.Telha : Cozy.Broto));
                deals.Add(Line("Guardas", guards.ToString()));
                if (attack) deals.Add(HelpRow(Em.GetComponentData<TravelMeeting>(met).Cell));
                deals.Add(Cozy.Button("Ver visitantes", () => ShowOutpostLocation(visit.Cell), Cozy.CreamDark, 11f));
            }
            if (t.OnRoad)
            {
                // H2-2: a carroça da entrega anda com um condutor; o estado é o do grupo dela.
                Entity deliveryCart = Entity.Null;
                foreach (Entity c in Carts.All(Em)) if (Em.GetComponentData<Cart>(c).Owner == town) deliveryCart = c;
                Entity ambush = Ambushes.MeetingOf(Em, deliveryCart);
                if (ambush != Entity.Null)
                    deals.Add(Line("Emboscada", "Orcs na estrada · mande ajuda", Cozy.Telha));
                else if (t.RoadBlocked)
                    deals.Add(Line("Caminho bloqueado", "A carroça espera e volta em até 1 dia", Cozy.Telha));
                else deals.Add(Line("Caravana a caminho", $"{ItemCatalog.CountName(t.RequestItem, t.RequestCount)} · {t.RequestReward} moedas", Cozy.Broto));
                deals.Add(Cozy.Button("Chamar de volta", () => { if (Trade.RecallCart(Em, town)) RenderWindow(); }, Cozy.CreamDark, 11f));
                {
                    int3 location = t.CartCell;
                    if (ambush != Entity.Null) deals.Add(HelpRow(Em.GetComponentData<TravelMeeting>(ambush).Cell));
                    deals.Add(Cozy.Button("Ver carroça", () => ShowOutpostLocation(location), Cozy.CreamDark, 11f));
                }
            }
            else if (t.RequestCount > 0)
            {
                var req = Cozy.Row(6);
                req.style.alignItems = Align.Center;
                req.style.marginTop = 4;
                req.Add(Cozy.ItemIcon(t.RequestItem, 20f));
                Label what = Cozy.Txt($"Pedem {t.RequestCount} {ItemCatalog.Name(t.RequestItem).ToLowerInvariant()} · {t.RequestReward} moedas (tem {stock.Get(t.RequestItem)})", 11f, Cozy.Creme);
                what.style.flexGrow = 1;
                req.Add(what);
                Button send = Cozy.Button("Enviar caravana", () => { Trade.FulfilRequest(Em, town); RenderWindow(); }, Cozy.Sage, 11f);
                send.tooltip = "Pagamento na chegada. O prazo do pedido vale para a saída.";
                send.SetEnabled(stock.Get(t.RequestItem) >= t.RequestCount && Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds <= t.RequestUntil);
                req.Add(send);
                // EXTRA-2: o caminho guardado da linha de carroça com esta vila.
                deals.Add(WayButton("vila:" + t.Name, t.Name.ToString(), Carts.ParkingSpot(Em), Trade.TownGate(Em, t), true, RenderWindow, line: town));
                deals.Add(req);
                // H2-3: a escolta da carroça que vai levar (a livre mais perto do estandarte).
                Entity colonyE = Colony.Ensure(Em);
                if (Em.HasComponent<ColonyBanner>(colonyE))
                {
                    Entity freeCart = Carts.Free(Em, Em.GetComponentData<ColonyBanner>(colonyE).Cell);
                    if (freeCart != Entity.Null) deals.Add(EscortRow(freeCart));
                }
            }
            if (t.Relation >= Spending.RareOrderFriendship)
            {
                int offered = 0;
                foreach (Item r in Spending.Rare)
                {
                    if (r == t.Produces1 || r == t.Produces2 || offered++ >= Spending.RareOffers) continue;
                    Item wanted = r;
                    Button order = Cozy.Button($"Encomendar {ItemCatalog.Name(wanted).ToLowerInvariant()} · {Spending.RareOrderPrice(wanted)} moedas", () =>
                    {
                        if (!Spending.OrderRare(Em, town, wanted, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu para encomendar: " + why + ".";
                        RenderWindow();
                    }, Cozy.CreamDark, 11f);
                    order.tooltip = $"Chega em {Spending.RareOrderDays:0} dias.";
                    order.style.marginTop = 4;
                    deals.Add(order);
                }
            }
            if (deals.childCount > 1) into.Add(deals);

            // Their trader, when one is here.
            if (Trade.TraderPresent(em, e))
            {
                VisualElement market = Section("Comerciante no estandarte");
                var grid = Cozy.Row(0);
                grid.style.flexWrap = Wrap.Wrap;
                grid.style.marginTop = 4;
                foreach (Item item in new[] { t.Produces1, t.Produces2, Item.Bread, Item.Log, Item.Bed, Item.Ladle })
                {
                    Item it = item;
                    var cell = Cozy.Column();
                    cell.style.width = 86;
                    cell.style.alignItems = Align.Center;
                    cell.style.marginRight = 4;
                    cell.style.marginBottom = 6;
                    cell.style.backgroundColor = Cozy.Fundo;
                    cell.style.paddingTop = cell.style.paddingBottom = 4;
                    cell.Add(Cozy.ItemIcon(it, 24f));
                    cell.Add(Cozy.Txt($"{ItemCatalog.Name(it)} ({stock.Get(it)})", 10f, Cozy.Creme));
                    int maker = Residents.ArtisanOf(em, town, it); // H3-2: quem fez
                    if (maker >= 0) cell.Add(Cozy.Txt($"{em.GetBuffer<TownResident>(town)[maker].Name} · {Residents.RoleName(em.GetBuffer<TownResident>(town)[maker])}", 9f, Cozy.CremeSuave));
                    int quantity = 1;
                    int buyPrice = Trade.BuyPrice(em, town, t, it); // H3-2: com o desconto do artesão amigo
                    int sellPrice = Trade.SellPrice(em, t, it);
                    int coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
                    var count = new TypeBox("1", 3);
                    count.name = "trade-amount-" + it;
                    count.tooltip = "Quantidade";
                    count.style.width = 56;
                    var buy = Cozy.Button("", () => { Trade.Buy(Em, town, it, quantity); RenderWindow(); }, null, 10f);
                    var sell = Cozy.Button("", () => { Trade.Sell(Em, town, it, quantity); RenderWindow(); }, null, 10f);
                    void Quote()
                    {
                        buy.text = $"Comprar {quantity * buyPrice}";
                        sell.text = $"Vender {quantity * sellPrice}";
                        buy.SetEnabled(coins >= quantity * buyPrice);
                        sell.SetEnabled(stock.Get(it) >= quantity);
                    }
                    count.Changed += text =>
                    {
                        if (int.TryParse(text, out int value)) quantity = Mathf.Clamp(value, 1, 99);
                        Quote();
                    };
                    count.RegisterCallback<FocusOutEvent>(_ => count.value = quantity.ToString());
                    Quote();
                    cell.Add(count);
                    cell.Add(buy);
                    cell.Add(sell);
                    grid.Add(cell);
                }
                market.Add(grid);
                into.Add(market);
            }
            DiplomacyDetail(town, into); // H3-2
        }
    }
}
