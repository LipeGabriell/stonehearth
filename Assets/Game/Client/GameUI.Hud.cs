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
            clock.tooltip = "Clique para o menu (Esc)";
            clock.RegisterCallback<ClickEvent>(_ => TogglePause());
            column.Add(clock);

            var stats = Cozy.Panel(Cozy.Row(0), 6f);
            stats.style.marginTop = 6;
            _people = StatSlot(stats, "icons/people", Cozy.Wood, "Moradores");
            _mood = StatSlot(stats, "icons/heart", Cozy.Berry, "Ânimo médio");
            _food = StatSlot(stats, "icons/apple", Cozy.Terracotta, "Comida no estoque");
            _coins = StatSlot(stats, "icons/coins", Cozy.Honey, "Moedas");
            column.Add(stats);
            _hud.Add(column);

            var title = Cozy.Panel(Cozy.Row(4), 6f);
            title.style.position = Position.Absolute;
            title.style.top = 10;
            title.style.left = 10;
            title.Add(Cozy.Icon("icons/house", Cozy.Terracotta, 22f));
            var name = Cozy.Text("Aconchego", 18f, Cozy.WoodDark, bold: true);
            name.style.marginLeft = 4;
            title.Add(name);
            _hud.Add(title);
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
            public string Id, Label, Icon, Key;
            public bool ItemIcon;
            public Command(string id, string label, string icon, string key, bool item = false)
            {
                Id = id; Label = label; Icon = icon; Key = key; ItemIcon = item;
            }
        }

        static readonly Command[] Commands =
        {
            new Command("cidade", "Cidade", "icons/flag", "I"),
            new Command("moradores", "Moradores", "icons/people", "C"),
            new Command("construir", "Construir", "icons/house", "B"),
            new Command("colocar", "Colocar", "items/chair", "P", true),
            new Command("colher", "Colher", "icons/lumber", "H"),
            new Command("zonas", "Zonas", "icons/farm", "Z"),
            new Command("oficios", "Ofícios", "items/hammer", "K", true),
            new Command("vizinhos", "Vizinhos", "icons/church", "T"),
            new Command("diario", "Diário", "icons/book", "J"),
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

            _hint = Cozy.Text("", 14f, Cozy.Paper, bold: true);
            _hint.style.marginBottom = 4;
            _hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            _hint.style.textShadow = new TextShadow { offset = new Vector2(1, 1), blurRadius = 2, color = new Color(0, 0, 0, 0.6f) };
            _hint.pickingMode = PickingMode.Ignore;
            bottom.Add(_hint);

            _submenu = Cozy.Panel(Cozy.Row(0), 6f);
            _submenu.style.display = DisplayStyle.None;
            _submenu.style.flexWrap = Wrap.Wrap;
            _submenu.style.justifyContent = Justify.Center;
            _submenu.style.maxWidth = 760;
            _submenu.style.marginBottom = 6;
            bottom.Add(_submenu);

            var bar = Cozy.Panel(Cozy.Row(0), 5f);
            foreach (Command c in Commands)
            {
                Command command = c;
                var button = new Button(() => OnCommand(command.Id));
                Cozy.StyleButton(button, Cozy.Cream, 10f);
                button.text = "";
                button.style.width = 62;
                button.style.height = 56;
                button.style.flexDirection = FlexDirection.Column;
                button.style.alignItems = Align.Center;
                button.style.justifyContent = Justify.Center;
                button.style.paddingLeft = button.style.paddingRight = 0;
                button.style.marginLeft = button.style.marginRight = 2;
                VisualElement icon = Cozy.Icon(command.Icon, command.ItemIcon ? Color.white : Cozy.WoodDark, 26f);
                icon.style.marginRight = 0;
                icon.pickingMode = PickingMode.Ignore;
                button.Add(icon);
                Label caption = Cozy.Text(command.Label, 10f, Cozy.Ink, bold: true);
                caption.pickingMode = PickingMode.Ignore;
                button.Add(caption);
                button.tooltip = $"{command.Label} ({command.Key})";
                _barButtons[command.Id] = button;
                bar.Add(button);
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
                    ToggleSubmenu(id);
                    break;
                case "cidade": ToggleWindow("cidade", "Geral"); break;
                case "moradores": ToggleWindow("moradores"); break;
                case "oficios": ToggleWindow("oficina", "Receitas"); break;
                case "vizinhos": ToggleWindow("cidade", "Vizinhos"); break;
                case "diario": ToggleWindow("cidade", "Diário"); break;
            }
            _refresh = 0f;
        }

        void ToggleSubmenu(string kind)
        {
            if (_submenuKind == kind && _submenu.style.display == DisplayStyle.Flex)
            {
                CloseSubmenu();
                return;
            }
            _submenuKind = kind;
            _submenu.Clear();
            _submenu.style.display = DisplayStyle.Flex;
            switch (kind)
            {
                case "construir":
                    string[] names = { "Casinha 7×6", "Casa 9×7", "Casarão 12×9" };
                    for (int i = 0; i < names.Length; i++)
                    {
                        int size = i;
                        AddSubButton(names[i], "icons/house", false, "", () =>
                        {
                            ToolController.Instance.HouseSize = size;
                            UseTool(Tool.House);
                        });
                    }
                    AddSubButton("Escada", "icons/tower", false, "L", () => UseTool(Tool.Ladder));
                    break;
                case "colher":
                    AddSubButton("Cortar árvores", "icons/lumber", false, "H", () => UseTool(Tool.Chop));
                    AddSubButton("Colher frutinhas", "icons/apple", false, "", () => UseTool(Tool.Forage));
                    AddSubButton("Escavar", "icons/ore", false, "M", () => UseTool(Tool.Mine));
                    break;
                case "zonas":
                    AddSubButton("Estoque", "icons/pouch", false, "O", () => UseTool(Tool.Stockpile));
                    AddSubButton("Campo de trigo", "icons/wheat", false, "F", () => UseTool(Tool.Field));
                    break;
                default: // colocar
                    AddGroup("Oficinas", new[] { PartKind.Workbench, PartKind.Oven, PartKind.Sawmill, PartKind.Millstone });
                    AddGroup("Móveis", new[] { PartKind.Bed, PartKind.Table, PartKind.Chair });
                    AddGroup("Engenharia", new[] { PartKind.WaterWheel, PartKind.Shaft, PartKind.VerticalShaft, PartKind.Gearbox, PartKind.HandCrank });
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
                string price = $"{cost.Need1} {ItemCatalog.Name(cost.Cost1).ToLowerInvariant()}" + (cost.Need2 > 0 ? $" + {cost.Need2} {ItemCatalog.Name(cost.Cost2).ToLowerInvariant()}" : "");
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
            _submenu.Add(group);
        }

        void AddSubButton(string label, string icon, bool item, string key, System.Action action)
        {
            Button b = Cozy.IconButton(label, Cozy.Icon(icon, item ? Color.white : Cozy.WoodDark, 18f), action, 13f);
            if (key.Length > 0) b.tooltip = $"{label} ({key})";
            _submenu.Add(b);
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
            layers.Add(Cozy.Icon("icons/ore", Cozy.WoodDark, 18f));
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
            string[] labels = { "Pausa", "1×", "2×", "4×" };
            float[] scales = { 0f, 1f, 2f, 4f };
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
            _immigrant = Cozy.Panel(Cozy.Column(), 10f);
            _immigrant.style.display = DisplayStyle.None;
            _immigrant.style.marginBottom = 6;
            _bulletins.Add(_immigrant);
            _hud.Add(_bulletins);
        }

        /// <summary>The window frame: title, tabs, a close button and a scrolling body.</summary>
        void BuildWindow()
        {
            _window = Cozy.Panel(Cozy.Column(), 14f);
            _window.style.position = Position.Absolute;
            _window.style.top = 60;
            _window.style.left = Length.Percent(50);
            _window.style.translate = new Translate(Length.Percent(-50), 0);
            _window.style.maxHeight = 680;
            _window.style.display = DisplayStyle.None;

            var header = Cozy.Row(0);
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.marginBottom = 6;
            _windowTitle = Cozy.Text("", 22f, Cozy.WoodDark, bold: true);
            header.Add(_windowTitle);
            Button close = Cozy.Button("×", () => CloseWindow(), Cozy.CreamDark, 16f);
            close.tooltip = "Fechar (Esc)";
            header.Add(close);
            _window.Add(header);
            _windowTabs = Cozy.Row(2);
            _windowTabs.style.marginBottom = 6;
            _window.Add(_windowTabs);
            _windowBody = new ScrollView(ScrollViewMode.Vertical);
            _windowBody.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _windowBody.style.maxHeight = 580;
            _window.Add(_windowBody);
            _hud.Add(_window);
        }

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
            else if (changed) _windowTab = kind switch { "cidade" => "Geral", "oficina" => "Receitas", _ => "" };
            _window.style.display = DisplayStyle.Flex;
            _window.style.width = kind switch { "moradores" => 860, "oficina" => 820, "ficha" => 700, "caixa" => 420, _ => 680 };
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
                case "oficina":
                    _windowTitle.text = "Ofícios";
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
                    Tabs(new[] { "Geral", "Estoque", "Metas", "Diário", "Vizinhos" });
                    switch (_windowTab)
                    {
                        case "Estoque": StockTab(); break;
                        case "Metas": GoalsTab(); break;
                        case "Diário": DiaryTab(); break;
                        case "Vizinhos": TownsTab(); break;
                        default: OverviewTab(); break;
                    }
                    break;
            }
            // Layout runs after this, so restore the scroll once the new content is measured.
            _windowBody.schedule.Execute(() => _windowBody.scrollOffset = scroll);
        }

        void Tabs(string[] names)
        {
            foreach (string name in names)
            {
                string key = name.Contains(" (") ? name.Substring(0, name.IndexOf(" (")) : name;
                Button b = Cozy.Button(name, () => { _windowTab = key; RenderWindow(); }, null, 13f);
                Cozy.SetActive(b, _windowTab == key);
                _windowTabs.Add(b);
            }
        }

        void Add(VisualElement e) => _windowBody.Add(e);

        static VisualElement Gap(float height)
        {
            var e = new VisualElement();
            e.style.height = height;
            return e;
        }

        // ------------------------------------------------------------------ citizens

        void CitizensWindow()
        {
            EntityManager em = Em;
            var head = Cozy.Row(0);
            head.style.marginBottom = 4;
            foreach ((string label, float width) in new[] { ("", 54f), ("Nome", 160f), ("Ofício", 140f), ("Fazendo agora", 170f), ("Ânimo", 90f), ("Trabalhos gerais", 170f) })
            {
                Label l = Cozy.Text(label, 12f, Cozy.InkSoft, bold: true);
                l.style.width = width;
                head.Add(l);
            }
            Add(head);
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerStatus));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                if (villager.IsTrader) continue;
                Entity who = v;
                var row = Cozy.Row(0);
                row.style.paddingTop = row.style.paddingBottom = 4;
                row.style.paddingLeft = 4;
                Cozy.Border(row, v == ColonyRenderSystem.Selected ? Cozy.Honey : Cozy.CreamDark, v == ColonyRenderSystem.Selected ? 2f : 1f, 8f);
                row.style.marginBottom = 4;
                row.style.backgroundColor = v == ColonyRenderSystem.Selected ? Cozy.Paper : new Color(0, 0, 0, 0);

                VisualElement face = Portraits.Element(villager.Look, villager.Profession, 44f);
                face.style.marginRight = 10;
                row.Add(face);
                var name = Cozy.Column();
                name.style.width = 160;
                name.Add(Cozy.Text(villager.Name.ToString(), 15f, Cozy.Ink, bold: true));
                name.Add(Cozy.Text(Traits.Name(villager.Trait), 11f, Cozy.SageDark));
                row.Add(name);
                var job = Cozy.Row(0);
                job.style.width = 140;
                job.Add(Cozy.ProfessionIcon(villager.Profession, 18f));
                var jobText = Cozy.Column();
                jobText.Add(Cozy.Text(Professions.Name(villager.Profession), 13f));
                jobText.Add(Cozy.Text(Professions.LevelName(villager.Experience), 10f, Cozy.InkSoft));
                job.Add(jobText);
                row.Add(job);
                Label status = Cozy.Text(em.GetComponentData<VillagerStatus>(v).Text.ToString(), 12f, Cozy.InkSoft);
                status.style.width = 170;
                status.style.whiteSpace = WhiteSpace.Normal;
                row.Add(status);
                VisualElement mood = Cozy.Bar(Cozy.Berry, 76f);
                Cozy.Fill(mood, em.GetComponentData<VillagerNeeds>(v).Mood);
                mood.style.marginRight = 14;
                row.Add(mood);
                Button build = Cozy.Button("Construir", () => TogglePermission(who, build: true), null, 11f);
                Button haul = Cozy.Button("Carregar", () => TogglePermission(who, build: false), null, 11f);
                Cozy.SetActive(build, villager.CanBuild, Cozy.Sage);
                Cozy.SetActive(haul, villager.CanHaul, Cozy.Sage);
                row.Add(build);
                row.Add(haul);
                Button sheet = Cozy.Button("Ficha", () => OpenSheet(who), Cozy.Honey, 12f);
                sheet.style.marginLeft = 8;
                row.Add(sheet);
                // Clicking the face or name selects them and looks at them.
                face.RegisterCallback<ClickEvent>(_ => Focus(who));
                name.RegisterCallback<ClickEvent>(_ => Focus(who));
                Add(row);
            }
            Add(Cozy.Text("Clique no rosto para ver o aldeão no mundo. Construir e Carregar dizem que trabalhos gerais cada um aceita.", 11f, Cozy.InkSoft));
        }

        void TogglePermission(Entity v, bool build)
        {
            if (!Em.Exists(v)) return;
            Hearth.Village.Villager villager = Em.GetComponentData<Hearth.Village.Villager>(v);
            if (build) villager.CanBuild = !villager.CanBuild;
            else villager.CanHaul = !villager.CanHaul;
            Em.SetComponentData(v, villager);
            RenderWindow();
            _refresh = 0f;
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
            OpenWindow("ficha");
        }

        // ------------------------------------------------------------------ character sheet

        void FichaWindow()
        {
            EntityManager em = Em;
            Entity v = ColonyRenderSystem.Selected;
            if (v == Entity.Null || !em.Exists(v) || !em.HasComponent<Hearth.Village.Villager>(v))
            {
                _windowTitle.text = "Ficha";
                Add(Cozy.Text("Escolha um aldeão.", 13f, Cozy.InkSoft));
                return;
            }
            Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            _windowTitle.text = villager.Name.ToString();

            var columns = Cozy.Row(0);
            columns.style.alignItems = Align.FlexStart;

            // Left: who they are.
            var left = Cozy.Column();
            left.style.width = 310;
            left.style.flexShrink = 0;
            left.style.marginRight = 18;
            var who = Cozy.Row(0);
            who.style.alignItems = Align.FlexStart;
            VisualElement bust = Portraits.Element(villager.Look, villager.Profession, 96f, villager.IsTrader);
            bust.style.marginRight = 10;
            who.Add(bust);
            var id = Cozy.Column();
            id.style.flexShrink = 1;
            id.style.flexGrow = 1;
            if (villager.IsTrader)
            {
                id.Add(Cozy.Text("Comerciante de passagem", 14f, Cozy.Ink, bold: true));
                id.Add(Cozy.Text("Negocie pela aba Vizinhos da cidade.", 12f, Cozy.InkSoft));
                who.Add(id);
                left.Add(who);
                columns.Add(left);
                Add(columns);
                return;
            }
            var job = Cozy.Row(0);
            job.Add(Cozy.ProfessionIcon(villager.Profession, 18f));
            job.Add(Cozy.Text(Professions.Name(villager.Profession), 15f, Cozy.Ink, bold: true));
            id.Add(job);
            id.Add(Cozy.Text(Capital(Professions.LevelName(villager.Experience)), 12f, Cozy.InkSoft));
            int level = Professions.Level(villager.Experience);
            int next = level == 0 ? 20 : level == 1 ? 60 : 0;
            if (next > 0)
            {
                VisualElement xp = Cozy.Bar(Cozy.Sky, 180f);
                xp.style.marginTop = 4;
                Cozy.Fill(xp, villager.Experience / (float)next);
                xp.tooltip = $"Experiência {villager.Experience}/{next}";
                id.Add(xp);
            }
            else id.Add(Cozy.Text($"Experiência {villager.Experience} (o máximo)", 11f, Cozy.InkSoft));
            var trait = Cozy.Text($"{Traits.Name(villager.Trait)}: {Traits.Description(villager.Trait)}", 12f, Cozy.SageDark, bold: true);
            trait.style.whiteSpace = WhiteSpace.Normal;
            trait.style.marginTop = 4;
            id.Add(trait);
            who.Add(id);
            left.Add(who);

            var chips = Cozy.Row(0);
            chips.style.marginTop = 10;
            for (int s = 0; s < VillagerStats.Count; s++) chips.Add(Portraits.StatChip(s, villager.Stats[s], 18f));
            left.Add(chips);
            left.Add(AttributesGrid(villager.Stats));
            Profession best = villager.Stats.BestProfession();
            left.Add(Cozy.Text("Leva jeito para " + Professions.Name(best).ToLowerInvariant(), 12f, Cozy.InkSoft));
            columns.Add(left);

            // Right: how they are, and their job.
            var right = Cozy.Column();
            right.style.flexGrow = 1;
            right.style.flexShrink = 1;
            right.Add(Need($"Vida {Mathf.RoundToInt(needs.Health * villager.Stats.MaxHealth)}/{villager.Stats.MaxHealth}", needs.Health, Cozy.Terracotta));
            right.Add(Need("Fome", needs.Food, Cozy.Honey));
            right.Add(Need("Energia", needs.Energy, Cozy.Sky));
            right.Add(Need("Ânimo", needs.Mood, Cozy.Berry));
            right.Add(Cozy.Text("Agora: " + em.GetComponentData<VillagerStatus>(v).Text, 13f));
            Carrying carrying = em.GetComponentData<Carrying>(v);
            if (carrying.Count > 0) right.Add(Cozy.Text($"Carregando {carrying.Count} {ItemCatalog.Name(carrying.Item).ToLowerInvariant()}", 12f, Cozy.InkSoft));
            var thoughts = new List<string>();
            if (needs.BedComfort > 0f) thoughts.Add("dormiu numa cama");
            if (needs.TableComfort > 0f) thoughts.Add("comeu à mesa");
            if (needs.Food < 0.25f) thoughts.Add("está com fome");
            if (needs.Energy < 0.25f) thoughts.Add("está cansado");
            if (needs.Health < VillagerRules.WeakBelow) thoughts.Add("está fraco, precisa comer e dormir");
            if (villager.Profession != Profession.Worker) thoughts.Add("gosta do seu ofício");
            if (thoughts.Count > 0)
            {
                var t = Cozy.Text("Pensamentos: " + string.Join(", ", thoughts), 12f, Cozy.InkSoft);
                t.style.whiteSpace = WhiteSpace.Normal;
                right.Add(t);
            }
            DynamicBuffer<QueuedCraft> queue = em.GetBuffer<QueuedCraft>(v);
            if (queue.Length > 0)
            {
                var names = new List<string>();
                for (int i = 0; i < queue.Length; i++) names.Add(Recipes.All[queue[i].Recipe].Name);
                var q = Cozy.Text($"Fila ({queue.Length}/{VillagerRules.QueueLimit}): " + string.Join(" → ", names), 12f);
                q.style.whiteSpace = WhiteSpace.Normal;
                right.Add(q);
            }

            right.Add(Gap(8));
            right.Add(Cozy.Text("Trocar de ofício", 15f, Cozy.WoodDark, bold: true));
            var jobs = Cozy.Row(0);
            jobs.style.flexWrap = Wrap.Wrap;
            ColonyStock stock = em.GetComponentData<ColonyStock>(Colony.Ensure(em));
            ProfessionRequest request = em.GetComponentData<ProfessionRequest>(v);
            for (int p = 0; p < Professions.Count; p++)
            {
                var prof = (Profession)p;
                bool hasTool = !Professions.Tool(prof, out Item tool) || stock.Get(tool) > 0 || villager.Profession == prof;
                Entity e = v;
                Button b = Cozy.IconButton(Professions.Name(prof), Cozy.ProfessionIcon(prof, 16f), () =>
                {
                    Em.SetComponentData(e, new ProfessionRequest { Wanted = prof, Pending = true });
                    RenderWindow();
                }, 12f);
                b.tooltip = hasTool ? $"Aptidão: {villager.Stats.Aptitude(prof):0}" : "precisa de " + ItemCatalog.Name(tool).ToLowerInvariant() + " no estoque";
                Cozy.SetActive(b, villager.Profession == prof || (request.Pending && request.Wanted == prof),
                    villager.Profession == prof ? Cozy.Sage : Cozy.Honey);
                b.SetEnabled(hasTool || villager.Profession == prof);
                jobs.Add(b);
            }
            right.Add(jobs);
            right.Add(Cozy.Text("Ofícios apagados precisam da ferramenta no estoque.", 11f, Cozy.InkSoft));
            var perms = Cozy.Row(2);
            perms.style.marginTop = 6;
            perms.Add(Cozy.Text("Trabalhos gerais:", 12f));
            Entity self = v;
            Button build = Cozy.Button("Construir", () => TogglePermission(self, build: true), null, 12f);
            Button haul = Cozy.Button("Carregar", () => TogglePermission(self, build: false), null, 12f);
            Cozy.SetActive(build, villager.CanBuild, Cozy.Sage);
            Cozy.SetActive(haul, villager.CanHaul, Cozy.Sage);
            perms.Add(build);
            perms.Add(haul);
            right.Add(perms);
            columns.Add(right);
            Add(columns);
        }

        static VisualElement Need(string name, float value, Color color)
        {
            var row = Cozy.Row(2);
            var label = Cozy.Text(name, 13f);
            label.style.width = 88;
            row.Add(label);
            VisualElement bar = Cozy.Bar(color, 200f);
            Cozy.Fill(bar, value);
            row.Add(bar);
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
            var groups = new List<Profession>();
            foreach (RecipeDef r in Recipes.All) if (!groups.Contains(r.Profession)) groups.Add(r.Profession);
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
                    int index = i;
                    var tile = new VisualElement();
                    tile.style.width = tile.style.height = 52;
                    tile.style.marginRight = tile.style.marginBottom = 4;
                    tile.style.alignItems = Align.Center;
                    tile.style.justifyContent = Justify.Center;
                    tile.style.backgroundColor = _orderRecipe == i ? Cozy.Hex(0xF3DFA8) : Cozy.Paper;
                    Cozy.Border(tile, _orderRecipe == i ? Cozy.Honey : Cozy.Wood, _orderRecipe == i ? 3f : 2f, 8f);
                    VisualElement icon = Cozy.ItemIcon(Recipes.All[i].Out, 34f);
                    icon.pickingMode = PickingMode.Ignore;
                    tile.Add(icon);
                    if (!crafters.Contains(group)) tile.style.opacity = 0.5f;
                    tile.tooltip = Recipes.All[i].Name;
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
            card.Add(Cozy.Text($"faz {def.OutCount} · {Professions.Name(def.Profession).ToLowerInvariant()} na {PartCatalog.Name(def.Station)}", 12f, Cozy.InkSoft));
            card.Add(Gap(8));
            card.Add(Cozy.Text("Ingredientes", 13f, Cozy.Ink, bold: true));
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
            var amount = Cozy.Row(2);
            amount.style.marginTop = 6;
            amount.Add(Cozy.Button("−", () => { _orderAmount = Mathf.Max(1, _orderAmount - 1); RenderWindow(); }));
            Label n = Cozy.Text(_orderAmount.ToString(), 20f, Cozy.Ink, bold: true);
            n.style.width = 40;
            n.style.unityTextAlign = TextAnchor.MiddleCenter;
            amount.Add(n);
            amount.Add(Cozy.Button("+", () => { _orderAmount = Mathf.Min(99, _orderAmount + 1); RenderWindow(); }));
            string what = _orderMode switch
            {
                OrderMode.Once => "agora",
                OrderMode.KeepStock => "no estoque",
                _ => "de cada vez",
            };
            amount.Add(Cozy.Text(what, 13f, Cozy.InkSoft));
            card.Add(amount);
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
            if (!crafters.Contains(def.Profession))
                card.Add(Cozy.Text($"Promova alguém a {Professions.Name(def.Profession).ToLowerInvariant()} para fazer isto.", 11f, Cozy.Terracotta));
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
            cell.Add(Cozy.Text($"{need} {ItemCatalog.Name(item).ToLowerInvariant()}", 13f, Cozy.Ink, bold: true));
            cell.Add(Cozy.Text($"tem {have}", 11f, have >= need ? Cozy.SageDark : Cozy.Terracotta));
            row.Add(cell);
        }

        void OrdersTab()
        {
            EntityManager em = Em;
            using var q = em.CreateEntityQuery(typeof(ProductionOrder));
            using var orders = q.ToEntityArray(Allocator.Temp);
            int shown = 0;
            foreach (Entity e in orders)
            {
                ProductionOrder o = em.GetComponentData<ProductionOrder>(e);
                if (o.Finished && o.Automatic) continue;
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
                text.Add(Cozy.Text(state, 12f, o.Blocked.Length > 0 && !o.Finished ? Cozy.Terracotta : Cozy.InkSoft));
                row.Add(text);
                Entity order = e;
                Button cancel = Cozy.Button("Cancelar", () => { if (Em.Exists(order)) Em.DestroyEntity(order); RenderWindow(); }, Cozy.CreamDark, 12f);
                row.Add(cancel);
                Add(row);
            }
            if (shown == 0) Add(Cozy.Text("Nenhum pedido. Escolha uma receita na aba Receitas.", 13f, Cozy.InkSoft));
        }

        // ------------------------------------------------------------------ town

        void OverviewTab()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            ColonyStock stock = em.GetComponentData<ColonyStock>(colony);
            CountPeople(out int people, out float mood);
            var numbers = Cozy.Row(0);
            numbers.style.marginBottom = 10;
            numbers.Add(BigNumber("icons/people", Cozy.Wood, people.ToString(), "moradores"));
            numbers.Add(BigNumber("icons/heart", Cozy.Berry, $"{mood:P0}", "ânimo médio"));
            numbers.Add(BigNumber("icons/apple", Cozy.Terracotta, (stock.Get(Item.Bread) + stock.Get(Item.Berries)).ToString(), "comida"));
            numbers.Add(BigNumber("icons/coins", Cozy.Honey, em.GetComponentData<Treasury>(colony).Coins.ToString(), "moedas"));
            Add(numbers);

            Add(Cozy.Text("Obras", 15f, Cozy.WoodDark, bold: true));
            using var sq = em.CreateEntityQuery(typeof(ConstructionSite));
            using var sites = sq.ToComponentDataArray<ConstructionSite>(Allocator.Temp);
            if (sites.Length == 0) Add(Cozy.Text("Nenhuma obra. Use Construir (B) para planejar uma casa.", 12f, Cozy.InkSoft));
            for (int i = 0; i < sites.Length; i++)
            {
                var row = Cozy.Row(4);
                row.Add(Cozy.Text($"{(sites[i].Mining ? "Escavação" : "Obra")} {i + 1}", 13f, Cozy.Ink, bold: true));
                VisualElement bar = Cozy.Bar(Cozy.Sage, 160f);
                Cozy.Fill(bar, sites[i].Total > 0 ? 1f - sites[i].Remaining / (float)sites[i].Total : 1f);
                row.Add(bar);
                row.Add(Cozy.Text(sites[i].Describe(), 12f, sites[i].Status == SiteStatus.Blocked ? Cozy.Terracotta : Cozy.InkSoft));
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
                if (n <= 0) continue;
                any = true;
                var tile = Cozy.Column();
                tile.style.width = 96;
                tile.style.height = 86;
                tile.style.alignItems = Align.Center;
                tile.style.justifyContent = Justify.Center;
                tile.style.marginRight = tile.style.marginBottom = 6;
                tile.style.backgroundColor = Cozy.Paper;
                Cozy.Border(tile, Cozy.Wood, 2f, 8f);
                tile.Add(Cozy.ItemIcon(item, 34f));
                tile.Add(Cozy.Text(n.ToString(), 15f, Cozy.Ink, bold: true));
                tile.Add(Cozy.Text(ItemCatalog.Name(item), 11f, Cozy.InkSoft));
                grid.Add(tile);
            }
            Add(grid);
            if (!any) Add(Cozy.Text("Vazio. Marque um estoque (Zonas › Estoque) e os aldeões guardam o que encontram.", 12f, Cozy.InkSoft));
        }

        void GoalsTab()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            ColonyMilestones reached = em.HasComponent<ColonyMilestones>(colony) ? em.GetComponentData<ColonyMilestones>(colony) : default;
            int done = 0;
            for (int g = 0; g < Milestones.All.Length; g++) if (reached.Has(g)) done++;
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
                text.Add(Cozy.Text(goal.Name + $"  (+{goal.Reward} moedas)", 14f, ok ? Cozy.SageDark : Cozy.Ink, bold: true));
                text.Add(Cozy.Text(ok ? "cumprida" : goal.Hint, 12f, Cozy.InkSoft));
                row.Add(text);
                Add(row);
            }
        }

        void DiaryTab()
        {
            DynamicBuffer<ColonyMessage> log = Em.GetBuffer<ColonyMessage>(Colony.Ensure(Em));
            if (log.Length == 0) Add(Cozy.Text("Nada ainda.", 12f, Cozy.InkSoft));
            for (int i = log.Length - 1; i >= 0; i--)
            {
                var time = new WorldTime { Seconds = log[i].Time };
                var row = Cozy.Row(6);
                row.style.marginBottom = 3;
                Label when = Cozy.Text(time.ToString(), 11f, Cozy.InkSoft);
                when.style.width = 110;
                row.Add(when);
                var text = Cozy.Text(log[i].Text.ToString(), 13f);
                text.style.whiteSpace = WhiteSpace.Normal;
                text.style.flexShrink = 1;
                row.Add(text);
                Add(row);
            }
        }

        void TownsTab()
        {
            EntityManager em = Em;
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            if (towns.Length == 0) Add(Cozy.Text("Ainda não se sabe de vizinhos.", 12f, Cozy.InkSoft));
            ColonyStock stock = em.GetComponentData<ColonyStock>(Colony.Ensure(em));
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                Entity town = e;
                var card = Cozy.Panel(Cozy.Column(), 10f);
                card.style.marginBottom = 8;
                card.Add(Cozy.Text(t.Name.ToString(), 17f, Cozy.WoodDark, bold: true));
                card.Add(Cozy.Text($"{t.Description} · {t.Population} habitantes", 12f, Cozy.InkSoft));
                var rel = Cozy.Row(2);
                rel.Add(Cozy.Text("Amizade", 12f));
                VisualElement bar = Cozy.Bar(t.Relation >= 0 ? Cozy.Sage : Cozy.Terracotta, 200f);
                Cozy.Fill(bar, (t.Relation + 1f) * 0.5f);
                rel.Add(bar);
                card.Add(rel);
                card.Add(Cozy.Text($"Produz {ItemCatalog.Name(t.Produces1).ToLowerInvariant()} e {ItemCatalog.Name(t.Produces2).ToLowerInvariant()} · procura {ItemCatalog.Name(t.Wants1).ToLowerInvariant()} e {ItemCatalog.Name(t.Wants2).ToLowerInvariant()}", 12f));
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
                    foreach (Item item in new[] { t.Produces1, t.Produces2, Item.Bread, Item.Plank, Item.Bed, Item.Ladle })
                    {
                        Item it = item;
                        var cell = Cozy.Column();
                        cell.style.width = 100;
                        cell.style.alignItems = Align.Center;
                        cell.style.marginBottom = 6;
                        cell.Add(Cozy.ItemIcon(it, 28f));
                        cell.Add(Cozy.Text($"{ItemCatalog.Name(it)} ({stock.Get(it)})", 11f));
                        Button buy = Cozy.Button($"Comprar {Trade.BuyPrice(t, it)}", () => { Trade.Buy(Em, town, it, 1); RenderWindow(); }, null, 10f);
                        cell.Add(buy);
                        Button sell = Cozy.Button($"Vender {Trade.SellPrice(t, it)}", () => { Trade.Sell(Em, town, it, 1); RenderWindow(); }, null, 10f);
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

        void RefreshHud()
        {
            RefreshClock();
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
                Cozy.SetActive(pair.Value, active);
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
            _clock.text = $"{(rain ? "☂" : time.IsNight ? "☾" : "☀")}  {time}{(rain ? " · chuva" : "")}";
            float dayPart = (float)(time.Seconds % WorldTime.DayLength / WorldTime.DayLength);
            Cozy.Fill(_dayBar, dayPart);
            float[] scales = { 0f, 1f, 2f, 4f };
            for (int i = 0; i < _speedButtons.Count; i++) Cozy.SetActive(_speedButtons[i], Mathf.Approximately(scales[i], scale));
            CountPeople(out int people, out float mood);
            _people.text = people.ToString();
            _mood.text = $"{mood:P0}";
            _food.text = (stock.Get(Item.Bread) + stock.Get(Item.Berries)).ToString();
            _coins.text = em.GetComponentData<Treasury>(colony).Coins.ToString();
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
            VisualElement bust = Portraits.Element(villager.Look, villager.Profession, 68f, villager.IsTrader);
            bust.style.marginRight = 10;
            _unitFrame.Add(bust);
            var info = Cozy.Column();
            info.style.flexGrow = 1;
            info.style.flexShrink = 1;
            info.Add(Cozy.Text(villager.Name.ToString(), 17f, Cozy.WoodDark, bold: true));
            if (villager.IsTrader)
            {
                info.Add(Cozy.Text("Comerciante de passagem", 12f, Cozy.InkSoft));
                info.Add(Cozy.Button("Negociar", () => OpenWindow("cidade", "Vizinhos"), Cozy.Honey, 12f));
                _unitFrame.Add(info);
                return;
            }
            var health = Cozy.Row(0);
            health.Add(Cozy.Icon("icons/heart", Cozy.Terracotta, 14f));
            health.Add(Cozy.Text($"{Mathf.RoundToInt(needs.Health * villager.Stats.MaxHealth)}/{villager.Stats.MaxHealth}", 12f, Cozy.Ink, bold: true));
            VisualElement hp = Cozy.Bar(Cozy.Terracotta, 90f);
            Cozy.Fill(hp, needs.Health);
            hp.style.marginLeft = 6;
            health.Add(hp);
            info.Add(health);
            var job = Cozy.Row(0);
            job.Add(Cozy.ProfessionIcon(villager.Profession, 14f));
            job.Add(Cozy.Text($"{Professions.Name(villager.Profession)} {Professions.LevelName(villager.Experience)}", 12f));
            info.Add(job);
            var status = Cozy.Text(em.GetComponentData<VillagerStatus>(v).Text.ToString(), 12f, Cozy.InkSoft);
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
            }
            _refresh = 0f;
        }

        void RefreshLayer()
        {
            if (_layerLabel == null) return;
            if (_followed != Entity.Null && Rig != null && Rig.Follow == null) _followed = Entity.Null; // let go by moving
            string text = !ViewSlice.Active ? "Superfície"
                : Rig != null ? $"{Mathf.Max(0, Rig.CutDepth())} abaixo do chão" : $"Camada {ViewSlice.Level}";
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
            var text = Cozy.Text($"{p.Name} gostaria de morar na vila.", 14f, Cozy.WoodDark, bold: true);
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.flexShrink = 1;
            head.Add(text);
            _immigrant.Add(head);
            var row = Cozy.Row(4);
            row.Add(Cozy.Button("Receber", () => { Trade.AcceptImmigrant(Em); _refresh = 0f; }, Cozy.Sage, 13f));
            row.Add(Cozy.Button("Agora não", () => { Trade.DeclineImmigrant(Em); _refresh = 0f; }, null, 13f));
            _immigrant.Add(row);
        }

        /// <summary>New diary lines pop up as small cards at the top left and fade after a while;
        /// clicking one opens the diary.</summary>
        void UpdateBulletins()
        {
            DynamicBuffer<ColonyMessage> log = Em.GetBuffer<ColonyMessage>(Colony.Ensure(Em));
            if (_lastMessageCount < 0 || log.Length < _lastMessageCount) _lastMessageCount = log.Length;
            float now = Time.unscaledTime;
            for (int i = _lastMessageCount; i < log.Length; i++)
            {
                var card = Cozy.Panel(Cozy.Row(4), 8f);
                card.style.marginBottom = 4;
                card.Add(Cozy.Icon("icons/notepad", Cozy.WoodDark, 16f));
                var text = Cozy.Text(log[i].Text.ToString(), 13f, Cozy.Ink);
                text.style.whiteSpace = WhiteSpace.Normal;
                text.style.flexShrink = 1;
                card.Add(text);
                card.RegisterCallback<ClickEvent>(_ => OpenWindow("cidade", "Diário"));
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

        void HandleShortcuts()
        {
            Keyboard k = Keyboard.current;
            if (k == null || Paused) return;
            if (k.iKey.wasPressedThisFrame) OnCommand("cidade");
            if (k.cKey.wasPressedThisFrame) OnCommand("moradores");
            if (k.bKey.wasPressedThisFrame) OnCommand("construir");
            if (k.pKey.wasPressedThisFrame) OnCommand("colocar");
            if (k.zKey.wasPressedThisFrame) OnCommand("zonas");
            if (k.kKey.wasPressedThisFrame) OnCommand("oficios");
            if (k.tKey.wasPressedThisFrame) OnCommand("vizinhos");
            if (k.jKey.wasPressedThisFrame) OnCommand("diario");
            if (k.hKey.wasPressedThisFrame) UseTool(Tool.Chop);
            if (k.mKey.wasPressedThisFrame) UseTool(Tool.Mine);
            if (k.oKey.wasPressedThisFrame) UseTool(Tool.Stockpile);
            if (k.fKey.wasPressedThisFrame) UseTool(Tool.Field);
            if (k.lKey.wasPressedThisFrame) UseTool(Tool.Ladder);
            if (k.digit1Key.wasPressedThisFrame) SetSpeed(0f);
            if (k.digit2Key.wasPressedThisFrame) SetSpeed(1f);
            if (k.digit3Key.wasPressedThisFrame) SetSpeed(2f);
            if (k.digit4Key.wasPressedThisFrame) SetSpeed(4f);
            if (k.leftBracketKey.wasPressedThisFrame) Rig?.StepLayer(-1);
            if (k.rightBracketKey.wasPressedThisFrame) Rig?.StepLayer(+1);
            if (k.backslashKey.wasPressedThisFrame) Rig?.ToSurface();
        }
    }
}
