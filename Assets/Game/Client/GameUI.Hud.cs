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

        Label _clock, _hint, _people, _mood, _food, _coins;
        VisualElement _forecast;
        /// <summary>Four days in icons, as on the chosen mockup (Tempo C).</summary>
        readonly WeatherKind[] _forecastDays = new WeatherKind[4];
        readonly float[] _forecastDryness = new float[3];
        float _forecastTimer;
        VisualElement _submenu, _unitFrame, _bulletins, _immigrant, _pause;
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

        /// <summary>
        /// The game's own screen, as Stonehearth's: top left a short bar (the village's name, a
        /// click opens it, and four numbers); top right the sun or moon with the time, the weather
        /// under it; the speed with the layers at the bottom right; pinned items under the clock.
        /// </summary>
        void BuildClock()
        {
            var bar = HudPanel(Cozy.Row(0), 10f, 5f);
            bar.style.position = Position.Absolute;
            bar.style.top = 10;
            bar.style.left = 10;
            bar.style.alignItems = Align.Center;
            bar.Add(Cozy.Icon("icons/flag", Cozy.Terracotta, 20f));
            _villageName = Cozy.Heading("", 17f);
            _villageName.style.marginLeft = 6;
            _villageName.style.marginRight = 10;
            _villageName.pickingMode = PickingMode.Position;
            _villageName.tooltip = "Ver estandarte e fogueira";
            _villageName.RegisterCallback<ClickEvent>(_ => OpenVillage());
            bar.Add(_villageName);
            _people = StatSlot(bar, "icons/people", Cozy.Wood, "Moradores");
            _mood = StatSlot(bar, MoodIcon(MoodLevel.Content), Cozy.Berry, "Ânimo médio");
            _food = StatSlot(bar, "icons/apple", Cozy.Terracotta, "Comida no estoque");
            _coins = StatSlot(bar, "icons/coins", Cozy.Honey, "Moedas");
            _hud.Add(bar);

            // Top right: what is stuck (H3-5, Gargalos B), then the clock and what hangs under it.
            var topRight = Cozy.Row(0);
            topRight.style.position = Position.Absolute;
            topRight.style.top = 10;
            topRight.style.right = 10;
            topRight.style.alignItems = Align.FlexStart;
            topRight.pickingMode = PickingMode.Ignore;
            VisualElement stuck = BuildStuckButton();
            stuck.style.marginRight = 90;
            topRight.Add(stuck);
            var column = Cozy.Column();
            column.style.alignItems = Align.FlexEnd;
            topRight.Add(column);
            // The clock in one line: the sky now, the hour, the season and the day.
            var clock = HudPanel(Cozy.Row(0), 12f, 6f);
            clock.style.alignItems = Align.Center;
            clock.tooltip = "Clique para o menu (Esc)";
            clock.RegisterCallback<ClickEvent>(_ => TogglePause());
            _clockGlyph = new VisualElement { pickingMode = PickingMode.Ignore };
            clock.Add(_clockGlyph);
            _clock = Cozy.Heading("", 18f, Cozy.Creme);
            _clock.style.marginLeft = 10;
            _clock.pickingMode = PickingMode.Ignore;
            clock.Add(_clock);
            _clockDay = Cozy.Txt("", 12f, Cozy.CremeSuave);
            _clockDay.style.marginLeft = 10;
            _clockDay.pickingMode = PickingMode.Ignore;
            clock.Add(_clockDay);
            column.Add(clock);
            // Under it (H2-5, Tempo C chosen on 19/12): the next three days in icons and the Secura.
            _forecast = HudPanel(Cozy.Row(0), 10f, 6f);
            _forecast.style.marginTop = 6;
            _forecast.style.alignItems = Align.Center;
            _forecastIcons = Cozy.Row(0);
            _forecastIcons.style.marginBottom = 0;
            _forecastIcons.pickingMode = PickingMode.Ignore;
            _forecast.Add(_forecastIcons);
            var split = new VisualElement { pickingMode = PickingMode.Ignore };
            split.style.width = 2;
            split.style.height = 20;
            split.style.marginLeft = split.style.marginRight = 8;
            split.style.backgroundColor = Cozy.Moldura;
            _forecast.Add(split);
            _forecast.Add(Cozy.Icon("icons/gota", Cozy.Ceu, 20f));
            _dryness = Cozy.Txt("", 14f, Cozy.Mel);
            _dryness.style.marginLeft = 6;
            _dryness.pickingMode = PickingMode.Ignore;
            _forecast.Add(_dryness);
            column.Add(_forecast);
            column.Add(BuildWorldEventLine()); // H4-7: a linha do evento mundial (provisória)
            _tracker = HudPanel(Cozy.Column(), 8f, 6f);
            _tracker.style.marginTop = 6;
            _tracker.style.minWidth = 150;
            column.Add(_tracker);
            _pins = ItemPins.Parse(PlayerPrefs.GetString(PinsKey, ""));
            RebuildTracker();
            _hud.Add(topRight);
        }

        VisualElement _clockGlyph, _forecastIcons;
        Label _clockDay, _dryness;
        string _clockGlyphShown, _forecastShown;

        /// <summary>The weather's square icon (uiicons): the sky now, or a day of the forecast.</summary>
        static string WeatherIcon(WeatherKind kind, bool night = false) => kind switch
        {
            WeatherKind.Rain => "icons/chuva",
            WeatherKind.Storm => "icons/tempestade",
            WeatherKind.Snow => "icons/neve",
            WeatherKind.Fog or WeatherKind.Wind => "icons/nuvem",
            _ => night ? "icons/lua" : "icons/sol",
        };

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
            var field = new TypeBox(VillageName.Of(Em), 30);
            field.Changed += v => VillageName.Set(Em, v);
            Add(field);
            var row = Cozy.Row(6);
            row.style.marginTop = 10;
            row.Add(Cozy.Button("Ir até o estandarte", () => { GoToBanner(); CloseWindow(); }, Cozy.CreamDark, 13f));
            Button move = Cozy.Button("Mover estandarte", () => { CloseWindow(); ToolController.Instance?.SetTool(Tool.MoveBanner); }, Cozy.Honey, 13f);
            // H1-4: its place cannot move while the banner is out of it; the reason shows.
            string moveBlocked = Banners.MoveBlocked(Em);
            move.SetEnabled(moveBlocked == null);
            if (moveBlocked != null) move.tooltip = Capital(moveBlocked) + ".";
            row.Add(move);
            row.Add(Cozy.Button("Mover fogueira", () => { CloseWindow(); ToolController.Instance?.SetTool(Tool.MoveCampfire); }, Cozy.Honey, 13f));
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
                var name = Cozy.Txt(ItemCatalog.Name(item), 11f, Cozy.CremeSuave);
                name.style.flexGrow = 1;
                name.style.marginLeft = 4;
                row.Add(name);
                Label count = Cozy.Txt("", 13f, Cozy.Creme);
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
            Label value = Cozy.Txt("", 14f, Cozy.Creme);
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
            _hint.style.marginBottom = 8;
            _hint.style.paddingLeft = _hint.style.paddingRight = 12;
            _hint.style.paddingTop = _hint.style.paddingBottom = 4;
            _hint.style.backgroundColor = new Color(Cozy.Barra.r, Cozy.Barra.g, Cozy.Barra.b, 0.92f);
            Cozy.Border(_hint, Cozy.Moldura, 1f, 6f);
            _hint.style.maxWidth = Length.Percent(86);
            _hint.style.whiteSpace = WhiteSpace.Normal;
            _hint.style.display = DisplayStyle.None;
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

            var bar = HudPanel(Cozy.Row(0), 4f, 4f);
            bar.style.backgroundColor = Cozy.Barra;
            foreach (Command c in Commands)
            {
                Command command = c;
                var button = new Button(() => OnCommand(command.Id)) { text = "" };
                Cozy.StyleBarButton(button);
                button.style.marginLeft = button.style.marginRight = 2;
                VisualElement icon = Cozy.Icon(command.Icon, command.ItemIcon ? Color.white : Cozy.Mel, 28f);
                icon.style.marginRight = 0;
                icon.pickingMode = PickingMode.Ignore;
                button.Add(icon);
                Label caption = Cozy.Txt(command.Label, 11f);
                caption.style.unityTextAlign = TextAnchor.MiddleCenter;
                caption.style.marginTop = 2;
                caption.style.whiteSpace = WhiteSpace.NoWrap;
                caption.pickingMode = PickingMode.Ignore;
                button.Add(caption);
                GameAction shortcut = command.Key;
                string label = command.Label;
                button.tooltip = $"{label} ({KeyBindings.Label(shortcut)})";
                button.RegisterCallback<MouseEnterEvent>(_ => button.tooltip = $"{label} ({KeyBindings.Label(shortcut)})");
                button.name = "bar-" + command.Id;
                _barButtons[command.Id] = button;
                bar.Add(button);
            }
            bottom.Add(bar);
            _hud.Add(bottom);

            // The big menus (building, placing) dock down the left of the screen, as Stonehearth's.
            _dock = Cozy.Column();
            _dock.style.position = Position.Absolute;
            _dock.style.left = 10;
            _dock.style.top = 56;
            _dock.style.bottom = 96;
            _dock.style.display = DisplayStyle.None;
            _dock.pickingMode = PickingMode.Ignore;
            _hud.Add(_dock);
        }

        VisualElement _dock;

        /// <summary>A menu panel down the left, the height of the screen.</summary>
        void Dock(VisualElement panel)
        {
            _dock.Clear();
            panel.style.flexGrow = 1;
            _dock.Add(panel);
            _dock.style.display = DisplayStyle.Flex;
            if (_bulletins != null) _bulletins.style.left = 480;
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
                case "oficios": ToggleSubmenu(id); break;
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
            _dock.Clear();
            _dock.style.display = DisplayStyle.None;
            if (_bulletins != null) _bulletins.style.left = 10;
            switch (kind)
            {
                case "zonas": ZonesMenu(); return;
                case "construir": BuildMenu(); return;
                case "colocar": PlaceMenu(); return;
                case "defesa": DefenseMenu(); return;
                case "oficios":
                {
                    var panel = StripPanel(800f);
                    panel.Add(Cozy.SectionHead("Escolha um ofício"));
                    var strip = Cozy.Row(4);
                    strip.style.flexWrap = Wrap.Wrap;
                    var shown = new HashSet<Profession>();
                    foreach (var recipe in Recipes.All)
                    {
                        var job = recipe.Profession;
                        if (!shown.Add(job)) continue;
                        VisualElement tile = StripTool(Professions.Name(job), Cozy.ProfessionIcon(job, 24f), false, () =>
                        {
                            _stationFilter = null;
                            _craftFilter = job;
                            _ordersTrade = null;
                            _ordersBlocked = false;
                            _recipeSearch = "";
                            OpenWindow("oficina", "Receitas");
                        }, Professions.Name(job));
                        tile.name = "trade-pick-" + job;
                        tile.style.width = 104; // "Artesão de pedra" whole
                        strip.Add(tile);
                    }
                    panel.Add(strip);
                    _submenu.Add(panel);
                    return;
                }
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
                    AddSubButton("Telhado", "icons/house", false, "", () => UseTool(Tool.Roof));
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
                            }, $"Enquanto o bando se reúne: ele se desfaz e o alerta do acampamento cai {CampRules.AlertPerToll:0}.");
                    // Villagers held at the orc camp: a ransom each (the attack to free them is on the defence strip, H1-3).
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
                    AddGroup("Oficinas", DeepKnowledge.AlchemyUnlocked(Em)
                        ? new[] { PartKind.Workbench, PartKind.Oven, PartKind.Millstone, PartKind.Smelter, PartKind.Forge, PartKind.Anvil, PartKind.MasonBench, PartKind.Loom, PartKind.Kiln, PartKind.AlchemyBench }
                        : new[] { PartKind.Workbench, PartKind.Oven, PartKind.Millstone, PartKind.Smelter, PartKind.Forge, PartKind.Anvil, PartKind.MasonBench, PartKind.Loom, PartKind.Kiln });
                    AddGroup("Treino", new[] { PartKind.TrainingDummy, PartKind.ApprenticeBench });
                    AddGroup("Criação", new[] { PartKind.Fence, PartKind.Gate, PartKind.Beehive, PartKind.Well });
                    // No wooden watchtower to place any more: towers are built of blocks, with a lookout post on top.
                    AddGroup("Defesa", new[] { PartKind.Trap, PartKind.TrophyStand });
                    AddGroup("Marcos", new[] { PartKind.VillageHearth, PartKind.Shrine });
                    AddGroup("Praça", new[] { PartKind.Statue, PartKind.Fountain });
                    AddGroup("Móveis", new[] { PartKind.Bed, PartKind.Table, PartKind.Chair, PartKind.Chest, PartKind.Crate, PartKind.Strongbox, PartKind.MarketStall });
                    AddGroup("Enfeites", new[] { PartKind.Rug, PartKind.FlowerPot, PartKind.Lamp, PartKind.LampPost, PartKind.Vase, PartKind.ClothBanner, PartKind.CrystalLamp, PartKind.Pedestal, PartKind.SilverBell, PartKind.StandingStone, PartKind.ContainmentMarker, PartKind.Astrolabe });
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

        /// <summary>H4-2, provisório até o painel de alquimia (mockup): o efeito, a regra de uso e a
        /// reserva mínima da poção, no cartão da receita.</summary>
        void AddPotionRule(VisualElement card, Potion potion)
        {
            EntityManager em = Em;
            card.Add(Cozy.Txt(Alchemy.Effect(potion), 12f, Cozy.CremeSuave, wrap: true));
            var rule = Cozy.Row(4);
            rule.style.marginTop = 4;
            rule.style.flexWrap = Wrap.Wrap;
            rule.Add(Cozy.Txt("Uso:", 12f));
            rule.Add(Cozy.Btn(Alchemy.RuleName(Alchemy.Rule(em, potion)), () => { Alchemy.NextRule(Em, potion); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true));
            int reserve = Alchemy.Reserve(em, potion);
            rule.Add(Cozy.Txt("Guardar", 12f));
            rule.Add(Cozy.Button("−", () => { Alchemy.SetReserve(Em, potion, reserve - 1); RenderWindow(); }));
            rule.Add(Cozy.Txt(reserve.ToString(), 13f));
            rule.Add(Cozy.Button("+", () => { Alchemy.SetReserve(Em, potion, reserve + 1); RenderWindow(); }));
            card.Add(rule);
            card.Add(Gap(12));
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
            if (_dock != null) { _dock.Clear(); _dock.style.display = DisplayStyle.None; }
            if (_bulletins != null) _bulletins.style.left = 10;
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

            var layers = HudPanel(Cozy.Row(2), 6f, 4f);
            layers.style.alignItems = Align.Center;
            layers.Add(Cozy.Icon("icons/layers", Cozy.Mel, 18f));
            Button down = Cozy.Button("▼", () => Rig?.StepLayer(-1), null, 12f);
            _layerLabel = Cozy.Txt("Superfície", 12f, Cozy.Creme);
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

            var speed = HudPanel(Cozy.Row(2), 6f, 4f);
            speed.style.marginTop = 6;
            string[] labels = { "❚❚", "½", "▶", "▶▶", "▶▶▶" };
            string[] names = { "Pausa", "0,5×", "1×", "2×", "3×" };
            float[] scales = { 0f, 0.5f, 1f, 2f, 3f };
            for (int i = 0; i < labels.Length; i++)
            {
                float s = scales[i];
                Button b = Cozy.Button(labels[i], () => SetSpeed(s), null, 11f);
                b.tooltip = $"Velocidade: {names[i]} ({i + 1})";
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
            _window.style.maxWidth = Length.Percent(97);
            _window.style.backgroundColor = Cozy.Madeira;
            Cozy.Border(_window, Cozy.Moldura, 4f, 10f);
            _window.style.overflow = Overflow.Hidden;
            _window.style.display = DisplayStyle.None;

            var header = Cozy.Row(0);
            header.style.marginBottom = 0;
            header.style.minHeight = 48;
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
            _windowTitle = Cozy.Title("", 23f);
            _windowTitle.style.paddingTop = _windowTitle.style.paddingBottom = 0;
            _windowTitle.style.flexGrow = 1;
            header.Add(_windowTitle);
            _windowExtra = Cozy.Row(0);
            _windowExtra.style.alignItems = Align.Center;
            _windowExtra.style.marginRight = 10;
            header.Add(_windowExtra);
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
            _windowTabs.style.paddingTop = 6;
            _windowTabs.style.flexWrap = Wrap.Wrap;
            _window.Add(_windowTabs);
            _windowBody = new ScrollView(ScrollViewMode.Vertical);
            _windowBody.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Cozy.StyleScroll(_windowBody);
            _windowBody.style.flexShrink = 1;
            _windowBody.contentContainer.style.paddingLeft = _windowBody.contentContainer.style.paddingRight = 16;
            _windowBody.contentContainer.style.paddingTop = 14;
            _windowBody.contentContainer.style.paddingBottom = 16;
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

        VisualElement _windowIcon, _windowFoot, _windowOverlay, _windowExtra;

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
            _window.style.width = kind switch { "postos" => 1400, "fundar" => 900, "moradores" => 1200, "oficina" => 880, "ficha" => 1120, "caixa" => 420, "barraca" => 420, "cama" => 460, "maquina" => 460, "armazem" => 520, "cercado" => 820, "animal" => 420, "vila" => 420, "arvore" => 400, "obra" => 460, "casa" => 460, "escada" => 360, "instalar" => 430, "chao" => 360, "moita" => 380, "rocha" => 400, "campo" => 460, "selvagem" => 460, "acampamento" => 440, "dragao" => 520, _ => 900 };
            // The sheet shows everything at once (no scrolling): it takes the screen's height.
            // The founding window sits on the left: the marker's spot shows beside it in the world.
            _window.style.left = kind == "obra" ? new Length(12) : kind == "fundar" ? new Length(40) : Length.Percent(50);
            // The orc camp's sheet stands beside the camp (UpdateCampSheet moves it there).
            _window.style.translate = new Translate(Length.Percent(kind is "obra" or "fundar" or "acampamento" ? 0 : -50), 0);
            _window.style.top = kind == "ficha" ? 10 : 40;
            _window.style.maxHeight = kind == "ficha" ? 792 : Length.Percent(86);
            if (changed) Sounds.Ui("open", 0.35f);
            if (changed) _stuckFresh = false;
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
            _windowExtra.Clear();
            _windowOverlay.Clear();
            _windowOverlay.pickingMode = PickingMode.Ignore;
            _windowTitle.parent?.Q(TitleChips)?.RemoveFromHierarchy(); // the pen's chips (EXTRA-1)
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
                case "maquina":
                    EngineWindow();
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
                case "campo":
                    FieldWindow();
                    break;
                case "selvagem":
                    WildAnimalWindow();
                    break;
                case "vila":
                    VillageWindow();
                    break;
                case "arvore":
                    TreeWindow();
                    break;
                case "escada": LadderWindow(); break;
                case "instalar": InstallationWindow(); break;
                case "obra":
                    SiteWindow();
                    break;
                case "casa":
                    HouseWindow();
                    break;
                case "postos": OutpostsWindow(); break;
                case "acampamento": CampWindow(); break;
                case "dragao": DragonWindow(); break; // H4-6
                case "fundar": FoundWindow(); break;
                case "chao":
                    GroundItemWindow();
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
                    _windowTitle.text = _stationFilter.HasValue ? "Ofícios · " + PartCatalog.Name(_stationFilter.Value) : _craftFilter.HasValue ? Professions.Name(_craftFilter.Value) : "Ofícios";
                    int open = 0;
                    using (var q = Em.CreateEntityQuery(typeof(ProductionOrder)))
                    using (var orders = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp))
                        foreach (ProductionOrder o in orders) if (!o.Finished && InWorkshop(Recipes.All[o.Recipe])) open++;
                    Tabs(new[] { "Receitas", "Como fazer", $"Pedidos ({open})" });
                    if (_windowTab == "Receitas") RecipesTab();
                    else if (_windowTab == "Como fazer") RecipeTreeTab();
                    else OrdersTab();
                    break;
                default:
                    _windowTitle.text = "Cidade";
                    if (_windowTab != "Travando") _stuckFresh = false; // back on the tab: worked out again at once
                    Tabs(new[] { "Geral", "Travando", "Estoque", "Metas", "Diário", "Vizinhos", "Mapa" });
                    switch (_windowTab)
                    {
                        case "Travando": StuckTab(); break;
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
            "Travando" => "icons/aviso",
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
                tab.style.height = 38;
                tab.style.paddingLeft = tab.style.paddingRight = 14;
                tab.style.borderBottomWidth = 2;
                tab.style.borderBottomColor = on ? Cozy.Mel : Color.clear;
                tab.style.borderTopLeftRadius = tab.style.borderTopRightRadius = 5;
                tab.style.marginRight = 2;
                tab.style.backgroundColor = on ? Cozy.Madeira : new Color(0, 0, 0, 0);
                string icon = TabIcon(key);
                if (icon != null)
                {
                    VisualElement i = Cozy.Icon(icon, on ? Cozy.Mel : Cozy.CremeSuave, 17f);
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
        Profession? _craftFilter;
        /// <summary>Is the workshop window open on this trade's recipes?</summary>
        public bool CraftListed(Profession job) => WindowOpen && _windowKind == "oficina" && _craftFilter == job;
        bool InWorkshop(RecipeDef r) => (!_craftFilter.HasValue || r.Profession == _craftFilter.Value)
            && (!_stationFilter.HasValue || r.Station == _stationFilter.Value);
        Entity _workshopPart;
        PartKind? _stationFilter;

        string _recipeSearch = "";
        /// <summary>Order list filter: a trade, or blocked orders only (null for all).</summary>
        Profession? _ordersTrade;
        bool _ordersBlocked;

        /// <summary>Open the recipes made at one station.</summary>
        public void OpenWorkshop(Entity part)
        {
            if (!Em.Exists(part) || !Em.HasComponent<MechanicalPart>(part)) return;
            _craftFilter = _ordersTrade = null;
            _ordersBlocked = false;
            _recipeSearch = "";
            _workshopPart = part;
            _stationFilter = Em.GetComponentData<MechanicalPart>(part).Kind;
            if (Recipes.All[_orderRecipe].Station != _stationFilter.Value)
                for (int i = 0; i < Recipes.All.Length; i++)
                    if (Recipes.All[i].Station == _stationFilter.Value) { SelectOrderRecipe(i); break; }
            OpenWindow("oficina", "Receitas");
        }

        void RecipesTab()
        {
            if (_stationFilter.HasValue && Em.HasComponent<MechanicalPart>(_workshopPart))
            {
                PartActions(_workshopPart);
                var station = _workshopPart;
                var part = Em.GetComponentData<MechanicalPart>(station);
                var row = Cozy.Row(4);
                row.style.flexWrap = Wrap.Wrap;
                row.Add(Cozy.Txt("Uso", 13f, Cozy.Creme));
                void Choice(int id, string name) => row.Add(Cozy.Button(name, () =>
                {
                    Recipes.AssignStation(Em, station, id);
                    RenderWindow();
                }, part.OwnerId == id ? Cozy.Honey : Cozy.CreamDark, 12));
                Choice(0, "Livre");
                using var q = Em.CreateEntityQuery(typeof(Villager));
                using var residents = q.ToComponentDataArray<Villager>(Allocator.Temp);
                foreach (var person in residents)
                    if (!person.IsTrader && !person.Retired && System.Array.Exists(Recipes.All, r => r.Station == part.Kind && r.Profession == person.Profession))
                        Choice(person.Id, person.Name.ToString());
                Add(row);
            }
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
            left.style.width = Length.Percent(46);
            left.style.flexShrink = 0;
            left.style.marginRight = 14;
            // Search by name, as the Stonehearth workshop has.
            var search = SearchBox(_recipeSearch, "Buscar receita", 240f, typed =>
            {
                _recipeSearch = typed;
                _typingSearch = true;
                RenderWindow();
            });
            search.style.marginBottom = 10;
            // The list is drawn anew as one types: the new box keeps the keyboard.
            if (_typingSearch) { _typingSearch = false; search.schedule.Execute(() => search.Type()); }
            left.Add(search);
            bool Matches(RecipeDef r) => InWorkshop(r)
                && (string.IsNullOrWhiteSpace(_recipeSearch) || MatchesRecipe(r, _recipeSearch.Trim()));
            int first = System.Array.FindIndex(Recipes.All, r => Matches(r));
            if (first < 0)
            {
                Add(left);
                VisualElement empty = Cozy.Inset(12f);
                empty.Add(Cozy.Txt("Nenhuma receita encontrada.", 14f));
                Add(empty);
                return;
            }
            if (!Matches(Recipes.All[_orderRecipe])) SelectOrderRecipe(first);
            var groups = new List<Profession>();
            foreach (RecipeDef r in Recipes.All)
                if (!groups.Contains(r.Profession) && Matches(r)) groups.Add(r.Profession);
            foreach (Profession group in groups)
            {
                VisualElement groupCard = Cozy.Inset(8f);
                groupCard.style.marginBottom = 8;
                var heading = Cozy.Row(0);
                heading.style.marginBottom = 5;
                heading.Add(Cozy.ProfessionIcon(group, 18f));
                heading.Add(Cozy.Heading(Professions.Name(group), 16f));
                if (!crafters.Contains(group))
                {
                    heading.Add(Cozy.Grow());
                    heading.Add(Cozy.Chip("Sem artesão", Cozy.ChipKind.Plain));
                }
                groupCard.Add(heading);
                var tiles = Cozy.Row(0);
                tiles.style.flexWrap = Wrap.Wrap;
                for (int i = 0; i < Recipes.All.Length; i++)
                {
                    if (Recipes.All[i].Profession != group) continue;
                    if (!Matches(Recipes.All[i])) continue;
                    int index = i;
                    VisualElement tile = Cozy.Tile(52f, 52f, () => { SelectOrderRecipe(index); _recipePath.Clear(); _recipeOwner = Entity.Null; RenderWindow(); },
                        chosen: _orderRecipe == i);
                    tile.style.marginRight = tile.style.marginBottom = 4;
                    VisualElement icon = Cozy.ItemIcon(Recipes.All[i].Out, 32f);
                    icon.style.marginRight = 0;
                    tile.Add(icon);
                    tile.name = "recipe-" + Recipes.All[i].Out;
                    tile.tooltip = RecipeDetails(em, i, Recipes.All[i]);
                    tiles.Add(tile);
                }
                groupCard.Add(tiles);
                left.Add(groupCard);
            }
            columns.Add(left);

            // Right: the chosen recipe and the order.
            RecipeDef def = Recipes.All[_orderRecipe];
            VisualElement card = Cozy.Inset(12f);
            card.style.flexGrow = 1;
            card.style.flexBasis = 0;
            card.style.minWidth = 0;

            var recipeHead = Cozy.Row(0);
            VisualElement picture = Cozy.ItemIcon(def.Out, 46f);
            picture.style.marginRight = 10;
            recipeHead.Add(picture);
            VisualElement summary = Cozy.Column();
            summary.style.flexGrow = 1;
            summary.style.flexShrink = 1;
            Label name = Cozy.Heading(def.Name, 19f);
            name.style.whiteSpace = WhiteSpace.Normal;
            summary.Add(name);
            summary.Add(Cozy.Txt($"{ItemCatalog.CountName(def.Out, def.OutCount)} por lote", 13f));
            summary.Add(Cozy.Txt($"No estoque: {stock.Get(def.Out)}", 12f, Cozy.CremeSuave));
            recipeHead.Add(summary);
            var guide = Cozy.Btn("Como fazer", () => ShowRecipeTree(_orderRecipe), small: true);
            guide.name = "recipe-guide";
            recipeHead.Add(guide);
            card.Add(recipeHead);

            string power = def.Station == PartKind.Millstone ? " · até 3× com energia" : "";
            Label timing = Cozy.Txt($"{Professions.Name(def.Profession)} · {Capital(PartCatalog.Name(def.Station))} · {def.Seconds.ToString("0.#", PtBr)} s{power}",
                12f, Cozy.CremeSuave, wrap: true);
            timing.tooltip = "Tempo de trabalho por lote. O deslocamento e a busca de ingredientes levam tempo extra.";
            timing.style.marginTop = 6;
            card.Add(timing);
            card.Add(Gap(12));

            var ingredients = Cozy.Column();
            card.Add(Cozy.SectionHead("Ingredientes por lote"));
            AddIngredient(ingredients, def.In1, def.N1, stock);
            if (def.N2 > 0) AddIngredient(ingredients, def.In2, def.N2, stock);
            if (def.Alchemy) AddIngredient(ingredients, Item.Flask, def.OutCount, stock); // H4-2: um frasco por dose
            card.Add(ingredients);
            card.Add(Gap(12));
            if (def.Alchemy && Alchemy.Of(def.Out, out Potion potion)) AddPotionRule(card, potion);

            var modes = Cozy.Row(4);
            modes.style.flexWrap = Wrap.Wrap;
            foreach ((OrderMode mode, string label) in new[] { (OrderMode.Once, "Por lotes"), (OrderMode.KeepStock, "Manter estoque"), (OrderMode.Repeat, "Repetir") })
            {
                OrderMode m = mode;
                bool current = _orderMode == m;
                Button b = Cozy.Btn(label, () => { _orderMode = m; RenderWindow(); }, current ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true);
                modes.Add(b);
            }
            card.Add(modes);
            if (_orderMode == OrderMode.Repeat)
            {
                card.Add(Cozy.Txt("Um lote por vez, até pausar ou cancelar.", 12f, Cozy.CremeSuave, wrap: true));
            }
            else
            {
                var amount = Cozy.Row(2);
                amount.style.marginTop = 6;
                amount.style.flexWrap = Wrap.Wrap;
                amount.Add(Cozy.Button("−", () => { _orderAmount = Mathf.Max(1, _orderAmount - 1); RenderWindow(); }));
                var n = new TypeBox(_orderAmount.ToString(), 3) { name = "recipe-amount" };
                n.style.width = 55;
                amount.Add(n);
                amount.Add(Cozy.Button("+", () => { _orderAmount = Mathf.Min(99, _orderAmount + 1); RenderWindow(); }));
                string OrderInstruction() => _orderMode == OrderMode.Once
                    ? $"{(_orderAmount == 1 ? "lote" : "lotes")} · {ItemCatalog.CountName(def.Out, _orderAmount * def.OutCount)}"
                    : "unidades no estoque";
                var units = Cozy.Txt(OrderInstruction(), 12f, Cozy.CremeSuave);
                amount.Add(units);
                n.Changed += text =>
                {
                    if (int.TryParse(text, out int value)) _orderAmount = Mathf.Clamp(value, 1, 99);
                    units.text = OrderInstruction();
                };
                n.RegisterCallback<FocusOutEvent>(_ => n.value = _orderAmount.ToString());
                card.Add(amount);
            }
            string missing = Recipes.Missing(em, _orderRecipe);
            if (missing != null)
            {
                Label why = Cozy.Txt(Recipes.ForVillage(em, _orderRecipe) ? Capital(missing) + " para iniciar." : Capital(missing) + ".", 13f, Cozy.Terracotta, wrap: true);
                why.style.marginTop = 8;
                card.Add(why);
            }
            Button order = Cozy.Stamp("Adicionar pedido", () =>
            {
                ProductionApi.AddOrder(Em, _orderRecipe, _orderMode, _orderAmount);
                Sounds.Ui("confirm", 0.4f);
                _windowTab = "Pedidos";
                RenderWindow();
            }, enabled: Recipes.ForVillage(em, _orderRecipe));
            order.name = "add-production-order";
            order.style.marginTop = 10;
            card.Add(order);
            columns.Add(card);
            Add(columns);
        }

        static void AddIngredient(VisualElement row, Item item, int need, in ColonyStock stock)
        {
            int have = stock.Get(item);
            var line = Cozy.Row(0);
            line.Add(Cozy.ItemIcon(item, 24f));
            line.Add(Cozy.Txt(ItemCatalog.CountName(item, need), 13f));
            line.Add(Cozy.Grow());
            line.Add(Cozy.Txt($"{have} no estoque", 12f, have >= need ? Cozy.CremeSuave : Cozy.Telha));
            row.Add(line);
        }

        static string RecipeDetails(EntityManager em, int index, RecipeDef recipe)
        {
            string input = ItemCatalog.CountName(recipe.In1, recipe.N1);
            if (recipe.N2 > 0) input += $" + {ItemCatalog.CountName(recipe.In2, recipe.N2)}";
            string text = $"{recipe.Name}\n1 lote: {input} → {ItemCatalog.CountName(recipe.Out, recipe.OutCount)}\nTrabalho base: {recipe.Seconds:0.#} s";
            if (recipe.Station == PartKind.Millstone) text += " · até 3× com energia";
            if (recipe.Knowledge != Knowledge.None && !DeepKnowledge.Has(em, recipe.Knowledge)) text += $"\nPede a {DeepKnowledge.Name(recipe.Knowledge).ToLowerInvariant()}, de uma ruína.";
            else if (!Recipes.ForVillage(em, index)) text += "\nReceita exclusiva de outra origem.";
            return text;
        }

        /// <summary>Who has batches of an order in their queue or in hand.</summary>
        /// <summary>Where an order is made and by whom: the station's kind, each maker with the
        /// bench they will really use (their own or a free one), or who it waits for.</summary>
        public string WorkersOn(Entity order)
        {
            EntityManager em = Em;
            RecipeDef r = Recipes.All[em.GetComponentData<ProductionOrder>(order).Recipe];
            bool station = Recipes.IsStation(r.Station);
            var names = new List<string>();
            bool anyOfTrade = false;
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(QueuedCraft));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                var person = em.GetComponentData<Hearth.Village.Villager>(v);
                anyOfTrade |= person.Profession == r.Profession && !person.Retired && !person.IsTrader;
                bool on = em.HasComponent<CraftBag>(v) && em.GetComponentData<CraftBag>(v).Order == order
                          && em.GetComponentData<VillagerTask>(v).Kind == TaskKind.Craft;
                foreach (QueuedCraft job in em.GetBuffer<QueuedCraft>(v)) on |= job.Order == order;
                if (!on) continue;
                string name = person.Name.ToString();
                if (station)
                {
                    Entity bench = Recipes.StationFor(em, r.Station, person.Id);
                    if (bench == Entity.Null) name += " (sem bancada)";
                    else if (em.GetComponentData<MechanicalPart>(bench).OwnerId == person.Id) name += " (bancada própria)";
                    else name += " (bancada livre)";
                }
                names.Add(name);
            }
            string who = names.Count > 0 ? string.Join(", ", names)
                : anyOfTrade ? "aguarda " + Professions.Name(r.Profession).ToLowerInvariant()
                : "sem " + Professions.Name(r.Profession).ToLowerInvariant();
            return station ? $"{PartCatalog.Name(r.Station)}: {who}" : who;
        }

        void OrdersTab()
        {
            EntityManager em = Em;
            List<Entity> orders = ProductionApi.InOrder(em);
            orders.RemoveAll(e => !InWorkshop(Recipes.All[em.GetComponentData<ProductionOrder>(e).Recipe]));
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
            var list = Cozy.Inset();
            foreach (Entity e in orders)
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                if (o.Finished && o.Automatic) continue;
                if (_ordersTrade.HasValue && Recipes.All[o.Recipe].Profession != _ordersTrade.Value) continue;
                if (_ordersBlocked && (o.Finished || o.Blocked.Length == 0)) continue;
                RecipeDef r = Recipes.All[o.Recipe];
                VisualElement row = Cozy.ListRow(shown++ == 0, 56f);
                row.style.flexWrap = Wrap.Wrap;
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
                text.style.minWidth = 190;
                text.style.marginRight = 8;
                text.Add(Cozy.Heading(r.Name, 16f));
                string state = o.Finished ? "Concluído" : o.Paused ? "Pausado" : o.Blocked.Length > 0
                    ? Capital(o.Blocked.ToString()) : o.Assigned > 0 ? "Em produção" : "Na fila";
                string workers = o.Finished ? "" : WorkersOn(e);
                text.Add(Cozy.Txt($"{state} · {progress}" + (o.Automatic ? " · automático" : "")
                    + (workers.Length > 0 ? $" · {workers}" : ""), 12f, o.Blocked.Length > 0 && !o.Finished ? Cozy.Telha : Cozy.CremeSuave, wrap: true));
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
                Button cancel = Cozy.Button(o.Finished ? "Remover" : "Cancelar", () => { if (Em.Exists(order)) Em.DestroyEntity(order); RenderWindow(); }, Cozy.CreamDark, 12f);
                row.Add(cancel);
                list.Add(row);
            }
            if (shown == 0)
            {
                VisualElement empty = Cozy.ListRow(true);
                empty.Add(Cozy.Txt(_ordersBlocked || _ordersTrade.HasValue ? "Nenhum pedido neste filtro." : "Nenhum pedido na fila.", 13f, Cozy.CremeSuave));
                list.Add(empty);
            }
            Add(list);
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

            var settlements = new Dictionary<int2, Outpost>();
            using (var posts = em.CreateEntityQuery(ComponentType.ReadOnly<Outpost>()))
            using (var data = posts.ToComponentDataArray<Outpost>(Allocator.Temp))
                foreach (Outpost item in data) settlements[Outposts.Region(item)] = item;
            var foundDens = new List<PredatorLair>();
            if (em.HasBuffer<PredatorLair>(colony))
                foreach (PredatorLair den in em.GetBuffer<PredatorLair>(colony))
                    if (den.Found) foundDens.Add(den);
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
                        int2 place = town.Location;
                        cell.RegisterCallback<ClickEvent>(_ =>
                        {
                            int height = TerrainGenerator.SurfaceHeight(place.x, place.y, VoxelWorldBootstrap.TerrainContextOf(Em));
                            Rig?.JumpTo(new Vector3(place.x + 0.5f, height + 1, place.y + 0.5f));
                            CloseWindow();
                        });
                        markerTip = markerTip == null ? $"{town.Name}: {town.Description}." : markerTip + $" {town.Name}: {town.Description}.";
                    }

                    if (settlements.TryGetValue(region, out Outpost post))
                    {
                        bool satellite = Cities.IsCityPlace(em, post.Place); // H3-1
                        int3 site = post.Site;
                        cell.RegisterCallback<ClickEvent>(_ =>
                        {
                            Rig?.JumpTo(new Vector3(site.x + 0.5f, site.y, site.z + 0.5f));
                            CloseWindow();
                        });
                        if (post.Phase == OutpostPhase.Taken)
                        {
                            // H2-4: a marca dos orcs e os dias que faltam para esvaziarem o posto.
                            Entity taken = PostRaids.PostAt(em, site);
                            int left = taken == Entity.Null ? 0 : PostRaids.DaysLeft(em, taken, em.GetComponentData<WorldTime>(colony).Seconds);
                            cell.Add(Cozy.Text($"O{left}", 13f, Cozy.Telha, bold: true));
                            markerTip = (markerTip == null ? "" : markerTip + " ") + $"Posto tomado pelos orcs: esvaziam em {left} {(left == 1 ? "dia" : "dias")}.";
                        }
                        else
                        {
                            cell.Add(Cozy.Text(satellite ? "C" : "P", 13f, Cozy.Creme, bold: true));
                            markerTip = (markerTip == null ? "" : markerTip + " ") + (satellite ? "Cidade." : "Posto avançado.");
                        }
                    }
                    // H4-5 (provisório até o mockup do mapa): o círculo de pedras, achada a floresta, na cor da faixa.
                    if (AncientForests.Has(em) && AncientForests.Of(em).Found && AncientForests.Exists(em)
                        && Regions.Of((int2)math.floor(((float3)AncientForests.Map(em).Forest.Spirit).xz)).Equals(region))
                    {
                        ForestState fs = AncientForests.Of(em);
                        ForestMood mood = AncientForests.MoodOf(fs.Favor);
                        cell.Add(Cozy.Text("F", 13f, !fs.Known ? Cozy.Creme : mood <= ForestMood.Wary ? Cozy.Telha : mood >= ForestMood.Friendly ? Cozy.Broto : Cozy.Mel, bold: true));
                        markerTip = (markerTip == null ? "" : markerTip + " ") + (fs.Known ? $"Floresta ancestral: {AncientForests.MoodName(mood).ToLowerInvariant()}." : "Floresta ancestral.");
                    }
                    foreach (PredatorLair den in foundDens)
                    {
                        if (!Regions.Of(den.At.xz).Equals(region)) continue;
                        bool bear = den.Kind == WildAnimalKind.Bear;
                        cell.Add(Cozy.Text(bear ? "U" : "L", 13f, Cozy.Telha, bold: true));
                        markerTip = (markerTip == null ? "" : markerTip + " ") + (bear ? "Toca de urso." : "Toca de lobos.");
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
            side.Add(Cozy.Text("Clique em um povoado para visitá-lo.", 11f, Cozy.InkSoft));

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
            AddRegionalDiscoveryPanel(side);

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
                button.tooltip = $"Enviar o cartógrafo (e quem estiver marcado para ir) para {bearing}, até {JourneyRules.RegionsBeyond} regiões além do conhecido.";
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
            _tutorial.Add(Cozy.Text($"{step + 1}/{Guides.Steps.Length}  ·  {e.Title}", 13f, Cozy.WoodDark, bold: true));
            Label text = Cozy.Text(e.Text, 12f, Cozy.Ink);
            text.style.whiteSpace = WhiteSpace.Normal;
            if (step != 0) _tutorial.Add(text);
            var actions = Cozy.Row(6);
            string label = step switch { 0 => "Moradores", 1 => "Cortar árvores", 2 => "Marcar campo", 4 => "Abrir mapa", _ => "Construir" };
            actions.Add(Cozy.Button(label, () =>
            {
                if (step == 0) OpenWindow("moradores", "Lista");
                else if (step == 3) OpenSubmenu("construir");
                else if (step == 4) OpenWindow("cidade", "Mapa");
                else UseTool(step == 1 ? Tool.Chop : Tool.Field);
            }, Cozy.Honey, 12f));
            Button away = Cozy.Button("Dispensar", () =>
            {
                GuideState s = Guides.Of(Em);
                s.TutorialDismissed = true;
                Guides.Set(Em, s);
                _tutorialShown = -2;
            }, Cozy.CreamDark, 11f);
            away.style.alignSelf = Align.FlexEnd;
            away.style.marginTop = 4;
            actions.Add(away);
            _tutorial.Add(actions);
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
            RefreshStuck();
            RefreshTutorial();
            RefreshEncounter();
            RefreshUnitFrame();
            RefreshImmigrant();
            ToolController tools = ToolController.Instance;
            if (tools != null)
            {
                _hint.text = tools.Message;
                _hint.style.display = string.IsNullOrEmpty(tools.Message) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            foreach (var pair in _barButtons)
            {
                bool active = pair.Key switch
                {
                    "cidade" => WindowOpen && _windowKind == "cidade" && _windowTab != "Vizinhos" && _windowTab != "Diário",
                    "vizinhos" => WindowOpen && _windowKind == "cidade" && _windowTab == "Vizinhos",
                    "diario" => WindowOpen && _windowKind == "cidade" && _windowTab == "Diário",
                    "moradores" => WindowOpen && (_windowKind == "moradores" || _windowKind == "ficha"),
                    "oficios" => _submenuKind == "oficios" || WindowOpen && _windowKind == "oficina",
                    "construir" => _submenuKind == "construir" || tools != null && (tools.Current == Tool.House || tools.Current == Tool.Ladder),
                    "colocar" => _submenuKind == "colocar" || tools != null && tools.Current == Tool.Place,
                    "colher" => _submenuKind == "colher" || tools != null && (tools.Current == Tool.Chop || tools.Current == Tool.Forage || tools.Current == Tool.Mine),
                    "zonas" => _submenuKind == "zonas" || tools != null && (tools.Current == Tool.Stockpile || tools.Current == Tool.Field || tools.Current == Tool.Pasture || tools.Current == Tool.Coop),
                    "defesa" => _submenuKind == "defesa" || WindowOpen && _windowKind == "acampamento" || tools != null && (tools.Current == Tool.Rally || tools.Current == Tool.Lookout),
                    _ => false,
                };
                Cozy.SetBarActive(pair.Value, active);
            }
            // Windows rebuild less often than the frame, so clicks land on what was drawn.
            _windowAge += 1;
            // (Not while something is typed in it: the box would be made anew and lose the keyboard.)
            if (_windowAge >= 3 && !Cozy.Typing && !_treeHeld)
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
            // The stock of the settlement the camera looks at (BASE-3).
            Entity watched = Settlements.Watched(em);
            ColonyStock stock = Settlements.Stock(em, watched);
            float scale = em.GetComponentData<ColonyClock>(colony).TimeScale;
            Weather weather = WeatherSystem.Of(em);
            WeatherKind kind = weather.Kind;
            RefreshWorldEventLine(); // H4-7
            string sky = WeatherIcon(kind, time.IsNight);
            if (_clockGlyphShown != sky)
            {
                _clockGlyphShown = sky;
                _clockGlyph.Clear();
                _clockGlyph.Add(Cozy.Icon(sky, Cozy.Mel, 24f));
            }
            {
                float h = time.Hour;
                int hh = (int)h, mm = (int)((h - hh) * 60f) / 10 * 10;
                _clock.text = $"{hh:00}:{mm:00}";
            }
            _clockDay.text = $"{WorldTime.SeasonName(time.Season)} · dia {time.Day}";
            _clock.tooltip = $"{WorldTime.SeasonName(time.Season)}, dia {time.DayOfSeason} de {WorldTime.DaysPerSeason}; agora: {WeatherSystem.Name(kind)}."
                             + (time.Season == Season.Winter ? " No inverno nada cresce nem se planta." : "")
                             + (weather.Drought ? $" Seca: lavoura sem água a {Mathf.RoundToInt(WeatherSystem.DroughtGrowth * 100f)}%, rios a {Mathf.RoundToInt(WeatherRules.SpringFactor(weather.Dryness) * 100f)}%." : "");
            _forecastTimer -= Time.unscaledDeltaTime;
            if (_forecastTimer <= 0f)
            {
                _forecastTimer = 1f;
                WeatherSystem.Forecast(weather, time.Seconds, _forecastDays);
                int droughtOn = WeatherSystem.ForecastDryness(weather, time.Seconds, _forecastDryness);
                // H4-7: a previsão mostra 1 dia além de hoje; com o astrolábio, 3.
                int ahead = Mathf.Clamp(WorldEvents.ForecastDays(Em), 1, _forecastDays.Length - 1);
                string days = ahead + ":" + string.Join("|", _forecastDays);
                if (_forecastShown != days)
                {
                    _forecastShown = days;
                    _forecastIcons.Clear();
                    for (int d = 0; d <= ahead; d++)
                    {
                        VisualElement icon = Cozy.Icon(WeatherIcon(_forecastDays[d]), Cozy.Mel, 20f);
                        if (d > 0) icon.style.marginLeft = 8;
                        _forecastIcons.Add(icon);
                    }
                }
                _dryness.text = Mathf.RoundToInt(weather.Dryness).ToString();
                string[] dayNames = { "hoje", "amanhã", "depois", "em 3 dias" };
                var forecastText = new System.Text.StringBuilder("Previsão:");
                for (int d = 0; d <= ahead; d++) forecastText.Append(d == 0 ? " " : ", ").Append(dayNames[d]).Append(' ').Append(WeatherSystem.Name(_forecastDays[d]));
                var drynessText = new System.Text.StringBuilder();
                for (int d = 0; d < Mathf.Min(ahead, _forecastDryness.Length); d++) drynessText.Append(d == 0 ? "" : ", ").Append(Mathf.RoundToInt(_forecastDryness[d]));
                _forecast.tooltip = forecastText + "."
                    + $"\nSecura {Mathf.RoundToInt(weather.Dryness)} → {drynessText} (seca a partir de {Mathf.RoundToInt(WeatherRules.DroughtFrom)})."
                    + (droughtOn >= 0 && droughtOn <= ahead ? $" Seca prevista {dayNames[droughtOn]}." : "");
            }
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
            foreach ((Item item, Label count) in _trackerRows) count.text = stock.Get(item).ToString();
            if (_villageName != null) _villageName.text = watched != colony ? Settlements.Name(em, watched)
                : VillageName.Of(Em) is string vn && vn.Length > 0 ? vn : "Vila sem nome";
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
            if (villager.IsTrader && DiplomacyUnitFrame(v, info)) { _unitFrame.Add(info); return; } // H3-2: gente de uma vila vizinha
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
            follow.tooltip = "Acompanhar o morador. Use WASD para parar.";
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
            var text = Cozy.Text($"Pedido para morar na vila · {hours} h para decidir", 13f, Cozy.WoodDark, bold: true);
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.flexShrink = 1;
            head.Add(text);
            _immigrant.Add(head);
            if (p.FromTown.Length > 0)
                _immigrant.Add(Cozy.Text($"Origem · {p.FromTown}", 12f, Cozy.WoodDark));
            uint look = p.Look != 0 ? p.Look : (uint)(p.Until * 7919);
            _immigrant.Add(CandidateCard(p.Name.ToString(), look, p.Trait, 56f));
            if (_immigrantSheet) _immigrant.Add(AttributesGrid(VillagerStats.FromLook(look)));
            var row = Cozy.Row(4);
            row.style.marginTop = 4;
            row.Add(Cozy.Button("Receber", () => { if (Trade.AcceptImmigrant(Em)) _immigrantSheet = false; _refresh = 0f; }, Cozy.Sage, 13f));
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
            if (KeyBindings.Pressed(GameAction.OutpostCamera)) CycleOutpostCamera();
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
