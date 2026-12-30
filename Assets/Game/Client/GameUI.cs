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
    /// The in-game interface, built with UI Toolkit from code, laid out the way hearth-style
    /// colony games do it: the world fills the screen; a row of command buttons along the bottom
    /// (with their submenus); the selected villager's frame at the bottom left; the clock and the
    /// town's numbers at the top right; the cut level and the game speed at the bottom right;
    /// bulletins at the top left; and windows (citizens, character sheet, workshop, town) that
    /// open on demand. This file holds the menus and the frame of it all; GameUI.Hud.cs the HUD.
    /// </summary>
    public partial class GameUI : MonoBehaviour
    {
        public static bool PointerOverUI;
        public static GameUI Instance;

        UIDocument _document;
        VisualElement _root, _hud, _menu, _tags;
        readonly Dictionary<Entity, Label> _nameTags = new Dictionary<Entity, Label>();
        float _refresh;
        Camera _camera;

        static EntityManager Em => World.DefaultGameObjectInjectionWorld.EntityManager;

        public void Build(Camera camera)
        {
            Instance = this;
            _camera = camera;
            // The panel's settings from their asset (Resources/HearthPanel, made by the editor:
            // Aconchego > Recriar o painel da interface), which carries the ICU data typed text
            // needs; a copy, so what the game changes on it stays out of the asset.
            PanelSettings asset = Resources.Load<PanelSettings>("HearthPanel");
            var settings = asset != null ? Instantiate(asset) : ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("HearthTheme");
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1600, 900);
            settings.match = 0.5f;
            settings.sortingOrder = 10;
            _document = gameObject.AddComponent<UIDocument>();
            _document.panelSettings = settings;
            _root = _document.rootVisualElement;
            // The design system's text face (Nunito), inherited by everything; titles take Baloo 2.
            if (Cozy.BodyFont != null) _root.style.unityFontDefinition = FontDefinition.FromFont(Cozy.BodyFont);
            _root.pickingMode = PickingMode.Ignore;
            _root.style.flexGrow = 1;

            _tags = Layer();
            _hud = Layer();
            _hud.style.display = DisplayStyle.None;
            _menu = Layer();
            _root.Add(_tags);
            _root.Add(_hud);
            _root.Add(_menu);
            BuildHud();
        }

        /// <summary>For capture tests: only the balloons over the world, without the bars and windows.</summary>
        public void ShowHud(bool on) { _hud.style.visibility = on ? Visibility.Visible : Visibility.Hidden; _hud.style.opacity = on ? 1f : 0f; }

        /// <summary>For capture tests: render the interface into a texture instead of the screen.</summary>
        public void RenderTo(RenderTexture texture)
        {
            _document.panelSettings.targetTexture = texture;
            _document.panelSettings.clearColor = true;
            _document.panelSettings.colorClearValue = new Color(0, 0, 0, 0);
        }

        static VisualElement Layer()
        {
            var e = new VisualElement();
            e.style.position = Position.Absolute;
            e.style.left = e.style.right = e.style.top = e.style.bottom = 0;
            e.pickingMode = PickingMode.Ignore;
            return e;
        }

        // ------------------------------------------------------------------ main menu

        /// <summary>The main menu: Continuar (the newest world, if any), Jogar (the four worlds),
        /// Configurações, Sair.</summary>
        public void ShowMenu(System.Action continueGame, System.Action play, System.Action settings, System.Action quit)
        {
            MenuBackdrop();
            var card = Cozy.Panel(new VisualElement(), 30f);
            card.style.width = 440;
            card.style.maxWidth = Length.Percent(94);
            card.style.alignItems = Align.Center;
            var emblem = Cozy.Icon("icons/campfire", Cozy.Honey, 52);
            card.Add(emblem);
            var title = Cozy.Title("Aconchego", 54f);
            title.style.marginBottom = 20f;
            card.Add(title);
            Button Big(string text, System.Action action, Color fill, float size = 22f)
            {
                Button b = Cozy.Button(text, action, fill, size);
                b.style.alignSelf = Align.Stretch;
                b.style.height = 54;
                b.style.marginTop = 5;
                return b;
            }
            if (continueGame != null) card.Add(Big("Continuar", continueGame, Cozy.Sage));
            card.Add(Big(continueGame != null ? "Mundos" : "Jogar", play, continueGame != null ? Cozy.CreamDark : Cozy.Sage));
            var utility = Cozy.Row(0);
            utility.style.alignSelf = Align.Stretch;
            utility.style.marginTop = 14;
            Button settingsButton = Cozy.Button("Configurações", settings, Cozy.Barra, 16f);
            settingsButton.style.flexGrow = 1;
            utility.Add(settingsButton);
            if (quit != null) utility.Add(Cozy.Button("Sair", quit, Cozy.Barra, 16f));
            card.Add(utility);
            _menu.Add(card);
        }

        void MenuBackdrop()
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            _hud.style.display = DisplayStyle.None;
            _menu.pickingMode = PickingMode.Position;
            _menu.style.backgroundColor = new Color(0.16f, 0.13f, 0.1f, 0.35f);
            _menu.style.alignItems = Align.Center;
            _menu.style.justifyContent = Justify.Center;
        }

        /// <summary>A world on the worlds screen: its newest save and the picture taken then.</summary>
        public struct WorldSlot
        {
            public SaveInfo? Save;
            public Texture2D Picture;
        }

        /// <summary>
        /// The four worlds side by side. A world with a village shows its picture (the camera when it
        /// was last saved), its name, day and people: click the picture or Jogar to open it. An empty
        /// one is a big plus that starts a new world in it.
        /// </summary>
        public void ShowWorlds(List<WorldSlot> slots, System.Action<int> play, System.Action<int> create, System.Action<int> delete, System.Action back)
        {
            MenuBackdrop();
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Title("Mundos", 34f));
            card.style.maxWidth = Length.Percent(95);
            var row = Cozy.Row(14);
            row.style.flexWrap = Wrap.Wrap;
            row.style.justifyContent = Justify.Center;
            row.style.marginTop = 14;
            for (int i = 0; i < slots.Count; i++)
            {
                int index = i;
                WorldSlot slot = slots[i];
                var tile = Cozy.Column();
                tile.style.width = 232;
                tile.style.height = 300;
                tile.style.marginLeft = tile.style.marginRight = 5;
                tile.style.marginTop = tile.style.marginBottom = 5;
                tile.style.alignItems = Align.Center;
                tile.style.paddingLeft = tile.style.paddingRight = tile.style.paddingTop = tile.style.paddingBottom = 8;
                tile.style.backgroundColor = Cozy.Paper;
                Cozy.Border(tile, Cozy.Wood, 3f, 0f);
                if (slot.Save.HasValue)
                {
                    SaveInfo save = slot.Save.Value;
                    var picture = new Image { image = slot.Picture, scaleMode = ScaleMode.ScaleAndCrop };
                    picture.style.width = 214;
                    picture.style.height = 132;
                    picture.style.backgroundColor = Cozy.CreamDark;
                    Cozy.Border(picture, Cozy.WoodDark, 2f, 0f);
                    picture.RegisterCallback<ClickEvent>(_ => play(index));
                    tile.Add(picture);
                    var name = Cozy.Text(save.Village ?? save.Name, 17f, Cozy.WoodDark, bold: true);
                    name.style.marginTop = 8;
                    tile.Add(name);
                    if (save.Test) tile.Add(Cozy.Chip("mundo de testes", Cozy.ChipKind.Outline)); // a bancada foi usada nele
                    if (save.Day > 0)
                        tile.Add(Cozy.Text($"Dia {save.Day} · {save.People} moradores", 12f, Cozy.InkSoft));
                    if (save.Saved != System.DateTime.MinValue)
                        tile.Add(Cozy.Text("Salva em " + save.Saved.ToLocalTime().ToString("dd/MM HH:mm"), 11f, Cozy.InkSoft));
                    var gap = new VisualElement();
                    gap.style.flexGrow = 1;
                    tile.Add(gap);
                    Button go = Cozy.Button("Jogar", () => play(index), Cozy.Sage, 18f);
                    go.style.width = 200;
                    go.style.height = 40;
                    tile.Add(go);
                    Button remove = null;
                    bool armed = false;
                    remove = Cozy.Button("Excluir", () =>
                    {
                        // A second click confirms: a deleted world cannot come back.
                        if (!armed) { armed = true; remove.text = "Confirmar exclusão"; Cozy.SetActive(remove, true, Cozy.Terracotta); return; }
                        delete(index);
                    }, Cozy.CreamDark, 11f);
                    remove.style.marginTop = 4;
                    tile.Add(remove);
                }
                else
                {
                    tile.style.justifyContent = Justify.Center;
                    Button createButton = Cozy.Button("+ Criar mundo", () => create(index), Cozy.CreamDark, 17f);
                    createButton.style.height = 44;
                    tile.Add(createButton);
                }
                row.Add(tile);
            }
            card.Add(row);
            Button backButton = Cozy.Button("Voltar", back, Cozy.CreamDark, 16f);
            backButton.style.marginTop = 14;
            card.Add(backButton);
            _menu.Add(card);
        }

        static string s_seedText = RandomSeedText();
        long _newSeed = SeedOf(s_seedText);

        /// <summary>The seed as the player typed it (a word or a number), shown on the banner
        /// screen; empty once another map was drawn there.</summary>
        public static string SeedText => s_seedText;
        public static void ForgetSeedText(long seed) => s_seedText = seed.ToString();

        /// <summary>A new seed to show: ten digits (a world among billions).</summary>
        public static string RandomSeedText() =>
            (1_000_000_000L + (long)(new System.Random().NextDouble() * 8_999_999_999L)).ToString();

        /// <summary>A typed seed: a number as it is; any other text hashed to one (FNV-1a), so a
        /// word always makes the same world.</summary>
        public static long SeedOf(string typed)
        {
            typed = (typed ?? "").Trim();
            if (typed.Length == 0) return 0;
            // Digits are the number itself (up to 20 of them); anything else, a word, is hashed
            // into the whole 64 bits ("Pedra" and "pedra" are the same world).
            if (ulong.TryParse(typed, out ulong n)) return (long)n;
            ulong h = 1469598103934665603UL;
            foreach (char c in typed.ToLowerInvariant()) h = (h ^ c) * 1099511628211UL;
            return (long)h;
        }

        /// <summary>
        /// A new world, before its settlers: the seed, how big, where the people come from (the
        /// origin), what they bring (the kit) and how hard the raids are. Next comes choosing the
        /// people (ShowEmbark).
        /// </summary>
        public void ShowNewWorld(System.Action<long> next, System.Action back)
        {
            MenuBackdrop();
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.style.width = 970;
            card.style.maxWidth = Length.Percent(94);
            card.style.maxHeight = Length.Percent(94);
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Title("Criar mundo", 34f));
            void Redraw() => ShowNewWorld(next, back);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            Cozy.StyleScroll(scroll);
            scroll.style.alignSelf = Align.Stretch;
            scroll.style.flexShrink = 1;
            scroll.style.marginTop = 12;
            card.Add(scroll);
            var columns = Cozy.Row(0);
            columns.style.alignItems = Align.Stretch;
            columns.style.flexWrap = Wrap.Wrap;
            scroll.Add(columns);

            VisualElement Column(string title)
            {
                var section = Cozy.Column();
                section.style.flexBasis = 340;
                section.style.flexGrow = 1;
                section.style.marginLeft = section.style.marginRight = 5;
                section.style.marginBottom = 8;
                section.style.paddingLeft = section.style.paddingRight = 13;
                section.style.paddingTop = section.style.paddingBottom = 9;
                section.style.backgroundColor = Cozy.Paper;
                Cozy.Border(section, Cozy.Moldura, 2);
                section.Add(Cozy.Title(title, 23f));
                columns.Add(section);
                return section;
            }
            void Effect(VisualElement column, string text)
            {
                column.Add(Cozy.Text(text, 13f, Cozy.InkSoft));
            }
            VisualElement Choices(VisualElement column, string title)
            {
                var label = Cozy.Text(title, 15f, Cozy.Creme, bold: true);
                label.style.marginTop = 10;
                column.Add(label);
                var row = Cozy.Row(4);
                row.style.flexWrap = Wrap.Wrap;
                column.Add(row);
                return row;
            }

            var world = Column("Mapa");
            var seedRow = Choices(world, "Semente");
            var seedField = Cozy.Field(s_seedText, 24, typed => { s_seedText = typed; _newSeed = SeedOf(typed); });
            seedField.style.width = 164;
            seedRow.Add(seedField);
            seedRow.Add(Cozy.Button("Sortear", () => { s_seedText = RandomSeedText(); _newSeed = SeedOf(s_seedText); Redraw(); }, Cozy.CreamDark, 13f));
            Effect(world, "A mesma palavra ou número gera o mesmo mapa.");

            var sizes = Choices(world, "Tamanho");
            foreach (WorldSize size in WorldSizes.Playable)
            {
                WorldSize s2 = size;
                Button b = Cozy.Button(WorldSizes.Name(s2), () => { ChosenWorldSize = s2; Redraw(); }, ChosenWorldSize == s2 ? Cozy.Honey : Cozy.CreamDark, 13f);
                sizes.Add(b);
            }
            Effect(world, WorldSizes.Description(ChosenWorldSize));

            var land = Choices(world, "Relevo");
            foreach (var option in new[] { (TerrainStyles.Highlands, "Platôs amplos"), (TerrainStyles.Natural, "Natural") })
            {
                byte style = option.Item1;
                land.Add(Cozy.Button(option.Item2, () => { ChosenStyle = style; Redraw(); },
                    ChosenStyle == style ? Cozy.Honey : Cozy.CreamDark, 13f));
            }
            Effect(world, ChosenStyle == TerrainStyles.Highlands ? "Mais espaço para construir. Penhascos altos exigem escadas." : "Encostas mais suaves e desníveis menores.");

            var hard = Choices(world, "Dificuldade");
            string hardEffect = "";
            foreach ((string label, Difficulty d, string effect) in new[]
            {
                ("Pacífico", Difficulty.Peaceful, "Sem ataques de orcs."),
                ("Normal", Difficulty.Normal, "Patrulhas que avistam moradores podem chamar reforços."),
                ("Desafiador", Difficulty.Challenging, "Grupos maiores atacam após avistarem moradores."),
            })
            {
                Difficulty level = d;
                Button b = Cozy.Button(label, () => { ChosenDifficulty = level; Redraw(); }, ChosenDifficulty == d ? Cozy.Honey : Cozy.CreamDark, 13f);
                hard.Add(b);
                if (ChosenDifficulty == d) hardEffect = effect;
            }
            Effect(world, hardEffect);

            var village = Column("Vila");
            var origins = Choices(village, "Origem");
            foreach (ColonySetup.Origin origin in System.Enum.GetValues(typeof(ColonySetup.Origin)))
            {
                ColonySetup.Origin o = origin;
                Button b = Cozy.Button(ColonySetup.OriginName(o), () => { ChosenOrigin = o; Redraw(); }, ChosenOrigin == o ? Cozy.Honey : Cozy.CreamDark, 13f);
                origins.Add(b);
            }
            Effect(village, ColonySetup.OriginDescription(ChosenOrigin));
            Effect(village, OriginExtras(ChosenOrigin));

            var kits = Choices(village, "Provisões iniciais");
            foreach (ColonySetup.StartKit kit in System.Enum.GetValues(typeof(ColonySetup.StartKit)))
            {
                ColonySetup.StartKit k = kit;
                Button b = Cozy.Button(ColonySetup.KitName(k), () => { ChosenKit = k; Redraw(); }, ChosenKit == k ? Cozy.Honey : Cozy.CreamDark, 13f);
                kits.Add(b);
            }
            Effect(village, ColonySetup.KitDescription(ChosenKit));
            village.Add(KitContentsView(ChosenKit, ChosenOrigin));

            var buttons = Cozy.Row(0);
            buttons.style.marginTop = 12;
            buttons.style.alignSelf = Align.Stretch;
            buttons.style.justifyContent = Justify.SpaceBetween;
            buttons.style.flexShrink = 0;
            buttons.Add(Cozy.Button("Voltar", back, Cozy.CreamDark, 16f));
            Button go = Cozy.Button("Escolher aldeões", () => next(_newSeed), Cozy.Sage, 18f);
            go.style.height = 44;
            buttons.Add(go);
            card.Add(buttons);
            _menu.Add(card);
        }

        /// <summary>What the chosen origin adds to the starting supplies.</summary>
        static string OriginExtras(ColonySetup.Origin origin)
        {
            var parts = new List<string>();
            List<(Item item, int count)> extras = ColonySetup.OriginContents(origin, out int coins);
            if (coins > 0) parts.Add($"{coins} moedas");
            foreach ((Item item, int count) in extras) parts.Add($"{count} {ItemCatalog.Name(item).ToLowerInvariant()}");
            return "Bônus inicial: " + string.Join(", ", parts) + ".";
        }

        /// <summary>The chosen kit's contents as item icons with counts (the origin's extras
        /// included), and the coins, wrapped under the kit row.</summary>
        static VisualElement KitContentsView(ColonySetup.StartKit kit, ColonySetup.Origin origin)
        {
            var box = Cozy.Row(4);
            box.style.flexWrap = Wrap.Wrap;
            box.style.justifyContent = Justify.FlexStart;
            box.style.marginTop = 6;
            box.style.maxWidth = 700;
            List<(Item item, int count)> items = ColonySetup.KitContents(kit, origin, out int coins);
            // Same items (an origin adding berries to the kit's) are shown once, summed.
            var merged = new List<(Item item, int count)>();
            foreach ((Item item, int count) in items)
            {
                int at = merged.FindIndex(m => m.item == item);
                if (at >= 0) merged[at] = (item, merged[at].count + count);
                else merged.Add((item, count));
            }
            VisualElement Entry(VisualElement icon, string text, string tip)
            {
                var e = Cozy.Row(2);
                e.style.alignItems = Align.Center;
                e.style.marginRight = 8;
                e.style.marginBottom = 2;
                e.Add(icon);
                e.Add(Cozy.Text(text, 13f, Cozy.WoodDark, bold: true));
                e.tooltip = tip;
                return e;
            }
            box.Add(Entry(Cozy.Icon("icons/coins", Cozy.Honey, 20f), coins.ToString(), "moedas"));
            foreach ((Item item, int count) in merged)
                box.Add(Entry(Cozy.ItemIcon(item, 22f), "×" + count, ItemCatalog.Name(item)));
            return box;
        }

        static string Capitalised(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

        Vector2 _settingsScroll;

        /// <summary>
        /// The settings, in sections: the picture (a quality that sets them all, or each on its own:
        /// sharpness, soft edges, shadows, the frame rate), the details that are only decoration
        /// (plants swaying, the visible wind, particles, clouds and their shadows), and sound and
        /// light. From the main menu over the menu's backdrop; from the pause menu (host) over the game.
        /// </summary>
        public void ShowSettings(System.Action back, VisualElement host = null)
        {
            if (host == null) MenuBackdrop();
            else host.Clear();
            var card = Cozy.Panel(new VisualElement(), 22f);
            card.style.width = 730;
            card.style.maxWidth = Length.Percent(94);
            card.style.maxHeight = Length.Percent(92);
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Title("Configurações", 34f));
            void Redraw() => ShowSettings(back, host);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            Cozy.StyleScroll(scroll);
            scroll.style.flexShrink = 1;
            scroll.style.alignSelf = Align.Stretch;
            scroll.style.marginTop = 12;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            Vector2 previousScroll = _settingsScroll;
            scroll.schedule.Execute(() => scroll.scrollOffset = previousScroll);
            scroll.verticalScroller.valueChanged += v => _settingsScroll = new Vector2(0f, v);
            card.Add(scroll);

            VisualElement section = null;
            void Section(string title)
            {
                section = Cozy.Column();
                section.style.paddingLeft = section.style.paddingRight = 12;
                section.style.paddingTop = section.style.paddingBottom = 8;
                section.style.marginBottom = 8;
                section.style.backgroundColor = Cozy.Paper;
                Cozy.Border(section, Cozy.Moldura, 2);
                section.Add(Cozy.Title(title, 22f));
                scroll.Add(section);
            }
            VisualElement Line(string title, string tip)
            {
                var row = Cozy.Row(6);
                row.style.marginTop = 6;
                row.style.alignItems = Align.Center;
                row.style.flexWrap = Wrap.Wrap;
                var label = Cozy.Text(title, 14f, Cozy.Creme, bold: true);
                label.style.width = 190;
                label.tooltip = tip;
                row.Add(label);
                section.Add(row);
                return row;
            }
            void Choice(string title, string tip, string[] options, int chosen, System.Action<int> pick)
            {
                VisualElement row = Line(title, tip);
                for (int i = 0; i < options.Length; i++)
                {
                    int index = i;
                    Button b = Cozy.Button(options[i], () => { pick(index); Redraw(); }, i == chosen ? Cozy.Honey : Cozy.CreamDark, 13f);
                    row.Add(b);
                }
            }
            void OnOff(string title, string tip, bool on, System.Action<bool> set) =>
                Choice(title, tip, new[] { "Ligado", "Desligado" }, on ? 0 : 1, i => set(i == 0));
            void Slide(string title, string tip, float low, float high, float value, System.Func<float, string> show, System.Action<float> set, bool redraw)
            {
                VisualElement row = Line(title, tip);
                var slider = new Slider(low, high) { value = value };
                slider.style.width = 260;
                var amount = Cozy.Text(show(value), 14f);
                slider.RegisterValueChangedCallback(e => { amount.text = show(e.newValue); });
                // Applied when let go (dragging the sharpness would redraw the picture each step).
                slider.RegisterCallback<PointerCaptureOutEvent>(_ => { set(slider.value); if (redraw) Redraw(); });
                slider.RegisterCallback<ChangeEvent<float>>(e => { if (!redraw) set(e.newValue); });
                row.Add(slider);
                row.Add(amount);
            }

            Section("Imagem");
            GameSettings.Quality q = GameSettings.Picture;
            Choice("Qualidade", "Muda o conjunto de opções de imagem.",
                new[] { "Baixa", "Média", "Alta" }, q == GameSettings.Quality.Custom ? -1 : (int)q, i => GameSettings.Picture = (GameSettings.Quality)i);
            var about = Cozy.Text((q == GameSettings.Quality.Custom ? "Personalizada. " : "") + GameSettings.Describe(q), 12f, Cozy.InkSoft);
            about.style.whiteSpace = WhiteSpace.Normal;
            about.style.marginLeft = 196;
            section.Add(about);
            Slide("Escala de renderização", "Reduza para ganhar desempenho.",
                0.5f, 1f, GameSettings.RenderScale, v => $"{Mathf.RoundToInt(v * 100)}%", v => GameSettings.RenderScale = v, redraw: true);
            Choice("Bordas suaves", null,
                new[] { "Desligadas", "2×", "4×" }, GameSettings.Antialias >= 4 ? 2 : GameSettings.Antialias >= 2 ? 1 : 0,
                i => GameSettings.Antialias = i == 2 ? 4 : i == 1 ? 2 : 1);
            Choice("Distância de visão", "Perto 64 · Média 96 · Longe 144 · Muito longe 192 blocos",
                new[] { "Perto", "Média", "Longe", "Muito longe" }, GameSettings.ViewDistance, i => GameSettings.ViewDistance = i);
            Choice("Sombras", "Reduza o alcance para ganhar desempenho.",
                new[] { "Desligadas", "Perto", "Média", "Longe" }, GameSettings.Shadows, i => GameSettings.Shadows = i);
            Choice("Limite de FPS", null,
                new[] { "Sem limite", "30", "60", "120" }, GameSettings.FrameCap switch { 30 => 1, 60 => 2, 120 => 3, _ => 0 },
                i => GameSettings.FrameCap = i switch { 1 => 30, 2 => 60, 3 => 120, _ => 0 });
            OnOff("Sincronia vertical", "Sincroniza os quadros com o monitor para evitar cortes na imagem.", GameSettings.VSync, on => GameSettings.VSync = on);
            if (Hearth.Fighting.TacticsRules.On) OnOff("Chamados na luta", "Os balões de quem avisa os outros", GameSettings.FightCalls, on => GameSettings.FightCalls = on);
            OnOff("Mostrar FPS", "Atalho: F3", GameSettings.ShowFps, on => GameSettings.ShowFps = on);
            OnOff("Bancada de testes", "Atalho: F10. Os mundos em que for usada ficam marcados como mundo de testes.", GameSettings.Bench, on => GameSettings.Bench = on);

            Section("Ambiente");
            OnOff("Plantas ao vento", null, GameSettings.PlantSway, on => GameSettings.PlantSway = on);
            OnOff("Rastros do vento", null, GameSettings.WindStreaks, on => GameSettings.WindStreaks = on);
            Choice("Partículas", "Chuva, neve, espuma, faíscas e outros efeitos.",
                new[] { "Nenhuma", "Poucas", "Todas" }, GameSettings.Particles, i => GameSettings.Particles = i);
            OnOff("Nuvens", null, GameSettings.Clouds, on => GameSettings.Clouds = on);
            OnOff("Sombras das nuvens", null, GameSettings.CloudShadows, on => GameSettings.CloudShadows = on);

            Section("Som e brilho");
            Slide("Volume geral", null, 0f, 1f, GameSettings.Volume, v => $"{Mathf.RoundToInt(v * 100)}%", v => GameSettings.Volume = v, redraw: false);
            Slide("Brilho", null, 0.7f, 1.3f, GameSettings.Brightness, v => $"{Mathf.RoundToInt(v * 100)}%", v => GameSettings.Brightness = v, redraw: false);

            Button backButton = Cozy.Button("Voltar", () => { _settingsScroll = Vector2.zero; back(); }, Cozy.CreamDark, 16f);
            backButton.style.marginTop = 14;
            backButton.style.alignSelf = Align.FlexStart;
            backButton.style.flexShrink = 0;
            card.Add(backButton);
            if (host != null) host.Add(card);
            else _menu.Add(card);
        }

        /// <summary>The starting kit chosen on the embark screen.</summary>
        public ColonySetup.StartKit ChosenKit = ColonySetup.StartKit.Balanced;
        /// <summary>Where the settlers come from, chosen on the embark screen.</summary>
        public ColonySetup.Origin ChosenOrigin = ColonySetup.Origin.Valley;
        public WorldSize ChosenWorldSize = WorldSize.Medium;
        /// <summary>The relief of the next world (<see cref="TerrainStyles"/>).</summary>
        public byte ChosenStyle = TerrainStyles.Highlands;
        public Difficulty ChosenDifficulty = Difficulty.Normal;

        /// <summary>Pick the first four villagers among the rolled candidates.</summary>
        public void ShowEmbark(List<ColonySetup.Candidate> candidates, System.Action<List<ColonySetup.Candidate>> confirm, System.Action reroll, System.Action back = null)
        {
            MenuBackdrop();
            // Picks survive redrawing (a kit chosen, one settler re-rolled); a new roll clears them.
            if (!ReferenceEquals(_embarkList, candidates)) { _embarkList = candidates; _embarkChosen = new HashSet<int>(); }
            HashSet<int> chosen = _embarkChosen;
            var card = Cozy.Panel(new VisualElement(), 20f);
            card.style.width = Length.Percent(96);
            card.style.maxWidth = 1300;
            card.style.maxHeight = Length.Percent(94);
            card.style.alignItems = Align.Center;
            int across = candidates.Count <= 6 ? 3 : 4;
            card.Add(Cozy.Title("Escolher aldeões", 34f));
            var count = Cozy.Text("", 15f, Cozy.Creme, bold: true);
            count.style.marginBottom = 12;
            card.Add(count);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            Cozy.StyleScroll(scroll);
            scroll.style.alignSelf = Align.Stretch;
            scroll.style.flexShrink = 1;
            card.Add(scroll);
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.justifyContent = Justify.Center;
            grid.style.alignContent = Align.Center;
            grid.style.alignSelf = Align.Stretch;
            Button start = null;
            var tiles = new List<(VisualElement Tile, Label State)>();
            void RefreshSelection()
            {
                for (int i = 0; i < tiles.Count; i++)
                {
                    bool selected = chosen.Contains(i);
                    (VisualElement tile, Label state) = tiles[i];
                    tile.style.backgroundColor = selected ? Cozy.MadeiraClara : Cozy.Paper;
                    Cozy.Border(tile, selected ? Cozy.Honey : Cozy.Moldura, 2f);
                    state.text = selected ? "Selecionado" : "Selecionar";
                    state.style.color = selected ? Cozy.Honey : Cozy.InkSoft;
                }
                count.text = $"{chosen.Count} de 4 selecionados";
                start.SetEnabled(chosen.Count == 4);
                start.tooltip = chosen.Count == 4 ? null : "Selecione quatro aldeões para avançar.";
            }
            for (int i = 0; i < candidates.Count; i++)
            {
                int index = i;
                ColonySetup.Candidate c = candidates[i];
                var tile = Cozy.Row(0);
                tile.style.width = Length.Percent(100f / across - 1.6f);
                tile.style.minWidth = 240;
                tile.style.alignItems = Align.FlexStart;
                tile.style.marginLeft = tile.style.marginRight = tile.style.marginTop = tile.style.marginBottom = 5;
                tile.style.paddingLeft = tile.style.paddingRight = 8;
                tile.style.paddingTop = tile.style.paddingBottom = 8;
                var column = Cozy.Column();
                column.style.flexGrow = 1;
                column.style.flexShrink = 1;
                var selection = Cozy.Text("", 12f, Cozy.InkSoft, bold: true);
                selection.style.alignSelf = Align.FlexEnd;
                selection.style.marginBottom = 5;
                column.Add(selection);
                var cardSlot = new VisualElement();
                void DrawCandidate()
                {
                    ColonySetup.Candidate current = candidates[index];
                    cardSlot.Clear();
                    cardSlot.Add(CandidateCard(current.Name, current.Look, current.Face, current.Trait, 76f));
                }
                DrawCandidate();
                column.Add(cardSlot);
                if (c.Veteran)
                    column.Add(Cozy.Text($"Veterano · {Professions.Name(c.Profession)} {Professions.LevelName(c.Experience)}", 12f, Cozy.Honey, bold: true));
                // Name and looks can be changed; the attributes stay (they come from the look).
                var edit = Cozy.Row(3);
                edit.style.flexWrap = Wrap.Wrap;
                edit.style.marginTop = 4;
                edit.RegisterCallback<ClickEvent>(e => e.StopPropagation()); // editing does not pick the tile
                var nameField = Cozy.Field(c.Name, 20, typed =>
                {
                    ColonySetup.Candidate changed = candidates[index];
                    changed.Name = string.IsNullOrWhiteSpace(typed) ? changed.Name : typed.Trim();
                    candidates[index] = changed;
                    DrawCandidate();
                });
                nameField.style.width = 146;
                edit.Add(nameField);
                void Restyle(System.Func<uint, uint> change)
                {
                    ColonySetup.Candidate changed = candidates[index];
                    changed.Face = change(changed.Face != 0 ? changed.Face : Appearance.FromLook(changed.Look));
                    candidates[index] = changed;
                    DrawCandidate();
                }
                edit.Add(Cozy.Button("Cor do cabelo", () => Restyle(f => Appearance.With(f, hair: Appearance.Hair(f) + 1)), Cozy.CreamDark, 12f));
                edit.Add(Cozy.Button("Penteado", () => Restyle(f => Appearance.With(f, style: Appearance.Style(f) + 1)), Cozy.CreamDark, 12f));
                edit.Add(Cozy.Button("Roupa", () => Restyle(f => Appearance.With(f, accent: Appearance.Accent(f) + 1)), Cozy.CreamDark, 12f));
                edit.Add(Cozy.Button("Pele", () => Restyle(f => Appearance.With(f, skin: Appearance.Skin(f) + 1)), Cozy.CreamDark, 12f));
                edit.Add(Cozy.Button("Barba", () => Restyle(f => Appearance.With(f, beard: Appearance.Beard(f) ? 0 : 1)), Cozy.CreamDark, 12f));
                edit.Add(Cozy.Button("Trocar aldeão", () =>
                {
                    // Re-roll just this one (Stonehearth lets you re-roll a single settler).
                    ColonySetup.Candidate fresh = ColonySetup.RollOne((uint)UnityEngine.Random.Range(1, int.MaxValue), candidates);
                    candidates[index] = fresh;
                    ShowEmbark(candidates, confirm, reroll, back);
                }, Cozy.Barra, 12f));
                column.Add(edit);
                tile.Add(column);
                tile.RegisterCallback<ClickEvent>(_ =>
                {
                    if (!chosen.Remove(index))
                    {
                        if (chosen.Count == 4) return;
                        chosen.Add(index);
                    }
                    RefreshSelection();
                    Sounds.Ui("select", 0.35f);
                });
                tiles.Add((tile, selection));
                grid.Add(tile);
            }
            scroll.Add(grid);
            var buttons = Cozy.Row(0);
            buttons.style.marginTop = 12;
            buttons.style.alignSelf = Align.Stretch;
            buttons.style.flexShrink = 0;
            buttons.style.flexWrap = Wrap.Wrap;
            if (back != null) buttons.Add(Cozy.Button("Voltar", back, Cozy.CreamDark, 16f));
            buttons.Add(Cozy.Button("Sortear todos", reroll, Cozy.CreamDark, 16f));
            buttons.Add(Cozy.Grow());
            start = Cozy.Button("Escolher região", () =>
            {
                var list = new List<ColonySetup.Candidate>();
                foreach (int i in chosen) list.Add(candidates[i]);
                confirm(list);
            }, Cozy.Sage, 18f);
            buttons.Add(start);
            card.Add(buttons);
            _menu.Add(card);
            RefreshSelection();
        }

        List<ColonySetup.Candidate> _embarkList;
        HashSet<int> _embarkChosen = new HashSet<int>();

        /// <summary>Who someone is, as a newcomer is shown (the first settlers, people asking to
        /// move in): portrait, name, trait, mind/body/spirit and what they would be good at.</summary>
        public static VisualElement CandidateCard(string name, uint look, Trait trait, float portrait) =>
            CandidateCard(name, look, Appearance.FromLook(look), trait, portrait);

        /// <summary>The card with looks of their own (face) and attributes from their look.</summary>
        public static VisualElement CandidateCard(string name, uint look, uint face, Trait trait, float portrait)
        {
            var row = Cozy.Row(0);
            row.style.alignItems = Align.FlexStart;
            row.style.flexShrink = 1;
            VisualElement bust = Portraits.Element(face != 0 ? face : look, Profession.Worker, portrait);
            bust.style.marginRight = 10;
            row.Add(bust);
            var info = Cozy.Column();
            info.style.flexGrow = 1;
            info.style.flexShrink = 1;
            info.Add(Cozy.Text(name, 18f, Cozy.WoodDark, bold: true));
            VillagerStats stats = VillagerStats.FromLook(look);
            var traitText = Cozy.Text(Traits.Name(trait), 12f, Cozy.SageDark, bold: true);
            traitText.tooltip = Traits.Description(trait);
            traitText.pickingMode = PickingMode.Position;
            info.Add(traitText);
            var chips = Cozy.Row(0);
            chips.style.marginTop = 4;
            for (int s = 0; s < VillagerStats.Count; s++) chips.Add(Portraits.StatChip(s, stats[s], 17f));
            info.Add(chips);
            var suits = Cozy.Text("Leva jeito para " + Professions.Name(stats.BestProfession()).ToLowerInvariant(), 12f, Cozy.InkSoft);
            suits.style.marginTop = 3;
            info.Add(suits);
            row.Add(info);
            return row;
        }

        public void ShowLoading(string text, System.Action back = null)
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.Add(Cozy.Text(text, 22f, Cozy.WoodDark, bold: true));
            if (back != null) card.Add(Cozy.Button("Voltar ao menu", back, Cozy.CreamDark, 15f));
            _menu.Add(card);
        }

        Label _genTitle, _genDetail;
        Label _layerLabel;
        CameraRig _rig;
        CameraRig Rig => _rig != null ? _rig : _rig = _camera != null ? _camera.GetComponent<CameraRig>() : null;

        /// <summary>The world-generation screen: a title, the map being painted and a line of detail.</summary>
        public void ShowWorldGen(WorldGenMap map, string title)
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            var card = Cozy.Panel(new VisualElement(), 20f);
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Banner("Um novo vale", 24f));
            _genTitle = Cozy.Text(title, 18f, Cozy.WoodDark, bold: true);
            _genTitle.style.marginTop = 8;
            _genTitle.style.marginBottom = 8;
            card.Add(_genTitle);
            var frame = new VisualElement();
            frame.style.width = frame.style.height = 420;
            Cozy.Border(frame, Cozy.WoodDark, 3f, 0f);
            var image = new Image { image = map.Texture, scaleMode = ScaleMode.StretchToFill };
            image.style.flexGrow = 1;
            // North (+z) up: the texture's first row is the south edge, as UI images draw it.
            frame.Add(image);
            card.Add(frame);
            _genDetail = Cozy.Text("", 13f, Cozy.InkSoft);
            _genDetail.style.marginTop = 8;
            card.Add(_genDetail);
            _menu.Add(card);
        }

        /// <summary>
        /// The whole world, painted, before the camp is chosen: the nine regions, the one where the
        /// camera will start lit and marked. A click on the map moves there (to open land near
        /// it), and the text says which region it is and what it holds.
        /// </summary>
        public void ShowWorldPreview(WorldGenMap map, string region, System.Func<int2, string> moveTo, System.Action go, System.Action back, string places = null)
        {
            MenuBackdrop();
            var card = Cozy.Panel(new VisualElement(), 20f);
            card.style.maxWidth = Length.Percent(94);
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Title("Escolher região", 34f));
            var body = Cozy.Row(0);
            body.style.alignItems = Align.Stretch;
            body.style.justifyContent = Justify.Center;
            body.style.flexWrap = Wrap.Wrap;
            body.style.marginTop = 12;
            card.Add(body);
            var frame = new VisualElement();
            frame.style.width = frame.style.height = 420;
            Cozy.Border(frame, Cozy.WoodDark, 3f, 0f);
            var image = new Image { image = map.Texture, scaleMode = ScaleMode.StretchToFill };
            image.style.flexGrow = 1;
            frame.Add(image);
            // Compass letters at the edges (north up).
            foreach ((string letter, float x, float y) in new[] { ("N", 0.5f, 0f), ("S", 0.5f, 1f), ("O", 0f, 0.5f), ("L", 1f, 0.5f) })
            {
                Label l = Cozy.Text(letter, 13f, Cozy.Creme, bold: true);
                l.pickingMode = PickingMode.Ignore;
                l.style.position = Position.Absolute;
                l.style.left = Length.Percent(x * 100f);
                l.style.top = Length.Percent(y * 100f);
                l.style.translate = new Translate(Length.Percent(x <= 0f ? 20f : x >= 1f ? -120f : -50f), Length.Percent(y <= 0f ? 10f : y >= 1f ? -110f : -50f));
                frame.Add(l);
            }
            body.Add(frame);
            var details = Cozy.Column();
            details.style.width = 260;
            details.style.marginLeft = 12;
            details.style.paddingLeft = details.style.paddingRight = 12;
            details.style.paddingTop = details.style.paddingBottom = 10;
            details.style.backgroundColor = Cozy.Paper;
            Cozy.Border(details, Cozy.Moldura, 2);
            var hint = Cozy.Text("Clique no mapa para mudar de região.", 14f, Cozy.InkSoft);
            hint.style.marginBottom = 12;
            details.Add(hint);
            Label where = Cozy.Text(region, 15f, Cozy.Creme, bold: true);
            details.Add(where);
            details.Add(Cozy.Grow());
            if (places != null) details.Add(Cozy.Text(places, 14f, Cozy.Creme)); // o que este mundo tem (as garantias)
            var next = Cozy.Text("Você vai escolher o local da vila no terreno.", 13f, Cozy.InkSoft);
            next.style.marginTop = 12;
            details.Add(next);
            body.Add(details);
            image.RegisterCallback<PointerDownEvent>(e =>
            {
                float w = image.resolvedStyle.width, h = image.resolvedStyle.height;
                if (w <= 0f || h <= 0f) return;
                // North (+z) up: the top of the picture is the far end of z.
                var voxel = new int2((int)(e.localPosition.x / w * map.SizeInVoxels.x), (int)((1f - e.localPosition.y / h) * map.SizeInVoxels.y));
                where.text = moveTo(voxel);
                Sounds.Ui("select", 0.4f);
            });
            var buttons = Cozy.Row(0);
            buttons.style.marginTop = 12;
            buttons.style.alignSelf = Align.Stretch;
            buttons.style.justifyContent = Justify.SpaceBetween;
            buttons.Add(Cozy.Button("Voltar ao menu", back, Cozy.CreamDark, 15f));
            Button goButton = Cozy.Button("Explorar região", go, Cozy.Sage, 17f);
            goButton.style.height = 40;
            buttons.Add(goButton);
            card.Add(buttons);
            _menu.Add(card);
        }

        /// <summary>The world-generation screen's current title (tests follow the stages with it).</summary>
        public string WorldGenTitle => _genTitle != null && _genTitle.panel != null ? _genTitle.text : "";

        public void SetWorldGenText(string title, string detail)
        {
            if (_genTitle != null && title != null) _genTitle.text = title;
            if (_genDetail != null && detail != null) _genDetail.text = detail;
        }

        public void ShowGame()
        {
            ChoosingBanner = false;
            _statusOverride = null;
            _menu.Clear();
            _menu.style.display = DisplayStyle.None;
            _menu.pickingMode = PickingMode.Ignore;
            _hud.style.display = DisplayStyle.Flex;
            ToolController.Instance?.SetTool(Tool.Select);
            ResetBulletins();
            LimparMapa(); // EXTRA-4
        }

        // ------------------------------------------------------------------ HUD

        float _speedBeforePause = 1f;

        public bool Paused => _pause != null && _pause.style.display == DisplayStyle.Flex;

        public void TogglePause()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyDefeat>(colony)) return;
            ColonyClock clock = em.GetComponentData<ColonyClock>(colony);
            Sounds.Ui(Paused ? "close" : "open", 0.4f);
            if (Paused)
            {
                _pause.style.display = DisplayStyle.None;
                SetSpeed(_speedBeforePause);
                return;
            }
            _speedBeforePause = clock.TimeScale > 0f ? clock.TimeScale : 1f;
            SetSpeed(0f);
            ShowPauseCard(help: false);
        }

        bool _defeatShown;

        VisualElement _dangerCard;

        void UpdateAttackNotice()
        {
            Entity colony = Colony.Ensure(Em);
            if (Paused || _dangerCard?.panel != null || !Em.HasBuffer<ColonyMessage>(colony)) return;
            var log = Em.GetBuffer<ColonyMessage>(colony);
            for (int i = log.Length - 1; i >= 0; i--)
            {
                var message = log[i];
                if (!message.PauseOnArrival) continue;
                message.PauseOnArrival = false;
                log[i] = message;
                if (Em.GetComponentData<WorldTime>(colony).Seconds - message.Time > 10) continue;
                float resume = Em.GetComponentData<ColonyClock>(colony).TimeScale;
                if (resume <= 0f) resume = 1f;
                SetSpeed(0f);
                ShowDangerCard(message, resume);
                message.Quiet = true; // o alerta sob o relógio já o mostra: não vira também cartão à esquerda
                log = Em.GetBuffer<ColonyMessage>(colony);
                log[i] = message;
                return;
            }
        }

        /// <summary>The danger card (paused by whoever shows it the first time): what happened and
        /// the choices — see it, see who, defend, go on.</summary>
        void ShowDangerCard(ColonyMessage message, float resume)
        {
            Entity colony = Colony.Ensure(Em);
            var card = _dangerCard = Cozy.Panel(new VisualElement(), 14f);
            card.style.position = Position.Absolute;
            card.style.top = TopoLivre;
            card.style.left = Length.Percent(50);
            card.style.translate = new Translate(Length.Percent(-50), 0);
            card.style.width = 500;
            card.style.maxWidth = Length.Percent(95);
            card.style.backgroundColor = (Color)new Color32(123, 39, 35, 255);
            bool paused = Em.GetComponentData<ColonyClock>(colony).TimeScale <= 0f;
            card.Add(Cozy.Txt(paused ? "PERIGO   ·   Jogo pausado" : "PERIGO", 13, Cozy.Mel));
            card.Add(Cozy.Txt(message.Text.ToString(), 16, Cozy.Creme, wrap: true));
            var actions = Cozy.Row(0);
            actions.style.flexWrap = Wrap.Wrap;
            actions.Add(Cozy.Button("Ver no mapa", () =>
            {
                CloseWindow();
                Rig?.MoveTo((float3)message.At + 0.5f);
                card.RemoveFromHierarchy();
            }, Cozy.Honey, 12));
            if (message.Who > 0)
                actions.Add(Cozy.Button("Ver morador", () =>
                {
                    Entity v = ColonyLog.Find(Em, message.Who);
                    if (v != Entity.Null) OpenSheet(v);
                    card.RemoveFromHierarchy();
                }, Cozy.CreamDark, 12));
            var victim = message.Who > 0 ? ColonyLog.Find(Em, message.Who) : Entity.Null;
            if (victim != Entity.Null && Em.HasComponent<VillagerBody>(victim) &&
                !Em.HasComponent<KnockedOut>(victim) && Defense.FacesThreat(Em, victim))
            {
                var guard = Cozy.Button("Defender-se", () =>
                {
                    if (Defense.Guard(Em, victim, Em.GetComponentData<WorldTime>(colony).Seconds))
                        SetSpeed(resume);
                    else card.RemoveFromHierarchy();
                }, Cozy.Honey, 12);
                guard.name = "guard-victim";
                guard.tooltip = "Recebe metade do dano por 10 segundos.";
                actions.Add(guard);
            }
            actions.Add(Cozy.Button("Continuar", () => SetSpeed(resume), Cozy.CreamDark, 12));
            card.Add(actions);
            // The stack under the clock keeps it once the card is gone (never both at once): a click
            // opens it again, without pausing; the card's choices are the same as before.
            string key = $"perigo-{message.Time:0.##}-{message.Who}";
            TirarAlerta(key);
            card.RegisterCallback<DetachFromPanelEvent>(_ => _hud.schedule.Execute(() =>
            {
                if (_dangerCard != card && _dangerCard?.panel != null) return; // aberto de novo
                Alertar(key, "aviso", message.Text.ToString(), true, message.Time + WorldTime.DayLength / 4.0, () =>
                {
                    float now = Em.GetComponentData<ColonyClock>(Colony.Ensure(Em)).TimeScale;
                    _dangerCard?.RemoveFromHierarchy();
                    ShowDangerCard(message, now > 0f ? now : 1f);
                });
            }));
            _hud.Add(card);
        }

        void ShowDefeat()
        {
            _defeatShown = true;
            SetSpeed(0f);
            CloseWindow();
            _pause.Clear();
            _pause.style.display = DisplayStyle.Flex;
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.style.width = 440;
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Banner("A vila caiu", 26f));
            card.Add(Cozy.Text("O chefe orc tomou o estandarte.", 16f, Cozy.Creme));
            card.Add(Cozy.Text("Seu último salvamento foi preservado.", 14f, Cozy.Creme));
            card.Add(Cozy.Button("Voltar ao menu", GameBootstrap.ReturnToMenu, Cozy.Honey, 16f));
            _pause.Add(card);
        }

        void ShowPauseCard(bool help)
        {
            _pause.Clear();
            _pause.style.display = DisplayStyle.Flex;
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.style.width = help ? 760 : 470;
            card.style.maxWidth = Length.Percent(94);
            card.style.maxHeight = Length.Percent(92);
            card.style.alignItems = Align.Center;
            var title = Cozy.Title(help ? "Como jogar" : "Jogo pausado", 32f);
            title.style.marginBottom = 14;
            card.Add(title);
            if (help)
            {
                var guide = new ScrollView(ScrollViewMode.Vertical);
                Cozy.StyleScroll(guide);
                guide.style.alignSelf = Align.Stretch;
                guide.style.flexShrink = 1;
                guide.style.marginBottom = 10;
                card.Add(guide);
                string[] lines =
                {
                    $"Câmera: {K(GameAction.CameraForward)}{K(GameAction.CameraLeft)}{K(GameAction.CameraBack)}{K(GameAction.CameraRight)} ou as setas movem, e a roda do mouse aproxima. Para girar e inclinar, segure o botão direito e arraste, ou use {K(GameAction.TurnLeft)} e {K(GameAction.TurnRight)}.",
                    $"Barra de baixo: Cidade ({K(GameAction.City)}), Moradores ({K(GameAction.Citizens)}), Construir ({K(GameAction.Build)}), Colocar ({K(GameAction.Place)}), Colher ({K(GameAction.Chop)}), Zonas ({K(GameAction.Zones)}), Ofícios ({K(GameAction.Trades)}), Vizinhos ({K(GameAction.Neighbours)}), Diário ({K(GameAction.Diary)}). Velocidade: {K(GameAction.Pause)} a {K(GameAction.Speed3)}. As teclas mudam em Pausa › Atalhos.",
                    $"Subterrâneo: {K(GameAction.LayerDown)} e {K(GameAction.LayerUp)} (ou Page Down / Page Up, ou Ctrl + roda) cortam a vista em camadas; Home volta à superfície. Cavernas só aparecem depois que um aldeão passa por lá.",
                    "Aldeões: clique num deles para abrir o quadro no canto de baixo, à esquerda. Na Ficha você vê os atributos e as necessidades e troca o ofício.",
                    $"Nomes: passe o mouse num aldeão para ver o nome dele. Segure Alt para ver todos, ou aperte {K(GameAction.Names)} para deixar todos sempre à vista.",
                    $"Casas: {K(GameAction.BuildingView)} esconde os telhados das casas prontas. Aperte outra vez para baixar as paredes e mais uma para voltar ao normal.",
                    $"Seguir: {K(GameAction.Follow)} acompanha o aldeão selecionado, e o duplo clique no rosto dele na lista de Moradores faz o mesmo. Mova a câmera para soltar.",
                    $"Minimapa: {K(GameAction.Minimap)} recolhe e abre, e a roda do mouse sobre ele troca a escala. Um clique leva a câmera até lá, dois abrem o mapa grande.",
                    "Andares: na superfície, Page Up corta a vista acima do térreo. Com Shift, a vista sobe um andar inteiro.",
                    "Ofícios precisam da ferramenta correspondente no estoque: enxada (fazendeiro), serrote (carpinteiro), concha (cozinheiro), martelo (ferreiro). Qualquer morador pode cortar árvores e minerar quando autorizado.",
                    "Estoque: arraste no chão. Os aldeões guardam ali o que colhem e buscam ali o que precisam.",
                    "Cortar / Colher / Escavar: arraste sobre árvores, arbustos ou rocha. Campo: arraste na terra para o fazendeiro plantar trigo.",
                    "Casa: escolha o tamanho e clique no chão. Os aldeões trazem toras, montam andaimes e constroem.",
                    $"Oficinas e móveis: a bancada faz ferramentas e móveis de madeira; o forno faz pão; o moinho faz farinha. {K(GameAction.Rotate)} gira o objeto.",
                    "Ofícios: escolha a receita e a quantidade, ou mande repetir ou manter um número no estoque. Se faltar material, a vila faz o pedido sozinha.",
                    "Vizinhos: comerciantes visitam a vila; compre, venda e atenda pedidos para ganhar moedas e amizade.",
                    "Esc ou um clique com o botão direito cancelam a ferramenta. A vila é salva sozinha a cada dia.",
                };
                foreach (string line in lines)
                {
                    var l = Cozy.Text("• " + line, 15f);
                    l.style.marginBottom = 9;
                    l.style.alignSelf = Align.Stretch;
                    guide.Add(l);
                }
                card.Add(Cozy.Button("Voltar", () => ShowPauseCard(help: false), Cozy.Honey, 16f));
            }
            else
            {
                void Action(VisualElement parent, string label, System.Action action, Color color, float height = 40)
                {
                    Button b = Cozy.Button(label, action, color, 16f);
                    b.style.alignSelf = Align.Stretch;
                    b.style.height = height;
                    b.style.flexGrow = 1;
                    parent.Add(b);
                }
                VisualElement Group(float margin)
                {
                    var row = Cozy.Row(0);
                    row.style.alignSelf = Align.Stretch;
                    row.style.marginTop = margin;
                    row.style.flexWrap = Wrap.Wrap;
                    card.Add(row);
                    return row;
                }
                Action(card, "Continuar", TogglePause, Cozy.Sage, 52);
                var saves = Group(9);
                Action(saves, "Salvar", () => { GameBootstrap.Save(); ShowPauseCard(false); }, Cozy.Honey);
                Action(saves, "Salvar como…", ShowSaveAs, Cozy.CreamDark);
                var tools = Group(9);
                Action(tools, "Como jogar", () => ShowPauseCard(help: true), Cozy.CreamDark);
                Action(tools, "Atalhos", ShowKeys, Cozy.CreamDark);
                Action(tools, "Configurações", () => ShowSettings(() => ShowPauseCard(false), _pause), Cozy.CreamDark);
                var leave = Group(14);
                Action(leave, "Salvar e ir ao menu", () => { GameBootstrap.Save(); GameBootstrap.ReturnToMenu(); }, Cozy.Barra);
            }
            _pause.Add(card);
        }

        static string K(GameAction action) => KeyBindings.Label(action);

        /// <summary>The action waiting for its new key, while the keys card listens.</summary>
        GameAction? _rebinding;
        string _keysNote = "";

        /// <summary>The keys card: every action, its key, a button to change it, and the defaults back.</summary>
        void ShowKeys()
        {
            _pause.Clear();
            var card = Cozy.Panel(new VisualElement(), 20f);
            card.style.width = 560;
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Banner("Atalhos", 24f));
            var list = new ScrollView();
            Cozy.StyleScroll(list);
            list.style.maxHeight = 440;
            list.style.width = 520;
            list.style.marginTop = 8;
            // In the enum's order, but half speed with the other speeds (it came later, at the end).
            var actions = new List<GameAction>();
            foreach (GameAction each in System.Enum.GetValues(typeof(GameAction)))
                if (each != GameAction.SpeedHalf) actions.Add(each);
            actions.Insert(actions.IndexOf(GameAction.Speed1), GameAction.SpeedHalf);
            foreach (GameAction action in actions)
            {
                GameAction a = action;
                var row = Cozy.Row(6);
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 3;
                Label name = Cozy.Text(KeyMap.Label(a), 13f, Cozy.Ink);
                name.style.flexGrow = 1;
                row.Add(name);
                bool waiting = _rebinding == a;
                Label key = Cozy.Text(waiting ? "aperte uma tecla…" : K(a), 13f, waiting ? Cozy.Terracotta : Cozy.WoodDark, bold: true);
                key.style.width = 130;
                key.style.unityTextAlign = TextAnchor.MiddleCenter;
                row.Add(key);
                row.Add(Cozy.Button(waiting ? "Cancelar" : "Trocar", () => { _rebinding = waiting ? (GameAction?)null : a; _keysNote = ""; ShowKeys(); }, Cozy.CreamDark, 12f));
                list.Add(row);
            }
            card.Add(list);
            if (_keysNote.Length > 0)
            {
                Label note = Cozy.Text(_keysNote, 12f, Cozy.Terracotta);
                note.style.whiteSpace = WhiteSpace.Normal;
                note.style.marginTop = 6;
                card.Add(note);
            }
            var buttons = Cozy.Row(8);
            buttons.style.marginTop = 10;
            buttons.Add(Cozy.Button("Restaurar padrão", () => { KeyBindings.Map.Reset(); KeyBindings.Save(); _rebinding = null; _keysNote = "Teclas de volta ao padrão."; ShowKeys(); }, Cozy.CreamDark, 14f));
            buttons.Add(Cozy.Button("Voltar", () => { _rebinding = null; _keysNote = ""; ShowPauseCard(false); }, Cozy.Honey, 14f));
            card.Add(buttons);
            _pause.Add(card);
        }

        /// <summary>While the keys card waits, the next key pressed becomes the action's.</summary>
        void ListenForKey()
        {
            if (!_rebinding.HasValue) return;
            Keyboard k = Keyboard.current;
            if (k == null) return;
            if (k.escapeKey.wasPressedThisFrame) { _rebinding = null; _keysNote = ""; ShowKeys(); return; }
            Key? pressed = KeyBindings.AnyPressed();
            if (!pressed.HasValue) return;
            GameAction action = _rebinding.Value;
            GameAction? taken = KeyBindings.Map.Set(action, pressed.Value.ToString());
            KeyBindings.Save();
            _rebinding = null;
            _keysNote = taken.HasValue
                ? $"{KeyMap.KeyLabel(pressed.Value.ToString())} era de “{KeyMap.Label(taken.Value)}”: as duas trocaram de tecla ({KeyMap.Label(taken.Value)} agora é {K(taken.Value)})."
                : "";
            ShowKeys();
        }

        /// <summary>The pause card asking for a name to save the village under.</summary>
        void ShowSaveAs()
        {
            _pause.Clear();
            var card = Cozy.Panel(new VisualElement(), 22f);
            card.style.width = 380;
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Banner("Salvar como", 24f));
            var field = Cozy.Field(GameBootstrap.CurrentName, 32);
            field.style.width = 300;
            field.style.marginTop = 12;
            card.Add(field);
            var row = Cozy.Row(8);
            row.style.marginTop = 12;
            row.Add(Cozy.Button("Salvar", () => { GameBootstrap.SaveAs(field.value); ShowPauseCard(false); }, Cozy.Honey, 16f));
            row.Add(Cozy.Button("Voltar", () => ShowPauseCard(false), Cozy.CreamDark, 16f));
            card.Add(row);
            _pause.Add(card);
        }

        /// <summary>The list of saves: name, day, people, when; load one or throw it away.</summary>
        public void ShowSaves(List<SaveInfo> saves, System.Action<string> load, System.Action back)
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.style.width = 620;
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Banner("Carregar uma vila", 26f));
            var list = new ScrollView();
            Cozy.StyleScroll(list);
            list.style.maxHeight = 420;
            list.style.width = 570;
            list.style.marginTop = 10;
            if (saves.Count == 0) list.Add(Cozy.Text("Nenhuma vila salva ainda.", 14f, Cozy.InkSoft));
            foreach (SaveInfo save in saves)
            {
                SaveInfo s = save;
                var row = Cozy.Row(6);
                row.style.alignItems = Align.Center;
                row.style.marginBottom = 6;
                row.style.paddingLeft = row.style.paddingRight = 8;
                row.style.paddingTop = row.style.paddingBottom = 6;
                row.style.backgroundColor = Cozy.Paper;
                Cozy.Border(row, s.Auto ? Cozy.CreamDark : Cozy.Wood, 2f, 8f);
                var text = Cozy.Column();
                text.style.flexGrow = 1;
                text.Add(Cozy.Text(s.Name, 15f, Cozy.Ink, bold: true));
                string when = s.Saved == System.DateTime.MinValue ? "" : " · " + s.Saved.ToLocalTime().ToString("dd/MM HH:mm");
                text.Add(Cozy.Text((s.Day > 0 ? $"Dia {s.Day} · {s.People} moradores" : "Vila de antes dos saves com nome") + when, 12f, Cozy.InkSoft));
                row.Add(text);
                row.Add(Cozy.Button("Carregar", () => load(s.Folder), Cozy.Honey, 13f));
                Button delete = null;
                bool armed = false;
                delete = Cozy.Button("Excluir", () =>
                {
                    // A second click confirms: a deleted save cannot come back.
                    if (!armed) { armed = true; delete.text = "Excluir mesmo?"; Cozy.SetActive(delete, true, Cozy.Terracotta); return; }
                    SaveSlots.Delete(s.Folder);
                    ShowSaves(SaveSlots.List(SaveSlots.Root), load, back);
                }, Cozy.CreamDark, 12f);
                row.Add(delete);
                list.Add(row);
            }
            card.Add(list);
            Button backButton = Cozy.Button("Voltar", back, Cozy.CreamDark, 16f);
            backButton.style.marginTop = 10;
            card.Add(backButton);
            _menu.Add(card);
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        void SetSpeed(float scale)
        {
            if (scale > 0f) _dangerCard?.RemoveFromHierarchy();
            if (scale > 0f && Em.HasComponent<ColonyDefeat>(Colony.Ensure(Em))) return;
            GameSpeed.Set(Em, scale); // simulação, água, lava, animações e efeitos: tudo deriva daqui
        }

        // ------------------------------------------------------------------ per frame

        /// <summary>The keys card is waiting for a key (Esc cancels it there, not the pause).</summary>
        public bool Rebinding => _rebinding.HasValue;

        void Update()
        {
            if (_root == null || _root.panel == null) return;
            ListenForKey();
            Vector2 mouse = UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.position.ReadValue() : Vector2.zero;
            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(mouse.x, Screen.height - mouse.y));
            VisualElement picked = _root.panel.Pick(panelPos);
            PointerOverUI = picked != null && picked != _root && picked.pickingMode == PickingMode.Position;
            UpdateTooltip(panelPos, picked);

            UpdateFps();
            UpdateBannerChoice();
            if (!GameBootstrap.Playing || _hud.style.display == DisplayStyle.None) return;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            if (_defeatShown) return;
            if (Em.HasComponent<ColonyDefeat>(Colony.Ensure(Em))) { ShowDefeat(); return; }
            UpdateAttackNotice();
            using (s_tagsMarker.Auto()) UpdateNameTags();
            using (s_balloonsMarker.Auto()) UpdateBalloons();
            using (s_marksMarker.Auto()) UpdateTaskMarks();
            UpdateFieldTag();
            UpdateMarkerTag();
            UpdateCampSheet();
            UpdateDraftHandles();
            UpdatePatrolMap();
            UpdateWay(); // EXTRA-2: a ficha do caminho
            using (s_mapMarker.Auto()) UpdateMapa(); // EXTRA-4: o minimapa, os pinos, a ficha do grupo
            UpdateCaptiveBalloons();
            UpdateMeasure(mouse);
            UpdateBulletins();
            RefreshLayer();
            HandleShortcuts();

            _refresh -= Time.unscaledDeltaTime;
            if (_refresh > 0f) return;
            _refresh = 0.4f;
            using (s_hudMarker.Auto()) RefreshHud();
        }

        Label _tip;
        string _tipText;
        float _tipSince;

        static bool RepeatsText(string tip, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            int tipEnd = tip.Length;
            int textEnd = text.Length;
            while (tipEnd > 0 && (char.IsWhiteSpace(tip[tipEnd - 1]) || tip[tipEnd - 1] == '.')) tipEnd--;
            while (textEnd > 0 && (char.IsWhiteSpace(text[textEnd - 1]) || text[textEnd - 1] == '.')) textEnd--;
            return tipEnd == textEnd && string.Compare(tip, 0, text, 0, tipEnd, System.StringComparison.OrdinalIgnoreCase) == 0;
        }

        static bool RepeatsCaption(string tip, VisualElement owner, TextElement pickedText)
        {
            if (pickedText != null && RepeatsText(tip, pickedText.text)) return true;
            if (owner is TextElement text && RepeatsText(tip, text.text)) return true;
            if (owner is Button)
                foreach (VisualElement child in owner.Children())
                    if (child is Label label && RepeatsText(tip, label.text)) return true;
            return false;
        }

        /// <summary>
        /// The tooltip: UI Toolkit shows an element's tooltip only in the Editor, so the game draws
        /// its own. After a short rest of the pointer on something with a tooltip (or inside it),
        /// a paper card with the text, by the pointer, kept inside the screen. The windows are
        /// redrawn every second or so: the same text under the pointer keeps the card up.
        /// </summary>
        void UpdateTooltip(Vector2 at, VisualElement picked)
        {
            if (_tip == null)
            {
                _tip = Cozy.Txt("", 14f, Cozy.Creme, wrap: true);
                _tip.pickingMode = PickingMode.Ignore;
                _tip.style.position = Position.Absolute;
                _tip.style.maxWidth = 300;
                // The guide's tooltip: the dark card, contorno and its light line.
                _tip.style.backgroundColor = new Color(Cozy.Fundo.r, Cozy.Fundo.g, Cozy.Fundo.b, 0.97f);
                Cozy.Border(_tip, Cozy.Contorno, 3f);
                Cozy.BrilhoInterno(_tip, Cozy.CartaoBrilho, 2f);
                _tip.style.paddingLeft = _tip.style.paddingRight = 12;
                _tip.style.paddingTop = _tip.style.paddingBottom = 7;
                _tip.style.unityTextAlign = TextAnchor.MiddleCenter;
                _tip.style.display = DisplayStyle.None;
                _root.Add(_tip);
            }
            if (_tip.parent != _root || _tip != _root[_root.childCount - 1]) { _tip.RemoveFromHierarchy(); _root.Add(_tip); }
            string text = null;
            VisualElement owner = null;
            TextElement pickedText = picked as TextElement;
            for (VisualElement e = picked; e != null && e != _root; e = e.parent)
            {
                if (!string.IsNullOrWhiteSpace(e.tooltip))
                {
                    if (!RepeatsCaption(e.tooltip, e, pickedText))
                    {
                        text = e.tooltip;
                        owner = e;
                    }
                    break;
                }
                if (e is Button) break;
            }
            if (_tipPinned != null) { text = _tipPinned; at = _tipPinnedAt; }
            if (text != _tipText)
            {
                _tipText = text;
                _tipSince = _tipPinned != null ? -10f : Time.unscaledTime;
                _tip.style.display = DisplayStyle.None;
            }
            if (text == null || Time.unscaledTime - _tipSince < 0.35f) return;
            if (_tip.text != text) _tip.text = text;
            _tip.style.display = DisplayStyle.Flex;
            float w = float.IsNaN(_tip.layout.width) ? 200f : _tip.layout.width;
            float h = float.IsNaN(_tip.layout.height) ? 30f : _tip.layout.height;
            float screenW = _root.layout.width, screenH = _root.layout.height;
            float x, y;
            if (owner != null && _tipPinned == null)
            {
                Rect b = owner.worldBound;
                x = Mathf.Max(4f, Mathf.Min(b.center.x - w * 0.5f, screenW - w - 4f));
                y = b.yMin - h - 6f;
                if (y < 4f) y = Mathf.Min(screenH - h - 4f, b.yMax + 6f);
            }
            else
            {
                x = at.x + 16f;
                y = at.y + 20f;
                if (x + w > screenW - 4f) x = Mathf.Max(4f, at.x - w - 8f);
                if (y + h > screenH - 4f) y = Mathf.Max(4f, at.y - h - 8f);
            }
            _tip.style.left = x;
            _tip.style.top = y;
        }

        string _tipPinned;
        Vector2 _tipPinnedAt;

        /// <summary>Captures: show a tooltip at a place as if the pointer rested there (null puts it away).</summary>
        public void PinTooltip(string text, Vector2 at)
        {
            _tipPinned = text;
            _tipPinnedAt = at;
        }

        Label _fps;
        int _fpsFrames;
        float _fpsTime, _fpsWorst;

        /// <summary>X-004: a largura do texto do F3 (px do painel): cabe no canto de baixo à esquerda,
        /// entre a borda e a barra de estandartes, e quebra em linhas em vez de crescer para o lado.</summary>
        const float FpsLargura = 200f;
        /// <summary>X-004: a distância do texto do F3 às bordas do canto (px do painel).</summary>
        const float FpsMargem = 6f;

        /// <summary>
        /// The frames a second over each half second and the slowest frame in it (a hitch shows
        /// there even when the average is high), on top of everything, menus included. F3 or the
        /// settings turn it on and off. X-004: no canto de baixo à esquerda, sob a ficha do
        /// selecionado (que começa em BaseLivre) e ao lado da barra: em cima ficava por cima do
        /// resumo da vila, e ali não cobre o resumo, o relógio nem os alertas.
        /// </summary>
        void UpdateFps()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.f3Key.wasPressedThisFrame && !Cozy.Typing) GameSettings.ShowFps = !GameSettings.ShowFps;
            if (_fps == null)
            {
                _fps = new Label();
                _fps.name = "fps-depuracao";
                _fps.pickingMode = PickingMode.Ignore;
                _fps.style.position = Position.Absolute;
                _fps.style.left = FpsMargem;
                _fps.style.bottom = FpsMargem;
                _fps.style.maxWidth = FpsLargura;
                _fps.style.maxHeight = BaseLivre - 2f * FpsMargem;
                _fps.style.overflow = Overflow.Hidden;
                _fps.style.whiteSpace = WhiteSpace.Normal;
                _fps.style.fontSize = 13;
                _fps.style.color = Cozy.Creme;
                _fps.style.unityFontStyleAndWeight = FontStyle.Bold;
                _fps.style.backgroundColor = new Color(0.16f, 0.11f, 0.08f, 0.7f);
                _fps.style.paddingLeft = _fps.style.paddingRight = 6;
                _fps.style.paddingTop = _fps.style.paddingBottom = 2;
                _root.Add(_fps);
            }
            if (_fps.parent != _root || _fps != _root[_root.childCount - 1]) { _fps.RemoveFromHierarchy(); _root.Add(_fps); }
            _fps.style.display = GameSettings.ShowFps ? DisplayStyle.Flex : DisplayStyle.None;
            float dt = Time.unscaledDeltaTime;
            _fpsFrames++;
            _fpsTime += dt;
            _fpsWorst = Mathf.Max(_fpsWorst, dt);
            if (_fpsTime < 0.5f) return;
            _fps.text = $"{_fpsFrames / _fpsTime:0} FPS · pior {_fpsWorst * 1000f:0} ms" + (GameSettings.ShowFps ? StreamingLine() : "");
            _fpsFrames = 0;
            _fpsTime = 0f;
            _fpsWorst = 0f;
        }

        /// <summary>For the developer (under the frame rate): columns loaded, drawn and only data,
        /// and the stream anchors by kind.</summary>
        static string StreamingLine()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            var anchors = world?.GetExistingSystemManaged<Hearth.Village.StreamAnchorSystem>();
            if (anchors == null) return "";
            anchors.Counts(out int loaded, out int dataOnly, out string kinds);
            return $"\nColunas: {loaded} carregadas · {loaded - dataOnly} desenhadas · {dataOnly} só de dados\nÂncoras: {kinds}";
        }

        // Where the interface's time goes, for the profiler and the benchmarks.
        static readonly Unity.Profiling.ProfilerMarker s_tagsMarker = new Unity.Profiling.ProfilerMarker("GameUI.NameTags");
        static readonly Unity.Profiling.ProfilerMarker s_balloonsMarker = new Unity.Profiling.ProfilerMarker("GameUI.Balloons");
        static readonly Unity.Profiling.ProfilerMarker s_marksMarker = new Unity.Profiling.ProfilerMarker("GameUI.TaskMarks");
        static readonly Unity.Profiling.ProfilerMarker s_mapMarker = new Unity.Profiling.ProfilerMarker("GameUI.Mapa");
        static readonly Unity.Profiling.ProfilerMarker s_hudMarker = new Unity.Profiling.ProfilerMarker("GameUI.RefreshHud");

        // ------------------------------------------------------------------ name tags

        /// <summary>Show every villager's name (V toggles it); otherwise only the one under the
        /// mouse and the selected one, or all of them while Alt is held.</summary>
        bool _showAllNames;

        /// <summary>Whose name shows now (their balloon goes above it).</summary>
        readonly Dictionary<Entity, bool> _nameShown = new Dictionary<Entity, bool>();

        /// <summary>The icon of what holds a villager up (no food, no tool…), for their balloon.</summary>
        static (string Icon, Color Colour) IdleLook(IdleReason reason) => reason switch
        {
            IdleReason.NoFood => ("icons/apple", Cozy.Terracotta),
            IdleReason.NoTool => ("icons/hand", Cozy.Honey),
            IdleReason.StockFull => ("icons/pouch", Cozy.Honey),
            IdleReason.NoPath => ("icons/flag", Cozy.Terracotta),
            IdleReason.Lost => ("icons/person", Cozy.Terracotta),
            _ => ("icons/hourglass", Cozy.InkSoft),
        };

        Label _measure;

        /// <summary>Width × depth next to the cursor while dragging an area (and the house size),
        /// in terracotta with the limit when the area is too big.</summary>
        void UpdateMeasure(Vector2 mouse)
        {
            ToolController tools = ToolController.Instance;
            int2? size = null, limit = null;
            if (tools != null && tools.Dragging) { size = tools.DragSize; limit = tools.DragLimit; }
            else if (tools != null && tools.HouseFootprint.HasValue) size = tools.HouseFootprint;
            if (_measure == null)
            {
                // Uma placa escura junto do cursor: lê-se sobre a grama, a neve e a pedra.
                _measure = Cozy.Txt("", 15f, Cozy.Creme);
                _measure.name = "nota-do-cursor";
                _measure.style.position = Position.Absolute;
                _measure.style.backgroundColor = new Color(Cozy.HudFundo.r, Cozy.HudFundo.g, Cozy.HudFundo.b, 0.92f);
                Cozy.Border(_measure, Cozy.Contorno, 2f);
                _measure.style.paddingLeft = _measure.style.paddingRight = 9;
                _measure.style.paddingTop = _measure.style.paddingBottom = 4;
                _measure.style.whiteSpace = WhiteSpace.Pre;
                _measure.pickingMode = PickingMode.Ignore;
                _tags.Add(_measure);
            }
            // Antes do clique: o custo, quanto cabe ou por que não dá (ToolController.Nota.cs).
            string note = tools == null || Paused ? "" : tools.HouseFootprint.HasValue ? tools.PreviewText ?? "" : tools.Note;
            if (!size.HasValue && note.Length == 0)
            {
                _measure.style.display = DisplayStyle.None;
                return;
            }
            int2 s = size ?? default;
            bool over = limit.HasValue && (s.x > limit.Value.x || s.y > limit.Value.y);
            _measure.text = !size.HasValue ? "" : $"{s.x} × {s.y} · {s.x * s.y} blocos" + (over ? $" · máx. {limit.Value.x} × {limit.Value.y}" : "");
            if (note.Length > 0) _measure.text += (size.HasValue ? "\n" : "") + note;
            bool bad = over || note.Length > 0 && (tools.HouseFootprint.HasValue ? tools.PreviewBad : tools.NoteBad);
            _measure.style.color = bad ? Cozy.Falta : Cozy.Creme;
            _measure.style.display = DisplayStyle.Flex;
            Vector2 at = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(mouse.x, Screen.height - mouse.y));
            _measure.style.left = at.x + 18;
            _measure.style.top = at.y + 14;
        }

        VisualElement _fieldTag;
        int _fieldTagCrop = -1;
        readonly Dictionary<Entity, (VisualElement balloon, Entity who)> _captiveBalloons = new Dictionary<Entity, (VisualElement, Entity)>();

        /// <summary>An orc carrying someone off (their basket shut): a balloon over it with the
        /// face of whoever is inside, so one sees at once who has been taken.</summary>
        void UpdateCaptiveBalloons()
        {
            if (_camera == null) return;
            EntityManager em = Em;
            var seen = new HashSet<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Raider)))
            using (var raiders = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in raiders)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    if (r.Carrying == Entity.Null || !em.Exists(r.Carrying) || !em.HasComponent<Hearth.Village.Villager>(r.Carrying)) continue;
                    if (!Sight.Sees(em, r.Position)) continue; // carried off out of everyone's sight
                    seen.Add(e);
                    if (!_captiveBalloons.TryGetValue(e, out var entry) || entry.who != r.Carrying)
                    {
                        entry.balloon?.RemoveFromHierarchy();
                        entry = (CaptiveBalloon(em.GetComponentData<Hearth.Village.Villager>(r.Carrying)), r.Carrying);
                        _tags.Add(entry.balloon);
                        _captiveBalloons[e] = entry;
                    }
                    Vector3 world = new Vector3(r.Position.x, r.Position.y + CharacterScale.Height + 1.1f, r.Position.z);
                    Vector3 screen = _camera.WorldToScreenPoint(world);
                    bool visible = screen.z > 0f && screen.z < 120f && !ViewSlice.HidesThingAt(r.Position.y);
                    entry.balloon.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!visible) continue;
                    Vector2 panel = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screen.x, Screen.height - screen.y));
                    entry.balloon.style.left = panel.x - 22f;
                    entry.balloon.style.top = panel.y - 52f;
                }
            var gone = new List<Entity>();
            foreach (var pair in _captiveBalloons)
                if (!seen.Contains(pair.Key)) { pair.Value.balloon.RemoveFromHierarchy(); gone.Add(pair.Key); }
            foreach (Entity e in gone) _captiveBalloons.Remove(e);
        }

        /// <summary>A light square with a dark border and the face inside, a stepped point below
        /// (pixel art: no curves).</summary>
        static VisualElement CaptiveBalloon(Hearth.Village.Villager who)
        {
            var balloon = new VisualElement { pickingMode = PickingMode.Ignore };
            balloon.style.position = Position.Absolute;
            balloon.style.alignItems = Align.Center;
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.width = box.style.height = 44;
            box.style.backgroundColor = Cozy.Paper;
            box.style.alignItems = Align.Center;
            box.style.justifyContent = Justify.Center;
            Cozy.Border(box, Cozy.Barra, 3f, 2f);
            VisualElement face = Portraits.Element(who.VisualLook, who.Profession, 36f);
            face.pickingMode = PickingMode.Ignore;
            box.Add(face);
            box.tooltip = who.Name.ToString();
            balloon.Add(box);
            // The point: two steps narrowing down to the orc.
            foreach (int w in new[] { 12, 6 })
            {
                var step = new VisualElement { pickingMode = PickingMode.Ignore };
                step.style.width = w;
                step.style.height = 4;
                step.style.backgroundColor = Cozy.Barra;
                balloon.Add(step);
            }
            return balloon;
        }

        /// <summary>With the pointer over a field: a little tag above it with what it grows (its
        /// harvest's icon and name), so one can tell the fields apart at a glance.</summary>
        void UpdateFieldTag()
        {
            ToolController tools = ToolController.Instance;
            Field over = default;
            bool found = false;
            if (_camera != null && tools != null && tools.HasHover && tools.Current == Tool.Select && !PointerOverUI && !Paused)
            {
                Entity field = Zones.FieldAt(Em, tools.HoverVoxel + new int3(0, 1, 0));
                found = field != Entity.Null;
                if (found) over = Em.GetComponentData<Field>(field);
            }
            if (!found)
            {
                if (_fieldTag != null) _fieldTag.style.display = DisplayStyle.None;
                return;
            }
            if (_fieldTag == null || _fieldTagCrop != (int)over.Crop)
            {
                _fieldTag?.RemoveFromHierarchy();
                _fieldTag = Cozy.Panel(Cozy.Row(4), 4f);
                _fieldTag.style.position = Position.Absolute;
                _fieldTag.style.alignItems = Align.Center;
                _fieldTag.pickingMode = PickingMode.Ignore;
                if (over.Crop != Crop.Fallow)
                    _fieldTag.Add(Cozy.ItemIcon(Crops.Yield(over.Crop, out _), 20f));
                _fieldTag.Add(Cozy.Text(Capital(Crops.Name(over.Crop)), 13f, Cozy.Creme, bold: true));
                _fieldTag.Query<VisualElement>().ForEach(e => e.pickingMode = PickingMode.Ignore);
                _tags.Add(_fieldTag);
                _fieldTagCrop = (int)over.Crop;
            }
            // Above the middle of the field.
            var world = new Vector3(over.Min.x + over.Size.x * 0.5f, over.Min.y + 2.2f, over.Min.z + over.Size.y * 0.5f);
            Vector3 screen = _camera.WorldToScreenPoint(world);
            if (screen.z <= 0f)
            {
                _fieldTag.style.display = DisplayStyle.None;
                return;
            }
            Vector2 panel = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screen.x, Screen.height - screen.y));
            _fieldTag.style.display = DisplayStyle.Flex;
            float width = _fieldTag.resolvedStyle.width;
            _fieldTag.style.left = panel.x - (float.IsNaN(width) ? 40f : width * 0.5f);
            _fieldTag.style.top = panel.y - 24f;
        }

        void UpdateNameTags()
        {
            if (_camera == null) return;
            EntityManager em = Em;
            Keyboard keys = Keyboard.current;
            if (keys != null && !Paused && !_rebinding.HasValue && KeyBindings.Pressed(GameAction.Names)) _showAllNames = !_showAllNames;
            if (keys != null && !Paused && !_rebinding.HasValue && KeyBindings.Pressed(GameAction.BuildingView))
            {
                // V: whole houses, without roofs, low walls, whole again.
                BuildingView.Set(em, BuildingView.Next(BuildingView.Mode));
                if (ToolController.Instance != null) ToolController.Instance.Message = BuildingView.Name(BuildingView.Mode) + $" ({KeyBindings.Label(GameAction.BuildingView)})";
            }
            bool showAll = _showAllNames || (keys != null && keys.altKey.isPressed);
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            var seen = new HashSet<Entity>();
            foreach (Entity v in all)
            {
                seen.Add(v);
                if (!_nameTags.TryGetValue(v, out Label tag))
                {
                    Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                    tag = Cozy.Text(villager.Name.ToString() + (villager.IsTrader ? " (comerciante)" : ""), 12f, villager.IsTrader ? Cozy.Honey : Cozy.Creme, bold: true);
                    tag.style.position = Position.Absolute;
                    tag.style.textShadow = new TextShadow { offset = new Vector2(1, 1), blurRadius = 2, color = new Color(0, 0, 0, 0.7f) };
                    tag.pickingMode = PickingMode.Ignore;
                    _tags.Add(tag);
                    _nameTags[v] = tag;
                }
                Vector3 world = (Vector3)(float3)em.GetComponentData<VillagerBody>(v).Position + new Vector3(0, CharacterScale.Height + 0.6f, 0);
                Vector3 screen = _camera.WorldToScreenPoint(world);
                bool visible = screen.z > 0 && screen.z < 90f && !ViewSlice.HidesThingAt(world.y - CharacterScale.Height)
                               && (showAll || v == ToolController.HoverVillager || v == ColonyRenderSystem.Selected);
                tag.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                bool onScreen = screen.z > 0 && screen.z < 90f && !ViewSlice.HidesThingAt(world.y - CharacterScale.Height);
                Vector2 panel = onScreen ? RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screen.x, Screen.height - screen.y)) : default;

                // Their balloons (thoughts, chats, moods, the market) are VillagerBalloons'; they
                // sit above the name when it shows.
                _nameShown[v] = visible;

                if (!visible) continue;
                tag.style.left = panel.x - 30;
                tag.style.top = panel.y - 10;
            }
            var gone = new List<Entity>();
            foreach (var pair in _nameTags) if (!seen.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (Entity e in gone)
            {
                _nameTags[e].RemoveFromHierarchy();
                _nameTags.Remove(e);
                _nameShown.Remove(e);
            }
        }
    }
}
