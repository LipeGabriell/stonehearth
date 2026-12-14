using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The in-game HUD. Layout, after the hearth-style colony games:
    /// bottom centre, the command bar (town, citizens, build, place, harvest, zones, crafting,
    /// neighbours, diary) with a submenu row above it; bottom left, the selected villager's frame;
    /// bottom right, the cut level and the game speed; top right, the clock and the town's numbers;
    /// top left, bulletins that fade. Windows open over the world on demand, one at a time.
    /// </summary>
    public partial class GameUI
    {
        // ------------------------------------------------------------------ state

        Label _clock, _hint, _people, _mood, _food, _coins, _storage, _rankLabel, _forecast;
        readonly WeatherKind[] _forecastDays = new WeatherKind[3];
        float _forecastTimer;
        VisualElement _rankBar;
        VisualElement _dayBar, _submenu, _unitFrame, _bulletins, _immigrant, _pause;
        readonly List<Button> _speedButtons = new List<Button>();
        readonly Dictionary<string, Button> _barButtons = new Dictionary<string, Button>();
        string _submenuKind = "";

        VisualElement _window, _windowTabs;
        Label _windowTitle;
        ScrollView _windowBody;
        string _windowKind = "", _windowTab = "";

        // Workshop window.
        int _orderRecipe;
        OrderMode _orderMode = OrderMode.Once;
        int _orderAmount = 1;

        Entity _followed = Entity.Null;

        struct Bulletin
        {
            public VisualElement Card;
            public float Until;
        }
        readonly List<Bulletin> _bulletinCards = new List<Bulletin>();
        int _lastMessageCount = -1;

        /// <summary>Start counting bulletins from now (a new or loaded game).</summary>
        void ResetBulletins()
        {
            foreach (Bulletin b in _bulletinCards) b.Card.RemoveFromHierarchy();
            _bulletinCards.Clear();
            _lastMessageCount = Em.GetBuffer<ColonyMessage>(Colony.Ensure(Em)).Length;
        }

        // ------------------------------------------------------------------ building

        void BuildHud()
        {
            BuildClock();
            BuildCommandBar();
            BuildUnitFrame();
            BuildViewControls();
            BuildBulletins();
            BuildWindow();

            _pause = Layer();
            _pause.style.display = DisplayStyle.None;
            _pause.style.backgroundColor = new Color(0.16f, 0.13f, 0.1f, 0.35f);
            _pause.style.alignItems = Align.Center;
            _pause.style.justifyContent = Justify.Center;
            _pause.pickingMode = PickingMode.Position;
            _hud.Add(_pause);
        }

        /// <summary>Top right: the day and time with a bar for the day passing (click for the menu),
        /// and the town's numbers under it.</summary>
        void BuildClock()
        {
            var column = Cozy.Column();
            column.style.position = Position.Absolute;
            column.style.top = 10;
            column.style.right = 10;
            column.style.alignItems = Align.FlexEnd;

            var clock = Cozy.Panel(Cozy.Column(), 8f);
            clock.style.width = 210;
            _clock = Cozy.Text("", 17f, Cozy.Ink, bold: true);
            _clock.style.unityTextAlign = TextAnchor.MiddleCenter;
            clock.Add(_clock);
            _dayBar = Cozy.Bar(Cozy.Honey, 190f);
            _dayBar.style.alignSelf = Align.Center;
            _dayBar.style.marginTop = 4;
            clock.Add(_dayBar);
            // The season and the weather of today and the next two days.
            _forecast = Cozy.Text("", 12f, Cozy.InkSoft, bold: true);
            _forecast.style.unityTextAlign = TextAnchor.MiddleCenter;
            _forecast.style.marginTop = 2;
            clock.Add(_forecast);
            // The village's title, its points and the way to the next one.
            _rankLabel = Cozy.Text("", 12f, Cozy.WoodDark, bold: true);
            _rankLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _rankLabel.style.marginTop = 4;
            clock.Add(_rankLabel);
            _rankBar = Cozy.Bar(Cozy.Sage, 190f);
            _rankBar.style.alignSelf = Align.Center;
            _rankBar.style.marginTop = 2;
            clock.Add(_rankBar);
            clock.tooltip = "Clique para o menu (Esc)";
            clock.RegisterCallback<ClickEvent>(_ => TogglePause());
            column.Add(clock);

            var stats = Cozy.Panel(Cozy.Row(0), 6f);
            stats.style.marginTop = 6;
            _people = StatSlot(stats, "icons/people", Cozy.Wood, "Moradores");
            _mood = StatSlot(stats, MoodIcon(MoodLevel.Content), Cozy.Berry, "Ânimo médio");
            _food = StatSlot(stats, "icons/apple", Cozy.Terracotta, "Comida no estoque");
            _coins = StatSlot(stats, "icons/coins", Cozy.Honey, "Moedas");
            _storage = StatSlot(stats, "icons/pouch", Cozy.Wood, "Estoque ocupado: itens guardados / lugares");
            column.Add(stats);
            // The resource tracker: items pinned from the stock tab, with their live count.
            _tracker = Cozy.Panel(Cozy.Column(), 6f);
            _tracker.style.marginTop = 6;
            _tracker.style.minWidth = 150;
            column.Add(_tracker);
            _pins = ItemPins.Parse(PlayerPrefs.GetString(PinsKey, ""));
            RebuildTracker();
            _hud.Add(column);

            // The village's name: a click takes the camera back to the banner; the pen renames it.
            var title = Cozy.Panel(Cozy.Row(4), 6f);
            title.style.position = Position.Absolute;
            title.style.top = 10;
            title.style.left = 10;
            title.style.alignItems = Align.Center;
            title.Add(Cozy.Icon("icons/flag", Cozy.Terracotta, 22f));
            _villageName = Cozy.Text("", 18f, Cozy.WoodDark, bold: true);
            _villageName.style.marginLeft = 4;
            _villageName.pickingMode = PickingMode.Position;
            _villageName.tooltip = "Ir até o estandarte";
            _villageName.RegisterCallback<ClickEvent>(_ => GoToBanner());
            title.Add(_villageName);
            Button rename = Cozy.Btn("", OpenVillage, Cozy.BtnKind.Secondary, "icons/notepad", small: true);
            rename.tooltip = "Nome da vila e estandarte";
            rename.style.marginLeft = 6;
            title.Add(rename);
            _hud.Add(title);
        }

        Label _villageName;

        /// <summary>The camera back to the village's banner.</summary>
        void GoToBanner()
        {
            using var q = Em.CreateEntityQuery(typeof(ColonyBanner));
            if (q.IsEmpty || Camera.main == null || !Camera.main.TryGetComponent(out CameraRig rig)) return;
            int3 b = q.GetSingleton<ColonyBanner>().Cell;
            rig.JumpTo(new Vector3(b.x + 0.5f, b.y, b.z + 0.5f));
            Sounds.Ui("select", 0.3f);
        }

        public void OpenVillage() => OpenWindow("vila");

        /// <summary>The village: its name (typed in), the banner (going to it, moving it).</summary>
        void VillageWindow()
        {
            _windowTitle.text = "A vila";
            var field = new TextField { value = VillageName.Of(Em), maxLength = 30 };
            field.style.fontSize = 16;
            field.RegisterValueChangedCallback(e => VillageName.Set(Em, e.newValue));
            Add(field);
            var row = Cozy.Row(6);
            row.style.marginTop = 10;
            row.Add(Cozy.Button("Ir até o estandarte", () => { GoToBanner(); CloseWindow(); }, Cozy.CreamDark, 13f));
            row.Add(Cozy.Button("Mover estandarte", () => { CloseWindow(); ToolController.Instance?.SetTool(Tool.MoveBanner); }, Cozy.Honey, 13f));
            Add(row);
        }

        const string PinsKey = "aconchego.pins";
        List<Item> _pins = new List<Item>();
        VisualElement _tracker;
        readonly List<(Item item, Label count)> _trackerRows = new List<(Item, Label)>();

        /// <summary>Pin or unpin an item in the tracker; kept in the preferences.</summary>
        void TogglePin(Item item)
        {
            if (!ItemPins.Toggle(_pins, item))
            {
                if (ToolController.Instance != null) ToolController.Instance.Message = $"O rastreador já tem {ItemPins.Max} itens: desafixe um antes.";
                return;
            }
            PlayerPrefs.SetString(PinsKey, ItemPins.Format(_pins));
            PlayerPrefs.Save();
            RebuildTracker();
            RenderWindow();
        }

        void RebuildTracker()
        {
            if (_tracker == null) return;
            _tracker.Clear();
            _trackerRows.Clear();
            _tracker.style.display = _pins.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            foreach (Item item in _pins)
            {
                Item pinned = item;
                var row = Cozy.Row(4);
                row.style.alignItems = Align.Center;
                row.tooltip = $"{ItemCatalog.Name(item)} no estoque · clique para desafixar";
                row.Add(Cozy.ItemIcon(item, 20f));
                var name = Cozy.Text(ItemCatalog.Name(item), 12f, Cozy.InkSoft);
                name.style.flexGrow = 1;
                name.style.marginLeft = 4;
                row.Add(name);
                Label count = Cozy.Text("", 14f, Cozy.Ink, bold: true);
                count.style.marginLeft = 8;
                row.Add(count);
                row.RegisterCallback<ClickEvent>(_ => TogglePin(pinned));
                _tracker.Add(row);
                _trackerRows.Add((item, count));
            }
        }

        Label StatSlot(VisualElement row, string icon, Color tint, string tooltip)
        {
            var slot = Cozy.Row(0);
            slot.tooltip = tooltip;
            slot.Add(Cozy.Icon(icon, tint, 20f));
            Label value = Cozy.Text("", 15f, Cozy.Ink, bold: true);
            value.style.marginLeft = 3;
            value.style.marginRight = 10;
            slot.Add(value);
            row.Add(slot);
            return value;
        }

        struct Command
        {
            public string Id, Label, Icon;
            public GameAction Key;
            public bool ItemIcon;
            public Command(string id, string label, string icon, GameAction key, bool item = false)
            {
                Id = id; Label = label; Icon = icon; Key = key; ItemIcon = item;
            }
        }

        static readonly Command[] Commands =
        {
            new Command("cidade", "Cidade", "icons/flag", GameAction.City),
            new Command("moradores", "Moradores", "icons/people", GameAction.Citizens),
            new Command("construir", "Construir", "icons/house", GameAction.Build),
            new Command("colocar", "Colocar", "items/chair", GameAction.Place, true),
            new Command("colher", "Colher", "icons/harvest", GameAction.Chop),
            new Command("zonas", "Zonas", "icons/farm", GameAction.Zones),
            new Command("oficios", "Ofícios", "items/hammer", GameAction.Trades, true),
            new Command("defesa", "Defesa", "items/sword", GameAction.Defense, true),
            new Command("vizinhos", "Vizinhos", "icons/church", GameAction.Neighbours),
            new Command("diario", "Diário", "icons/book", GameAction.Diary),
        };

        /// <summary>Bottom centre: the command bar, the submenu above it and the tool's hint.</summary>
        void BuildCommandBar()
        {
            var bottom = Cozy.Column();
            bottom.style.position = Position.Absolute;
            bottom.style.bottom = 10;
            bottom.style.left = 0;
            bottom.style.right = 0;
            bottom.style.alignItems = Align.Center;
            bottom.pickingMode = PickingMode.Ignore;

            _hint = Cozy.Text("", 14f, Cozy.Creme, bold: true);
            _hint.style.marginBottom = 4;
            _hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            _hint.style.textShadow = new TextShadow { offset = new Vector2(1, 1), blurRadius = 2, color = new Color(0, 0, 0, 0.6f) };
            _hint.pickingMode = PickingMode.Ignore;
            bottom.Add(_hint);

            // The submenus grow upward from the bar: each kind lays out its own wood panels here.
            _submenu = Cozy.Column();
            _submenu.style.display = DisplayStyle.None;
            _submenu.style.alignItems = Align.Center;
            _submenu.style.marginBottom = 6;
            _submenu.pickingMode = PickingMode.Ignore;
            bottom.Add(_submenu);

            // The bottom bar: square buttons floating over the world (no panel behind them), the
            // label under each, shadowed so it reads on any ground.
            var bar = Cozy.Row(0);
            bar.pickingMode = PickingMode.Ignore;
            bar.style.paddingLeft = bar.style.paddingRight = 10;
            bar.style.paddingTop = 8;
            bar.style.paddingBottom = 4;
            foreach (Command c in Commands)
            {
                Command command = c;
                var cell = Cozy.Column();
                cell.style.alignItems = Align.Center;
                cell.style.marginLeft = cell.style.marginRight = 4;
                cell.style.width = 64;
                var button = new Button(() => OnCommand(command.Id)) { text = "" };
                Cozy.StyleBarButton(button);
                VisualElement icon = Cozy.Icon(command.Icon, command.ItemIcon ? Color.white : Cozy.Mel, 30f);
                icon.style.marginRight = 0;
                icon.pickingMode = PickingMode.Ignore;
                button.Add(icon);
                cell.Add(button);
                Label caption = Cozy.Text(command.Label, 11f, Cozy.Creme, bold: true);
                caption.style.unityTextAlign = TextAnchor.MiddleCenter;
                caption.style.marginTop = 2;
                caption.style.whiteSpace = WhiteSpace.NoWrap;
                caption.style.textShadow = new TextShadow { offset = new Vector2(1, 1), blurRadius = 2, color = new Color(0, 0, 0, 0.85f) };
                caption.pickingMode = PickingMode.Ignore;
                cell.Add(caption);
                GameAction shortcut = command.Key;
                string label = command.Label;
                button.tooltip = $"{label} ({KeyBindings.Label(shortcut)})";
                button.RegisterCallback<MouseEnterEvent>(_ => button.tooltip = $"{label} ({KeyBindings.Label(shortcut)})");
                _barButtons[command.Id] = button;
                bar.Add(cell);
            }
            bottom.Add(bar);
            _hud.Add(bottom);
        }

        void OnCommand(string id)
        {
            Sounds.Ui("select", 0.3f);
            switch (id)
            {
                case "construir":
                case "colocar":
                case "colher":
                case "zonas":
                case "defesa":
                    ToggleSubmenu(id);
                    break;
                case "cidade": ToggleWindow("cidade", "Geral"); break;
                case "moradores": ToggleWindow("moradores"); break;
                case "oficios": _stationFilter = null; ToggleWindow("oficina", "Receitas"); break;
                case "vizinhos": ToggleWindow("cidade", "Vizinhos"); break;
                case "diario": ToggleWindow("cidade", "Diário"); break;
            }
            _refresh = 0f;
        }

        /// <summary>Redraw a submenu as it is (after a choice in it).</summary>
        void OpenSubmenu(string kind)
        {
            _submenu.style.display = DisplayStyle.None;
            _submenuKind = null;
            ToggleSubmenu(kind);
        }

        void ToggleSubmenu(string kind)
        {
            if (_submenuKind == kind && _submenu.style.display == DisplayStyle.Flex)
            {
                CloseSubmenu();
                return;
            }
            // One thing open at a time: a submenu closes the window open over the world.
            if (WindowOpen)
            {
                _window.style.display = DisplayStyle.None;
                _windowKind = "";
            }
            _submenuKind = kind;
            _submenu.Clear();
            _submenu.style.display = DisplayStyle.Flex;
            switch (kind)
            {
                case "zonas": ZonesMenu(); return;
                case "construir": BuildMenu(); return;
                case "colocar": PlaceMenu(); return;
                case "defesa": DefenseMenu(); return;
                case "colher": HarvestMenu(); return;
            }
            // The kinds not redrawn yet: their buttons in one wood panel.
            _subRow = HudPanel(Cozy.Row(0));
            _subRow.style.flexWrap = Wrap.Wrap;
            _subRow.style.justifyContent = Justify.Center;
            _subRow.style.maxWidth = 760;
            _submenu.Add(_subRow);
            switch (kind)
            {
                case "construir":
                    AddSubButton("Cômodo (arraste)", "icons/house", false, "", () =>
                    {
                        ToolController.Instance.HouseStoreys = 1;
                        UseTool(Tool.House);
                    });
                    AddSubButton("Sobrado (arraste, 2 andares)", "icons/house", false, "", () =>
                    {
                        ToolController.Instance.HouseStoreys = 2;
                        UseTool(Tool.House);
                    });
                    AddSubButton("Telhado (arraste sobre as paredes)", "icons/house", false, "", () => UseTool(Tool.Roof));
                    {
                        // The roof's shape, for new rooms and for the roof tool.
                        var roofs = Cozy.Column();
                        roofs.style.marginLeft = 10;
                        roofs.Add(Cozy.Text("Telhado:", 11f, Cozy.InkSoft, bold: true));
                        var row = Cozy.Row(2);
                        foreach ((string label, RoofStyle style) in new[]
                        {
                            ("Duas águas", RoofStyle.Gable), ("Quatro águas", RoofStyle.Hip), ("Plano", RoofStyle.Flat), ("Nenhum", RoofStyle.None),
                        })
                        {
                            RoofStyle chosen = style;
                            row.Add(Cozy.Button(label, () => { ToolController.Instance.HouseRoof = chosen; OpenSubmenu("construir"); },
                                ToolController.Instance != null && ToolController.Instance.HouseRoof == chosen ? Cozy.Honey : Cozy.CreamDark, 11f));
                        }
                        roofs.Add(row);
                        _subRow.Add(roofs);
                    }
                    {
                        // Sides left open (a porch, a shed): only the corner posts and a beam stand there.
                        var sides = Cozy.Column();
                        sides.style.marginLeft = 10;
                        sides.Add(Cozy.Text("Lados abertos:", 11f, Cozy.InkSoft, bold: true));
                        var row = Cozy.Row(2);
                        string[] sideNames = { "Frente", "Direita", "Fundos", "Esquerda" };
                        for (int side = 0; side < 4; side++)
                        {
                            int bit = 1 << side;
                            bool on = ToolController.Instance != null && (ToolController.Instance.HouseOpenSides & bit) != 0;
                            row.Add(Cozy.Button(sideNames[side], () => { ToolController.Instance.HouseOpenSides ^= (byte)bit; OpenSubmenu("construir"); },
                                on ? Cozy.Honey : Cozy.CreamDark, 11f));
                        }
                        sides.Add(row);
                        _subRow.Add(sides);
                    }
                    AddSubButton("Escada", "icons/tower", false, KeyBindings.Label(GameAction.Ladder), () => UseTool(Tool.Ladder));
                    AddSubButton("Estrada", "icons/flag", false, "", () => UseTool(Tool.Road));
                    AddSubButton("Nova porta", "icons/house", false, "", () => { ToolController.Instance.OpeningIsWindow = false; UseTool(Tool.AddOpening); });
                    AddSubButton("Nova janela", "icons/house", false, "", () => { ToolController.Instance.OpeningIsWindow = true; UseTool(Tool.AddOpening); });
                    AddSubButton("Fechar abertura", "icons/planks", false, "", () => UseTool(Tool.CloseOpening));
                    AddSubButton("Parede", "icons/planks", false, "", () => UseTool(Tool.Wall));
                    AddSubButton("Desmontar parede", "icons/planks", false, "", () => UseTool(Tool.RemoveWall));
                    {
                        var blocks = Cozy.Column();
                        blocks.style.marginLeft = 10;
                        blocks.Add(Cozy.Text("Blocos:", 11f, Cozy.InkSoft, bold: true));
                        var row = Cozy.Row(2);
                        foreach ((string label, ushort block) in new (string, ushort)[]
                        {
                            ("Tijolo", BlockIds.StoneBrick), ("Pedra escura", BlockIds.StoneBrickDark), ("Arenito", BlockIds.SandstoneBrick), ("Barro", BlockIds.ClayBrick), ("Tábuas", BlockIds.Planks), ("Tirar", BlockIds.Air),
                        })
                        {
                            ushort chosen = block;
                            row.Add(Cozy.Button(label, () => { ToolController.Instance.BlockMaterial = chosen; UseTool(Tool.Blocks); OpenSubmenu("construir"); },
                                ToolController.Instance != null && ToolController.Instance.Current == Tool.Blocks && ToolController.Instance.BlockMaterial == chosen ? Cozy.Honey : Cozy.CreamDark, 11f));
                        }
                        blocks.Add(row);
                        _subRow.Add(blocks);
                    }
                    foreach ((string path, Blueprint bp) in Blueprints.List())
                    {
                        Blueprint chosen = bp;
                        AddSubButton("Planta: " + bp.name, "icons/notepad", false, "", () =>
                        {
                            ToolController.Instance.ChosenBlueprint = chosen;
                            UseTool(Tool.Blueprint);
                        });
                    }
                    {
                        // The walls' material: wood, or bricks of each stone (each uses its own stone).
                        var walls = Cozy.Column();
                        walls.style.marginLeft = 10;
                        walls.Add(Cozy.Text("Paredes de:", 11f, Cozy.InkSoft, bold: true));
                        var row = Cozy.Row(2);
                        foreach ((string label, ushort block) in new (string, ushort)[]
                        {
                            ("Madeira", 0), ("Tijolo de pedra", BlockIds.StoneBrick), ("Pedra escura", BlockIds.StoneBrickDark), ("Arenito", BlockIds.SandstoneBrick), ("Tijolo de barro", BlockIds.ClayBrick),
                        })
                        {
                            ushort chosen = block;
                            Button b = Cozy.Button(label, () => { ToolController.Instance.HouseWall = chosen; OpenSubmenu("construir"); },
                                ToolController.Instance != null && ToolController.Instance.HouseWall == chosen ? Cozy.Honey : Cozy.CreamDark, 11f);
                            if (Colony.CostOf(block, out Item stone)) b.tooltip = $"Gasta {ItemCatalog.Name(stone).ToLowerInvariant()}.";
                            row.Add(b);
                        }
                        walls.Add(row);
                        _subRow.Add(walls);
                    }
                    break;
                case "defesa":
                {
                    // The alert, the fighters' stance, the rally point and, with a raid coming, the toll.
                    DefenseRules rules = Defense.Rules(Em);
                    AddSubButton(rules.Alert ? "Encerrar alerta" : "Alerta da vila", "icons/flag", rules.Alert, "", () =>
                    {
                        DefenseRules r = Defense.Rules(Em);
                        r.Alert = !r.Alert;
                        Defense.SetRules(Em, r);
                        ToolController.Instance.Message = r.Alert ? "Alerta: quem não luta vai para debaixo de um teto." : "Alerta encerrado: todos voltam à rotina.";
                        OpenSubmenu("defesa");
                    }, rules.Alert ? "Encerra o alerta e deixa os moradores voltarem à rotina." : "Durante um ataque, moradores que não lutam procuram abrigo.");
                    foreach ((string label, Stance stance, string tip) in new[]
                    {
                        ("Defensiva", Stance.Defensive, "Protegem a área ao redor do ponto de reunião e enfrentam os orcs que se aproximam."),
                        ("Agressiva", Stance.Aggressive, "Perseguem os orcs pelo mapa durante o ataque."),
                        ("Recuar", Stance.Retreat, "Voltam ao ponto de reunião e evitam lutar."),
                    })
                    {
                        Stance chosen = stance;
                        Button b = Cozy.Button(label, () => { DefenseRules r = Defense.Rules(Em); r.Stance = chosen; Defense.SetRules(Em, r); OpenSubmenu("defesa"); },
                            rules.Stance == stance ? Cozy.Mel : Cozy.MadeiraClara, 12f);
                        b.tooltip = tip;
                        _subRow.Add(b);
                    }
                    AddSubButton("Ponto de reunião", "icons/flag", false, "", () => UseTool(Tool.Rally), "Clique no mapa para escolher onde os guardas se reúnem.");
                    AddSubButton("Posto de vigia", "icons/flag", false, "", () => UseTool(Tool.Lookout), "Marque o alto de uma torre para avisar a vila mais cedo; arqueiros também ganham alcance.");
                    using (var wq = Em.CreateEntityQuery(typeof(RaidWarning)))
                        if (!wq.IsEmpty)
                            AddSubButton($"Pagar pedágio ({Defense.TollCoins} moedas)", "icons/coins", false, "", () =>
                            {
                                if (!Defense.PayToll(Em, out string why)) ToolController.Instance.Message = "Não deu: " + why + ".";
                                OpenSubmenu("defesa");
                            }, "Paga o pedágio dos orcs e adia o ataque por 2 dias.");
                    // Villagers held at the orc camp: a ransom each, or the fighters to fetch them all.
                    List<Entity> captives = Defense.Captives(Em);
                    if (captives.Count > 0)
                    {
                        double now = Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;
                        foreach (Entity captive in captives)
                        {
                            Entity who = captive;
                            double left = (Em.GetComponentData<Captive>(who).KillAt - now) / (WorldTime.DayLength / 24.0);
                            AddSubButton($"Resgatar {Em.GetComponentData<Villager>(who).Name} ({Combat.RansomCoins} moedas, {math.max(0, left):0} h)", "icons/coins", false, "", () =>
                            {
                                if (!Defense.PayRansom(Em, who, out string why)) ToolController.Instance.Message = "Não deu: " + why + ".";
                                OpenSubmenu("defesa");
                            }, $"Paga {Combat.RansomCoins} moedas para trazer {Em.GetComponentData<Villager>(who).Name} de volta.");
                        }
                        AddSubButton($"Mandar os lutadores ao acampamento (força {Defense.CampStrength(Em)})", "icons/people", false, "", () =>
                        {
                            if (!Defense.SendRescue(Em, out string why)) ToolController.Instance.Message = "Não deu: " + why + ".";
                            OpenSubmenu("defesa");
                        }, "Envia os guardas para tentar libertar os moradores capturados. A força atual aparece no botão.");
                    }
                    break;
                }
                case "colher":
                    AddSubButton("Cortar árvores", "icons/lumber", false, KeyBindings.Label(GameAction.Chop), () => UseTool(Tool.Chop), "Marque árvores para os moradores autorizados a cortar; as toras vão para o estoque.");
                    AddSubButton("Colher frutinhas", "icons/berries", false, "", () => UseTool(Tool.Forage), "Marque arbustos com frutinhas. Os moradores colhem os frutos e levam ao estoque.");
                    AddSubButton("Escavar", "icons/ore", false, KeyBindings.Label(GameAction.Mine), () => UseTool(Tool.Mine), "Marque uma área para os moradores autorizados a minerar escavarem até 3 camadas.");
                    AddSubButton("Plantar árvore", "icons/sapling", false, "", () => UseTool(Tool.PlantTree), "Clique no chão para marcar o local. Precisa de 1 muda no estoque e de um agricultor experiente para plantar.");
                    break;
                default: // colocar
                    AddGroup("Oficinas", new[] { PartKind.Workbench, PartKind.Oven, PartKind.Millstone, PartKind.Smelter, PartKind.Forge, PartKind.Anvil, PartKind.MasonBench, PartKind.Loom, PartKind.Kiln });
                    AddGroup("Treino", new[] { PartKind.TrainingDummy, PartKind.ApprenticeBench });
                    AddGroup("Criação", new[] { PartKind.Fence, PartKind.Gate, PartKind.Beehive });
                    // No wooden watchtower to place any more: towers are built of blocks, with a lookout post on top.
                    AddGroup("Defesa", new[] { PartKind.Trap, PartKind.TrophyStand });
                    AddGroup("Marcos", new[] { PartKind.VillageHearth, PartKind.Shrine });
                    AddGroup("Praça", new[] { PartKind.Statue, PartKind.Fountain });
                    AddGroup("Móveis", new[] { PartKind.Bed, PartKind.Table, PartKind.Chair, PartKind.Chest, PartKind.Crate, PartKind.Strongbox, PartKind.MarketStall });
                    AddGroup("Enfeites", new[] { PartKind.Rug, PartKind.FlowerPot, PartKind.Lamp, PartKind.LampPost, PartKind.Vase, PartKind.ClothBanner });
                    AddGroup("Engenharia", new[] { PartKind.WaterWheel, PartKind.Windmill, PartKind.Windmill2, PartKind.Windmill3, PartKind.Windmill4, PartKind.Shaft, PartKind.VerticalShaft, PartKind.Gearbox, PartKind.HandCrank, PartKind.ChainSprocket });
                    {
                        // Laying a chain between two sprockets already placed.
                        Button chain = Cozy.Button("Ligar com corrente", () => UseTool(Tool.Chain), null, 12f);
                        chain.tooltip = $"Clique numa roda dentada e depois em outra: eixos paralelos, alinhadas, até {Chains.Reach} blocos e nada no caminho. Gasta uma corrente de ferro do estoque.";
                        _subRow.Add(chain);
                    }
                    break;
            }
        }

        void AddGroup(string title, PartKind[] kinds)
        {
            var group = Cozy.Column();
            group.style.marginLeft = group.style.marginRight = 6;
            group.Add(Cozy.Text(title, 11f, Cozy.InkSoft, bold: true));
            var row = Cozy.Row(0);
            row.style.flexWrap = Wrap.Wrap;
            foreach (PartKind k in kinds)
            {
                PartKind part = k;
                ObjectBuild cost = ObjectCosts.For(part);
                string price = $"{cost.Need1} {ItemCatalog.Name(cost.Cost1).ToLowerInvariant()}" + (cost.Need2 > 0 ? $" + {cost.Need2} {ItemCatalog.Name(cost.Cost2).ToLowerInvariant()}" : "")
                               + (PartCatalog.CoinCost(part) > 0 ? $" + {PartCatalog.CoinCost(part)} moedas" : "");
                Button b = Cozy.Button(Capital(PartCatalog.Name(part)), () =>
                {
                    ToolController.Instance.PlaceKind = part;
                    ToolController.Instance.Orientation = 0;
                    UseTool(Tool.Place);
                }, null, 12f);
                b.tooltip = $"Custa {price}. R gira.";
                row.Add(b);
            }
            group.Add(row);
            _subRow.Add(group);
        }

        void AddSubButton(string label, string icon, bool item, string key, System.Action action, string tip = null)
        {
            Button b = Cozy.IconButton(label, Cozy.Icon(icon, item ? Color.white : Cozy.WoodDark, 18f), action, 13f);
            if (!string.IsNullOrEmpty(tip)) b.tooltip = tip + (key.Length > 0 ? $"\nAtalho: {key}." : "");
            else if (key.Length > 0) b.tooltip = $"{label}. Atalho: {key}.";
            _subRow.Add(b);
        }

        void UseTool(Tool tool)
        {
            CloseSubmenu();
            ToolController.Instance?.SetTool(tool);
        }

        void CloseSubmenu()
        {
            _submenu.style.display = DisplayStyle.None;
            _submenuKind = "";
        }

        /// <summary>Bottom left: the selected villager's frame (portrait, health, job, what they do).</summary>
        void BuildUnitFrame()
        {
            _unitFrame = Cozy.Panel(Cozy.Row(0), 8f);
            _unitFrame.style.paddingTop = 22;
            _unitFrame.style.position = Position.Absolute;
            _unitFrame.style.left = 10;
            _unitFrame.style.bottom = 10;
            _unitFrame.style.width = 340;
            _unitFrame.style.alignItems = Align.FlexStart;
            _unitFrame.style.display = DisplayStyle.None;
            _hud.Add(_unitFrame);
        }

        /// <summary>Bottom right: the cut level (to look underground) and the game speed.</summary>
        void BuildViewControls()
        {
            var column = Cozy.Column();
            column.style.position = Position.Absolute;
            column.style.bottom = 10;
            column.style.right = 10;
            column.style.alignItems = Align.FlexEnd;

            var layers = Cozy.Panel(Cozy.Row(2), 5f);
            layers.Add(Cozy.Icon("icons/layers", Cozy.WoodDark, 18f));
            Button down = Cozy.Button("▼", () => Rig?.StepLayer(-1), null, 12f);
            _layerLabel = Cozy.Text("Superfície", 12f, Cozy.Ink, bold: true);
            _layerLabel.style.width = 112;
            _layerLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            Button up = Cozy.Button("▲", () => Rig?.StepLayer(+1), null, 12f);
            Button surface = Cozy.Button("Voltar", () => Rig?.ToSurface(), Cozy.CreamDark, 11f);
            down.tooltip = "Descer uma camada e ver o subterrâneo ([, Page Down ou Ctrl + roda)";
            up.tooltip = "Subir uma camada (], Page Up ou Ctrl + roda)";
            surface.tooltip = "Voltar à superfície (Home)";
            layers.tooltip = "Corte da vista: o que ninguém explorou aparece como rocha escura.";
            layers.Add(down);
            layers.Add(_layerLabel);
            layers.Add(up);
            layers.Add(surface);
            column.Add(layers);

            var speed = Cozy.Panel(Cozy.Row(0), 5f);
            speed.style.marginTop = 6;
            string[] labels = { "Pausa", "0,5×", "1×", "2×", "3×" };
            float[] scales = { 0f, 0.5f, 1f, 2f, 3f };
            for (int i = 0; i < labels.Length; i++)
            {
                float s = scales[i];
                Button b = Cozy.Button(labels[i], () => SetSpeed(s), null, 13f);
                b.tooltip = $"Velocidade: {labels[i].ToLowerInvariant()} ({i + 1})";
                _speedButtons.Add(b);
                speed.Add(b);
            }
            column.Add(speed);
            _hud.Add(column);
        }

        /// <summary>Top left, under the title: bulletins (news that fade) and the newcomer's request.</summary>
        void BuildBulletins()
        {
            _bulletins = Cozy.Column();
            _bulletins.style.position = Position.Absolute;
            _bulletins.style.top = 58;
            _bulletins.style.left = 10;
            _bulletins.style.width = 330;
            _bulletins.pickingMode = PickingMode.Ignore;
            _tutorial = Cozy.Panel(Cozy.Column(), 10f);
            _tutorial.style.display = DisplayStyle.None;
            _tutorial.style.marginBottom = 6;
            _tutorial.pickingMode = PickingMode.Position;
            _bulletins.Add(_tutorial);
            _immigrant = Cozy.Panel(Cozy.Column(), 10f);
            _immigrant.style.display = DisplayStyle.None;
            _immigrant.style.marginBottom = 6;
            _bulletins.Add(_immigrant);
            _encounter = Cozy.Panel(Cozy.Column(), 10f);
            _encounter.style.display = DisplayStyle.None;
            _encounter.style.marginBottom = 6;
            _encounter.pickingMode = PickingMode.Position;
            _bulletins.Add(_encounter);
            _hud.Add(_bulletins);
        }

        /// <summary>
        /// The window frame, as the design system draws it: a 4 px moldura round a madeira body,
        /// square; the title on a moss tab (musgo-claro along its top), its icon and name in mel,
        /// the close square at the right; the folder tabs on a moldura strip under it; the body,
        /// which scrolls when it must; and a footer that stays (shown when a window puts
        /// something in it). An overlay layer over it all holds a window's own pop-ups.
        /// </summary>
        void BuildWindow()
        {
            _window = Cozy.Column();
            _window.style.position = Position.Absolute;
            _window.style.top = 50;
            _window.style.left = Length.Percent(50);
            _window.style.translate = new Translate(Length.Percent(-50), 0);
            _window.style.maxHeight = 720;
            _window.style.backgroundColor = Cozy.Madeira;
            Cozy.Border(_window, Cozy.Moldura, 4f);
            _window.style.display = DisplayStyle.None;

            var header = Cozy.Row(0);
            header.style.marginBottom = 0;
            header.style.minHeight = 46;
            header.style.flexShrink = 0;
            header.style.backgroundColor = Cozy.Musgo;
            header.style.borderTopColor = Cozy.MusgoClaro;
            header.style.borderTopWidth = 3;
            header.style.borderBottomColor = Cozy.Moldura;
            header.style.borderBottomWidth = 4;
            header.style.paddingLeft = 14;
            header.style.paddingRight = 8;
            header.style.paddingTop = header.style.paddingBottom = 4;
            _windowIcon = new VisualElement { pickingMode = PickingMode.Ignore };
            _windowIcon.style.marginRight = 8;
            header.Add(_windowIcon);
            _windowTitle = Cozy.Title("", 20f);
            _windowTitle.style.paddingTop = _windowTitle.style.paddingBottom = 0;
            _windowTitle.style.flexGrow = 1;
            header.Add(_windowTitle);
            Button close = Cozy.Btn("", () => CloseWindow(), Cozy.BtnKind.Secondary, "icons/x", iconTint: Cozy.Creme);
            close.style.width = close.style.height = 34;
            close.style.backgroundColor = Cozy.Moldura;
            close.tooltip = "Fechar (Esc)";
            header.Add(close);
            _window.Add(header);
            _windowTabs = Cozy.Row(0);
            _windowTabs.style.marginBottom = 0;
            _windowTabs.style.flexShrink = 0;
            _windowTabs.style.alignItems = Align.FlexEnd;
            _windowTabs.style.backgroundColor = Cozy.Moldura;
            _windowTabs.style.paddingLeft = 12;
            _windowTabs.style.paddingTop = 8;
            _window.Add(_windowTabs);
            _windowBody = new ScrollView(ScrollViewMode.Vertical);
            _windowBody.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _windowBody.style.flexShrink = 1;
            _windowBody.contentContainer.style.paddingLeft = _windowBody.contentContainer.style.paddingRight = 16;
            _windowBody.contentContainer.style.paddingTop = 12;
            _windowBody.contentContainer.style.paddingBottom = 12;
            _window.Add(_windowBody);
            _windowFoot = Cozy.Row(0);
            _windowFoot.style.marginBottom = 0;
            _windowFoot.style.flexShrink = 0;
            _windowFoot.style.minHeight = 52;
            _windowFoot.style.paddingLeft = _windowFoot.style.paddingRight = 16;
            _windowFoot.style.paddingTop = _windowFoot.style.paddingBottom = 8;
            _windowFoot.style.borderTopWidth = 2;
            _windowFoot.style.borderTopColor = Cozy.Moldura;
            _windowFoot.style.backgroundColor = new Color(0.14f, 0.11f, 0.09f, 0.35f);
            _window.Add(_windowFoot);
            _windowOverlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _windowOverlay.style.position = Position.Absolute;
            _windowOverlay.style.left = _windowOverlay.style.right = _windowOverlay.style.top = _windowOverlay.style.bottom = 0;
            _window.Add(_windowOverlay);
            _hud.Add(_window);
        }

        VisualElement _windowIcon, _windowFoot, _windowOverlay;

        /// <summary>The icon on the window's title tab.</summary>
        void WindowIcon(string icon, Color? tint = null)
        {
            _windowIcon.Clear();
            _windowIcon.style.display = icon == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (icon != null) _windowIcon.Add(Cozy.Icon(icon, tint ?? Cozy.Mel, 22f));
        }

        void Foot(VisualElement e) => _windowFoot.Add(e);

        // ------------------------------------------------------------------ windows

        public bool WindowOpen => _window != null && _window.style.display == DisplayStyle.Flex;

        /// <summary>Open a window (or switch its tab); the same call on the open window closes it.</summary>
        public void ToggleWindow(string kind, string tab = "")
        {
            if (WindowOpen && _windowKind == kind && (tab == "" || tab == _windowTab))
            {
                CloseWindow();
                return;
            }
            OpenWindow(kind, tab);
        }

        public void OpenWindow(string kind, string tab = "")
        {
            CloseSubmenu();
            bool changed = _windowKind != kind || !WindowOpen;
            _windowKind = kind;
            if (tab != "") _windowTab = tab;
            else if (changed) _windowTab = kind switch { "cidade" => "Geral", "oficina" => "Receitas", "moradores" => "Lista", _ => "" };
            _window.style.display = DisplayStyle.Flex;
            _window.style.width = kind switch { "moradores" => 920, "oficina" => 880, "ficha" => 1120, "caixa" => 420, "barraca" => 420, "cama" => 460, "armazem" => 520, "cercado" => 520, "animal" => 420, "vila" => 420, "arvore" => 400, "obra" => 460, "casa" => 460, "moita" => 380, "rocha" => 400, _ => 900 };
            // The sheet shows everything at once (no scrolling): it takes the screen's height.
            _window.style.top = kind == "ficha" ? 10 : 40;
            _window.style.maxHeight = kind == "ficha" ? 792 : 730;
            if (changed) Sounds.Ui("open", 0.35f);
            RenderWindow();
        }

        /// <summary>Close the open window or submenu; false when nothing was open (Esc goes on).</summary>
        public bool CloseWindow()
        {
            bool closed = false;
            if (_submenu != null && _submenu.style.display == DisplayStyle.Flex)
            {
                CloseSubmenu();
                closed = true;
            }
            if (WindowOpen)
            {
                _window.style.display = DisplayStyle.None;
                _windowKind = "";
                Sounds.Ui("close", 0.35f);
                closed = true;
            }
            return closed;
        }

        /// <summary>The town window at a tab (also used by capture tests).</summary>
        public void SelectTab(string tab) => OpenWindow("cidade", tab);

        void RenderWindow()
        {
            if (!WindowOpen) return;
            Vector2 scroll = _windowBody.scrollOffset;
            _windowBody.Clear();
            _windowTabs.Clear();
            _windowFoot.Clear();
            _windowOverlay.Clear();
            _windowOverlay.pickingMode = PickingMode.Ignore;
            WindowIcon(_windowKind switch
            {
                "moradores" => "icons/people",
                "ficha" => "icons/ficha",
                "oficina" => "icons/hammer",
                "cidade" => "icons/flag",
                "armazem" => "icons/pouch",
                "cama" => "items/bed",
                "caixa" => "icons/engrenagem",
                _ => null,
            }, _windowKind == "cama" ? Color.white : (Color?)null);
            switch (_windowKind)
            {
                case "moradores":
                    _windowTitle.text = "Moradores";
                    CitizensWindow();
                    break;
                case "ficha":
                    FichaWindow();
                    break;
                case "caixa":
                    GearboxWindow();
                    break;
                case "barraca":
                    StallWindow();
                    break;
                case "cama":
                    BedWindow();
                    break;
                case "armazem":
                    StorageWindow();
                    break;
                case "cercado":
                    PenWindow();
                    break;
                case "animal":
                    AnimalWindow();
                    break;
                case "vila":
                    VillageWindow();
                    break;
                case "arvore":
                    TreeWindow();
                    break;
                case "obra":
                    SiteWindow();
                    break;
                case "casa":
                    HouseWindow();
                    break;
                case "moita":
                    BushWindow();
                    break;
                case "rocha":
                    BlocksWindow();
                    break;
                case "expedicao":
                    ExpeditionWindow();
                    break;
                case "oficina":
                    _windowTitle.text = _stationFilter.HasValue ? "Ofícios · " + PartCatalog.Name(_stationFilter.Value) : "Ofícios";
                    int open = 0;
                    using (var q = Em.CreateEntityQuery(typeof(ProductionOrder)))
                    using (var orders = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp))
                        foreach (ProductionOrder o in orders) if (!o.Finished) open++;
                    Tabs(new[] { "Receitas", $"Pedidos ({open})" });
                    if (_windowTab == "Receitas") RecipesTab();
                    else OrdersTab();
                    break;
                default:
                    _windowTitle.text = "Cidade";
                    Tabs(new[] { "Geral", "Estoque", "Metas", "Diário", "Vizinhos", "Mapa" });
                    switch (_windowTab)
                    {
                        case "Estoque": StockTab(); break;
                        case "Metas": GoalsTab(); break;
                        case "Diário": DiaryTab(); break;
                        case "Vizinhos": TownsTab(); break;
                        case "Mapa": MapTab(); break;
                        default: OverviewTab(); break;
                    }
                    break;
            }
            _windowTabs.style.display = _windowTabs.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _windowFoot.style.display = _windowFoot.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            // Layout runs after this, so restore the scroll once the new content is measured.
            _windowBody.schedule.Execute(() => _windowBody.scrollOffset = scroll);
        }

        /// <summary>The icon of a window tab, by its name.</summary>
        static string TabIcon(string key) => key switch
        {
            "Lista" => "icons/person",
            "Trabalhos" => "icons/hammer",
            "Receitas" => "icons/book",
            "Pedidos" => "icons/ficha",
            "Geral" => "icons/flag",
            "Estoque" => "icons/pouch",
            "Metas" => "icons/estrela",
            "Diário" => "icons/book",
            "Vizinhos" => "icons/church",
            "Mapa" => "icons/mapa",
            _ => null,
        };

        /// <summary>Folder tabs on the moldura strip under the title: icon and name, the open one
        /// on the body's madeira with its name in mel; a count after "(n)" in a name goes in a
        /// mel square.</summary>
        void Tabs(string[] names)
        {
            foreach (string name in names)
            {
                string key = name.Contains(" (") ? name.Substring(0, name.IndexOf(" (")) : name;
                int count = -1;
                if (name.Contains(" (") && name.EndsWith(")"))
                    int.TryParse(name.Substring(name.IndexOf(" (") + 2, name.Length - name.IndexOf(" (") - 3), out count);
                bool on = _windowTab == key;
                var tab = Cozy.Row(0);
                tab.style.marginBottom = 0;
                tab.style.height = 36;
                tab.style.paddingLeft = tab.style.paddingRight = 14;
                tab.style.marginRight = 2;
                tab.style.backgroundColor = on ? Cozy.Madeira : new Color(0, 0, 0, 0);
                string icon = TabIcon(key);
                if (icon != null)
                {
                    VisualElement i = Cozy.Icon(icon, Cozy.Mel, 18f);
                    i.style.marginRight = 6;
                    tab.Add(i);
                }
                Label l = Cozy.Txt(key, 13f, on ? Cozy.Mel : Cozy.CremeSuave);
                l.pickingMode = PickingMode.Ignore;
                tab.Add(l);
                if (count >= 0)
                {
                    Label c = Cozy.Count(count, honey: true);
                    c.style.marginLeft = 6;
                    tab.Add(c);
                }
                if (!on)
                {
                    tab.RegisterCallback<PointerEnterEvent>(_ => { tab.style.backgroundColor = new Color(Cozy.MadeiraClara.r, Cozy.MadeiraClara.g, Cozy.MadeiraClara.b, 0.45f); l.style.color = Cozy.Creme; });
                    tab.RegisterCallback<PointerLeaveEvent>(_ => { tab.style.backgroundColor = new Color(0, 0, 0, 0); l.style.color = Cozy.CremeSuave; });
                    tab.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); _windowTab = key; RenderWindow(); });
                }
                _windowTabs.Add(tab);
            }
        }

        void Add(VisualElement e) => _windowBody.Add(e);

        static VisualElement Gap(float height)
        {
            var e = new VisualElement();
            e.style.height = height;
            return e;
        }

        // ------------------------------------------------------------------ citizens (GameUI.Citizens.cs)

        readonly HashSet<Entity> _expeditionPeople = new HashSet<Entity>();
        readonly Dictionary<Item, int> _expeditionItems = new Dictionary<Item, int>();

        /// <summary>Choosing who and what goes on the new expedition, then setting off.</summary>
        void ExpeditionWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Nova expedição";
            Add(Cozy.Text($"Até {Expedition.MostPeople} moradores e {Expedition.MostItems} itens", 12f, Cozy.InkSoft));
            var people = Cozy.Row(4);
            people.style.flexWrap = Wrap.Wrap;
            people.style.marginTop = 6;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                    if (villager.IsTrader || em.HasComponent<Lent>(v)) continue;
                    Entity who = v;
                    bool going = _expeditionPeople.Contains(v);
                    Button b = Cozy.Button($"{villager.Name} · {Professions.Name(villager.Profession)}", () =>
                    {
                        if (!_expeditionPeople.Remove(who) && _expeditionPeople.Count < Expedition.MostPeople) _expeditionPeople.Add(who);
                        RenderWindow();
                    }, going ? Cozy.Honey : Cozy.CreamDark, 12f);
                    people.Add(b);
                }
            Add(people);
            int chosen = 0;
            foreach (int n in _expeditionItems.Values) chosen += n;
            Add(Cozy.Text($"Itens ({chosen}/{Expedition.MostItems}):", 13f, Cozy.WoodDark, bold: true));
            var items = Cozy.Row(4);
            items.style.flexWrap = Wrap.Wrap;
            ColonyStock stock = Colony.Stock(em);
            for (int i = 0; i < ColonyStock.ItemCount; i++)
            {
                var item = (Item)i;
                int have = stock.Get(item);
                if (have <= 0) continue;
                _expeditionItems.TryGetValue(item, out int taking);
                Button b = Cozy.Button($"{ItemCatalog.Name(item)} {taking}/{have}", () =>
                {
                    _expeditionItems.TryGetValue(item, out int now);
                    int total = 0;
                    foreach (int n in _expeditionItems.Values) total += n;
                    if (total < Expedition.MostItems && now < have) _expeditionItems[item] = now + 1;
                    else _expeditionItems.Remove(item); // a click past the limit puts them back
                    RenderWindow();
                }, taking > 0 ? Cozy.Honey : Cozy.CreamDark, 11f);
                items.Add(b);
            }
            Add(items);
            Button go = Cozy.Button("Partir! (salva esta cidade e volta ao menu)", () =>
            {
                var who = new List<Entity>(_expeditionPeople);
                var what = new List<(Item, int)>();
                foreach (var pair in _expeditionItems) what.Add((pair.Key, pair.Value));
                Expedition.Write(SaveSlots.Root, Expedition.Make(Em, who, what, GameBootstrap.CurrentName));
                GameBootstrap.Save("A expedição partiu.");
                GameBootstrap.ReturnToMenu();
            }, Cozy.Sage, 15f);
            go.style.marginTop = 10;
            go.SetEnabled(_expeditionPeople.Count > 0);
            Add(go);
        }

        void SetRetired(Entity v, bool retired)
        {
            if (!Em.Exists(v)) return;
            Hearth.Village.Villager villager = Em.GetComponentData<Hearth.Village.Villager>(v);
            villager.Retired = retired;
            Em.SetComponentData(v, villager);
            ColonyLog.Post(Em, retired ? $"{villager.Name} se aposentou: agora é só descanso." : $"{villager.Name} voltou ao trabalho.", MessageKind.Villager, null, v);
            RenderWindow();
        }

        /// <summary>Select a villager and move the camera to them.</summary>
        public void Focus(Entity v)
        {
            if (!Em.Exists(v)) return;
            ColonyRenderSystem.Selected = v;
            Rig?.JumpTo(Em.GetComponentData<VillagerBody>(v).Position);
            _refresh = 0f;
        }

        public void OpenSheet(Entity v)
        {
            ColonyRenderSystem.Selected = v;
            _jobGrid = false;
            OpenWindow("ficha");
        }

        // ------------------------------------------------------------------ character sheet (GameUI.Ficha.cs)

        MoodLevel _moodShown;
        bool _moodKnown;

        /// <summary>The face of a mood level: cross, sad, so-so, glad, overjoyed (tinted with MoodColor).</summary>
        public static string MoodIcon(MoodLevel level) => "icons/mood_" + Mathf.Clamp((int)level, 0, 4);

        public static Color MoodColor(MoodLevel level) => level switch
        {
            MoodLevel.Sad => Cozy.Hex(0x6E94A8),
            MoodLevel.Down => Cozy.Sky,
            MoodLevel.Content => Cozy.Sage,
            MoodLevel.Happy => Cozy.Honey,
            _ => Cozy.Berry,
        };

        /// <summary>The mood as the same badge everywhere: a heart in the level's colour, the
        /// level's name and, on the sheet, which way it is going.</summary>
        public static VisualElement MoodBadge(float mood, float size, bool withName = true, int trend = 0)
        {
            MoodLevel level = MoodLevels.Of(mood);
            var row = Cozy.Row(0);
            row.style.alignItems = Align.Center;
            row.tooltip = $"Ânimo: {MoodLevels.Name(level)} ({Mathf.RoundToInt(mood * 100f)}%)"
                + (trend > 0 ? " · melhorando" : trend < 0 ? " · piorando" : "");
            row.Add(Cozy.Icon(MoodIcon(level), MoodColor(level), size));
            if (withName)
            {
                Label name = Cozy.Text(MoodLevels.Name(level), Mathf.Max(11f, size * 0.8f), Cozy.Ink, bold: true);
                name.style.marginLeft = 4;
                row.Add(name);
            }
            if (trend != 0)
            {
                Label arrow = Cozy.Text(trend > 0 ? "▲" : "▼", Mathf.Max(9f, size * 0.6f), trend > 0 ? Cozy.SageDark : Cozy.Terracotta);
                arrow.style.marginLeft = 4;
                row.Add(arrow);
            }
            return row;
        }

        /// <summary>The eight attributes in two columns, marked with the main stat they come from.</summary>
        static VisualElement AttributesGrid(VillagerStats stats)
        {
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.marginTop = 6;
            grid.style.marginBottom = 4;
            for (int i = 0; i < VillagerStats.AttributeCount; i++)
            {
                var a = (VillagerStats.Attribute)i;
                var cell = Cozy.Row(0);
                cell.style.width = 148;
                var dot = new VisualElement();
                dot.style.width = dot.style.height = 11;
                dot.style.marginRight = 4;
                dot.style.backgroundImage = Portraits.StatIcon(VillagerStats.MainOf(a));
                cell.Add(dot);
                var name = Cozy.Text(VillagerStats.Name(a), 12f, Cozy.InkSoft);
                name.style.flexGrow = 1;
                cell.Add(name);
                var value = Cozy.Text(stats.Value(a).ToString(), 12f, Cozy.Ink, bold: true);
                value.style.marginRight = 10;
                cell.Add(value);
                cell.tooltip = $"{VillagerStats.Name(a)} ({VillagerStats.Name(VillagerStats.MainOf(a)).ToLowerInvariant()}): {VillagerStats.Effect(a)}";
                grid.Add(cell);
            }
            return grid;
        }

        // ------------------------------------------------------------------ workshop

        /// <summary>The station the workshop window was opened from (a double click on it): only
        /// its recipes are listed. Null for all of them (the K key, the bar button).</summary>
        PartKind? _stationFilter;

        string _recipeSearch = "";
        /// <summary>Order list filter: a trade, or blocked orders only (null for all).</summary>
        Profession? _ordersTrade;
        bool _ordersBlocked;

        /// <summary>Open the recipes made at one station.</summary>
        public void OpenWorkshop(Entity part)
        {
            if (!Em.Exists(part) || !Em.HasComponent<MechanicalPart>(part)) return;
            _stationFilter = Em.GetComponentData<MechanicalPart>(part).Kind;
            if (Recipes.All[_orderRecipe].Station != _stationFilter.Value)
                for (int i = 0; i < Recipes.All.Length; i++)
                    if (Recipes.All[i].Station == _stationFilter.Value) { _orderRecipe = i; break; }
            OpenWindow("oficina", "Receitas");
        }

        void RecipesTab()
        {
            EntityManager em = Em;
            var crafters = new HashSet<Profession>();
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToComponentDataArray<Hearth.Village.Villager>(Allocator.Temp))
                foreach (Hearth.Village.Villager v in all) crafters.Add(v.Profession);
            ColonyStock stock = em.GetComponentData<ColonyStock>(Colony.Ensure(em));

            var columns = Cozy.Row(0);
            columns.style.alignItems = Align.FlexStart;

            // Left: recipes as tiles, grouped by who makes them.
            var left = Cozy.Column();
            left.style.width = 400;
            left.style.marginRight = 14;
            // Search by name, as the Stonehearth workshop has.
            var search = Cozy.Field(_recipeSearch ?? "", 30, typed => { _recipeSearch = typed; _typingSearch = true; RenderWindow(); });
            search.style.marginBottom = 6;
            // The list is drawn anew as one types: the new box keeps the keyboard.
            if (_typingSearch) { _typingSearch = false; search.schedule.Execute(() => search.Focus()); }
            search.tooltip = "Buscar receita pelo nome";
            left.Add(search);
            bool Matches(RecipeDef r) => (!_stationFilter.HasValue || r.Station == _stationFilter.Value)
                && (string.IsNullOrWhiteSpace(_recipeSearch) || r.Name.IndexOf(_recipeSearch.Trim(), System.StringComparison.CurrentCultureIgnoreCase) >= 0);
            var groups = new List<Profession>();
            foreach (RecipeDef r in Recipes.All)
                if (!groups.Contains(r.Profession) && Matches(r)) groups.Add(r.Profession);
            foreach (Profession group in groups)
            {
                var heading = Cozy.Row(0);
                heading.Add(Cozy.ProfessionIcon(group, 16f));
                heading.Add(Cozy.Text(Professions.Name(group), 13f, Cozy.WoodDark, bold: true));
                if (!crafters.Contains(group)) heading.Add(Cozy.Text("  · ninguém tem este ofício ainda", 11f, Cozy.InkSoft));
                left.Add(heading);
                var tiles = Cozy.Row(0);
                tiles.style.flexWrap = Wrap.Wrap;
                tiles.style.marginBottom = 8;
                for (int i = 0; i < Recipes.All.Length; i++)
                {
                    if (Recipes.All[i].Profession != group) continue;
                    if (!Matches(Recipes.All[i])) continue;
                    int index = i;
                    var tile = new VisualElement();
                    tile.style.width = tile.style.height = 52;
                    tile.style.marginRight = tile.style.marginBottom = 4;
                    tile.style.alignItems = Align.Center;
                    tile.style.justifyContent = Justify.Center;
                    tile.style.backgroundColor = _orderRecipe == i ? Cozy.MadeiraClara : Cozy.Paper;
                    Cozy.Border(tile, _orderRecipe == i ? Cozy.Honey : Cozy.Wood, _orderRecipe == i ? 3f : 2f, 8f);
                    VisualElement icon = Cozy.ItemIcon(Recipes.All[i].Out, 34f);
                    icon.pickingMode = PickingMode.Ignore;
                    tile.Add(icon);
                    if (!crafters.Contains(group)) tile.style.opacity = 0.5f;
                    tile.tooltip = RecipeDetails(Em, i, Recipes.All[i]);
                    tile.RegisterCallback<ClickEvent>(_ => { _orderRecipe = index; Sounds.Ui("select", 0.3f); RenderWindow(); });
                    tiles.Add(tile);
                }
                left.Add(tiles);
            }
            columns.Add(left);

            // Right: the chosen recipe and the order.
            RecipeDef def = Recipes.All[_orderRecipe];
            var card = Cozy.Panel(Cozy.Column(), 12f);
            card.style.flexGrow = 1;
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Text(def.Name, 18f, Cozy.WoodDark, bold: true));
            var big = Cozy.ItemIcon(def.Out, 64f);
            big.style.marginTop = 6;
            big.style.marginBottom = 4;
            card.Add(big);
            card.Add(Cozy.Text($"1 lote rende {ItemCatalog.CountName(def.Out, def.OutCount)}", 13f, Cozy.InkSoft));
            string power = def.Station == PartKind.Millstone ? " · até 3× com energia" : "";
            Label timing = Cozy.Text($"{Professions.Name(def.Profession)} na {PartCatalog.Name(def.Station)} · trabalho base: {def.Seconds:0.#} s por lote{power}", 12f, Cozy.InkSoft);
            timing.style.whiteSpace = WhiteSpace.Normal;
            timing.tooltip = "Tempo de trabalho da receita. Buscar ingredientes e caminhar até a oficina leva tempo adicional.";
            card.Add(timing);
            card.Add(Cozy.Text($"No estoque: {ItemCatalog.CountName(def.Out, stock.Get(def.Out))}", 12f, Cozy.SageDark));
            card.Add(Gap(8));
            card.Add(Cozy.Text("Cada lote consome", 13f, Cozy.Ink, bold: true));
            var ingredients = Cozy.Row(0);
            ingredients.style.justifyContent = Justify.Center;
            AddIngredient(ingredients, def.In1, def.N1, stock);
            if (def.N2 > 0) AddIngredient(ingredients, def.In2, def.N2, stock);
            card.Add(ingredients);
            card.Add(Gap(10));

            var modes = Cozy.Row(2);
            foreach ((OrderMode mode, string name) in new[] { (OrderMode.Once, "Fazer agora"), (OrderMode.KeepStock, "Manter no estoque"), (OrderMode.Repeat, "Repetir sempre") })
            {
                OrderMode m = mode;
                Button b = Cozy.Button(name, () => { _orderMode = m; RenderWindow(); }, null, 12f);
                Cozy.SetActive(b, _orderMode == m);
                modes.Add(b);
            }
            card.Add(modes);
            if (_orderMode == OrderMode.Repeat)
            {
                Label repeat = Cozy.Text("Repete 1 lote por vez, enquanto este pedido estiver ativo.", 12f, Cozy.InkSoft);
                repeat.style.whiteSpace = WhiteSpace.Normal;
                card.Add(repeat);
            }
            else
            {
                var amount = Cozy.Row(2);
                amount.style.marginTop = 6;
                amount.Add(Cozy.Button("−", () => { _orderAmount = Mathf.Max(1, _orderAmount - 1); RenderWindow(); }));
                Label n = Cozy.Text(_orderAmount.ToString(), 20f, Cozy.Ink, bold: true);
                n.style.width = 40;
                n.style.unityTextAlign = TextAnchor.MiddleCenter;
                amount.Add(n);
                amount.Add(Cozy.Button("+", () => { _orderAmount = Mathf.Min(99, _orderAmount + 1); RenderWindow(); }));
                string instruction = _orderMode == OrderMode.Once
                    ? $"{(_orderAmount == 1 ? "lote" : "lotes")} · total: {ItemCatalog.CountName(def.Out, _orderAmount * def.OutCount)}"
                    : "unidades para manter no estoque";
                amount.Add(Cozy.Text(instruction, 13f, Cozy.InkSoft));
                card.Add(amount);
            }
            Button order = Cozy.Button("Pedir", () =>
            {
                ProductionApi.AddOrder(Em, _orderRecipe, _orderMode, _orderAmount);
                Sounds.Ui("confirm", 0.4f);
                _windowTab = "Pedidos";
                RenderWindow();
            }, Cozy.Sage, 20f);
            order.style.width = 220;
            order.style.height = 46;
            order.style.marginTop = 10;
            card.Add(order);
            string missing = Recipes.Missing(Em, _orderRecipe);
            if (missing != null)
            {
                // What stops it, plainly: the trade, the skill or the station.
                Label why = Cozy.Text(Capital(missing) + ".", 12f, Cozy.Terracotta, bold: true);
                why.style.whiteSpace = WhiteSpace.Normal;
                card.Add(why);
                order.SetEnabled(false);
            }
            columns.Add(card);
            Add(columns);
        }

        static void AddIngredient(VisualElement row, Item item, int need, in ColonyStock stock)
        {
            var cell = Cozy.Column();
            cell.style.alignItems = Align.Center;
            cell.style.marginLeft = cell.style.marginRight = 10;
            cell.Add(Cozy.ItemIcon(item, 32f));
            int have = stock.Get(item);
            cell.Add(Cozy.Text(ItemCatalog.CountName(item, need), 13f, Cozy.Ink, bold: true));
            cell.Add(Cozy.Text($"No estoque: {have}", 11f, have >= need ? Cozy.SageDark : Cozy.Terracotta));
            row.Add(cell);
        }

        static string RecipeDetails(EntityManager em, int index, RecipeDef recipe)
        {
            string input = ItemCatalog.CountName(recipe.In1, recipe.N1);
            if (recipe.N2 > 0) input += $" + {ItemCatalog.CountName(recipe.In2, recipe.N2)}";
            string text = $"{recipe.Name}\n1 lote: {input} → {ItemCatalog.CountName(recipe.Out, recipe.OutCount)}\nTrabalho base: {recipe.Seconds:0.#} s";
            if (recipe.Station == PartKind.Millstone) text += " · até 3× com energia";
            if (!Recipes.ForVillage(em, index)) text += "\nReceita exclusiva de outra origem.";
            return text;
        }

        /// <summary>Who has batches of an order in their queue or in hand.</summary>
        string WorkersOn(Entity order)
        {
            EntityManager em = Em;
            var names = new List<string>();
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(QueuedCraft));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                bool on = em.HasComponent<CraftBag>(v) && em.GetComponentData<CraftBag>(v).Order == order
                          && em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Craft;
                foreach (QueuedCraft job in em.GetBuffer<QueuedCraft>(v)) on |= job.Order == order;
                if (on) names.Add(em.GetComponentData<Hearth.Village.Villager>(v).Name.ToString());
            }
            return string.Join(", ", names);
        }

        void OrdersTab()
        {
            EntityManager em = Em;
            List<Entity> orders = ProductionApi.InOrder(em);
            // Filters: by trade, or only what is blocked.
            var filters = Cozy.Row(4);
            filters.style.flexWrap = Wrap.Wrap;
            filters.style.marginBottom = 6;
            filters.Add(Cozy.Button("Todos", () => { _ordersTrade = null; _ordersBlocked = false; RenderWindow(); },
                !_ordersTrade.HasValue && !_ordersBlocked ? Cozy.Honey : Cozy.CreamDark, 11f));
            var trades = new List<Profession>();
            foreach (Entity e in orders)
            {
                Profession p = Recipes.All[em.GetComponentData<ProductionOrder>(e).Recipe].Profession;
                if (!trades.Contains(p)) trades.Add(p);
            }
            foreach (Profession p in trades)
            {
                Profession trade = p;
                filters.Add(Cozy.Button(Professions.Name(p), () => { _ordersTrade = trade; _ordersBlocked = false; RenderWindow(); },
                    _ordersTrade == p ? Cozy.Honey : Cozy.CreamDark, 11f));
            }
            filters.Add(Cozy.Button("Parados", () => { _ordersBlocked = true; _ordersTrade = null; RenderWindow(); },
                _ordersBlocked ? Cozy.Terracotta : Cozy.CreamDark, 11f));
            Add(filters);
            int shown = 0;
            foreach (Entity e in orders)
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                if (o.Finished && o.Automatic) continue;
                if (_ordersTrade.HasValue && Recipes.All[o.Recipe].Profession != _ordersTrade.Value) continue;
                if (_ordersBlocked && (o.Finished || o.Blocked.Length == 0)) continue;
                shown++;
                RecipeDef r = Recipes.All[o.Recipe];
                var row = Cozy.Row(2);
                row.style.marginBottom = 6;
                row.Add(Cozy.ItemIcon(r.Out, 30f));
                string progress = o.Mode switch
                {
                    OrderMode.Once => $"{o.Made}/{o.Amount}",
                    OrderMode.Repeat => $"{o.Made} feitos, repetindo",
                    _ => $"manter {o.Amount} no estoque",
                };
                var text = Cozy.Column();
                text.style.flexGrow = 1;
                text.style.marginLeft = 6;
                text.Add(Cozy.Text($"{r.Name} · {progress}" + (o.Automatic ? " (a vila pediu)" : "") + (o.Finished ? " ✓" : ""), 14f, Cozy.Ink, bold: true));
                string state = o.Finished ? "pronto" : o.Blocked.Length > 0 ? o.Blocked.ToString() : o.Assigned > 0 ? "em produção" : "aguardando";
                string workers = o.Finished ? "" : WorkersOn(e);
                text.Add(Cozy.Text(state + (workers.Length > 0 ? " · com " + workers : ""), 12f, o.Blocked.Length > 0 && !o.Finished ? Cozy.Terracotta : Cozy.InkSoft));
                row.Add(text);
                Entity order = e;
                if (!o.Finished)
                {
                    row.Add(Cozy.Button("▲", () => { ProductionApi.Move(Em, order, -1); RenderWindow(); }, Cozy.CreamDark, 11f));
                    row.Add(Cozy.Button("▼", () => { ProductionApi.Move(Em, order, +1); RenderWindow(); }, Cozy.CreamDark, 11f));
                    row.Add(Cozy.Button("Topo", () => { ProductionApi.Move(Em, order, int.MinValue); RenderWindow(); }, Cozy.CreamDark, 11f));
                    Button urgent = Cozy.Button(o.Urgent ? "Urgente ✓" : "Urgente", () => { ProductionApi.SetUrgent(Em, order, !o.Urgent); RenderWindow(); },
                        o.Urgent ? Cozy.Terracotta : Cozy.CreamDark, 12f);
                    urgent.tooltip = "Passa na frente da fila de quem faz isto, sem apagar os outros pedidos.";
                    row.Add(urgent);
                    row.Add(Cozy.Button(o.Paused ? "Retomar" : "Pausar", () => { ProductionApi.SetPaused(Em, order, !o.Paused); RenderWindow(); },
                        o.Paused ? Cozy.Sage : Cozy.CreamDark, 12f));
                }
                Button cancel = Cozy.Button("Cancelar", () => { if (Em.Exists(order)) Em.DestroyEntity(order); RenderWindow(); }, Cozy.CreamDark, 12f);
                row.Add(cancel);
                Add(row);
            }
            if (shown == 0) Add(Cozy.Text("Nenhum pedido. Escolha uma receita na aba Receitas.", 13f, Cozy.InkSoft));
        }

        // ------------------------------------------------------------------ town

        /// <summary>When the village stops work to eat and to sleep (the notebook's policy), with
        /// one choice per threshold.</summary>
        VisualElement PolicyRow(Entity villager = default)
        {
            var box = Cozy.Column();
            box.style.marginBottom = 8;
            bool own = villager != Entity.Null && Em.Exists(villager);
            NeedsPolicy village = NeedsPolicy.Of(Em);
            VillagerPolicy mine = own ? Em.GetComponentData<VillagerPolicy>(villager) : default;
            for (int need = 0; need < 2; need++)
            {
                int n = need;
                var row = Cozy.Row(4);
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 3;
                Label title = own
                    ? Cozy.Text(n == 0 ? "Comer com fome de:" : "Dormir com cansaço de:", 11f, Cozy.Ink)
                    : Cozy.Text(n == 0 ? "Para de trabalhar para comer com fome de:" : "Para de trabalhar para dormir com cansaço de:", 12f, Cozy.Ink);
                title.style.width = own ? 130 : 290;
                row.style.flexWrap = Wrap.Wrap;
                row.Add(title);
                float[] choices = n == 0 ? NeedsPolicy.Choices : NeedsPolicy.SleepChoices;
                float current = n == 0 ? (own && mine.EatBelow > 0f ? mine.EatBelow : village.EatBelow) : (own && mine.SleepBelow > 0f ? mine.SleepBelow : village.SleepBelow);
                if (own)
                {
                    bool follows = n == 0 ? mine.EatBelow <= 0f : mine.SleepBelow <= 0f;
                    Button vila = Cozy.Button("como a vila", () => SetPolicy(villager, n, 0f), follows ? Cozy.Sage : Cozy.CreamDark, 11f);
                    row.Add(vila);
                }
                for (int i = 0; i < choices.Length; i++)
                {
                    float value = choices[i];
                    bool on = Mathf.Abs(current - value) < 0.001f && !(own && (n == 0 ? mine.EatBelow <= 0f : mine.SleepBelow <= 0f));
                    if (!own) on = Mathf.Abs(current - value) < 0.001f;
                    row.Add(Cozy.Button(NeedsPolicy.ChoiceName(i), () => SetPolicy(villager, n, value), on ? Cozy.Honey : Cozy.CreamDark, 11f));
                }
                box.Add(row);
            }
            return box;
        }

        void SetPolicy(Entity villager, int need, float value)
        {
            if (villager != Entity.Null && Em.Exists(villager))
            {
                VillagerPolicy p = Em.GetComponentData<VillagerPolicy>(villager);
                if (need == 0) p.EatBelow = value; else p.SleepBelow = value;
                Em.SetComponentData(villager, p);
            }
            else
            {
                NeedsPolicy p = NeedsPolicy.Of(Em);
                if (need == 0) p.EatBelow = value; else p.SleepBelow = value;
                NeedsPolicy.Set(Em, p);
            }
            RenderWindow();
        }

        void OverviewTab()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            ColonyStock stock = em.GetComponentData<ColonyStock>(colony);
            CountPeople(out int people, out float mood);
            var numbers = Cozy.Row(0);
            numbers.style.marginBottom = 10;
            numbers.Add(BigNumber("icons/people", Cozy.Wood, people.ToString(), "moradores"));
            numbers.Add(BigNumber(MoodIcon(MoodLevels.Of(mood)), MoodColor(MoodLevels.Of(mood)), people > 0 ? MoodLevels.Name(MoodLevels.Of(mood)) : "–", "ânimo médio"));
            numbers.Add(BigNumber("icons/apple", Cozy.Terracotta, stock.Food.ToString(), "comida"));
            numbers.Add(BigNumber("icons/coins", Cozy.Honey, em.GetComponentData<Treasury>(colony).Coins.ToString(), "moedas"));
            Add(numbers);
            {
                // The title and what its points are made of.
                TownScore score = TownScore.Compute(em);
                ColonyRank rank = TownRanks.Of(em);
                string next = rank.Rank >= TownRanks.Top ? "o maior título" : $"{TownRanks.From[rank.Rank + 1]} para {TownRanks.Names[rank.Rank + 1]}";
                Add(Cozy.Text($"{TownRanks.Names[rank.Rank]} · {score.Total} pontos ({next})", 15f, Cozy.WoodDark, bold: true));
                var parts = Cozy.Text($"Moradores {score.FromPeople} · Casas prontas {score.FromHouses} · Estoque {score.FromStock} · Metas {score.FromGoals} · Ânimo {score.FromMood} · Praça {score.FromMonuments}", 12f, Cozy.InkSoft);
                parts.style.marginBottom = 8;
                Add(parts);
            }
            {
                // The herald's offer: one path for each new title; the chosen ones and their bonus.
                ColonyPaths paths = TownPaths.Of(em);
                if (paths.Pending > 0)
                {
                    Add(Cozy.Text("O arauto espera: que caminho a vila segue?", 14f, Cozy.Terracotta, bold: true));
                    var cards = Cozy.Row(6);
                    cards.style.flexWrap = Wrap.Wrap;
                    cards.style.marginBottom = 8;
                    for (int p = 0; p < TownPaths.Count; p++)
                    {
                        var path = (TownPath)p;
                        if ((paths.Chosen & (1 << p)) != 0) continue;
                        var card = Cozy.Panel(Cozy.Column(), 8f);
                        card.style.width = 200;
                        card.Add(Cozy.Text(TownPaths.Name(path), 15f, Cozy.WoodDark, bold: true));
                        Label what = Cozy.Text(TownPaths.Description(path), 12f, Cozy.Ink);
                        what.style.whiteSpace = WhiteSpace.Normal;
                        card.Add(what);
                        card.Add(Cozy.Button("Escolher", () => { TownPaths.Choose(Em, path); RenderWindow(); }, Cozy.Honey, 12f));
                        cards.Add(card);
                    }
                    Add(cards);
                }
                if (paths.Chosen != 0)
                {
                    var chosen = new System.Collections.Generic.List<string>();
                    for (int p = 0; p < TownPaths.Count; p++)
                        if ((paths.Chosen & (1 << p)) != 0) chosen.Add($"{TownPaths.Name((TownPath)p)} ({TownPaths.Description((TownPath)p)})");
                    Label c = Cozy.Text("Caminhos: " + string.Join(" · ", chosen), 12f, Cozy.SageDark);
                    c.style.whiteSpace = WhiteSpace.Normal;
                    c.style.marginBottom = 6;
                    Add(c);
                }
                StanceSection(em);
                Add(TitleTrack(em));
            }
            {
                // What a newcomer looks for: the immigration rule as a checklist, what is missing in terracotta.
                ImmigrationCheck check = ImmigrationCheck.Of(em);
                var list = Cozy.Row(6);
                list.style.flexWrap = Wrap.Wrap;
                list.style.marginBottom = 8;
                list.Add(Cozy.Text("Para chegar alguém:", 12f, Cozy.WoodDark, bold: true));
                void Requirement(string text, bool ok) => list.Add(Cozy.Text(text + (ok ? " · ok" : " · falta"), 12f, ok ? Cozy.SageDark : Cozy.Terracotta, bold: !ok));
                Requirement($"ânimo médio {Mathf.RoundToInt(check.Mood * 100f)}% / {Mathf.RoundToInt(check.MoodNeeded * 100f)}%", check.MoodOk);
                Requirement($"comida {check.Food} / {check.FoodNeeded}", check.FoodOk);
                Requirement($"moradores {check.People} / {ImmigrationCheck.MostPeople}", check.RoomOk);
                Add(list);
            }
            if (Expedition.CanSend(em))
            {
                Button send = Cozy.Button("Nova expedição…", () => { _expeditionPeople.Clear(); _expeditionItems.Clear(); OpenWindow("expedicao"); }, Cozy.Honey, 13f);
                send.tooltip = "A cidade já pode mandar até 3 moradores e 10 itens fundar uma vila nova (num save novo).";
                send.style.marginBottom = 8;
                Add(send);
            }
            {
                // Where the gold goes: a festival, a visiting master.
                var spend = Cozy.Row(4);
                spend.style.flexWrap = Wrap.Wrap;
                spend.style.alignItems = Align.Center;
                spend.style.marginBottom = 8;
                spend.Add(Cozy.Text("Gastar:", 12f, Cozy.WoodDark, bold: true));
                bool festival = Spending.FestivalOn(em);
                Button party = Cozy.Button(festival ? "Festa acontecendo" : $"Festa da colheita ({Spending.FestivalPrice(em)} moedas + {Spending.FestivalFood} comida)", () =>
                {
                    if (!Spending.HoldFestival(Em, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu para fazer a festa: " + why + ".";
                    RenderWindow();
                }, festival ? Cozy.Honey : Cozy.CreamDark, 11f);
                party.tooltip = "Um dia de festa: todos ficam bem mais animados.";
                party.SetEnabled(!festival);
                spend.Add(party);
                spend.Add(Cozy.Text($"Chamar um mestre ({Spending.MasterCoins} moedas):", 11f, Cozy.InkSoft));
                for (int p = 1; p < Professions.Count; p++)
                {
                    Profession trade = (Profession)p;
                    if (!Professions.Selectable(trade)) continue;
                    if (!Deeds.Known(Em, trade)) continue;
                    Button master = Cozy.Button(Professions.Name(trade), () =>
                    {
                        if (!Spending.InviteMaster(Em, trade, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu para chamar o mestre: " + why + ".";
                        RenderWindow();
                    }, Cozy.CreamDark, 11f);
                    master.tooltip = "Fica um dia: quem é deste ofício aprende em dobro.";
                    spend.Add(master);
                }
                Add(spend);
            }
            Add(PolicyRow());
            {
                // What the trapper does with a catch (let go by default; never harm without asking).
                var trap = Cozy.Row(4);
                trap.Add(Cozy.Text("Caçador:", 12f, Cozy.InkSoft, bold: true));
                CatchPolicy current = TrapperRules.Of(em);
                foreach ((string label, CatchPolicy policy, string tip) in new[]
                {
                    ("Soltar", CatchPolicy.Release, "O bicho é solto: ninguém se machuca."),
                    ("Mascote", CatchPolicy.Pet, "Traz o coelho para quem ainda não tem mascote."),
                    ("Carne", CatchPolicy.Meat, "O bicho vira carne para a cozinha."),
                })
                {
                    CatchPolicy chosen = policy;
                    Button b = Cozy.Button(label, () => { TrapperRules.Set(Em, chosen); RenderWindow(); }, current == policy ? Cozy.Honey : Cozy.CreamDark, 11f);
                    b.tooltip = tip;
                    trap.Add(b);
                }
                Add(trap);
            }

            Add(Cozy.Text("Obras", 15f, Cozy.WoodDark, bold: true));
            using var sq = em.CreateEntityQuery(typeof(ConstructionSite));
            using var sites = sq.ToComponentDataArray<ConstructionSite>(Allocator.Temp);
            using var siteEntities = sq.ToEntityArray(Allocator.Temp);
            if (sites.Length == 0) Add(Cozy.Text("Nenhuma obra.", 12f, Cozy.InkSoft));
            for (int i = 0; i < sites.Length; i++)
            {
                var row = Cozy.Row(4);
                row.Add(Cozy.Text($"{(sites[i].Mining ? "Escavação" : sites[i].Draft ? "Planta" : "Obra")} {i + 1}", 13f, Cozy.Ink, bold: true));
                VisualElement bar = Cozy.Bar(Cozy.Sage, 160f);
                Cozy.Fill(bar, sites[i].Total > 0 ? 1f - sites[i].Remaining / (float)sites[i].Total : 1f);
                row.Add(bar);
                row.Add(Cozy.Text(sites[i].Describe(), 12f, sites[i].Status == SiteStatus.Blocked ? Cozy.Terracotta : Cozy.InkSoft));
                if (em.HasComponent<BuildingSpec>(siteEntities[i]))
                {
                    RoomSpec room = em.GetComponentData<BuildingSpec>(siteEntities[i]).Room;
                    string name = $"Casa {room.Size.x}×{room.Size.y} ({i + 1})";
                    Button keep = Cozy.Button("Salvar planta", () =>
                    {
                        Blueprints.Write(Blueprints.FromRooms(name, new[] { room }));
                        if (ToolController.Instance != null) ToolController.Instance.Message = $"Planta “{name}” salva. Veja em Construir.";
                    }, Cozy.CreamDark, 11f);
                    keep.tooltip = "Guarda esta casa como planta para construir igual em outro lugar.";
                    row.Add(keep);
                }
                if (sites[i].Status != SiteStatus.Complete && !sites[i].Mining)
                {
                    Entity site = siteEntities[i];
                    bool draft = sites[i].Draft;
                    Button go = Cozy.Button(draft ? "Construir" : "Pausar", () => { ConstructionApi.SetDraft(Em, site, !draft); RenderWindow(); }, draft ? Cozy.Honey : Cozy.CreamDark, 11f);
                    go.tooltip = draft ? "Os construtores começam esta obra" : "Volta a ser planta: ninguém trabalha nela até mandar construir de novo";
                    row.Add(go);
                    Button cancel = Cozy.Button("Cancelar", () => { if (Em.Exists(site)) Em.DestroyEntity(site); RenderWindow(); }, Cozy.CreamDark, 11f);
                    cancel.tooltip = "Desiste do que falta (o que já foi erguido fica de pé)";
                    row.Add(cancel);
                }
                Add(row);
            }
            Add(Gap(8));
            Add(Cozy.Text("Pedidos de produção", 15f, Cozy.WoodDark, bold: true));
            int open = 0;
            using (var oq = em.CreateEntityQuery(typeof(ProductionOrder)))
            using (var orders = oq.ToComponentDataArray<ProductionOrder>(Allocator.Temp))
                foreach (ProductionOrder o in orders) if (!o.Finished) open++;
            Add(Cozy.Text(open == 0 ? "Nenhum. Veja Ofícios (K)." : $"{open} em andamento. Veja Ofícios (K).", 12f, Cozy.InkSoft));
        }

        static VisualElement BigNumber(string icon, Color tint, string value, string label)
        {
            var cell = Cozy.Column();
            cell.style.width = 150;
            cell.style.alignItems = Align.Center;
            var top = Cozy.Row(0);
            top.Add(Cozy.Icon(icon, tint, 26f));
            Label v = Cozy.Text(value, 22f, Cozy.Ink, bold: true);
            v.style.marginLeft = 4;
            top.Add(v);
            cell.Add(top);
            cell.Add(Cozy.Text(label, 12f, Cozy.InkSoft));
            return cell;
        }

        void StockTab()
        {
            ColonyStock stock = Em.GetComponentData<ColonyStock>(Colony.Ensure(Em));
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            bool any = false;
            for (int i = 0; i < ColonyStock.ItemCount; i++)
            {
                var item = (Item)i;
                int n = stock.Get(item);
                if (n <= 0 && !_pins.Contains(item)) continue;
                any = true;
                var tile = Cozy.Column();
                tile.style.width = 96;
                tile.style.height = 86;
                tile.style.alignItems = Align.Center;
                tile.style.justifyContent = Justify.Center;
                tile.style.marginRight = tile.style.marginBottom = 6;
                tile.style.backgroundColor = Cozy.Paper;
                Cozy.Border(tile, Cozy.Wood, 2f, 8f);
                tile.style.position = Position.Relative;
                tile.Add(Cozy.ItemIcon(item, 34f));
                tile.Add(Cozy.Text(n.ToString(), 15f, Cozy.Ink, bold: true));
                tile.Add(Cozy.Text(ItemCatalog.Name(item), 11f, Cozy.InkSoft));
                // A pin in the corner puts the item in the tracker by the clock.
                bool pinned = _pins.Contains(item);
                VisualElement pin = Cozy.Icon("icons/flag", pinned ? Cozy.Honey : Cozy.CreamDark, 16f);
                pin.style.position = Position.Absolute;
                pin.style.top = 4;
                pin.style.right = 4;
                pin.tooltip = pinned ? "Fixado no canto da tela · clique para desafixar" : "Fixar no canto da tela, com a contagem ao vivo";
                Item toPin = item;
                pin.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); TogglePin(toPin); });
                tile.Add(pin);
                grid.Add(tile);
            }
            Add(grid);
            if (!any) Add(Cozy.Text("Vazio.", 12f, Cozy.InkSoft));
        }

        void GoalsTab()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            {
                // The guides shown so far, to read again.
                GuideState seen = Guides.Of(em);
                bool any = false;
                for (int g = 0; g < Guides.All.Length; g++)
                {
                    if ((seen.Shown & (1 << g)) == 0) continue;
                    if (!any) Add(Cozy.Text("Guias", 16f, Cozy.WoodDark, bold: true));
                    any = true;
                    Add(Cozy.Text(Guides.All[g].Title, 13f, Cozy.Ink, bold: true));
                    Label t = Cozy.Text(Guides.All[g].Text, 12f, Cozy.InkSoft);
                    t.style.whiteSpace = WhiteSpace.Normal;
                    t.style.marginBottom = 4;
                    Add(t);
                }
                if (seen.TutorialDismissed)
                    Add(Cozy.Button("Mostrar o tutorial de novo", () => { GuideState s = Guides.Of(Em); s.TutorialDismissed = false; Guides.Set(Em, s); _tutorialShown = -2; RenderWindow(); }, Cozy.CreamDark, 11f));
            }
            ColonyMilestones reached = em.HasComponent<ColonyMilestones>(colony) ? em.GetComponentData<ColonyMilestones>(colony) : default;
            int done = 0;
            for (int g = 0; g < Milestones.All.Length; g++) if (reached.Has(g)) done++;
            Add(TitleTrack(em));
            Add(Cozy.Text($"Metas da vila · {done}/{Milestones.All.Length}", 16f, Cozy.WoodDark, bold: true));
            VisualElement total = Cozy.Bar(Cozy.Sage, 600f);
            Cozy.Fill(total, done / (float)Milestones.All.Length);
            total.style.marginBottom = 8;
            Add(total);
            for (int g = 0; g < Milestones.All.Length; g++)
            {
                Milestones.Goal goal = Milestones.All[g];
                bool ok = reached.Has(g);
                var row = Cozy.Row(6);
                row.style.alignItems = Align.FlexStart;
                row.style.marginBottom = 4;
                row.Add(Cozy.Icon(ok ? "ui/check_on" : "ui/check_off", Color.white, 22f));
                var text = Cozy.Column();
                text.style.marginLeft = 6;
                text.style.flexShrink = 1;
                bool secret = goal.Hidden && !ok;
                text.Add(Cozy.Text((secret ? "???" : goal.Name) + $"  (+{goal.Reward} moedas)", 14f, ok ? Cozy.SageDark : Cozy.Ink, bold: true));
                text.Add(Cozy.Text(ok ? "cumprida" : secret ? "Uma conquista escondida." : goal.Hint, 12f, Cozy.InkSoft));
                row.Add(text);
                Add(row);
            }
        }

        /// <summary>
        /// The road of titles, Acampamento to Cidade, as a row of milestones: the points and the
        /// landmark each wants, its reward and what it opens (the stance, a path); the ones reached
        /// in sage, the next one framed in honey with the bar of the way there.
        /// </summary>
        VisualElement TitleTrack(EntityManager em)
        {
            ColonyRank rank = TownRanks.Of(em);
            int points = TownScore.Compute(em).Total;
            var box = Cozy.Column();
            box.style.marginTop = 6;
            box.style.marginBottom = 10;
            box.Add(Cozy.Text("Marcos da vila", 16f, Cozy.WoodDark, bold: true));
            var row = Cozy.Row(6);
            row.style.alignItems = Align.Stretch;
            row.style.marginTop = 4;
            for (int i = 0; i <= TownRanks.Top; i++)
            {
                bool reached = i <= rank.Rank;
                bool next = i == rank.Rank + 1;
                var node = Cozy.Panel(Cozy.Column(), 8f);
                node.style.width = 165;
                node.style.opacity = reached || next ? 1f : 0.6f;
                if (next) Cozy.Border(node, Cozy.Honey, 3f, 6f);
                node.Add(Cozy.Text(TownRanks.Names[i] + (reached ? " · alcançado" : ""), 15f, reached ? Cozy.SageDark : Cozy.WoodDark, bold: true));
                var lines = new List<string>();
                if (i > 0)
                {
                    lines.Add($"{TownRanks.From[i]} pontos");
                    lines.Add($"marco: {PartCatalog.Name(TownRanks.Landmark(i)).ToLowerInvariant()}");
                    lines.Add($"+{TownRanks.Reward[i]} moedas");
                    lines.Add("o arauto oferece um caminho");
                    if (i == TownStances.FromRank) lines.Add("escolha da postura da vila");
                }
                else lines.Add("o começo de tudo");
                foreach (string line in lines)
                {
                    Label l = Cozy.Text(line, 11f, Cozy.InkSoft);
                    l.style.whiteSpace = WhiteSpace.Normal;
                    node.Add(l);
                }
                if (next)
                {
                    VisualElement bar = Cozy.Bar(Cozy.Honey, 145f);
                    Cozy.Fill(bar, TownRanks.Progress(rank.Rank, points));
                    bar.style.marginTop = 4;
                    node.Add(bar);
                    node.tooltip = $"{points} de {TownRanks.From[i]} pontos; construa {PartCatalog.Name(TownRanks.Landmark(i)).ToLowerInvariant()} em Colocar › Marcos.";
                }
                row.Add(node);
            }
            box.Add(row);
            return box;
        }

        /// <summary>The village's stance towards the world: three cards to choose from once it is a
        /// hamlet (each with its gain and its cost, for good), then the one taken.</summary>
        void StanceSection(EntityManager em)
        {
            TownStance stance = TownStances.Of(em);
            if (stance != TownStance.None)
            {
                Label taken = Cozy.Text($"{TownStances.Name(stance)}: {TownStances.Gain(stance)}. Em troca, {TownStances.Cost(stance)}.", 12f, Cozy.SageDark);
                taken.style.whiteSpace = WhiteSpace.Normal;
                taken.style.marginBottom = 6;
                Add(taken);
                return;
            }
            if (!TownStances.CanChoose(em))
            {
                Add(Cozy.Text($"Ao virar {TownRanks.Names[TownStances.FromRank]}, a vila escolhe como trata o mundo: pacífica, mercante ou fortaleza.", 12f, Cozy.InkSoft));
                return;
            }
            Add(Cozy.Text("Como a vila vai tratar o mundo? (escolha definitiva)", 14f, Cozy.Terracotta, bold: true));
            var cards = Cozy.Row(6);
            cards.style.flexWrap = Wrap.Wrap;
            cards.style.marginBottom = 8;
            for (int s = 1; s <= TownStances.Count; s++)
            {
                var option = (TownStance)s;
                var card = Cozy.Panel(Cozy.Column(), 8f);
                card.style.width = 220;
                card.Add(Cozy.Text(TownStances.Name(option), 15f, Cozy.WoodDark, bold: true));
                Label gain = Cozy.Text("+ " + TownStances.Gain(option), 12f, Cozy.SageDark);
                gain.style.whiteSpace = WhiteSpace.Normal;
                card.Add(gain);
                Label cost = Cozy.Text("- " + TownStances.Cost(option), 12f, Cozy.Terracotta);
                cost.style.whiteSpace = WhiteSpace.Normal;
                cost.style.marginBottom = 4;
                card.Add(cost);
                card.Add(Cozy.Button("Escolher", () => { TownStances.Choose(Em, option); RenderWindow(); }, Cozy.Honey, 12f));
                cards.Add(card);
            }
            Add(cards);
        }

        /// <summary>Kinds of message the diary hides, one bit per MessageKind.</summary>
        int _diaryHidden;

        void DiaryTab()
        {
            // Filters: one chip per kind, coloured when shown.
            var filters = Cozy.Row(4);
            filters.style.flexWrap = Wrap.Wrap;
            filters.style.marginBottom = 6;
            for (int k = 0; k < MessageKinds.Count; k++)
            {
                int bit = 1 << k;
                bool shown = (_diaryHidden & bit) == 0;
                (string _, Color colour) = KindLook((MessageKind)k);
                Button chip = Cozy.Button(MessageKinds.Name((MessageKind)k), () => { _diaryHidden ^= bit; RenderWindow(); },
                    shown ? colour : Cozy.CreamDark, 11f);
                chip.style.opacity = shown ? 1f : 0.6f;
                filters.Add(chip);
            }
            Add(filters);

            DynamicBuffer<ColonyMessage> log = Em.GetBuffer<ColonyMessage>(Colony.Ensure(Em));
            var byDay = new Dictionary<int, List<ColonyMessage>>();
            var days = new List<int>();
            int listed = 0;
            for (int i = 0; i < log.Length; i++)
            {
                ColonyMessage message = log[i];
                if ((_diaryHidden & (1 << (int)message.Kind)) != 0) continue;
                listed++;
                int day = new WorldTime { Seconds = message.Time }.Day;
                if (!byDay.TryGetValue(day, out List<ColonyMessage> entries))
                {
                    entries = new List<ColonyMessage>();
                    byDay.Add(day, entries);
                    days.Add(day);
                }
                entries.Add(message);
            }
            days.Sort((a, b) => b.CompareTo(a));
            int today = Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Day;
            foreach (int day in days)
            {
                List<ColonyMessage> entries = byDay[day];
                var dayTime = new WorldTime { Seconds = (day - 1) * WorldTime.DayLength };
                var card = Cozy.Panel(Cozy.Column(), 10f);
                card.style.marginBottom = 8;
                var heading = Cozy.Row(2);
                heading.style.alignItems = Align.Center;
                heading.style.marginBottom = 5;
                string dayTitle = day == today ? $"Hoje · dia {day}" : $"Dia {day}";
                heading.Add(Cozy.Text($"{dayTitle} · {WorldTime.SeasonName(dayTime.Season)}", 15f, Cozy.WoodDark, bold: true));
                heading.Add(Cozy.Grow());
                heading.Add(Cozy.Chip($"{entries.Count} {(entries.Count == 1 ? "registro" : "registros")}", Cozy.ChipKind.Plain));
                card.Add(heading);

                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    ColonyMessage message = entries[i];
                    (string icon, Color colour) = KindLook(message.Kind);
                    var row = Cozy.Row(6);
                    row.style.alignItems = Align.FlexStart;
                    row.style.marginBottom = i > 0 ? 4 : 0;
                    row.Add(Cozy.Icon(icon, colour, 16f));
                    WorldTime happened = new WorldTime { Seconds = message.Time };
                    int minute = (int)((happened.Hour - (int)happened.Hour) * 60f) / 10 * 10;
                    Label when = Cozy.Text($"{(int)happened.Hour:00}:{minute:00}", 11f, Cozy.InkSoft);
                    when.style.width = 42;
                    row.Add(when);
                    var text = Cozy.Text(message.Text.ToString(), 13f, Cozy.Ink);
                    text.style.whiteSpace = WhiteSpace.Normal;
                    text.style.flexGrow = 1;
                    text.style.flexShrink = 1;
                    row.Add(text);
                    if (HasPlace(message)) row.Add(Cozy.Button("Ver", () => GoTo(message), Cozy.CreamDark, 10f));
                    card.Add(row);
                }
                Add(card);
            }
            if (listed == 0) Add(Cozy.Text(log.Length == 0 ? "Nada ainda." : "Nada nestas categorias.", 12f, Cozy.InkSoft));
        }

        void MapTab()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (configQuery.IsEmpty)
            {
                Add(Cozy.Text("O mapa ainda não está disponível.", 13f, Cozy.InkSoft));
                return;
            }

            VoxelWorldConfig config = configQuery.GetSingleton<VoxelWorldConfig>();
            int2 worldSize = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int2 regionCount = (worldSize + Regions.Size - 1) / Regions.Size;
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            int2 home = Regions.Of(banner.xz);
            int count = math.max(regionCount.x, regionCount.y);
            float tile = math.min(36f, (420f - (count - 1) * 2f) / count);
            tile = math.max(18f, tile);

            var knownTowns = new List<(Entity Entity, Town Town)>();
            using (var townQuery = em.CreateEntityQuery(typeof(Town)))
            using (var towns = townQuery.ToEntityArray(Allocator.Temp))
                foreach (Entity e in towns)
                {
                    Town t = em.GetComponentData<Town>(e);
                    if (t.Known) knownTowns.Add((e, t));
                }

            int mapped = 0;
            for (int z = 0; z < regionCount.y; z++)
            for (int x = 0; x < regionCount.x; x++)
                if (Journeys.Known(em, colony, new int2(x, z))) mapped++;

            var outer = Cozy.Panel(Cozy.Column(), 12f);
            outer.Add(Cozy.Text("O mundo conhecido", 17f, Cozy.WoodDark, bold: true));
            outer.Add(Cozy.Text($"{mapped} {(mapped == 1 ? "região mapeada" : "regiões mapeadas")} · {knownTowns.Count} {(knownTowns.Count == 1 ? "povo conhecido" : "povos conhecidos")}", 12f, Cozy.InkSoft));

            var content = Cozy.Row(12f);
            content.style.alignItems = Align.FlexStart;
            content.style.marginTop = 10;

            var map = Cozy.Column();
            map.style.flexShrink = 0;
            map.style.paddingLeft = map.style.paddingRight = map.style.paddingTop = map.style.paddingBottom = 8;
            map.style.backgroundColor = Cozy.Barra;
            Cozy.Border(map, Cozy.Moldura, 2f, 5f);
            var north = Cozy.Text("Norte ↑", 11f, Cozy.InkSoft, bold: true);
            north.style.unityTextAlign = TextAnchor.MiddleCenter;
            north.style.marginBottom = 5;
            map.Add(north);

            var grid = Cozy.Column();
            for (int z = regionCount.y - 1; z >= 0; z--)
            {
                var row = Cozy.Row(0);
                for (int x = 0; x < regionCount.x; x++)
                {
                    int2 region = new int2(x, z);
                    bool isHome = region.Equals(home);
                    bool explored = Journeys.Known(em, colony, region);
                    var cell = new VisualElement();
                    cell.style.width = tile;
                    cell.style.height = tile;
                    cell.style.marginRight = 2;
                    cell.style.marginBottom = 2;
                    cell.style.alignItems = Align.Center;
                    cell.style.justifyContent = Justify.Center;
                    cell.style.backgroundColor = isHome ? Cozy.Musgo : explored ? Cozy.MadeiraClara : Cozy.Fundo;
                    Cozy.Border(cell, explored || isHome ? Cozy.MadeiraClara : Cozy.Moldura, 1f, 3f);

                    string markerTip = null;
                    if (isHome)
                    {
                        cell.Add(Cozy.Icon("icons/flag", Cozy.Mel, 18f));
                        markerTip = "A vila fica aqui.";
                    }
                    foreach ((Entity townEntity, Town town) in knownTowns)
                    {
                        if (!Regions.Of(town.Location).Equals(region)) continue;
                        cell.Add(Cozy.Icon("icons/church", Cozy.Creme, 16f));
                        markerTip = markerTip == null ? $"{town.Name}: {town.Description}." : markerTip + $" {town.Name}: {town.Description}.";
                    }

                    cell.tooltip = markerTip ?? (explored
                        ? $"Região {x + 1}, {z + 1}. Mapeada pelo cartógrafo."
                        : "Área ainda não mapeada. Uma expedição pode revelar esta região.");
                    row.Add(cell);
                }
                grid.Add(row);
            }
            map.Add(grid);
            var south = Cozy.Text("Sul ↓", 11f, Cozy.InkSoft, bold: true);
            south.style.unityTextAlign = TextAnchor.MiddleCenter;
            south.style.marginTop = 3;
            map.Add(south);
            content.Add(map);

            var side = Cozy.Column();
            side.style.flexGrow = 1;
            side.style.minWidth = 230;
            side.Add(Cozy.Text("Como ler", 14f, Cozy.WoodDark, bold: true));
            side.Add(MapLegend(Cozy.Musgo, "Sua vila"));
            side.Add(MapLegend(Cozy.MadeiraClara, "Região mapeada"));
            side.Add(MapLegend(Cozy.Fundo, "Ainda não explorada"));
            var townLegend = Cozy.Row(6f);
            townLegend.Add(Cozy.Icon("icons/church", Cozy.Creme, 16f));
            townLegend.Add(Cozy.Text("Povo conhecido", 11f, Cozy.InkSoft));
            side.Add(townLegend);
            side.Add(Cozy.Text("Cada quadrado é uma região. As posições dos povoados são aproximadas.", 11f, Cozy.InkSoft));

            var explore = Cozy.Panel(Cozy.Column(), 10f);
            explore.style.marginTop = 10;
            explore.Add(Cozy.Text("Escolha um rumo", 13f, Cozy.WoodDark, bold: true));
            explore.Add(Cozy.Text("A viagem dura 2 dias. Ao voltar, o cartógrafo mapeia a área e traz recursos.", 11f, Cozy.InkSoft));

            Entity cartographer = FindAvailableCartographer(em);
            if (cartographer == Entity.Null)
            {
                explore.Add(Cozy.Text(HasCartographer(em)
                    ? "Seu cartógrafo está em expedição. Você pode esperar a volta ou designar outra pessoa."
                    : "Para explorar, designe um morador como cartógrafo.", 11f, Cozy.InkSoft));
                Button citizens = Cozy.Button("Ver moradores", () => OpenWindow("moradores"), Cozy.Sage, 11f);
                explore.Add(citizens);
            }
            else
            {
                var compass = Cozy.Column();
                compass.style.alignItems = Align.Center;
                compass.style.marginTop = 5;
                AddCompassRow(compass, em, cartographer,
                    ("NO", new int2(-1, 1)), ("N", new int2(0, 1)), ("NE", new int2(1, 1)));
                AddCompassRow(compass, em, cartographer,
                    ("O", new int2(-1, 0)), ("Vila", int2.zero), ("L", new int2(1, 0)));
                AddCompassRow(compass, em, cartographer,
                    ("SO", new int2(-1, -1)), ("S", new int2(0, -1)), ("SE", new int2(1, -1)));
                explore.Add(compass);
            }
            side.Add(explore);

            if (knownTowns.Count > 0)
            {
                side.Add(Cozy.Text("Na aba Vizinhos, veja amizade, pedidos e comércio.", 11f, Cozy.InkSoft));
                Button neighbors = Cozy.Button("Ver vizinhos", () => SelectTab("Vizinhos"), Cozy.CreamDark, 11f);
                neighbors.style.marginTop = 4;
                side.Add(neighbors);
            }
            content.Add(side);
            outer.Add(content);
            Add(outer);
        }

        static VisualElement MapLegend(Color color, string label)
        {
            var row = Cozy.Row(6f);
            var swatch = Cozy.Swatch(color, 14f);
            swatch.style.borderTopWidth = swatch.style.borderBottomWidth = swatch.style.borderLeftWidth = swatch.style.borderRightWidth = 1;
            swatch.style.borderTopColor = swatch.style.borderBottomColor = swatch.style.borderLeftColor = swatch.style.borderRightColor = Cozy.Moldura;
            row.Add(swatch);
            row.Add(Cozy.Text(label, 11f, Cozy.InkSoft));
            return row;
        }

        static Entity FindAvailableCartographer(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager));
            using var villagers = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in villagers)
            {
                Hearth.Village.Villager v = em.GetComponentData<Hearth.Village.Villager>(e);
                if (v.Profession == Profession.Cartographer && !v.IsTrader && !em.HasComponent<Away>(e)) return e;
            }
            return Entity.Null;
        }

        static bool HasCartographer(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager));
            using var villagers = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in villagers)
            {
                Hearth.Village.Villager v = em.GetComponentData<Hearth.Village.Villager>(e);
                if (v.Profession == Profession.Cartographer && !v.IsTrader) return true;
            }
            return false;
        }

        void AddCompassRow(VisualElement compass, EntityManager em, Entity cartographer,
            (string Label, int2 Direction) a, (string Label, int2 Direction) b, (string Label, int2 Direction) c)
        {
            var row = Cozy.Row(3f);
            foreach ((string label, int2 direction) in new[] { a, b, c })
            {
                if (direction.Equals(int2.zero))
                {
                    var home = Cozy.Text("Vila", 11f, Cozy.Ink, bold: true);
                    home.style.width = 48;
                    home.style.height = 34;
                    home.style.backgroundColor = Cozy.Musgo;
                    home.style.unityTextAlign = TextAnchor.MiddleCenter;
                    Cozy.Border(home, Cozy.MadeiraClara, 1f, 4f);
                    row.Add(home);
                    continue;
                }

                int2 toward = direction;
                string bearing = label switch
                {
                    "N" => "norte", "NE" => "nordeste", "L" => "leste", "SE" => "sudeste",
                    "S" => "sul", "SO" => "sudoeste", "O" => "oeste", _ => "noroeste",
                };
                Button button = Cozy.Button(label, () => SendCartographer(em, cartographer, toward), Cozy.CreamDark, 11f);
                button.style.width = 48;
                button.style.height = 34;
                button.tooltip = $"Enviar o cartógrafo para {bearing}. Ele volta em {Journeys.Days:0} dias com o mapa atualizado.";
                row.Add(button);
            }
            compass.Add(row);
        }

        void SendCartographer(EntityManager em, Entity cartographer, int2 toward)
        {
            string why = null;
            bool sent = em.Exists(cartographer) && Journeys.Send(em, cartographer, toward, out why);
            if (!sent)
            {
                if (ToolController.Instance != null) ToolController.Instance.Message = "Não deu para partir: " + (why ?? "o cartógrafo não está disponível") + ".";
            }
            RenderWindow();
        }

        static string DirectionName(int2 delta)
        {
            if (math.all(delta == 0)) return "perto da vila";
            float angle = math.atan2(delta.x, delta.y) * Mathf.Rad2Deg;
            int sector = ((Mathf.RoundToInt(angle / 45f) % 8) + 8) % 8;
            return new[] { "ao norte", "a nordeste", "a leste", "a sudeste", "ao sul", "a sudoeste", "a oeste", "a noroeste" }[sector];
        }

        void TownsTab()
        {
            {
                Label fame = Cozy.Text(TownStances.Reputation(TownStances.Of(Em)), 12f, Cozy.InkSoft);
                fame.style.whiteSpace = WhiteSpace.Normal;
                fame.style.marginBottom = 6;
                Add(fame);
            }
            EntityManager em = Em;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            int known = 0;
            foreach (Entity e in towns) if (em.GetComponentData<Town>(e).Known) known++;
            if (known == 0)
            {
                var empty = Cozy.Panel(Cozy.Column(), 12f);
                empty.Add(Cozy.Text("Ainda não conhecemos outros povos", 16f, Cozy.WoodDark, bold: true));
                empty.Add(Cozy.Text("Um cartógrafo pode encontrar os povoados ao redor. Quando se aproximar de uma região já mapeada, o primeiro contato aparece aqui.", 12f, Cozy.InkSoft));
                Button map = Cozy.Button("Ver o mapa e escolher um rumo", () => SelectTab("Mapa"), Cozy.Sage, 12f);
                map.style.marginTop = 8;
                empty.Add(map);
                Add(empty);
                return;
            }

            ColonyStock stock = em.GetComponentData<ColonyStock>(Colony.Ensure(em));
            int2 banner = em.GetComponentData<ColonyBanner>(Colony.Ensure(em)).Cell.xz;
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (!t.Known) continue;
                Entity town = e;
                var card = Cozy.Panel(Cozy.Column(), 10f);
                card.style.marginBottom = 8;
                card.Add(Cozy.Text(t.Name.ToString(), 17f, Cozy.WoodDark, bold: true));
                card.Add(Cozy.Text($"{t.Description} · {t.Population} habitantes", 12f, Cozy.InkSoft));
                int distance = Mathf.RoundToInt(math.distance((float2)Regions.Of(banner), (float2)Regions.Of(t.Location)));
                card.Add(Cozy.Text($"Fica {DirectionName(t.Location - banner)}, a cerca de {distance} {(distance == 1 ? "região" : "regiões")} daqui.", 11f, Cozy.InkSoft));
                var rel = Cozy.Row(2);
                rel.Add(Cozy.Text("Amizade", 12f));
                VisualElement bar = Cozy.Bar(t.Relation >= 0 ? Cozy.Sage : Cozy.Terracotta, 200f);
                Cozy.Fill(bar, (t.Relation + 1f) * 0.5f);
                rel.Add(bar);
                // What the friendship does: prices and how often their traders come.
                int buyPct = Mathf.RoundToInt((1.1f - 0.2f * t.Relation - 1f) * 100f);
                int sellPct = Mathf.RoundToInt((0.9f + 0.2f * t.Relation - 1f) * 100f);
                Label mood = Cozy.Text($"{Trade.Mood(t)} · mercador a cada {Trade.VisitInterval(t):0.0} dias", 12f, t.Relation >= 0 ? Cozy.SageDark : Cozy.Terracotta, bold: true);
                mood.style.marginLeft = 8;
                rel.Add(mood);
                rel.tooltip = $"Comprar deles: {(buyPct >= 0 ? "+" : "")}{buyPct}% · Vender para eles: {(sellPct >= 0 ? "+" : "")}{sellPct}%. "
                    + "A amizade sobe com negócios e pedidos atendidos; pedido sem resposta a baixa um pouco.";
                card.Add(rel);
                card.Add(Cozy.Text($"Produz {ItemCatalog.Name(t.Produces1).ToLowerInvariant()} e {ItemCatalog.Name(t.Produces2).ToLowerInvariant()} · procura {ItemCatalog.Name(t.Wants1).ToLowerInvariant()} e {ItemCatalog.Name(t.Wants2).ToLowerInvariant()}", 12f));
                if (t.Treaty)
                {
                    double daysLeft = (t.TreatyDue - Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds) / WorldTime.DayLength;
                    var treaty = Cozy.Text($"Tratado de comércio · preços 10% melhores, mercadores mais vezes · próximo pedido em {System.Math.Max(0, daysLeft):0.0} dias", 12f, Cozy.SageDark, bold: true);
                    treaty.style.whiteSpace = WhiteSpace.Normal;
                    treaty.tooltip = "Preços 10% melhores, mercadores mais vezes.";
                    treaty.pickingMode = PickingMode.Position;
                    card.Add(treaty);
                }
                else if (Trade.CanSignTreaty(t))
                {
                    Button sign = Cozy.Button("Assinar tratado de comércio", () => { Trade.SignTreaty(Em, town); RenderWindow(); }, Cozy.Sage, 11f);
                    sign.tooltip = "Preços 10% melhores nos dois sentidos e mercadores um quarto mais frequentes; em troca, atender um pedido da cidade por semana. Se a semana passar sem pedido atendido, o tratado se desfaz, sem ressentimentos.";
                    card.Add(sign);
                }
                if (t.Relation >= Spending.RareOrderFriendship)
                {
                    // A friend takes rare orders: something they do not make, delivered in two days.
                    Item rare = Item.GoldOre;
                    foreach (Item r in Spending.Rare) if (r != t.Produces1 && r != t.Produces2) { rare = r; break; }
                    Item wanted = rare;
                    Button order = Cozy.Button($"Encomendar {ItemCatalog.Name(rare).ToLowerInvariant()} ({Spending.RareOrderPrice(rare)} moedas)", () =>
                    {
                        if (!Spending.OrderRare(Em, town, wanted, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu para encomendar: " + why + ".";
                        RenderWindow();
                    }, Cozy.CreamDark, 11f);
                    order.tooltip = $"Chega em {Spending.RareOrderDays:0} dias.";
                    card.Add(order);
                }
                if (Em.HasBuffer<TownTrader>(e))
                {
                    // The town's own traders: who comes, how often they have, how good friends they are.
                    var who = new System.Collections.Generic.List<string>();
                    foreach (TownTrader tr in Em.GetBuffer<TownTrader>(e))
                        who.Add(tr.Visits == 0 ? $"{tr.Name} (ainda não veio)"
                            : $"{tr.Name} ({tr.Visits} {(tr.Visits == 1 ? "visita" : "visitas")}{(tr.Friendship >= TownTrader.AskFrom ? ", amigo da vila" : tr.Friendship >= 0.25f ? ", conhecido" : "")})");
                    card.Add(Cozy.Text("Comerciantes: " + string.Join(" · ", who), 12f, Cozy.InkSoft));
                }
                if (t.RequestCount > 0)
                {
                    var req = Cozy.Row(2);
                    req.Add(Cozy.ItemIcon(t.RequestItem, 22f));
                    req.Add(Cozy.Text($"Pedido: {t.RequestCount} {ItemCatalog.Name(t.RequestItem).ToLowerInvariant()} por {t.RequestReward} moedas", 12f, Cozy.Ink, bold: true));
                    Button send = Cozy.Button("Enviar", () => { Trade.FulfilRequest(Em, town); RenderWindow(); }, Cozy.Sage, 12f);
                    send.SetEnabled(stock.Get(t.RequestItem) >= t.RequestCount);
                    req.Add(send);
                    card.Add(req);
                }
                if (Trade.TraderPresent(em, e))
                {
                    card.Add(Cozy.Text("O comerciante está no estandarte:", 13f, Cozy.SageDark, bold: true));
                    var goods = Cozy.Row(0);
                    goods.style.flexWrap = Wrap.Wrap;
                    foreach (Item item in new[] { t.Produces1, t.Produces2, Item.Bread, Item.Log, Item.Bed, Item.Ladle })
                    {
                        Item it = item;
                        var cell = Cozy.Column();
                        cell.style.width = 100;
                        cell.style.alignItems = Align.Center;
                        cell.style.marginBottom = 6;
                        cell.Add(Cozy.ItemIcon(it, 28f));
                        cell.Add(Cozy.Text($"{ItemCatalog.Name(it)} ({stock.Get(it)})", 11f));
                        Button buy = Cozy.Button($"Comprar {Trade.BuyPrice(Em, t, it)}", () => { Trade.Buy(Em, town, it, 1); RenderWindow(); }, null, 10f);
                        cell.Add(buy);
                        Button sell = Cozy.Button($"Vender {Trade.SellPrice(Em, t, it)}", () => { Trade.Sell(Em, town, it, 1); RenderWindow(); }, null, 10f);
                        sell.SetEnabled(stock.Get(it) > 0);
                        cell.Add(sell);
                        goods.Add(cell);
                    }
                    card.Add(goods);
                }
                else
                {
                    card.Add(Cozy.Text("Nenhum comerciante na vila agora.", 12f, Cozy.InkSoft));
                }
                Add(card);
            }
        }

        // ------------------------------------------------------------------ refresh

        VisualElement _tutorial;
        int _tutorialShown = -2;

        /// <summary>The tutorial's current step as a card, until the village is on its feet (or it is put away).</summary>
        void RefreshTutorial()
        {
            int step = Guides.CurrentStep(Guides.Of(Em));
            if (step == _tutorialShown) return;
            _tutorialShown = step;
            _tutorial.Clear();
            _tutorial.style.display = step < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (step < 0) return;
            Guides.Entry e = Guides.Steps[step];
            _tutorial.Add(Cozy.Text($"Primeiros passos {step + 1}/{Guides.Steps.Length}: {e.Title}", 13f, Cozy.WoodDark, bold: true));
            Label text = Cozy.Text(e.Text, 12f, Cozy.Ink);
            text.style.whiteSpace = WhiteSpace.Normal;
            _tutorial.Add(text);
            Button away = Cozy.Button("Dispensar o tutorial", () =>
            {
                GuideState s = Guides.Of(Em);
                s.TutorialDismissed = true;
                Guides.Set(Em, s);
                _tutorialShown = -2;
            }, Cozy.CreamDark, 11f);
            away.style.alignSelf = Align.FlexEnd;
            away.style.marginTop = 4;
            _tutorial.Add(away);
        }

        VisualElement _encounter;
        int _encounterShown = -1;

        /// <summary>An encounter waiting for an answer, as a card with its choices.</summary>
        void RefreshEncounter()
        {
            int pending = Encounters.Of(Em).Pending;
            if (pending == _encounterShown) return;
            _encounterShown = pending;
            _encounter.Clear();
            _encounter.style.display = pending == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (pending == 0) return;
            Encounters.Def def = Encounters.All[pending - 1];
            _encounter.Add(Cozy.Text(def.Title, 15f, Cozy.WoodDark, bold: true));
            Label text = Cozy.Text(def.Text, 12f, Cozy.Ink);
            text.style.whiteSpace = WhiteSpace.Normal;
            _encounter.Add(text);
            for (int c = 0; c < def.Choices.Length; c++)
            {
                int choice = c;
                Button b = Cozy.Button(def.Choices[c].Label, () =>
                {
                    if (!Encounters.Choose(Em, choice, out string why) && why != null && ToolController.Instance != null)
                        ToolController.Instance.Message = "Não deu: " + why + ".";
                    _encounterShown = -1;
                }, c == 0 ? Cozy.Honey : Cozy.CreamDark, 11f);
                b.style.marginTop = 4;
                b.style.whiteSpace = WhiteSpace.Normal;
                _encounter.Add(b);
            }
        }

        void RefreshHud()
        {
            RefreshClock();
            RefreshTutorial();
            RefreshEncounter();
            RefreshUnitFrame();
            RefreshImmigrant();
            ToolController tools = ToolController.Instance;
            if (tools != null) _hint.text = tools.Message;
            foreach (var pair in _barButtons)
            {
                bool active = pair.Key switch
                {
                    "cidade" => WindowOpen && _windowKind == "cidade" && _windowTab != "Vizinhos" && _windowTab != "Diário",
                    "vizinhos" => WindowOpen && _windowKind == "cidade" && _windowTab == "Vizinhos",
                    "diario" => WindowOpen && _windowKind == "cidade" && _windowTab == "Diário",
                    "moradores" => WindowOpen && (_windowKind == "moradores" || _windowKind == "ficha"),
                    "oficios" => WindowOpen && _windowKind == "oficina",
                    "construir" => _submenuKind == "construir" || tools != null && (tools.Current == Tool.House || tools.Current == Tool.Ladder),
                    "colocar" => _submenuKind == "colocar" || tools != null && tools.Current == Tool.Place,
                    "colher" => _submenuKind == "colher" || tools != null && (tools.Current == Tool.Chop || tools.Current == Tool.Forage || tools.Current == Tool.Mine),
                    "zonas" => _submenuKind == "zonas" || tools != null && (tools.Current == Tool.Stockpile || tools.Current == Tool.Field),
                    _ => false,
                };
                Cozy.SetBarActive(pair.Value, active);
            }
            // Windows rebuild less often than the frame, so clicks land on what was drawn.
            _windowAge += 1;
            if (_windowAge >= 3)
            {
                _windowAge = 0;
                RenderWindow();
            }
        }

        int _windowAge;

        void CountPeople(out int people, out float mood)
        {
            EntityManager em = Em;
            people = 0;
            mood = 0f;
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerNeeds));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Hearth.Village.Villager>(v).IsTrader) continue;
                people++;
                mood += em.GetComponentData<VillagerNeeds>(v).Mood;
            }
            if (people > 0) mood /= people;
        }

        void RefreshClock()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            ColonyStock stock = em.GetComponentData<ColonyStock>(colony);
            float scale = em.GetComponentData<ColonyClock>(colony).TimeScale;
            bool rain = WeatherSystem.IsRaining(em);
            WeatherKind kind = WeatherSystem.KindNow(em);
            _clock.text = $"{(kind != WeatherKind.Clear ? WeatherSystem.Glyph(kind) : time.IsNight ? "☾" : "☀")}  {time}";
            _clock.tooltip = $"{WorldTime.SeasonName(time.Season)}, dia {time.DayOfSeason} de {WorldTime.DaysPerSeason}; agora: {WeatherSystem.Name(kind)}."
                             + (time.Season == Season.Winter ? " No inverno nada cresce nem se planta." : "");
            _forecastTimer -= Time.unscaledDeltaTime;
            if (_forecastTimer <= 0f)
            {
                _forecastTimer = 1f;
                WeatherSystem.Forecast(WeatherSystem.Of(em), time.Seconds, _forecastDays);
                _forecast.text = $"{WorldTime.SeasonName(time.Season)}   {WeatherSystem.Glyph(_forecastDays[0])}  {WeatherSystem.Glyph(_forecastDays[1])}  {WeatherSystem.Glyph(_forecastDays[2])}";
                _forecast.tooltip = $"Previsão: hoje {WeatherSystem.Name(_forecastDays[0])}, amanhã {WeatherSystem.Name(_forecastDays[1])}, depois {WeatherSystem.Name(_forecastDays[2])}.";
            }
            float dayPart = (float)(time.Seconds % WorldTime.DayLength / WorldTime.DayLength);
            Cozy.Fill(_dayBar, dayPart);
            float[] scales = { 0f, 0.5f, 1f, 2f, 3f };
            for (int i = 0; i < _speedButtons.Count; i++) Cozy.SetActive(_speedButtons[i], Mathf.Approximately(scales[i], scale));
            CountPeople(out int people, out float mood);
            _people.text = people.ToString();
            MoodLevel townLevel = MoodLevels.Of(mood);
            _mood.text = people > 0 ? MoodLevels.Name(townLevel) : "–";
            if (_mood.parent != null && _mood.parent.childCount > 0 && (_moodShown != townLevel || !_moodKnown))
            {
                // The face for the town's mood (a new icon when the level changes, not every frame).
                _moodShown = townLevel;
                _moodKnown = true;
                _mood.parent.RemoveAt(0);
                _mood.parent.Insert(0, Cozy.Icon(MoodIcon(townLevel), MoodColor(townLevel), 20f));
            }
            _mood.parent.tooltip = $"Ânimo médio: {MoodLevels.Name(townLevel)} ({Mathf.RoundToInt(mood * 100f)}%)";
            _food.text = stock.Food.ToString();
            _coins.text = em.GetComponentData<Treasury>(colony).Coins.ToString();
            if (em.HasComponent<StorageStatus>(colony))
            {
                StorageStatus storage = em.GetComponentData<StorageStatus>(colony);
                _storage.text = $"{storage.Used}/{storage.Capacity}";
                bool full = storage.FullFor != 0 || (storage.Capacity > 0 && storage.Used >= storage.Capacity * 0.95f);
                _storage.style.color = full ? Cozy.Terracotta : Cozy.Ink;
            }
            else _storage.text = "–";
            foreach ((Item item, Label count) in _trackerRows) count.text = stock.Get(item).ToString();
            ColonyRank rank = TownRanks.Of(em);
            _rankLabel.text = $"{TownRanks.Names[rank.Rank]} · {rank.Points} pts";
            if (_villageName != null) _villageName.text = VillageName.Of(Em) is string vn && vn.Length > 0 ? vn : "Vila sem nome";
            _rankLabel.parent.tooltip = rank.Rank >= TownRanks.Top ? "A vila chegou ao maior título."
                : $"Faltam {math.max(0, TownRanks.From[rank.Rank + 1] - rank.Points)} pontos para {TownRanks.Names[rank.Rank + 1]} · clique para o menu (Esc)";
            Cozy.Fill(_rankBar, TownRanks.Progress(rank.Rank, rank.Points));
        }

        void RefreshUnitFrame()
        {
            EntityManager em = Em;
            Entity v = ColonyRenderSystem.Selected;
            if (v == Entity.Null || !em.Exists(v) || !em.HasComponent<Hearth.Village.Villager>(v))
            {
                _unitFrame.style.display = DisplayStyle.None;
                _followed = Entity.Null;
                return;
            }
            _unitFrame.style.display = DisplayStyle.Flex;
            _unitFrame.Clear();
            Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            VisualElement bust = Portraits.Element(villager.VisualLook, villager.Profession, 68f, villager.IsTrader);
            bust.style.marginRight = 10;
            _unitFrame.Add(bust);
            var info = Cozy.Column();
            info.style.flexGrow = 1;
            info.style.flexShrink = 1;
            // The name on a moss tab (the design system's unit frame).
            Label nameTab = Cozy.Title(villager.Name.ToString(), 19f);
            nameTab.style.alignSelf = Align.FlexStart;
            nameTab.style.backgroundColor = Cozy.Musgo;
            Cozy.Border(nameTab, Cozy.Moldura, 3f, 4f);
            nameTab.style.paddingLeft = nameTab.style.paddingRight = 10;
            nameTab.style.marginTop = -22;
            nameTab.style.marginBottom = 4;
            info.Add(nameTab);
            if (villager.IsTrader)
            {
                info.Add(Cozy.Text("Comerciante de passagem", 12f, Cozy.InkSoft));
                info.Add(Cozy.Button("Negociar", () => OpenWindow("cidade", "Vizinhos"), Cozy.Honey, 12f));
                _unitFrame.Add(info);
                return;
            }
            // Health as hearts in eighths (five hearts), the number in the tooltip.
            var health = Cozy.Row(0);
            float hearts = needs.Health * 5f;
            for (int h = 0; h < 5; h++)
            {
                float part = Mathf.Clamp01(hearts - h);
                var heart = Cozy.Icon("icons/heart", part >= 0.99f ? Cozy.Telha : part >= 0.5f ? Color.Lerp(Cozy.Telha, Cozy.Moldura, 0.45f) : Cozy.Moldura, 16f);
                heart.style.marginRight = 1;
                health.Add(heart);
            }
            health.tooltip = $"Vida {Mathf.RoundToInt(needs.Health * villager.Stats.MaxHealth)}/{villager.Stats.MaxHealth}";
            info.Add(health);
            info.Add(MoodBadge(needs.Mood, 14f));
            var job = Cozy.Row(0);
            job.Add(Cozy.ProfessionIcon(villager.Profession, 14f));
            job.Add(Cozy.Text($"{Professions.Name(villager.Profession)} {Professions.LevelName(villager.Experience)}", 12f));
            info.Add(job);
            // What they are doing now, in broto (a reason for a standstill in telha).
            VillagerStatus st = em.GetComponentData<VillagerStatus>(v);
            var status = Cozy.Text(st.Text.ToString(), 13f, (st.Idle != IdleReason.None && st.Idle != IdleReason.NoWork) || st.NoFood ? Cozy.Telha : Cozy.Broto, bold: true);
            status.style.whiteSpace = WhiteSpace.Normal;
            info.Add(status);
            var buttons = Cozy.Row(2);
            buttons.style.marginTop = 4;
            Entity who = v;
            buttons.Add(Cozy.Button("Ficha", () => OpenSheet(who), Cozy.Honey, 12f));
            Button follow = Cozy.Button("Seguir", () => ToggleFollow(who), null, 12f);
            Cozy.SetActive(follow, _followed == v);
            follow.tooltip = "A câmera acompanha o aldeão (WASD para soltar)";
            buttons.Add(follow);
            info.Add(buttons);
            _unitFrame.Add(info);
        }

        void ToggleFollow(Entity v)
        {
            CameraRig rig = Rig;
            if (rig == null) return;
            if (_followed == v)
            {
                _followed = Entity.Null;
                rig.Follow = null;
            }
            else
            {
                _followed = v;
                rig.Follow = () =>
                {
                    var world = World.DefaultGameObjectInjectionWorld;
                    if (world == null || !world.EntityManager.Exists(v) || !world.EntityManager.HasComponent<VillagerBody>(v)) return null;
                    return (Vector3)(float3)world.EntityManager.GetComponentData<VillagerBody>(v).Position;
                };
                // A gentle zoom in as it starts.
                rig.SetView(rig.Yaw, rig.Pitch, Mathf.Min(rig.Distance, 24f));
            }
            _refresh = 0f;
        }

        void RefreshLayer()
        {
            if (_layerLabel == null) return;
            if (_followed != Entity.Null && Rig != null && Rig.Follow == null) _followed = Entity.Null; // let go by moving
            string text = !ViewSlice.Active ? "Superfície" : Rig != null ? Rig.LayerName() : $"Camada {ViewSlice.Level}";
            if (_followed != Entity.Null && Em.Exists(_followed) && Em.HasComponent<Hearth.Village.Villager>(_followed))
                text += " · seguindo " + Em.GetComponentData<Hearth.Village.Villager>(_followed).Name;
            if (_layerLabel.text != text) _layerLabel.text = text;
        }

        // ------------------------------------------------------------------ bulletins

        void RefreshImmigrant()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<PendingImmigrant>(colony) || !em.GetComponentData<PendingImmigrant>(colony).Active)
            {
                _immigrant.style.display = DisplayStyle.None;
                return;
            }
            PendingImmigrant p = em.GetComponentData<PendingImmigrant>(colony);
            _immigrant.style.display = DisplayStyle.Flex;
            _immigrant.Clear();
            var head = Cozy.Row(4);
            head.Add(Cozy.Icon("icons/people", Cozy.Wood, 20f));
            double left = p.Until - em.GetComponentData<WorldTime>(colony).Seconds;
            int hours = Mathf.Max(1, Mathf.CeilToInt((float)(left / WorldTime.DayLength * 24.0)));
            var text = Cozy.Text($"Gostaria de morar na vila (resposta em até {hours} h):", 13f, Cozy.WoodDark, bold: true);
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.flexShrink = 1;
            head.Add(text);
            _immigrant.Add(head);
            uint look = p.Look != 0 ? p.Look : (uint)(p.Until * 7919);
            _immigrant.Add(CandidateCard(p.Name.ToString(), look, p.Trait, 56f));
            if (_immigrantSheet) _immigrant.Add(AttributesGrid(VillagerStats.FromLook(look)));
            var row = Cozy.Row(4);
            row.style.marginTop = 4;
            row.Add(Cozy.Button("Receber", () => { Trade.AcceptImmigrant(Em); _immigrantSheet = false; _refresh = 0f; }, Cozy.Sage, 13f));
            row.Add(Cozy.Button("Agora não", () => { Trade.DeclineImmigrant(Em); _immigrantSheet = false; _refresh = 0f; }, null, 13f));
            row.Add(Cozy.Button(_immigrantSheet ? "Fechar ficha" : "Ver ficha", () => { _immigrantSheet = !_immigrantSheet; _refresh = 0f; }, Cozy.CreamDark, 12f));
            _immigrant.Add(row);
        }

        /// <summary>Whether the immigrant card shows all eight attributes.</summary>
        bool _immigrantSheet;

        /// <summary>Icon and colour of a kind of message (cards, diary and its filters).</summary>
        static (string Icon, Color Colour) KindLook(MessageKind kind) => kind switch
        {
            MessageKind.Villager => ("icons/person", Cozy.Sky),
            MessageKind.Work => ("icons/hand", Cozy.Honey),
            MessageKind.Trade => ("icons/coins", Cozy.Sage),
            MessageKind.Danger => ("icons/flag", Cozy.Terracotta),
            MessageKind.Goal => ("icons/award", Cozy.Berry),
            MessageKind.Decision => ("icons/book", Cozy.Hex(0x7E5E9C)),
            _ => ("icons/notepad", Cozy.WoodDark),
        };

        static bool HasPlace(in ColonyMessage m) => m.HasAt || m.Who != 0;

        /// <summary>Take the camera to what a message is about: the villager (selected), else
        /// its place; without either, open the diary.</summary>
        void GoTo(ColonyMessage m)
        {
            Entity who = ColonyLog.Find(Em, m.Who);
            if (who != Entity.Null && Em.HasComponent<VillagerBody>(who))
            {
                ColonyRenderSystem.Selected = who;
                Rig?.MoveTo(Em.GetComponentData<VillagerBody>(who).Position);
                _refresh = 0f;
                return;
            }
            if (m.HasAt)
            {
                Rig?.MoveTo(new Vector3(m.At.x + 0.5f, m.At.y, m.At.z + 0.5f));
                return;
            }
            OpenWindow("cidade", "Diário");
        }

        /// <summary>New diary lines pop up as small cards at the top left and fade after a while;
        /// clicking one goes to what it is about (or opens the diary).</summary>
        void UpdateBulletins()
        {
            DynamicBuffer<ColonyMessage> log = Em.GetBuffer<ColonyMessage>(Colony.Ensure(Em));
            if (_lastMessageCount < 0 || log.Length < _lastMessageCount) _lastMessageCount = log.Length;
            float now = Time.unscaledTime;
            for (int i = _lastMessageCount; i < log.Length; i++)
            {
                ColonyMessage message = log[i];
                (string icon, Color colour) = KindLook(message.Kind);
                var card = Cozy.Panel(Cozy.Row(4), 8f);
                card.style.marginBottom = 4;
                card.style.borderLeftWidth = 5;
                card.style.borderLeftColor = colour;
                card.Add(Cozy.Icon(icon, colour, 16f));
                var text = Cozy.Text(message.Text.ToString(), 13f, Cozy.Ink);
                text.style.whiteSpace = WhiteSpace.Normal;
                text.style.flexShrink = 1;
                card.Add(text);
                if (HasPlace(message)) card.Add(Cozy.Text("›", 16f, Cozy.InkSoft, bold: true));
                card.RegisterCallback<ClickEvent>(_ => GoTo(message));
                _bulletins.Add(card);
                _bulletinCards.Add(new Bulletin { Card = card, Until = now + 7f });
            }
            _lastMessageCount = log.Length;
            for (int i = _bulletinCards.Count - 1; i >= 0; i--)
            {
                Bulletin b = _bulletinCards[i];
                float left = b.Until - now;
                if (left <= 0f || _bulletinCards.Count - i > 4)
                {
                    b.Card.RemoveFromHierarchy();
                    _bulletinCards.RemoveAt(i);
                    continue;
                }
                b.Card.style.opacity = Mathf.Clamp01(left / 1.2f);
            }
        }

        // ------------------------------------------------------------------ keyboard

        bool _typingSearch;

        void HandleShortcuts()
        {
            Keyboard k = Keyboard.current;
            if (k == null || Paused || _rebinding.HasValue || Cozy.Typing) return;
            if (KeyBindings.Pressed(GameAction.City)) OnCommand("cidade");
            if (KeyBindings.Pressed(GameAction.Citizens)) OnCommand("moradores");
            if (KeyBindings.Pressed(GameAction.Build)) OnCommand("construir");
            if (KeyBindings.Pressed(GameAction.Place)) OnCommand("colocar");
            if (KeyBindings.Pressed(GameAction.Zones)) OnCommand("zonas");
            if (KeyBindings.Pressed(GameAction.Trades)) OnCommand("oficios");
            if (KeyBindings.Pressed(GameAction.Neighbours)) OnCommand("vizinhos");
            if (KeyBindings.Pressed(GameAction.Follow) && ColonyRenderSystem.Selected != Entity.Null && Em.Exists(ColonyRenderSystem.Selected))
                ToggleFollow(ColonyRenderSystem.Selected);
            if (KeyBindings.Pressed(GameAction.Diary)) OnCommand("diario");
            if (KeyBindings.Pressed(GameAction.Defense)) OnCommand("defesa");
            if (KeyBindings.Pressed(GameAction.Chop)) UseTool(Tool.Chop);
            if (KeyBindings.Pressed(GameAction.Mine)) UseTool(Tool.Mine);
            if (KeyBindings.Pressed(GameAction.Stockpile)) UseTool(Tool.Stockpile);
            if (KeyBindings.Pressed(GameAction.Field)) UseTool(Tool.Field);
            if (KeyBindings.Pressed(GameAction.Ladder)) UseTool(Tool.Ladder);
            if (KeyBindings.Pressed(GameAction.Pause)) SetSpeed(0f);
            if (KeyBindings.Pressed(GameAction.SpeedHalf)) SetSpeed(0.5f);
            if (KeyBindings.Pressed(GameAction.Speed1)) SetSpeed(1f);
            if (KeyBindings.Pressed(GameAction.Speed2)) SetSpeed(2f);
            if (KeyBindings.Pressed(GameAction.Speed3)) SetSpeed(3f);
            if (KeyBindings.Pressed(GameAction.LayerDown)) Rig?.StepLayer(-1);
            if (KeyBindings.Pressed(GameAction.LayerUp)) Rig?.StepLayer(+1);
            if (KeyBindings.Pressed(GameAction.Surface)) Rig?.ToSurface();
            if (k.f9Key.wasPressedThisFrame) ToggleDev(); // the developer's controls
        }
    }
}
