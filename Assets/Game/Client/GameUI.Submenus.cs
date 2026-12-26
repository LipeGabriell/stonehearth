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
    /// The submenus over the bottom bar (zones, building, placing, harvesting, defence). They grow
    /// upward from the bar: the row of tools sits just over it, and what a chosen tool offers
    /// opens above that. Each is drawn on the design system's wood panels.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>The panel the submenus not redrawn yet put their buttons in.</summary>
        VisualElement _subRow;

        /// <summary>A wood panel of the HUD: madeira in a 4 px moldura frame, square.</summary>
        static VisualElement HudPanel(VisualElement e, float padX = 14f, float padY = 12f)
        {
            // The guide's HUD panel: dark wood, a 4 px contorno and the light line inside it.
            Cozy.Moldura4(e, Cozy.HudFundo, Cozy.HudContorno, Cozy.HudBrilho);
            e.style.paddingLeft = e.style.paddingRight = padX + 3f;
            e.style.paddingTop = e.style.paddingBottom = padY + 3f;
            e.style.marginBottom = 0;
            e.pickingMode = PickingMode.Position;
            return e;
        }

        /// <summary>Set a tool and keep the submenu open (its options stay at hand).</summary>
        void PickTool(Tool tool)
        {
            ToolController.Instance?.SetTool(tool);
            _refresh = 0f;
        }

        // ------------------------------------------------------------------ zones

        /// <summary>The zone chosen in the zones submenu: "campo" or "estoque" ("" for none yet).</summary>
        string _zoneKind = "";
        /// <summary>The category the place menu shows; -1 for all.</summary>
        int _placeCat = -1;

        static string[] PlaceCats => PlaceCatalog.Categories;
        static readonly string[] PlaceCatIcons = { "items/hammer", "icons/people", "uiicons/cerca", "uiicons/espadas", "icons/church", "uiicons/estrela", "items/chair", "uiicons/folha", "uiicons/engrenagem" };

        /// <summary>Os grupos vêm de PlaceCatalog (a varredura dos testes confere que nada com custo fica de fora).</summary>
        static PartKind[] PlaceKinds(int category) => PlaceCatalog.Shown(Em, category);

        static string PlaceIcon(PartKind kind) => kind switch
        {
            PartKind.Workbench or PartKind.Anvil or PartKind.ApprenticeBench => "items/hammer",
            PartKind.Oven or PartKind.Smelter or PartKind.Kiln => "uiicons/forno",
            PartKind.AlchemyBench => "icons/heart",
            PartKind.Millstone => "icons/farm",
            PartKind.Forge or PartKind.VillageHearth => "icons/campfire",
            PartKind.MasonBench => "uiicons/bloco",
            PartKind.Loom => "itemicons/cloth",
            PartKind.TrainingDummy or PartKind.WeaponRack => "uiicons/espadas",
            PartKind.Fence or PartKind.Gate => "uiicons/cerca",
            PartKind.Beehive => "uiicons/berries",
            PartKind.Trap => "itemicons/snare",
            PartKind.TrophyStand => "itemicons/trophy",
            PartKind.Ballista or PartKind.Catapult => "icons/tower",
            PartKind.Shrine => "icons/church",
            PartKind.Statue => "uiicons/estrela",
            PartKind.Fountain or PartKind.Well => "uiicons/gota",
            PartKind.Bed => "itemicons/bed",
            PartKind.Table or PartKind.SideTable or PartKind.MayorDesk => "itemicons/table",
            PartKind.Chair => "itemicons/chair",
            PartKind.Chest => "itemicons/chest",
            PartKind.Crate => "itemicons/crate",
            PartKind.Strongbox => "icons/pouch",
            PartKind.MarketStall => "icons/coins",
            PartKind.Rug => "uiicons/folha",
            PartKind.FlowerPot => "itemicons/pot",
            PartKind.Lamp or PartKind.LampPost or PartKind.CrystalLamp => "uiicons/vela",
            PartKind.Pedestal or PartKind.StandingStone or PartKind.ContainmentMarker or PartKind.Astrolabe => "uiicons/bloco",
            PartKind.SilverBell => "icons/award",
            PartKind.Vase => "itemicons/vase",
            PartKind.ClothBanner or PartKind.Tent => "icons/flag",
            // H4-3 e H4-6, provisórios até o ícone próprio.
            PartKind.IceBox => "itemicons/crate",
            PartKind.ColdChamber => "itemicons/chest",
            PartKind.FurRug => "uiicons/folha",
            PartKind.OfferingPost => "uiicons/cerca",
            PartKind.IgneousAltar => "icons/campfire",
            PartKind.DragonSkull => "icons/award",
            _ => "uiicons/engrenagem",
        };

        static string PlaceDescription(PartKind kind) => kind switch
        {
            PartKind.Workbench => "O carpinteiro usa para fazer ferramentas e móveis de madeira.",
            PartKind.Oven => "O cozinheiro assa pão e prepara refeições.",
            PartKind.Millstone => "Transforma trigo em farinha. Com energia, mói até 3 vezes mais rápido.",
            PartKind.Smelter => "O ferreiro usa toras para fundir ferro e cobre. Cobre e estanho viram bronze.",
            PartKind.Forge => "O ferreiro aquece o metal aqui antes de trabalhá-lo na bigorna.",
            PartKind.Anvil => "O ferreiro fabrica ferramentas, armas e armaduras; precisa de uma forja por perto.",
            PartKind.MasonBench => "O artesão de pedra transforma pedra em tijolos.",
            PartKind.Loom => "O tecelão transforma linho ou lã em tecido.",
            PartKind.Kiln => "O oleiro queima argila para fazer peças de cerâmica.",
            PartKind.AlchemyBench => "Precisa de teto.",
            PartKind.TrainingDummy => "Lenhadores, mineiros e agricultores praticam seus ofícios aqui.",
            PartKind.ApprenticeBench => "Artesãos praticam o próprio ofício nesta bancada.",
            PartKind.Fence => "Cerca baixa: impede a passagem de moradores e animais.",
            PartKind.Gate => "Moradores passam pelo portão; animais e invasores ficam do lado de fora.",
            PartKind.Beehive => "Abelhas produzem mel e cera perto de flores; o agricultor recolhe os dois.",
            PartKind.Well => $"Balde para regar em qualquer lugar: {WeatherRules.WellSeconds:0} s por balde, {WeatherRules.WellDroughtSeconds:0} s na seca. Não enche canal nem roda.",
            PartKind.Trap => "Fica escondida no chão e derruba por um tempo o invasor que pisa nela.",
            PartKind.TrophyStand => "Exibe o troféu do chefe orc e deixa o cômodo mais bonito.",
            PartKind.Ballista => "Atira nos orcs a até 12 blocos. Só o engenheiro monta.",
            PartKind.WeaponRack => $"Guarda até {MilitiaRules.RackSlots} armas de milícia (lanças e fundas).",
            PartKind.Catapult => "Arremessa pedras nos orcs entre 4 e 16 blocos. Só o engenheiro monta.",
            PartKind.VillageHearth => "Marco central do acampamento; construa-o para fundar um povoado.",
            PartKind.Shrine => "Marco central do povoado; permite que ele cresça para vila e depois cidade.",
            PartKind.Statue => "Enfeita a praça e custa moedas do tesouro além dos materiais.",
            PartKind.Fountain => "Enfeita a praça e custa moedas do tesouro além dos materiais.",
            PartKind.Bed => "Um morador usa esta cama para dormir; quartos bonitos melhoram o ânimo.",
            PartKind.Table => "Mesa de 2 × 2 blocos.",
            PartKind.SideTable => "Mesa de 1 × 1 bloco.",
            PartKind.Chair => "Parte da mobília de um quarto; ajuda a deixá-lo mais bonito.",
            PartKind.Chest => "Guarda itens fora da chuva; alimentos estragam mais devagar aqui.",
            PartKind.Crate => "Um pequeno espaço fechado para guardar itens.",
            PartKind.Strongbox => "Mostra as moedas do tesouro da vila; não guarda itens.",
            PartKind.MarketStall => "Itens colocados à venda aqui podem ser comprados por viajantes.",
            PartKind.Tent => $"Teto de {FrostRules.TentReach * 2 + 1} × {FrostRules.TentReach * 2 + 1}. Com 1 tora, fogo por meio dia.",
            PartKind.IceBox => $"Com gelo, a comida a até {ColdStoreRules.IceBoxReach:0} blocos não estraga. Gasta 1 gelo a cada {ColdStoreRules.IceDays:0} dias.",
            PartKind.ColdChamber => $"A comida a até {ColdStoreRules.ChamberReach:0} blocos não estraga.",
            PartKind.OfferingPost => $"No território do dragão: um animal amarrado aqui tira {DragonRules.IreOffering:0} de Ira no próximo voo.",
            PartKind.IgneousAltar => $"A até {MageRules.AltarLavaReach} blocos de lava, um por mundo. O rito de {MageRules.RiteDays:0} dias faz o Mago de Fogo.",
            PartKind.DragonSkull => $"+{DragonRules.SkullRank} no rank da vila.",
            PartKind.Rug or PartKind.FurRug or PartKind.FlowerPot or PartKind.Vase or PartKind.ClothBanner => "Enfeite que deixa o cômodo mais bonito.",
            PartKind.Lamp => "Ilumina um cômodo depois que escurece.",
            PartKind.LampPost => "Ilumina o lado de fora à noite; quem trabalha perto mantém o ritmo do dia.",
            PartKind.CrystalLamp => $"Luz de {CaveRules.CrystalLampRadius:0} blocos.",
            PartKind.Pedestal => $"Com uma relíquia: +{CaveRules.PedestalRank} no rank da vila.",
            PartKind.SilverBell => "Sino do vigia.",
            PartKind.MayorDesk => "Uma por cidade, sob teto, fora de casa.",
            PartKind.StandingStone => $"Com {ForestRules.GroveTrees} árvores vivas a {ForestRules.GroveReach:0} blocos, uma a muda ancestral crescida: o Vigor do Druida se refaz aqui.",
            PartKind.ContainmentMarker => $"A mancha não avança a menos de {SwampRules.HoldReach:0} blocos dele.",
            PartKind.Astrolabe => $"A céu aberto. Sinais dos eventos {WorldEventRules.AstrolabeEarlierDays:0} dias antes; previsão de {WorldEventRules.ForecastDaysAstrolabe} dias.",
            PartKind.WaterWheel => "Gera energia quando água cai sobre a roda; deixe espaço livre para as pás girarem.",
            PartKind.Windmill or PartKind.Windmill2 or PartKind.Windmill3 or PartKind.Windmill4 => $"Gera energia com o vento. As pás ocupam {PartCatalog.SailRadiusOf(kind) * 2 + 1} × {PartCatalog.SailRadiusOf(kind) * 2 + 1} blocos ao girar.",
            PartKind.Shaft or PartKind.VerticalShaft => "Leva energia entre máquinas alinhadas.",
            PartKind.Gearbox => "Liga eixos; pode mudar a direção ou dividir a energia.",
            PartKind.HandCrank => "Um morador gira a manivela para fornecer energia às máquinas.",
            PartKind.ChainSprocket => "Duas rodas dentadas ligadas por corrente levam energia entre eixos distantes.",
            _ => "",
        };

        string _placeSearch = "";

        /// <summary>
        /// Placing, laid out as Stonehearth's place menu: the categories down the left, a search
        /// box, the objects as a grid of square icons (greyed when the village lacks what one
        /// takes), and under it the chosen object's card: what it does, what it takes, R to turn.
        /// </summary>
        void PlaceMenu()
        {
            ToolController tools = ToolController.Instance;
            var panel = HudPanel(Cozy.Row(0), 10f, 10f);
            panel.style.width = 492;
            panel.style.alignItems = Align.FlexStart;

            // Categories down the left.
            var cats = Cozy.Column();
            cats.style.width = 132;
            cats.style.flexShrink = 0;
            cats.style.marginRight = 10;
            cats.style.backgroundColor = Cozy.Fundo;
            Cozy.Border(cats, Cozy.Moldura, 2f, 5f);
            cats.Add(Cozy.SectionHead("Objetos"));
            cats.style.paddingTop = cats.style.paddingBottom = 4;
            for (int c = -1; c < PlaceCats.Length; c++)
            {
                int cat = c;
                bool on = c == _placeCat && _placeSearch.Length == 0;
                var tab = Cozy.Row(0);
                tab.style.height = 30;
                tab.style.paddingLeft = 8;
                tab.style.alignItems = Align.Center;
                tab.style.backgroundColor = on ? Cozy.Madeira : Color.clear;
                tab.style.borderLeftWidth = 2;
                tab.style.borderLeftColor = on ? Cozy.Mel : Color.clear;
                VisualElement icon = Cozy.Icon(c < 0 ? "icons/pouch" : PlaceCatIcons[c], on ? Cozy.Mel : Color.white, 16f);
                icon.style.marginRight = 6;
                icon.pickingMode = PickingMode.Ignore;
                tab.Add(icon);
                Label name = Cozy.Txt(c < 0 ? "Tudo" : PlaceCats[c], 12f, on ? Cozy.Mel : Cozy.CremeSuave);
                name.pickingMode = PickingMode.Ignore;
                tab.Add(name);
                tab.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); _placeCat = cat; _placeSearch = ""; OpenSubmenu("colocar"); });
                if (!on)
                {
                    tab.RegisterCallback<PointerEnterEvent>(_ => tab.style.backgroundColor = new Color(Cozy.MadeiraClara.r, Cozy.MadeiraClara.g, Cozy.MadeiraClara.b, 0.45f));
                    tab.RegisterCallback<PointerLeaveEvent>(_ => tab.style.backgroundColor = new Color(0, 0, 0, 0));
                }
                cats.Add(tab);
            }
            panel.Add(cats);

            var right = Cozy.Column();
            right.style.flexGrow = 1;
            right.style.flexShrink = 1;
            right.style.flexBasis = 0;
            right.style.minWidth = 0;

            // Search, and moving what is already placed.
            var head = Cozy.Row(6);
            head.style.alignItems = Align.Center;
            head.style.marginBottom = 6;
            head.style.flexShrink = 0;
            var search = SearchBox(_placeSearch, "Buscar objeto", 172f, null);
            search.style.flexGrow = 1;
            search.tooltip = "Procurar pelo nome";
            head.Add(search);
            bool moving = tools != null && tools.Current == Tool.MovePart;
            Button move = Cozy.Button(moving ? "Cancelar" : "Mover objeto", () => UseTool(moving ? Tool.Select : Tool.MovePart), moving ? Cozy.Honey : Cozy.CreamDark, 11f);
            move.tooltip = "Clique num objeto já colocado para levá-lo a outro lugar";
            head.Add(move);
            right.Add(head);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1;
            scroll.style.flexShrink = 1; // a grade cede o lugar; o cartão da peça fica inteiro
            scroll.style.flexBasis = 0;
            scroll.style.minHeight = 0;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Cozy.StyleScroll(scroll);
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.alignItems = Align.FlexStart;
            scroll.Add(grid);
            right.Add(scroll);

            var card = Cozy.Inset(8f);
            card.name = "place-card";
            card.style.flexShrink = 0;
            card.style.marginTop = 8;
            right.Add(card);

            FillPlaceGrid(grid, card);
            search.Changed += v => { _placeSearch = v ?? ""; FillPlaceGrid(grid, card); };
            panel.Add(right);

            if (_placeCat == 8 && _placeSearch.Length == 0)
            {
                Button chain = Cozy.Button($"Ligar rodas dentadas · corrente: {Colony.Stock(Em).Get(Item.Chain)}", () => UseTool(Tool.Chain), null, 11f);
                chain.tooltip = $"Clique numa roda dentada e depois na outra. Os eixos precisam ser paralelos, no mesmo plano, a até {Chains.Reach} blocos e sem obstáculo entre eles. Gasta 1 corrente de ferro do estoque.";
                chain.style.marginTop = 6;
                right.Add(chain);
            }
            right.style.alignSelf = Align.Stretch;
            Dock(panel);
        }

        /// <summary>The objects of the category (or all that match the search) as square icons,
        /// and the card of the one in hand.</summary>
        void FillPlaceGrid(VisualElement grid, VisualElement card)
        {
            grid.Clear();
            card.Clear();
            ToolController tools = ToolController.Instance;
            ColonyStock stock = Colony.Stock(Em);
            int coins = Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins;
            var kinds = new List<PartKind>();
            if (_placeSearch.Length == 0 && _placeCat >= 0) kinds.AddRange(PlaceKinds(_placeCat));
            else
                for (int c = 0; c < PlaceCats.Length; c++)
                    foreach (PartKind k in PlaceKinds(c))
                        if (!kinds.Contains(k) && PartCatalog.Name(k).IndexOf(_placeSearch, System.StringComparison.OrdinalIgnoreCase) >= 0) kinds.Add(k);
            PartKind? inHand = tools != null && tools.Current == Tool.Place ? tools.PlaceKind : (PartKind?)null;
            foreach (PartKind kind in kinds)
            {
                ObjectBuild cost = ObjectCosts.For(kind);
                int coinCost = PartCatalog.CoinCost(kind);
                string blocked = PlaceCatalog.Blocked(Em, kind);
                bool can = blocked == null && stock.Get(cost.Cost1) >= cost.Need1 && (cost.Need2 == 0 || stock.Get(cost.Cost2) >= cost.Need2) && coins >= coinCost;
                PartKind chosen = kind;
                VisualElement tile = Cozy.Tile(76f, 74f, () =>
                {
                    ToolController.Instance.PlaceKind = chosen;
                    ToolController.Instance.Orientation = 0;
                    UseTool(Tool.Place);
                }, chosen: inHand == kind, off: !can);
                tile.name = "place-" + kind;
                tile.style.marginRight = 5;
                tile.style.marginBottom = 5;
                tile.style.paddingTop = 6;
                VisualElement icon = Cozy.Icon(PlaceIcon(kind), Color.white, 28f);
                icon.pickingMode = PickingMode.Ignore;
                tile.Add(icon);
                string label = Capital(PartCatalog.Name(kind));
                Label name = Cozy.Txt(label, 11f, Cozy.Creme, wrap: true);
                name.style.width = Length.Percent(100);
                name.style.unityTextAlign = TextAnchor.MiddleCenter;
                name.pickingMode = PickingMode.Ignore;
                tile.Add(name);
                string prices = ItemCatalog.CountName(cost.Cost1, cost.Need1) + (cost.Need2 > 0 ? $" e {ItemCatalog.CountName(cost.Cost2, cost.Need2)}" : "") + (coinCost > 0 ? $" e {coinCost} moedas" : "");
                int recipe = Recipes.Making(cost.Cost1);
                string supply = can ? "Disponível" : blocked != null ? Capital(blocked) : kind == PartKind.Workbench ? "Um carpinteiro pode montar com uma tora."
                    : recipe >= 0 ? "Encomendar de " + Professions.Name(Recipes.All[recipe].Profession).ToLowerInvariant()
                    : "Aguardando materiais";
                tile.tooltip = $"{PlaceDescription(kind)}\n{prices} · {supply}";
                grid.Add(tile);
            }
            if (kinds.Count == 0) grid.Add(Cozy.Txt("Nenhum objeto encontrado.", 12f, Cozy.CremeSuave));

            // The card of the object in hand.
            card.style.display = inHand.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            if (!inHand.HasValue) return;
            PartKind k2 = inHand.Value;
            ObjectBuild c2 = ObjectCosts.For(k2, tools.StyleInHand);
            var line = Cozy.Row(8);
            line.style.alignItems = Align.Center;
            line.style.flexWrap = Wrap.Wrap;
            line.Add(Cozy.Icon(PlaceIcon(k2), Cozy.Mel, 22f));
            line.Add(Cozy.Txt(Capital(PartCatalog.Name(k2)), 14f, Cozy.Mel));
            MaterialCost(line, c2.Cost1, c2.Need1, stock.Get(c2.Cost1));
            if (c2.Need2 > 0) MaterialCost(line, c2.Cost2, c2.Need2, stock.Get(c2.Cost2));
            if (PartCatalog.CoinCost(k2) > 0) line.Add(Cozy.Txt($"{PartCatalog.CoinCost(k2)} moedas", 11f, coins >= PartCatalog.CoinCost(k2) ? Cozy.Creme : Cozy.Telha));
            var grow = new VisualElement();
            grow.style.flexGrow = 1;
            line.Add(grow);
            line.Add(Cozy.Key(KeyBindings.Label(GameAction.Rotate)));
            line.Add(Cozy.Txt("gira", 11f, Cozy.CremeSuave));
            card.Add(line);
            Label about = Cozy.Txt(PlaceDescription(k2), 11f, Cozy.CremeSuave);
            about.style.whiteSpace = WhiteSpace.Normal;
            card.Add(about);
            string no = PlaceCatalog.Blocked(Em, k2);
            if (no != null) card.Add(Cozy.Txt(Capital(no) + ".", 11f, Cozy.Telha, wrap: true));
            if (PlaceCatalog.AncientChoice(k2)) card.Add(AncientRow(tools, () => FillPlaceGrid(grid, card)));
            foreach (VisualElement part in line.Children()) part.style.flexShrink = 0;
            foreach (VisualElement part in card.Children()) part.style.flexShrink = 0;
        }

        /// <summary>H4-5: a madeira da porta e do portão: comum, ou ancestral (com o que custa e o que dá).</summary>
        VisualElement AncientRow(ToolController tools, System.Action redraw)
        {
            var box = Cozy.Column();
            box.name = "ancient-choice";
            box.Add(PaletteRow("Madeira", Cozy.Seg(new[] { "Comum", "Ancestral" }, tools.AncientWood ? 1 : 0, i => { tools.AncientWood = i == 1; redraw(); }, small: true)));
            if (tools.AncientWood)
                box.Add(Cozy.Txt($"{ItemCatalog.CountName(Item.AncientLog, ObjectCosts.AncientLogs)} · no estoque: {Colony.Stock(Em).Get(Item.AncientLog)} · aguenta o dobro contra arrombamento, a lava não queima", 11f,
                    Colony.Stock(Em).Get(Item.AncientLog) >= ObjectCosts.AncientLogs ? Cozy.CremeSuave : Cozy.Telha, wrap: true));
            return box;
        }

        static void MaterialCost(VisualElement tile, Item item, int need, int have)
        {
            var line = Cozy.Row(0);
            line.style.alignSelf = Align.Center;
            line.style.marginTop = 2;
            VisualElement icon = Cozy.ItemIcon(item, 14f);
            icon.style.marginRight = 3;
            line.Add(icon);
            line.Add(Cozy.Txt($"Precisa {need} · estoque: {have}", 10f, have >= need ? Cozy.CremeSuave : Cozy.Telha));
            line.tooltip = $"Precisa de {ItemCatalog.CountName(item, need)}; no estoque há {ItemCatalog.CountName(item, have)}.";
            tile.Add(line);
        }

        /// <summary>Captures: the zones submenu with one zone chosen.</summary>
        void ZonesFor(string kind)
        {
            _zoneKind = kind;
            OpenSubmenu("zonas");
        }

        static string SeasonIcon(Season s) => s switch
        {
            Season.Summer => "icons/sol",
            Season.Autumn => "icons/folha",
            Season.Winter => "icons/neve",
            _ => "icons/planta",
        };

        // ------------------------------------------------------------------ building

        /// <summary>A building tool: its key, name, picture, what it sets the tool controller to,
        /// and what it does (the tooltip).</summary>
        struct BuildTool
        {
            public string Key, Label, Icon, Tip, Shortcut;
            public Tool Tool;
            public System.Action Setup;
        }

        string _buildTool = "piso";

        /// <summary>Every building tool in one strip, as Stonehearth's building editor has them,
        /// in groups (null: a gap between groups).</summary>
        List<BuildTool?> BuildStrip()
        {
            ToolController t = ToolController.Instance;
            var list = new List<BuildTool?>();
            void Add(string key, string label, string icon, Tool tool, string tip, System.Action setup = null, string shortcut = null) =>
                list.Add(new BuildTool { Key = key, Label = label, Icon = icon, Tool = tool, Tip = tip, Setup = setup, Shortcut = shortcut });
            Add("telhado", "Telhado", "icons/telhado", Tool.Roof, "Clique no topo para cobrir o cômodo ou arraste para definir a área.");
            list.Add(null);
            Add("parede", "Parede", "icons/parede", Tool.Wall, "Clique em cada quina. Botão direito encerra.");
            Add("piso", "Piso", "icons/bloco", Tool.Floor, "Arraste sobre o chão para marcar a área.");
            Add("degraus", "Escadaria", "icons/escada", Tool.Stairs, "Clique onde começa; R gira");
            list.Add(null);
            Add("porta", "Porta", "icons/porta", Tool.AddOpening, "Clique numa parede (pronta ou em planta)", () => t.OpeningIsWindow = false);
            Add("janela", "Janela", "icons/janela", Tool.AddOpening, "Clique numa parede (pronta ou em planta)", () => t.OpeningIsWindow = true);
            Add("fechar", "Fechar", "icons/parede", Tool.CloseOpening, "Clique numa porta ou janela: a parede fecha");
            list.Add(null);
            Add("estrada", "Estrada", "icons/estrada", Tool.Road, "Arraste: chão de cascalho");
            Add("rampa", "Rampa", "icons/estrada", Tool.Ramp, "Clique no pé e no topo do desnível");
            Add("ponte", "Ponte", "icons/estrada", Tool.Bridge, "Clique numa margem e na outra");
            Add("passadico", "Passadiço", "icons/estrada", Tool.Boardwalk, "Clique no começo e no fim: tábuas sobre a lama e as poças"); // H4-4
            Add("escada", "Escada de mão", "icons/escada", Tool.Ladder, "Clique na parede ou no barranco", null, KeyBindings.Label(GameAction.Ladder));
            list.Add(null);
            Add("blocos", "Blocos", "icons/bloco", Tool.Blocks, "Cliques marcam blocos; Ctrl+Z desfaz; Enter manda");
            Add("desmontar", "Desmontar", "icons/lixeira", Tool.RemoveWall, "Clique numa parede feita com Parede: o material volta");
            list.Add(null);
            Add("plantas", "Plantas", "icons/notepad", Tool.Blueprint, "Casas salvas para construir igual");
            return list;
        }

        void UseBuildTool(BuildTool tool)
        {
            _buildTool = tool.Key;
            if (ToolController.Instance == null) return;
            tool.Setup?.Invoke();
            if (tool.Key == "plantas")
            {
                // The first saved blueprint in hand (the others are chosen in the palette).
                ToolController t = ToolController.Instance;
                if (t.ChosenBlueprint == null) foreach ((string _, Blueprint bp) in Blueprints.List()) { t.ChosenBlueprint = bp; break; }
                if (t.ChosenBlueprint == null) { t.SetTool(Tool.Select); OpenSubmenu("construir"); return; }
            }
            PickTool(tool.Tool);
            OpenSubmenu("construir");
        }

        /// <summary>Captures: the building menu with one of its tools in hand.</summary>
        void ShowBuildTool(string key)
        {
            foreach (BuildTool? tool in BuildStrip()) if (tool.HasValue && tool.Value.Key == key) { UseBuildTool(tool.Value); return; }
        }

        int _decorTab;
        void BuildMenu()
        {
            var tools = ToolController.Instance;
            var panel = StripPanel(1030f);
            panel.name = "construction-menu";
            var body = Cozy.Row(6);
            body.style.alignItems = Align.FlexStart;
            panel.Add(body);
            VisualElement Group(string title, float width)
            {
                var column = Cozy.Column();
                column.style.width = width;
                column.style.flexShrink = 0;
                column.Add(Cozy.SectionHead(title));
                body.Add(column);
                return column;
            }
            VisualElement Grid(VisualElement parent)
            {
                var grid = Cozy.Row(0);
                grid.style.flexWrap = Wrap.Wrap;
                parent.Add(grid);
                return grid;
            }
            var decor = Group("Decoração", 280);
            decor.Add(Cozy.Seg(new[] { "Vãos", "Móveis", "Enfeites", "Oficinas" }, _decorTab,
                i => { _decorTab = i; OpenSubmenu("construir"); }, small: true));
            var objects = Grid(decor);
            objects.style.marginTop = 5;
            var structure = Grid(Group("Estrutura", 304));
            var palette = Group("Materiais e opções", 402);
            void Tile(VisualElement grid, string label, string icon, string tip, bool active, System.Action click)
            {
                var tile = Cozy.Tile(grid == objects ? 53f : 58f, 51f, click, chosen: active);
                tile.style.marginRight = 2;
                tile.style.marginBottom = 3;
                tile.style.paddingTop = 4;
                var art = Cozy.Icon(icon, active ? Cozy.Mel : Color.white, 23f);
                art.pickingMode = PickingMode.Ignore;
                tile.Add(art);
                var name = Cozy.Txt(label, 10f, active ? Cozy.Mel : Cozy.Creme);
                name.pickingMode = PickingMode.Ignore;
                tile.Add(name);
                tile.tooltip = tip;
                grid.Add(tile);
            }
            BuildTool? current = null;
            foreach (var entry in BuildStrip())
            {
                if (!entry.HasValue) continue;
                var tool = entry.Value;
                bool opening = tool.Tool == Tool.AddOpening || tool.Tool == Tool.CloseOpening;
                bool selected = tool.Key == _buildTool && tools.Current != Tool.Place;
                if (selected) current = tool;
                if (opening && _decorTab != 0) continue;
                Tile(opening ? objects : structure, tool.Key == "escada" ? "Escada" : tool.Label,
                    tool.Icon, tool.Tip, selected, () => UseBuildTool(tool));
            }
            if (_decorTab != 0)
            {
                foreach (var kind in PlaceKinds(_decorTab == 3 ? 0 : _decorTab + 5))
                {
                    string label = Capital(PartCatalog.Name(kind));
                    Tile(objects, label.Length > 9 ? label.Substring(0, 8) + "…" : label, PlaceIcon(kind), label,
                        tools.Current == Tool.Place && tools.PlaceKind == kind, () =>
                        {
                            tools.PlaceKind = kind;
                            tools.Orientation = 0;
                            PickTool(Tool.Place);
                            OpenSubmenu("construir");
                        });
                }
            }
            if (tools.Current == Tool.Place)
            {
                palette.Add(Cozy.Txt(Capital(PartCatalog.Name(tools.PlaceKind)), 14f, Cozy.Mel));
                palette.Add(Cozy.Txt(PlaceDescription(tools.PlaceKind), 12f, Cozy.CremeSuave, wrap: true));
                string no = PlaceCatalog.Blocked(Em, tools.PlaceKind);
                if (no != null) palette.Add(Cozy.Txt(Capital(no) + ".", 11f, Cozy.Telha, wrap: true));
                if (PartStyles.HasTiers(tools.PlaceKind))
                {
                    // Shown rough, common, fine; stored as PartStyles (0 is the common piece).
                    byte[] tiers = { PartStyles.Rough, PartStyles.Common, PartStyles.Fine };
                    palette.Add(PaletteRow("Modelo", Cozy.Seg(new[] { "Tosco", "Comum", "Fino" }, System.Array.IndexOf(tiers, tools.PlaceStyle), i =>
                    {
                        tools.PlaceStyle = tiers[i];
                        OpenSubmenu("construir");
                    }, small: true)));
                    ObjectBuild bill = ObjectCosts.For(tools.PlaceKind, tools.PlaceStyle);
                    palette.Add(Cozy.Txt(ItemCatalog.CountName(bill.Cost1, bill.Need1) + (bill.Need2 > 0 ? $" e {ItemCatalog.CountName(bill.Cost2, bill.Need2)}" : "")
                        + $" · beleza {PartCatalog.Beauty(tools.PlaceKind, tools.PlaceStyle):0.#}", 11f, Cozy.Creme));
                }
                palette.Add(Cozy.Txt("R para girar", 11f, Cozy.Creme));
            }
            else if (current.HasValue)
            {
                var options = new ScrollView(ScrollViewMode.Vertical);
                options.style.maxHeight = 210;
                options.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                Cozy.StyleScroll(options);
                options.Add(BuildPalette(current.Value, tools, Colony.Stock(Em)));
                palette.Add(options);
            }
            panel.Add(ProjectBar(Em));
            _submenu.Add(panel);
        }

        readonly Dictionary<Item, int> _draftCost = new Dictionary<Item, int>();

        /// <summary>Redraw the building menu if it is open (a blueprint was drawn).</summary>
        public void RefreshBuildMenu()
        {
            if (_submenuKind == "construir" && _submenu.style.display == DisplayStyle.Flex) OpenSubmenu("construir");
        }

        /// <summary>The blueprint, as in Stonehearth: what is drawn stays a plan (in blue) until
        /// Construir; its bill; planning can be switched off; and the floor being looked at.</summary>
        VisualElement ProjectBar(EntityManager em)
        {
            var bar = Cozy.Row(6);
            bar.style.alignItems = Align.Center;
            bar.style.marginTop = 8;
            bar.style.paddingTop = 8;
            bar.style.borderTopWidth = 1;
            bar.style.borderTopColor = Cozy.MadeiraClara;
            bar.style.flexWrap = Wrap.Wrap;

            Button down = Cozy.Button("▼", () => { Rig?.StepLayer(-1, true); OpenSubmenu("construir"); }, Cozy.CreamDark, 11f);
            down.tooltip = "Um andar abaixo (Shift+PageDown): para ver e mobiliar o de baixo";
            Button up = Cozy.Button("▲", () => { Rig?.StepLayer(+1, true); OpenSubmenu("construir"); }, Cozy.CreamDark, 11f);
            up.tooltip = "Um andar acima (Shift+PageUp)";
            bar.Add(down);
            bar.Add(up);
            Label level = Cozy.Txt(Rig != null ? Rig.LayerName() : "", 11f, Cozy.CremeSuave);
            level.style.minWidth = 70;
            bar.Add(level);

            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            bar.Add(spacer);

            Button mode = Cozy.Button(ToolController.PlanMode ? "✎ Projeto" : "⚒ Direto", () =>
            {
                ToolController.PlanMode = !ToolController.PlanMode;
                OpenSubmenu("construir");
            }, ToolController.PlanMode ? Cozy.Sage : Cozy.CreamDark, 11f);
            mode.tooltip = ToolController.PlanMode ? "Revise os materiais antes de dar a ordem."
                                                   : "Os moradores começam assim que você marca a obra.";
            bar.Add(mode);

            int drafts = ConstructionApi.Drafts(em, _draftCost);
            if (drafts == 0)
            {
                if (ToolController.PlanMode) bar.Add(Cozy.Txt("Arraste para desenhar o piso.", 11f, Cozy.CremeSuave));
                return bar;
            }
            ColonyStock stock = Colony.Stock(em);
            foreach (var pair in _draftCost)
            {
                VisualElement i = Cozy.ItemIcon(pair.Key, 18f);
                i.tooltip = $"{ItemCatalog.Name(pair.Key)}: precisa {pair.Value}, tem {stock.Get(pair.Key)}";
                bar.Add(i);
                bar.Add(Cozy.Txt($"{pair.Value}", 12f, stock.Get(pair.Key) >= pair.Value ? Cozy.Creme : Cozy.Telha));
            }
            bar.Add(Cozy.Button("Desfazer  Ctrl+Z", () => ToolController.Instance?.UndoDraft(), Cozy.CreamDark, 11f));
            Button go = Cozy.Button(drafts == 1 ? "Construir" : $"Construir ({drafts})", () =>
            {
                ConstructionApi.BuildDrafts(Em);
                Sounds.Ui("confirm", 0.45f);
                OpenSubmenu("construir");
            }, Cozy.Honey, 13f);
            go.tooltip = "Os moradores levam os materiais até a obra.";
            bar.Add(go);
            Button discard = Cozy.Button("Descartar", () =>
            {
                ConstructionApi.DiscardDrafts(Em);
                Sounds.Ui("click", 0.3f);
                OpenSubmenu("construir");
            }, Cozy.CreamDark, 11f);
            discard.tooltip = "Remove todos os projetos em espera.";
            bar.Add(discard);
            return bar;
        }

        /// <summary>One line of the palette: a small label, then its choices.</summary>
        static VisualElement PaletteRow(string label, VisualElement choices)
        {
            var row = Cozy.Row(0);
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 6;
            Label l = Cozy.Txt(label, 12f, Cozy.CremeSuave);
            l.style.width = 92;
            l.style.flexShrink = 0;
            row.Add(l);
            choices.style.flexShrink = 1;
            row.Add(choices);
            return row;
        }

        /// <summary>Materials as swatches (the item's picture), the chosen one framed; the tooltip
        /// says what it is, what one costs and what the stock holds.</summary>
        static VisualElement Swatches((string name, ushort block, Item picture)[] items, ushort chosen, ColonyStock stock, System.Action<ushort> pick, bool allowRemoval = false)
        {
            var row = Cozy.Row(0);
            row.style.flexWrap = Wrap.Wrap;
            foreach ((string name, ushort block, Item picture) in items)
            {
                ushort b = block;
                bool remove = allowRemoval && block == BlockIds.Air;
                bool on = chosen == block;
                VisualElement tile = Cozy.Tile(38f, 38f, () => pick(b), chosen: on, fill: Cozy.Fundo);
                tile.name = "material-" + block;
                tile.style.marginRight = 4;
                tile.style.marginBottom = 2;
                VisualElement pic = remove ? Cozy.Icon("icons/lixeira", Color.white, 22f)
                    // Sem ícone próprio, um bloco na cor do material (o genérico é uma picareta ou um machado).
                    : Cozy.Sprite("itemicons/" + picture.ToString().ToLowerInvariant()) == null ? Cozy.Icon("uiicons/bloco", Color.Lerp(ItemCatalog.Color(picture), Color.white, 0.35f), 24f)
                    : Cozy.ItemIcon(picture, 24f);
                pic.pickingMode = PickingMode.Ignore;
                tile.Add(pic);
                Item cost = block == 0 ? Item.Log : Colony.CostOf(block, out Item c) ? c : Item.Log;
                bool hasCost = !remove && (block == 0 || Colony.CostOf(block, out _));
                tile.tooltip = remove ? $"{name}: o material volta (1 a cada {BuildCredit.BlocksPerResource} blocos)"
                    : hasCost ? $"{name}\n1 {ItemCatalog.Name(cost).ToLowerInvariant()} a cada {BuildCredit.BlocksPerResource} blocos · no estoque: {stock.Get(cost)}" : name;
                if (hasCost && stock.Get(cost) == 0) tile.style.opacity = 0.55f;
                row.Add(tile);
            }
            return row;
        }

        /// <summary>The chosen tool's palette: only what that tool uses, each on one short line.</summary>
        VisualElement BuildPalette(BuildTool tool, ToolController tools, ColonyStock stock)
        {
            var box = Cozy.Column();
            box.style.backgroundColor = Cozy.Moldura;
            box.style.paddingLeft = box.style.paddingRight = 10;
            box.style.paddingTop = 8;
            box.style.paddingBottom = 2;

            var title = Cozy.Row(8);
            title.style.alignItems = Align.Center;
            title.style.marginBottom = 6;
            title.Add(Cozy.Txt(tool.Label, 14f, Cozy.Mel));
            Label tip = Cozy.Txt(tool.Tip, 11f, Cozy.CremeSuave);
            tip.style.whiteSpace = WhiteSpace.Normal;
            tip.style.flexShrink = 1;
            tip.style.marginLeft = 10;
            title.Add(tip);
            box.Add(title);

            void Height() => box.Add(PaletteRow("Altura", Cozy.Seg(new[] { "5", "6", "7", "8" }, System.Array.IndexOf(new[] { 5, 6, 7, 8 }, tools.HouseWallHeight),
                i => { ToolController.Instance.HouseWallHeight = 5 + i; OpenSubmenu("construir"); }, small: true)));
            void RoofShape()
            {
                RoofStyle[] styles = { RoofStyle.Gable, RoofStyle.Hip, RoofStyle.Flat, RoofStyle.None };
                box.Add(PaletteRow("Telhado", Cozy.Seg(new[] { "2 águas", "4 águas", "Plano", "Sem teto" }, System.Array.IndexOf(styles, tools.HouseRoof),
                    i => { ToolController.Instance.HouseRoof = styles[i]; OpenSubmenu("construir"); }, small: true)));
            }
            void RoofCover()
            {
                box.Add(PaletteRow("Cobertura", Swatches(PlaceCatalog.Covers, tools.HouseRoofBlock, stock, b => { ToolController.Instance.HouseRoofBlock = b; OpenSubmenu("construir"); })));
            }
            void Walls() => box.Add(PaletteRow("Paredes", Swatches(PlaceCatalog.Walls, tools.HouseWall, stock, b => { ToolController.Instance.HouseWall = b; OpenSubmenu("construir"); })));
            void Floors() => box.Add(PaletteRow("Piso", Swatches(PlaceCatalog.Floors, tools.FloorMaterial, stock, b => { ToolController.Instance.FloorMaterial = b; OpenSubmenu("construir"); })));
            void Note(string text) => box.Add(Cozy.Txt(text, 11f, Cozy.CremeSuave, wrap: true));

            switch (tool.Key)
            {
                case "comodo":
                case "sobrado":
                {
                    Walls();
                    Floors();
                    RoofCover();
                    RoofShape();
                    Height();
                    var sides = OpenSides(tools.HouseOpenSides);
                    sides.style.transformOrigin = new TransformOrigin(0, 0);
                    sides.style.scale = new Scale(new Vector2(0.6f, 0.6f));
                    sides.style.marginBottom = -32;
                    sides.style.marginRight = -32;
                    var sidesRow = PaletteRow("Lados abertos", sides);
                    sidesRow.tooltip = "Clique num lado para deixá-lo aberto (varanda, galpão)";
                    box.Add(sidesRow);
                    Note(tool.Key == "sobrado" ? $"Lado maior de {tools.HouseWallHeight + 3} a {RoomSpec.MaxDrag} blocos (cabe a escada)" : $"De {RoomSpec.MinDrag} a {RoomSpec.MaxDrag} blocos por lado.");
                    break;
                }
                case "telhado":
                    RoofCover();
                    RoofShape();
                    Note($"Até {RoomSpec.MaxDrag + 2} × {RoomSpec.MaxDrag + 2}");
                    break;
                case "parede":
                    Walls();
                    Height();
                    break;
                case "piso":
                    Floors();
                    break;
                case "degraus":
                    Floors();
                    Height();
                    break;
                case "blocos":
                {
                    ushort chosen = tools.Current == Tool.Blocks ? tools.BlockMaterial : (ushort)0xFFFF;
                    box.Add(PaletteRow("Bloco", Swatches(PlaceCatalog.Blocks, chosen, stock, b => { ToolController.Instance.BlockMaterial = b; PickTool(Tool.Blocks); OpenSubmenu("construir"); }, allowRemoval: true)));
                    break;
                }
                case "desmontar":
                    Note($"Devolve 1 a cada {BuildCredit.BlocksPerResource} blocos. Para uma casa inteira, clique nela e use Desmontar.");
                    break;
                case "escada":
                    Note($"1 tora a cada {BuildCredit.BlocksPerResource} degraus · no estoque: {stock.Get(Item.Log)}");
                    break;
                case "estrada":
                {
                    int2 most = ToolController.MaxSize(Tool.Road).Value;
                    Note($"1 pedra a cada {BuildCredit.BlocksPerResource} blocos · até {most.x} × {most.y} · no estoque: {stock.Get(Item.Stone)}");
                    break;
                }
                case "porta":
                case "janela":
                    bool window = tool.Key == "janela";
                    box.Add(PaletteRow(window ? "Modelo" : "Batente", Cozy.Seg(window ? new[] { "Cruz", "Treliça", "Pedra" } : new[] { "Simples", "Talhada", "Pedra", "Trabalhada" },
                        window ? tools.WindowStyle : tools.DoorStyle, i =>
                        {
                            if (window) tools.WindowStyle = (byte)i;
                            else tools.DoorStyle = (byte)i;
                            OpenSubmenu("construir");
                        }, small: true)));
                    if (!window)
                    {
                        box.Add(PaletteRow("Folha", Cozy.Seg(new[] { "Tábuas", "Almofada", "Nó", "Losango", "Arco", "Reforçada" }, tools.DoorLeaf, i =>
                        {
                            tools.DoorLeaf = (byte)i;
                            OpenSubmenu("construir");
                        }, small: true)));
                        if (tools.DoorLeaf == PartStyles.ReinforcedLeaf)
                            Note($"1 barra de ferro · no estoque: {stock.Get(Item.IronBar)} · aguenta o dobro contra arrombamento");
                        box.Add(AncientRow(tools, () => OpenSubmenu("construir")));
                    }
                    Note("Instalação ao concluir a obra.");
                    break;
                case "plantas":
                {
                    var list = Cozy.Row(4);
                    list.style.flexWrap = Wrap.Wrap;
                    int count = 0;
                    foreach ((string _, Blueprint bp) in Blueprints.List())
                    {
                        Blueprint chosen = bp;
                        bool on = tools.ChosenBlueprint != null && tools.ChosenBlueprint.name == bp.name;
                        Button b = Cozy.Button(bp.name, () => { ToolController.Instance.ChosenBlueprint = chosen; PickTool(Tool.Blueprint); OpenSubmenu("construir"); },
                            on ? Cozy.Honey : Cozy.CreamDark, 11f);
                        b.tooltip = $"{bp.rooms.Count} cômodo(s) · R gira";
                        list.Add(b);
                        count++;
                    }
                    box.Add(PaletteRow("Planta", count > 0 ? list : Cozy.Txt("Nenhuma ainda: clique numa casa pronta e use Salvar planta.", 11f, Cozy.CremeSuave)));
                    break;
                }
            }
            return box;
        }

        /// <summary>Materials to choose from (the swatches of the palette).</summary>
        static VisualElement MaterialGrid((string name, ushort block, Item picture)[] items, ushort chosen, ColonyStock stock, System.Action<ushort> pick, bool allowRemoval = false) =>
            Swatches(items, chosen, stock, pick, allowRemoval);

        /// <summary>The four walls as bars round a house: a click opens or closes one (open:
        /// only the corner posts and a beam stand there).</summary>
        VisualElement OpenSides(byte open)
        {
            var box = new VisualElement();
            box.style.width = box.style.height = 84;
            box.style.backgroundColor = Cozy.Fundo;
            Cozy.Border(box, Cozy.Moldura, 2f);
            VisualElement house = Cozy.Icon("icons/house", Color.white, 28f);
            house.style.position = Position.Absolute;
            house.style.left = house.style.top = 26;
            box.Add(house);
            string[] names = { "Frente", "Direita", "Fundos", "Esquerda" };
            for (int side = 0; side < 4; side++)
            {
                int bit = 1 << side;
                bool isOpen = (open & bit) != 0;
                var bar = new VisualElement();
                bar.style.position = Position.Absolute;
                bool across = side == 0 || side == 2;
                bar.style.width = across ? 60 : 8;
                bar.style.height = across ? 8 : 60;
                if (side == 0) { bar.style.left = 10; bar.style.bottom = 6; }
                else if (side == 2) { bar.style.left = 10; bar.style.top = 6; }
                else if (side == 3) { bar.style.left = 6; bar.style.top = 10; }
                else { bar.style.right = 6; bar.style.top = 10; }
                bar.style.backgroundColor = isOpen ? new Color(0, 0, 0, 0) : Cozy.Wood;
                if (isOpen)
                {
                    // An open side: a dashed line in mel.
                    bar.style.flexDirection = across ? FlexDirection.Row : FlexDirection.Column;
                    for (int d = 0; d < 6; d++)
                    {
                        var dash = new VisualElement { pickingMode = PickingMode.Ignore };
                        dash.style.width = across ? 6 : 8;
                        dash.style.height = across ? 8 : 6;
                        dash.style.marginRight = across ? 4 : 0;
                        dash.style.marginBottom = across ? 0 : 4;
                        dash.style.backgroundColor = Cozy.Mel;
                        bar.Add(dash);
                    }
                }
                bar.tooltip = $"{names[side]}: {(isOpen ? "aberto" : "fechado")}";
                bar.RegisterCallback<ClickEvent>(_ =>
                {
                    Sounds.Ui("click", 0.3f);
                    ToolController.Instance.HouseOpenSides ^= (byte)bit;
                    OpenSubmenu("construir");
                });
                box.Add(bar);
            }
            return box;
        }
    }
}
