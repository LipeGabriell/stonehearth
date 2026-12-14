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
            e.style.backgroundColor = Cozy.Madeira;
            Cozy.Border(e, Cozy.Moldura, 4f);
            e.style.paddingLeft = e.style.paddingRight = padX;
            e.style.paddingTop = e.style.paddingBottom = padY;
            e.style.marginBottom = 0;
            e.pickingMode = PickingMode.Position;
            return e;
        }

        /// <summary>A tool's tile: its picture over its name, the key in the corner; the chosen one
        /// on the darker wood with its name in mel and bracketed.</summary>
        static VisualElement ToolTile(string label, VisualElement icon, string key, bool on, System.Action pick, float width, float height, string tip = null)
        {
            VisualElement tile = Cozy.Tile(width, height, pick, chosen: on);
            icon.style.marginRight = 0;
            icon.style.marginBottom = 4;
            tile.Add(icon);
            Label name = Cozy.Txt(label, 12f, on ? Cozy.Mel : Cozy.Creme, wrap: true);
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            tile.Add(name);
            if (!string.IsNullOrEmpty(key))
            {
                Label k = Cozy.Key(key);
                k.style.position = Position.Absolute;
                k.style.top = 3;
                k.style.right = 3;
                tile.Add(k);
            }
            tile.tooltip = tip;
            return tile;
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
        int _placeCat = 6;

        static readonly string[] PlaceCats = { "Oficinas", "Treino", "Criação", "Defesa", "Marcos", "Praça", "Móveis", "Enfeites", "Engenharia" };
        static readonly string[] PlaceCatIcons = { "items/hammer", "icons/people", "uiicons/cerca", "uiicons/espadas", "icons/church", "uiicons/estrela", "items/chair", "uiicons/folha", "uiicons/engrenagem" };

        static PartKind[] PlaceKinds(int category) => category switch
        {
            0 => new[] { PartKind.Workbench, PartKind.Oven, PartKind.Millstone, PartKind.Smelter, PartKind.Forge, PartKind.Anvil, PartKind.MasonBench, PartKind.Loom, PartKind.Kiln },
            1 => new[] { PartKind.TrainingDummy, PartKind.ApprenticeBench },
            2 => new[] { PartKind.Fence, PartKind.Gate, PartKind.Beehive },
            3 => new[] { PartKind.Trap, PartKind.TrophyStand },
            4 => new[] { PartKind.VillageHearth, PartKind.Shrine },
            5 => new[] { PartKind.Statue, PartKind.Fountain },
            6 => new[] { PartKind.Bed, PartKind.Table, PartKind.Chair, PartKind.Chest, PartKind.Crate, PartKind.Strongbox, PartKind.MarketStall },
            7 => new[] { PartKind.Rug, PartKind.FlowerPot, PartKind.Lamp, PartKind.LampPost, PartKind.Vase, PartKind.ClothBanner },
            _ => new[] { PartKind.WaterWheel, PartKind.Windmill, PartKind.Windmill2, PartKind.Windmill3, PartKind.Windmill4, PartKind.Shaft, PartKind.VerticalShaft, PartKind.Gearbox, PartKind.HandCrank, PartKind.ChainSprocket },
        };

        static string PlaceIcon(PartKind kind) => kind switch
        {
            PartKind.Workbench or PartKind.Anvil or PartKind.ApprenticeBench => "items/hammer",
            PartKind.Oven or PartKind.Smelter or PartKind.Kiln => "uiicons/forno",
            PartKind.Millstone => "icons/farm",
            PartKind.Forge or PartKind.VillageHearth => "icons/campfire",
            PartKind.MasonBench => "uiicons/bloco",
            PartKind.Loom => "itemicons/cloth",
            PartKind.TrainingDummy => "uiicons/espadas",
            PartKind.Fence or PartKind.Gate => "uiicons/cerca",
            PartKind.Beehive => "uiicons/berries",
            PartKind.Trap => "itemicons/snare",
            PartKind.TrophyStand => "itemicons/trophy",
            PartKind.Shrine => "icons/church",
            PartKind.Statue => "uiicons/estrela",
            PartKind.Fountain => "uiicons/gota",
            PartKind.Bed => "itemicons/bed",
            PartKind.Table => "itemicons/table",
            PartKind.Chair => "itemicons/chair",
            PartKind.Chest => "itemicons/chest",
            PartKind.Crate => "itemicons/crate",
            PartKind.Strongbox => "icons/pouch",
            PartKind.MarketStall => "icons/coins",
            PartKind.Rug => "uiicons/folha",
            PartKind.FlowerPot => "itemicons/pot",
            PartKind.Lamp or PartKind.LampPost => "uiicons/vela",
            PartKind.Vase => "itemicons/vase",
            PartKind.ClothBanner => "icons/flag",
            _ => "uiicons/engrenagem",
        };

        static string PlaceDescription(PartKind kind) => kind switch
        {
            PartKind.Workbench => "O carpinteiro usa para fazer ferramentas e móveis de madeira.",
            PartKind.Oven => "O cozinheiro assa pão e prepara refeições.",
            PartKind.Millstone => "Transforma trigo em farinha. Com energia, mói até 3 vezes mais rápido.",
            PartKind.Smelter => "Derrete minério e carvão para produzir barras de metal.",
            PartKind.Forge => "O ferreiro aquece o metal aqui antes de trabalhá-lo na bigorna.",
            PartKind.Anvil => "O ferreiro fabrica ferramentas, armas e armaduras; precisa de uma forja por perto.",
            PartKind.MasonBench => "O artesão de pedra transforma pedra em tijolos.",
            PartKind.Loom => "O tecelão transforma linho ou lã em tecido.",
            PartKind.Kiln => "O oleiro queima argila para fazer peças de cerâmica.",
            PartKind.TrainingDummy => "Lenhadores, mineiros e agricultores praticam seus ofícios aqui.",
            PartKind.ApprenticeBench => "Artesãos praticam o próprio ofício nesta bancada.",
            PartKind.Fence => "Cerca baixa: impede a passagem de moradores e animais.",
            PartKind.Gate => "Moradores passam pelo portão; animais e invasores ficam do lado de fora.",
            PartKind.Beehive => "Abelhas produzem mel e cera perto de flores; o agricultor recolhe os dois.",
            PartKind.Trap => "Fica escondida no chão e derruba por um tempo o invasor que pisa nela.",
            PartKind.TrophyStand => "Exibe o troféu do chefe orc e deixa o cômodo mais bonito.",
            PartKind.VillageHearth => "Marco central do acampamento; construa-o para fundar um povoado.",
            PartKind.Shrine => "Marco central do povoado; permite que ele cresça para vila e depois cidade.",
            PartKind.Statue => "Enfeita a praça e custa moedas do tesouro além dos materiais.",
            PartKind.Fountain => "Enfeita a praça e custa moedas do tesouro além dos materiais.",
            PartKind.Bed => "Um morador usa esta cama para dormir; quartos bonitos melhoram o ânimo.",
            PartKind.Table => "Parte da mobília de um quarto; ajuda a deixá-lo mais bonito.",
            PartKind.Chair => "Parte da mobília de um quarto; ajuda a deixá-lo mais bonito.",
            PartKind.Chest => "Guarda itens fora da chuva; alimentos estragam mais devagar aqui.",
            PartKind.Crate => "Um pequeno espaço fechado para guardar itens.",
            PartKind.Strongbox => "Mostra as moedas do tesouro da vila; não guarda itens.",
            PartKind.MarketStall => "Itens colocados à venda aqui podem ser comprados por viajantes.",
            PartKind.Rug or PartKind.FlowerPot or PartKind.Vase or PartKind.ClothBanner => "Enfeite que deixa o cômodo mais bonito.",
            PartKind.Lamp => "Ilumina um cômodo depois que escurece.",
            PartKind.LampPost => "Ilumina o lado de fora à noite; quem trabalha perto mantém o ritmo do dia.",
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
            panel.style.width = 760;
            panel.style.alignItems = Align.FlexStart;

            // Categories down the left.
            var cats = Cozy.Column();
            cats.style.width = 150;
            cats.style.flexShrink = 0;
            cats.style.marginRight = 10;
            cats.style.backgroundColor = Cozy.Moldura;
            cats.style.paddingTop = cats.style.paddingBottom = 4;
            for (int c = 0; c < PlaceCats.Length; c++)
            {
                int cat = c;
                bool on = c == _placeCat && _placeSearch.Length == 0;
                var tab = Cozy.Row(0);
                tab.style.height = 30;
                tab.style.paddingLeft = 8;
                tab.style.alignItems = Align.Center;
                tab.style.backgroundColor = on ? Cozy.Madeira : new Color(0, 0, 0, 0);
                VisualElement icon = Cozy.Icon(PlaceCatIcons[c], on ? Cozy.Mel : Color.white, 16f);
                icon.style.marginRight = 6;
                icon.pickingMode = PickingMode.Ignore;
                tab.Add(icon);
                Label name = Cozy.Txt(PlaceCats[c], 12f, on ? Cozy.Mel : Cozy.CremeSuave);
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

            // Search, and moving what is already placed.
            var head = Cozy.Row(6);
            head.style.alignItems = Align.Center;
            head.style.marginBottom = 6;
            var search = new TextField { value = _placeSearch };
            search.style.flexGrow = 1;
            search.tooltip = "Procurar pelo nome";
            head.Add(Cozy.Txt("Buscar", 11f, Cozy.CremeSuave));
            head.Add(search);
            bool moving = tools != null && tools.Current == Tool.MovePart;
            Button move = Cozy.Button(moving ? "Cancelar" : "Mover objeto", () => UseTool(moving ? Tool.Select : Tool.MovePart), moving ? Cozy.Honey : Cozy.CreamDark, 11f);
            move.tooltip = "Clique num objeto já colocado para levá-lo a outro lugar";
            head.Add(move);
            right.Add(head);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.height = 196;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.alignItems = Align.FlexStart;
            scroll.Add(grid);
            right.Add(scroll);

            var card = Cozy.Column();
            card.style.marginTop = 6;
            card.style.paddingTop = 6;
            card.style.borderTopWidth = 1;
            card.style.borderTopColor = Cozy.MadeiraClara;
            right.Add(card);

            FillPlaceGrid(grid, card);
            search.RegisterValueChangedCallback(e => { _placeSearch = e.newValue ?? ""; FillPlaceGrid(grid, card); });
            panel.Add(right);

            if (_placeCat == 8 && _placeSearch.Length == 0)
            {
                Button chain = Cozy.Button($"Ligar rodas dentadas · corrente: {Colony.Stock(Em).Get(Item.Chain)}", () => UseTool(Tool.Chain), null, 11f);
                chain.tooltip = $"Clique numa roda dentada e depois na outra. Os eixos precisam ser paralelos, no mesmo plano, a até {Chains.Reach} blocos e sem obstáculo entre eles. Gasta 1 corrente de ferro do estoque.";
                chain.style.marginTop = 6;
                right.Add(chain);
            }
            _submenu.Add(panel);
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
            if (_placeSearch.Length == 0) kinds.AddRange(PlaceKinds(_placeCat));
            else
                for (int c = 0; c < PlaceCats.Length; c++)
                    foreach (PartKind k in PlaceKinds(c))
                        if (!kinds.Contains(k) && PartCatalog.Name(k).IndexOf(_placeSearch, System.StringComparison.OrdinalIgnoreCase) >= 0) kinds.Add(k);
            PartKind? inHand = tools != null && tools.Current == Tool.Place ? tools.PlaceKind : (PartKind?)null;
            foreach (PartKind kind in kinds)
            {
                ObjectBuild cost = ObjectCosts.For(kind);
                int coinCost = PartCatalog.CoinCost(kind);
                bool can = stock.Get(cost.Cost1) >= cost.Need1 && (cost.Need2 == 0 || stock.Get(cost.Cost2) >= cost.Need2) && coins >= coinCost;
                PartKind chosen = kind;
                VisualElement tile = Cozy.Tile(64f, 70f, () =>
                {
                    ToolController.Instance.PlaceKind = chosen;
                    ToolController.Instance.Orientation = 0;
                    UseTool(Tool.Place);
                }, chosen: inHand == kind, off: !can);
                tile.style.marginRight = 5;
                tile.style.marginBottom = 5;
                tile.style.paddingTop = 6;
                VisualElement icon = Cozy.Icon(PlaceIcon(kind), Color.white, 28f);
                icon.pickingMode = PickingMode.Ignore;
                tile.Add(icon);
                string label = Capital(PartCatalog.Name(kind));
                Label name = Cozy.Txt(label.Length > 11 ? label.Substring(0, 10) + "." : label, 9f, can ? Cozy.Creme : Cozy.CremeSuave);
                name.pickingMode = PickingMode.Ignore;
                tile.Add(name);
                string prices = ItemCatalog.CountName(cost.Cost1, cost.Need1) + (cost.Need2 > 0 ? $" e {ItemCatalog.CountName(cost.Cost2, cost.Need2)}" : "") + (coinCost > 0 ? $" e {coinCost} moedas" : "");
                tile.tooltip = $"{label}\n{PlaceDescription(kind)}\nPrecisa de {prices}." + (can ? "" : "\nFalta material.");
                grid.Add(tile);
            }
            if (kinds.Count == 0) grid.Add(Cozy.Txt("Nada com esse nome.", 12f, Cozy.CremeSuave));

            // The card of the object in hand.
            if (!inHand.HasValue)
            {
                card.Add(Cozy.Txt("Escolha um objeto e clique no chão para colocá-lo. A vila junta o material e monta. Dentro de uma casa em planta, ele entra no projeto.", 11f, Cozy.CremeSuave));
                return;
            }
            PartKind k2 = inHand.Value;
            ObjectBuild c2 = ObjectCosts.For(k2);
            var line = Cozy.Row(8);
            line.style.alignItems = Align.Center;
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
        }

        /// <summary>Defence A: commands on one strip, with the actual danger beneath them.</summary>
        void DefenseMenu()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            DefenseRules rules = Defense.Rules(em);
            int fighters = 0;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToComponentDataArray<Hearth.Village.Villager>(Allocator.Temp))
                foreach (Hearth.Village.Villager v in all)
                    if (Combat.Attack(v.Profession) > 0f && !v.Retired && !v.IsTrader) fighters++;

            var panel = HudPanel(Cozy.Column(), 12f, 10f);
            panel.style.width = 920;
            panel.style.maxWidth = 920;

            var heading = Cozy.Row(0);
            heading.style.alignItems = Align.Center;
            heading.style.marginBottom = 7;
            heading.Add(Cozy.Heading("Defesa da vila", 16f));
            heading.Add(Cozy.Grow());
            heading.Add(Cozy.Chip($"{fighters} {(fighters == 1 ? "combatente" : "combatentes")}", Cozy.ChipKind.Plain, "icons/people"));
            panel.Add(heading);

            var commands = Cozy.Row(4);
            commands.style.alignItems = Align.Stretch;
            Button alert = Cozy.Button(rules.Alert ? "Encerrar alerta" : "Alerta da vila", () =>
            {
                DefenseRules updated = Defense.Rules(Em);
                updated.Alert = !updated.Alert;
                Defense.SetRules(Em, updated);
                ToolController.Instance.Message = updated.Alert ? "Alerta: quem não luta procura abrigo." : "Alerta encerrado: todos voltam à rotina.";
                OpenSubmenu("defesa");
            }, rules.Alert ? Cozy.Terracotta : Cozy.CreamDark, 12f);
            alert.style.minWidth = 132;
            alert.tooltip = "Durante um ataque, os moradores que não lutam procuram abrigo. Os combatentes continuam defendendo a vila.";
            commands.Add(alert);

            var stances = Cozy.Row(2);
            stances.style.flexGrow = 1;
            foreach ((string label, Stance stance, string tip) in new[]
            {
                ("Defensiva", Stance.Defensive, "Ficam perto do ponto de reunião e enfrentam os orcs que se aproximam."),
                ("Agressiva", Stance.Aggressive, "Perseguem os orcs pelo mapa durante o ataque."),
                ("Recuar", Stance.Retreat, "Voltam ao ponto de reunião e evitam lutar."),
            })
            {
                Stance chosen = stance;
                Button b = Cozy.Button(label, () =>
                {
                    DefenseRules updated = Defense.Rules(Em);
                    updated.Stance = chosen;
                    Defense.SetRules(Em, updated);
                    OpenSubmenu("defesa");
                }, Cozy.CreamDark, 12f);
                Cozy.SetActive(b, rules.Stance == stance);
                b.style.flexGrow = 1;
                b.tooltip = tip;
                stances.Add(b);
            }
            commands.Add(stances);

            int3 rally = Defense.RallyPoint(em);
            Button rallyButton = Cozy.Button(rules.HasRally ? "Mudar reunião" : "Ponto de reunião", () => UseTool(Tool.Rally), null, 12f);
            rallyButton.style.minWidth = 142;
            rallyButton.tooltip = rules.HasRally
                ? $"Ponto atual: {rally.x}, {rally.z}. Clique no mapa para escolher outro local."
                : "Os guardas se reúnem na bandeira. Clique no mapa para marcar outro ponto.";
            commands.Add(rallyButton);

            int posts = Lookouts.Of(em).Length;
            Button lookout = Cozy.Button($"Vigias {posts}/{Lookouts.Most}", () => UseTool(Tool.Lookout), null, 12f);
            lookout.style.minWidth = 116;
            lookout.tooltip = "Marque um ponto alto da torre. Um arqueiro sobe para vigiar; quanto mais alto, mais cedo avista o ataque e maior é o alcance do arco.";
            commands.Add(lookout);
            panel.Add(commands);

            WorldTime time = em.GetComponentData<WorldTime>(colony);
            bool warning = em.HasComponent<RaidWarning>(colony);
            bool raiders = Defense.RaidersAround(em);
            bool danger = warning || raiders;
            var status = HudPanel(Cozy.Row(8), 10f, 8f);
            status.style.marginTop = 7;
            status.style.alignItems = Align.Center;
            status.style.backgroundColor = danger ? Cozy.TelhaEscura : Cozy.Moldura;
            Cozy.Border(status, danger ? Cozy.Terracotta : Cozy.MadeiraClara, 2f);
            status.Add(Cozy.Icon(danger ? "icons/flag" : "icons/people", Color.white, 20f));
            var message = Cozy.Column();
            message.style.flexGrow = 1;
            message.style.marginLeft = 8;
            string title;
            string detail;
            if (warning)
            {
                RaidWarning incoming = em.GetComponentData<RaidWarning>(colony);
                float hours = math.max(0f, (float)((incoming.ArriveAt - time.Seconds) / (WorldTime.DayLength / 24.0)));
                title = "Ataque anunciado";
                detail = $"{incoming.Strength} {(incoming.Strength == 1 ? "orc" : "orcs")} chegam em {hours.ToString("0.#", PtBr)} h" + (incoming.Chief ? ", com o chefe." : ".");
            }
            else if (raiders)
            {
                title = "Ataque em andamento";
                detail = "Há orcs no território. Confira os moradores feridos e os estoques.";
            }
            else if (rules.Difficulty == Difficulty.Peaceful)
            {
                title = "Vila em paz";
                detail = "Os ataques estão desativados nesta partida.";
            }
            else
            {
                title = "Nenhum ataque anunciado";
                detail = "Os batedores avisam antes de uma invasão; os postos de vigia podem ampliar esse prazo.";
            }
            message.Add(Cozy.Text(title, 13f, danger ? Cozy.Mel : Cozy.Creme, bold: true));
            Label description = Cozy.Txt(detail, 12f, Cozy.CremeSuave);
            description.style.whiteSpace = WhiteSpace.Normal;
            message.Add(description);
            status.Add(message);

            if (warning)
            {
                Treasury treasury = em.GetComponentData<Treasury>(colony);
                Button toll = Cozy.Button($"Adiar 2 dias · {Defense.TollCoins} moedas", () =>
                {
                    if (!Defense.PayToll(Em, out string why)) ToolController.Instance.Message = "Não deu: " + why + ".";
                    OpenSubmenu("defesa");
                }, Cozy.Terracotta, 11f);
                toll.SetEnabled(treasury.Coins >= Defense.TollCoins);
                toll.tooltip = $"Paga {Defense.TollCoins} moedas para adiar o ataque por 2 dias. Tesouro: {treasury.Coins}.";
                status.Add(toll);
            }
            panel.Add(status);

            List<Entity> captives = Defense.Captives(em);
            if (captives.Count > 0)
            {
                var rescue = HudPanel(Cozy.Row(4), 10f, 7f);
                rescue.style.marginTop = 6;
                rescue.style.flexWrap = Wrap.Wrap;
                rescue.Add(Cozy.Text("Moradores capturados", 12f, Cozy.Creme, bold: true));
                double now = time.Seconds;
                double hour = WorldTime.DayLength / 24.0;
                foreach (Entity captive in captives)
                {
                    Entity who = captive;
                    string name = em.GetComponentData<Hearth.Village.Villager>(who).Name.ToString();
                    double left = (em.GetComponentData<Captive>(who).KillAt - now) / hour;
                    Button ransom = Cozy.Button($"Resgatar {name} · {math.max(0, left):0} h", () =>
                    {
                        if (!Defense.PayRansom(Em, who, out string why)) ToolController.Instance.Message = "Não deu: " + why + ".";
                        OpenSubmenu("defesa");
                    }, Cozy.CreamDark, 11f);
                    ransom.tooltip = $"Paga {Combat.RansomCoins} moedas para trazer {name} de volta antes do prazo.";
                    rescue.Add(ransom);
                }
                int strength = Defense.CampStrength(em);
                Button send = Cozy.Button($"Enviar resgate armado · força {strength}", () =>
                {
                    if (!Defense.SendRescue(Em, out string why)) ToolController.Instance.Message = "Não deu: " + why + ".";
                    OpenSubmenu("defesa");
                }, Cozy.Sage, 11f);
                send.tooltip = "Envia os combatentes para tentar libertar todos do acampamento. Uma força maior melhora a chance de sucesso.";
                rescue.Add(send);
                panel.Add(rescue);
            }

            _submenu.Add(panel);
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

        /// <summary>
        /// Zones: the strip of zones over the bar (the stockpile and the field, each with its key),
        /// the season and how the weather makes things grow at its right; above it, the chosen
        /// zone's options: for a field, its crop, one tile each with the days it takes now, how
        /// much it gives and the season's bonus; for a stockpile, what one holds.
        /// </summary>
        void ZonesMenu()
        {
            EntityManager em = Em;
            ToolController tools = ToolController.Instance;
            if (tools != null && _zoneKind == "")
                _zoneKind = tools.Current == Tool.Stockpile ? "estoque" : tools.Current == Tool.Field ? "campo" : "";
            Entity colony = Colony.Ensure(em);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            Weather weather = WeatherSystem.Of(em);
            float weatherGrowth = WeatherSystem.GrowthFactor(weather, time.Seconds);

            // Above: the options of the zone chosen.
            if (_zoneKind == "campo")
            {
                VisualElement options = HudPanel(Cozy.Column());
                options.style.width = 820;
                options.style.marginBottom = 6;
                var head = Cozy.Row(0);
                head.style.marginBottom = 10;
                Label title = Cozy.Heading("Cultura", 16f);
                title.style.flexGrow = 1;
                head.Add(title);
                int2 most = ToolController.MaxSize(Tool.Field).Value;
                VisualElement limit = Cozy.Chip($"até {most.x} × {most.y}", Cozy.ChipKind.Plain);
                limit.tooltip = "Tamanho máximo que você pode marcar de uma vez.";
                head.Add(limit);
                options.Add(head);
                var grid = Cozy.Row(0);
                grid.style.marginBottom = 0;
                Crop chosen = tools != null ? tools.FieldCrop : Crop.Wheat;
                float growth = Seasons.Growth(time.Season) * weatherGrowth;
                for (int c = 0; c < Crops.Count; c++)
                {
                    var crop = (Crop)c;
                    Item yield = Crops.Yield(crop, out int count);
                    bool liked = crop != Crop.Fallow && Crops.Likes(crop) == time.Season;
                    float now = growth <= 0f ? 0f : Crops.DaysToGrow(crop) / (growth * (liked ? 1.5f : 1f));
                    Crop pick = crop;
                    VisualElement tile = Cozy.Tile(0f, 104f, () =>
                    {
                        if (ToolController.Instance != null) ToolController.Instance.FieldCrop = pick;
                        PickTool(Tool.Field);
                        OpenSubmenu("zonas");
                    }, chosen: crop == chosen);
                    tile.style.flexGrow = 1;
                    tile.style.flexBasis = 0;
                    tile.style.width = StyleKeyword.Auto;
                    tile.style.marginRight = c < Crops.Count - 1 ? 6 : 0;
                    VisualElement icon = crop == Crop.Fallow ? Cozy.Icon("icons/wood", Color.white, 28f) : Cozy.ItemIcon(yield, 28f);
                    icon.style.marginRight = 0;
                    icon.style.marginBottom = 3;
                    tile.Add(icon);
                    tile.Add(Cozy.Txt(Capital(Crops.Name(crop)), 12f, crop == chosen ? Cozy.Mel : Cozy.Creme));
                    string meta = crop == Crop.Fallow ? "—" : growth <= 0f ? "parado" : $"{now.ToString("0.0", PtBr)} d · ×{count}";
                    Label m = Cozy.Txt(meta, 11f, Cozy.CremeSuave);
                    m.style.marginTop = 2;
                    tile.Add(m);
                    if (liked)
                    {
                        VisualElement bonus = Cozy.Chip("+50%", Cozy.ChipKind.Honey);
                        bonus.style.height = 18;
                        bonus.style.marginTop = 3;
                        bonus.style.paddingLeft = bonus.style.paddingRight = 4;
                        ((Label)bonus[bonus.childCount - 1]).style.fontSize = 11;
                        tile.Add(bonus);
                    }
                    string baseDays = Crops.DaysToGrow(crop).ToString("0.##", PtBr);
                    string currentDays = now.ToString("0.0", PtBr);
                    string favoriteSeason = WorldTime.SeasonName(Crops.Likes(crop)).ToLowerInvariant();
                    tile.tooltip = crop == Crop.Fallow ? "O campo descansa. Nada é plantado nem colhido."
                        : $"{Capital(Crops.Name(crop))}: {baseDays} {(Crops.DaysToGrow(crop) == 1f ? "dia" : "dias")} no ritmo padrão."
                          + (growth > 0f ? $" Se a estação e o tempo atuais continuarem, a estimativa é {currentDays} dias." : " No inverno, nada cresce.")
                          + $" Rende {ItemCatalog.CountName(yield, count)} por quadrado do campo."
                          + $" Cresce 50% mais rápido na estação preferida: {favoriteSeason}.";
                    grid.Add(tile);
                }
                options.Add(grid);
                _submenu.Add(options);
            }
            else if (_zoneKind == "estoque")
            {
                VisualElement options = HudPanel(Cozy.Row(0));
                options.style.width = 820;
                options.style.marginBottom = 6;
                Label title = Cozy.Heading("Estoque", 16f);
                title.style.flexGrow = 1;
                options.Add(title);
                void Fact(VisualElement chip, string tip)
                {
                    chip.tooltip = tip;
                    chip.style.marginLeft = 8;
                    options.Add(chip);
                }
                int2 most = ToolController.MaxSize(Tool.Stockpile).Value;
                Fact(Cozy.Chip($"até {most.x} × {most.y}", Cozy.ChipKind.Plain), "Tamanho máximo que você pode marcar de uma vez.");
                Fact(Cozy.Chip($"{Stockpile.SlotCapacity} por lugar", Cozy.ChipKind.Plain, "icons/pouch"), $"Cada quadrado guarda até {Stockpile.SlotCapacity} unidades de um tipo de item.");
                Fact(Cozy.Chip($"prioridade {Stockpile.DefaultPriority}", Cozy.ChipKind.Plain), "Carregadores levam itens dos estoques com prioridade menor para os de prioridade maior. Clique num estoque para mudar a prioridade.");
                Fact(Cozy.Chip("aceita tudo", Cozy.ChipKind.Outline), "Clique num estoque para escolher quais itens ele aceita.");
                _submenu.Add(options);
            }

            // Just over the bar: the zones, the season and the weather.
            VisualElement strip = HudPanel(Cozy.Row(0));
            strip.style.width = 820;
            strip.style.alignItems = Align.Stretch;
            strip.Add(ToolTile("Estoque", Cozy.Icon("icons/zone_stock", Color.white, 28f), KeyBindings.Label(GameAction.Stockpile), _zoneKind == "estoque",
                () => { _zoneKind = "estoque"; PickTool(Tool.Stockpile); OpenSubmenu("zonas"); }, 100f, 74f, "Estoque: arraste no chão"));
            strip[strip.childCount - 1].style.marginRight = 8;
            strip.Add(ToolTile("Campo", Cozy.Icon("icons/zone_field", Color.white, 28f), KeyBindings.Label(GameAction.Field), _zoneKind == "campo",
                () => { _zoneKind = "campo"; PickTool(Tool.Field); OpenSubmenu("zonas"); }, 100f, 74f, "Campo: arraste no chão; clique num campo para trocar a cultura"));
            strip.Add(Cozy.Grow());
            var facts = Cozy.Column();
            facts.style.justifyContent = Justify.Center;
            facts.style.alignItems = Align.FlexEnd;
            VisualElement season = Cozy.Chip(WorldTime.SeasonName(time.Season), Cozy.ChipKind.Plain, SeasonIcon(time.Season));
            season.tooltip = Seasons.Growth(time.Season) <= 0f ? "Estação agora: no inverno nada cresce nem se planta"
                : Seasons.Growth(time.Season) < 1f ? $"Estação agora: as plantações crescem {Cozy.Change(Seasons.Growth(time.Season))}" : "Estação agora";
            season.style.marginBottom = 6;
            facts.Add(season);
            float factor = weatherGrowth;
            string wet = weather.Raining ? "chovendo" : factor > 1f ? "chão molhado" : factor < 1f ? "seco" : "sem chuva";
            VisualElement rain = Cozy.Chip(wet + (factor != 1f ? " · " + Cozy.Change(factor) : ""), factor > 1f ? Cozy.ChipKind.Good : factor < 1f ? Cozy.ChipKind.Bad : Cozy.ChipKind.Plain,
                weather.Raining || factor > 1f ? "icons/chuva" : "icons/sol");
            rain.tooltip = "Na chuva e por 6 h depois, as plantações crescem 50% mais rápido. Após 3 dias sem chuva, crescem 30% mais devagar.";
            facts.Add(rain);
            strip.Add(facts);
            _submenu.Add(strip);
        }

        static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

        // ------------------------------------------------------------------ building

        /// <summary>A building tool: its key, name, picture, what it sets the tool controller to,
        /// and what it does (the tooltip).</summary>
        struct BuildTool
        {
            public string Key, Label, Icon, Tip, Shortcut;
            public Tool Tool;
            public System.Action Setup;
        }

        string _buildTool = "comodo";

        /// <summary>Every building tool in one strip, as Stonehearth's building editor has them,
        /// in groups (null: a gap between groups).</summary>
        List<BuildTool?> BuildStrip()
        {
            ToolController t = ToolController.Instance;
            var list = new List<BuildTool?>();
            void Add(string key, string label, string icon, Tool tool, string tip, System.Action setup = null, string shortcut = null) =>
                list.Add(new BuildTool { Key = key, Label = label, Icon = icon, Tool = tool, Tip = tip, Setup = setup, Shortcut = shortcut });
            Add("comodo", "Cômodo", "icons/house", Tool.House, "Arraste no chão: piso, paredes e telhado juntos", () => t.HouseStoreys = 1);
            Add("sobrado", "Sobrado", "icons/house", Tool.House, "Arraste: dois andares com escada dentro", () => t.HouseStoreys = 2);
            Add("telhado", "Telhado", "icons/telhado", Tool.Roof, "Arraste sobre o topo das paredes");
            list.Add(null);
            Add("parede", "Parede", "icons/parede", Tool.Wall, "Clique onde começa e em cada quina; botão direito termina");
            Add("piso", "Piso", "icons/bloco", Tool.Floor, "Arraste: o chão vira piso");
            Add("degraus", "Escadaria", "icons/escada", Tool.Stairs, "Clique onde começa; R gira");
            list.Add(null);
            Add("porta", "Porta", "icons/porta", Tool.AddOpening, "Clique numa parede (pronta ou em planta)", () => t.OpeningIsWindow = false);
            Add("janela", "Janela", "icons/janela", Tool.AddOpening, "Clique numa parede (pronta ou em planta)", () => t.OpeningIsWindow = true);
            Add("fechar", "Fechar", "icons/parede", Tool.CloseOpening, "Clique numa porta ou janela: a parede fecha");
            list.Add(null);
            Add("blocos", "Blocos", "icons/bloco", Tool.Blocks, "Cliques marcam blocos; Ctrl+Z desfaz; Enter manda");
            Add("desmontar", "Desmontar", "icons/lixeira", Tool.RemoveWall, "Clique numa parede feita com Parede: o material volta");
            list.Add(null);
            Add("escada", "Escada de mão", "icons/escada", Tool.Ladder, "Clique na parede ou no barranco", null, KeyBindings.Label(GameAction.Ladder));
            Add("estrada", "Estrada", "icons/estrada", Tool.Road, "Arraste: chão de cascalho");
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

        /// <summary>
        /// Building, laid out as Stonehearth's building editor: one strip of tools along the top,
        /// the chosen tool's palette under it (materials as swatches, shapes and heights as
        /// small toggles), and along the bottom the blueprint (Projeto): its bill, Construir and
        /// Descartar, and the floor being looked at.
        /// </summary>
        void BuildMenu()
        {
            EntityManager em = Em;
            ToolController tools = ToolController.Instance;
            ColonyStock stock = Colony.Stock(em);
            VisualElement panel = HudPanel(Cozy.Column(), 10f, 10f);
            panel.style.width = 760;

            // The tool strip.
            List<BuildTool?> strip = BuildStrip();
            BuildTool? current = null;
            foreach (BuildTool? t in strip) if (t.HasValue && t.Value.Key == _buildTool) current = t;
            var bar = Cozy.Row(0);
            bar.style.flexWrap = Wrap.NoWrap;
            bar.style.marginBottom = 8;
            foreach (BuildTool? entry in strip)
            {
                if (!entry.HasValue)
                {
                    var gap = new VisualElement();
                    gap.style.width = 1;
                    gap.style.height = 40;
                    gap.style.marginLeft = gap.style.marginRight = 5;
                    gap.style.backgroundColor = Cozy.MadeiraClara;
                    bar.Add(gap);
                    continue;
                }
                BuildTool tool = entry.Value;
                bool on = current.HasValue && current.Value.Key == tool.Key;
                VisualElement b = Cozy.Tile(46f, 50f, () => UseBuildTool(tool), chosen: on);
                b.style.marginRight = 3;
                b.style.paddingTop = 4;
                VisualElement icon = Cozy.Icon(tool.Icon, on ? Cozy.Mel : Color.white, 22f);
                icon.pickingMode = PickingMode.Ignore;
                b.Add(icon);
                Label name = Cozy.Txt(tool.Label.Length > 8 ? tool.Label.Substring(0, 7) + "." : tool.Label, 9f, on ? Cozy.Mel : Cozy.CremeSuave);
                name.pickingMode = PickingMode.Ignore;
                b.Add(name);
                b.tooltip = tool.Label + (string.IsNullOrEmpty(tool.Shortcut) ? "" : $" ({tool.Shortcut})") + "\n" + tool.Tip;
                bar.Add(b);
            }
            panel.Add(bar);

            // The palette of the chosen tool.
            if (current.HasValue) panel.Add(BuildPalette(current.Value, tools, stock));

            // The blueprint along the bottom.
            panel.Add(ProjectBar(em));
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
            mode.tooltip = ToolController.PlanMode ? "Projeto: o que você desenha fica em planta azul até apertar Construir (clique para construir direto)"
                                                   : "Direto: o que você desenha começa a ser construído na hora (clique para planejar antes)";
            bar.Add(mode);

            int drafts = ConstructionApi.Drafts(em, _draftCost);
            if (drafts == 0)
            {
                if (ToolController.PlanMode) bar.Add(Cozy.Txt("Nada em planta", 11f, Cozy.CremeSuave));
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
            Button go = Cozy.Button(drafts == 1 ? "Construir" : $"Construir ({drafts})", () =>
            {
                ConstructionApi.BuildDrafts(Em);
                Sounds.Ui("confirm", 0.45f);
                OpenSubmenu("construir");
            }, Cozy.Honey, 13f);
            go.tooltip = "Os construtores começam tudo o que está em planta";
            bar.Add(go);
            Button discard = Cozy.Button("Descartar", () =>
            {
                ConstructionApi.DiscardDrafts(Em);
                Sounds.Ui("click", 0.3f);
                OpenSubmenu("construir");
            }, Cozy.CreamDark, 11f);
            discard.tooltip = "Apaga tudo o que está em planta (nada foi gasto)";
            bar.Add(discard);
            return bar;
        }

        /// <summary>One line of the palette: a small label, then its choices.</summary>
        static VisualElement PaletteRow(string label, VisualElement choices)
        {
            var row = Cozy.Row(0);
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 6;
            Label l = Cozy.Txt(label, 11f, Cozy.CremeSuave);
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
                tile.style.marginRight = 4;
                tile.style.marginBottom = 2;
                VisualElement pic = remove ? Cozy.Icon("icons/lixeira", Color.white, 22f) : Cozy.ItemIcon(picture, 24f);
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

        static readonly (string name, ushort block, Item picture)[] WallMaterials =
        {
            ("Madeira", 0, Item.Log), ("Tijolo de pedra", BlockIds.StoneBrick, Item.StoneBrick), ("Pedra escura", BlockIds.StoneBrickDark, Item.DarkStone),
            ("Arenito", BlockIds.SandstoneBrick, Item.Sandstone), ("Tijolo de barro", BlockIds.ClayBrick, Item.ClayBrick),
            ("Enxaimel", BlockIds.Plaster, Item.Clay), ("Sapê", BlockIds.Thatch, Item.Grain),
        };

        static readonly (string name, ushort block, Item picture)[] FloorMaterials =
        {
            ("Tijolo de pedra", BlockIds.StoneBrick, Item.StoneBrick), ("Tábuas", BlockIds.Planks, Item.Log), ("Pedra escura", BlockIds.StoneBrickDark, Item.DarkStone),
            ("Arenito", BlockIds.SandstoneBrick, Item.Sandstone), ("Tijolo de barro", BlockIds.ClayBrick, Item.ClayBrick),
        };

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
            title.Add(tip);
            box.Add(title);

            void Height() => box.Add(PaletteRow("Altura", Cozy.Seg(new[] { "5", "6", "7", "8" }, System.Array.IndexOf(new[] { 5, 6, 7, 8 }, tools.HouseWallHeight),
                i => { ToolController.Instance.HouseWallHeight = 5 + i; OpenSubmenu("construir"); }, small: true)));
            void RoofShape()
            {
                RoofStyle[] styles = { RoofStyle.Gable, RoofStyle.Hip, RoofStyle.Flat, RoofStyle.None };
                box.Add(PaletteRow("Telhado", Cozy.Seg(new[] { "Duas águas", "Quatro águas", "Plano", "Nenhum" }, System.Array.IndexOf(styles, tools.HouseRoof),
                    i => { ToolController.Instance.HouseRoof = styles[i]; OpenSubmenu("construir"); }, small: true)));
            }
            void RoofCover()
            {
                (string, ushort, Item)[] covers = { ("Telhas de madeira", BlockIds.RoofTiles, Item.Log), ("Sapê (trigo)", BlockIds.Thatch, Item.Grain) };
                box.Add(PaletteRow("Cobertura", Swatches(covers, tools.HouseRoofBlock, stock, b => { ToolController.Instance.HouseRoofBlock = b; OpenSubmenu("construir"); })));
            }
            void Walls() => box.Add(PaletteRow("Paredes", Swatches(WallMaterials, tools.HouseWall, stock, b => { ToolController.Instance.HouseWall = b; OpenSubmenu("construir"); })));
            void Floors() => box.Add(PaletteRow("Piso", Swatches(FloorMaterials, tools.FloorMaterial, stock, b => { ToolController.Instance.FloorMaterial = b; OpenSubmenu("construir"); })));
            void Note(string text) => box.Add(PaletteRow("", Cozy.Txt(text, 11f, Cozy.CremeSuave)));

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
                    Note(tool.Key == "sobrado" ? $"Lado maior de {tools.HouseWallHeight + 3} a {RoomSpec.MaxDrag} blocos (cabe a escada)" : $"De {RoomSpec.MinDrag} a {RoomSpec.MaxDrag} blocos por lado. Depois, clique na planta para mudar tamanho e material.");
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
                    (string, ushort, Item)[] blocks =
                    {
                        ("Tijolo de pedra", BlockIds.StoneBrick, Item.StoneBrick), ("Pedra escura", BlockIds.StoneBrickDark, Item.DarkStone), ("Arenito", BlockIds.SandstoneBrick, Item.Sandstone),
                        ("Tijolo de barro", BlockIds.ClayBrick, Item.ClayBrick), ("Madeira", BlockIds.Planks, Item.Log), ("Reboco", BlockIds.Plaster, Item.Clay),
                        ("Sapê", BlockIds.Thatch, Item.Grain), ("Tirar", BlockIds.Air, Item.Log),
                    };
                    ushort chosen = tools.Current == Tool.Blocks ? tools.BlockMaterial : (ushort)0xFFFF;
                    box.Add(PaletteRow("Bloco", Swatches(blocks, chosen, stock, b => { ToolController.Instance.BlockMaterial = b; PickTool(Tool.Blocks); OpenSubmenu("construir"); }, allowRemoval: true)));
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
                    Note("Também nas paredes em planta: a peça vai quando a casa termina.");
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
