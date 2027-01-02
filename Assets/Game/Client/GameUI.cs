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
        public void ShowMenu(System.Action continueGame, System.Action play, System.Action settings, System.Action quit,
            SaveInfo? latest = null, Texture2D photo = null)
        {
            MenuBackdrop(true);
            bool saved = continueGame != null;
            var cover = AtlasCanvas(818, 610);
            var brand = Illustration("MarcaInicio", 622, 155);
            AtlasAt(cover, brand, 98, 0, 622, 155);
            if (saved)
            {
                var view = Illustration("CantoInicio0", 172, 172);
                if (photo != null)
                {
                    view.image = photo;
                    cover.RegisterCallback<DetachFromPanelEvent>(_ => Destroy(photo));
                }
                view.scaleMode = ScaleMode.ScaleAndCrop;
                AtlasAt(cover, view, 128, 272, 172, 172);
            }
            AtlasAt(cover, Illustration(saved ? "AtlasSalvo" : "AtlasNovo", 818, 410), 0, 200, 818, 410);
            AtlasLabel(cover, saved ? latest?.Village ?? latest?.Name ?? "Última partida" : "Um novo começo",
                46, 478, 336, 40, 27, Cozy.Hex(0x254768));
            if (saved && latest.HasValue)
            {
                var info = latest.Value;
                AtlasLabel(cover, $"Dia {info.Day}   •   {info.People} moradores", 46, 520, 336, 35, 20, Cozy.Tinta);
            }
            int pos = 0;
            void Link(string title, System.Action action)
            {
                int y = saved ? 325 + pos * 64 : 334 + pos * 79;
                var hit = AtlasButton(title, action, Color.clear, Color.clear);
                hit.style.backgroundColor = Color.clear;
                hit.RegisterCallback<PointerEnterEvent>(_ => hit.style.backgroundColor = new Color(1, .8f, .3f, .19f));
                hit.RegisterCallback<PointerLeaveEvent>(_ => hit.style.backgroundColor = Color.clear);
                hit.RegisterCallback<FocusInEvent>(_ => Cozy.Border(hit, Brass, 2));
                hit.RegisterCallback<FocusOutEvent>(_ => Cozy.Border(hit, Color.clear, 0));
                AtlasAt(cover, hit, 454, y - 30, 300, 60);
                pos++;
            }
            if (saved) Link("Continuar", continueGame);
            Link(saved ? "Mundos" : "Jogar", play);
            Link("Configurações", settings);
            if (quit != null) Link("Sair", quit);
        }

        VisualElement AtlasCanvas(int width, int height)
        {
            var root = new VisualElement();
            root.style.width = width;
            root.style.height = height;
            root.style.flexShrink = 0;
            _menu.Add(root);
            void Fit()
            {
                float ratio = Mathf.Min(1, _menu.contentRect.width * .96f / width, _menu.contentRect.height * .96f / height);
                if (ratio > 0) root.style.scale = new Scale(new Vector3(ratio, ratio, 1));
            }
            EventCallback<GeometryChangedEvent> resize = _ => Fit();
            _menu.RegisterCallback(resize);
            root.RegisterCallback<DetachFromPanelEvent>(_ => _menu.UnregisterCallback(resize));
            Fit();
            return root;
        }

        static void AtlasAt(VisualElement host, VisualElement e, float x, float y, float w, float h)
        {
            e.style.position = Position.Absolute;
            e.style.left = x; e.style.top = y;
            e.style.width = w; e.style.height = h;
            e.style.marginTop = e.style.marginBottom = e.style.marginLeft = e.style.marginRight = 0;
            host.Add(e);
        }

        static void AtlasLabel(VisualElement host, string value, int x, int y, int w, int h, int size, Color color)
        {
            var label = Cozy.Text(value, size, color, true);
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.overflow = Overflow.Hidden;
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.tooltip = value;
            AtlasAt(host, label, x, y, w, h);
        }

        static Button AtlasButton(string label, System.Action action, Color fill, Color ink)
        {
            var button = new Button(() => { Sounds.Ui("click", .35f); action(); }) { text = label, tooltip = label };
            button.style.backgroundImage = StyleKeyword.None;
            button.style.backgroundColor = fill;
            button.style.color = ink;
            button.style.fontSize = 20;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            Cozy.Border(button, fill.a == 0 ? Color.clear : Cozy.Tinta, fill.a == 0 ? 0 : 3);
            if (fill.a > 0)
            {
                button.RegisterCallback<PointerEnterEvent>(_ => button.style.backgroundColor = Color.Lerp(fill, Color.white, .18f));
                button.RegisterCallback<PointerLeaveEvent>(_ => button.style.backgroundColor = fill);
            }
            return button;
        }

        static Image Illustration(string resource, float width, float height)
        {
            var image = new Image { image = Resources.Load<Texture2D>(resource), scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.style.width = width;
            image.style.height = height;
            return image;
        }

        static readonly Color SeaInk = Cozy.Hex(0x183639), SeaPanel = Cozy.Hex(0x24474A), Brass = Cozy.Hex(0xDCA75B);
        static VisualElement TravelPanel(float padding)
        {
            var panel = new VisualElement();
            panel.style.backgroundColor = SeaInk;
            Cozy.Border(panel, Brass, 3);
            panel.style.paddingLeft = panel.style.paddingRight = padding;
            panel.style.paddingTop = panel.style.paddingBottom = 16;
            return panel;
        }

        static VisualElement Heading(string text, string icon, bool small = false)
        {
            var row = Cozy.Row(0);
            row.style.alignItems = Align.Center;
            row.style.marginBottom = small ? 6 : 10;
            var tag = Illustration(small ? "FaixaMar" : "FaixaVinho", small ? 36 : 48, small ? 48 : 64);
            tag.style.marginTop = small ? -10 : -19;
            tag.style.marginRight = 12;
            var mark = Cozy.Icon("icons/" + icon, Cozy.Creme, small ? 26 : 34);
            tag.style.alignItems = Align.Center;
            tag.style.justifyContent = Justify.Center;
            tag.Add(mark);
            row.Add(tag);
            row.Add(Cozy.Title(text, small ? 22 : 32));
            return row;
        }

        static Button TravelButton(string text, System.Action action, Color? fill = null, float size = 14f)
        {
            bool primary = fill == Cozy.Sage, picked = fill == Cozy.Honey;
            Color tone = primary ? Cozy.Honey : picked ? Cozy.Hex(0x9BE0BA) : Cozy.Hex(0x31595A);
            var b = Cozy.Button(text, action, tone, size);
            Cozy.Border(b, primary ? Cozy.Hex(0xAC692D) : picked ? Cozy.Hex(0x488773) : Cozy.Hex(0x517475), 2);
            b.style.paddingTop = b.style.paddingBottom = 7;
            b.style.color = primary || picked ? Cozy.Tinta : Cozy.Creme;
            return b;
        }

        void MenuBackdrop(bool opening = false)
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            _hud.style.display = DisplayStyle.None;
            _menu.pickingMode = PickingMode.Position;
            _menu.style.backgroundColor = SeaInk;
            _menu.style.alignItems = Align.Center;
            _menu.style.justifyContent = Justify.Center;
            var vista = Illustration("Inicio", 0, 0);
            vista.scaleMode = ScaleMode.ScaleAndCrop;
            vista.style.position = Position.Absolute;
            vista.style.width = vista.style.height = Length.Percent(100);
            vista.style.left = vista.style.top = 0;
            _menu.Add(vista);
            if (opening)
            {
                foreach (var cloud in new[] { (-.08f,.02f,.34f), (.72f,-.09f,.41f), (.61f,.68f,.47f), (-.12f,.60f,.39f) })
                {
                    var mist = Illustration("NuvemInicio", 0, 0);
                    mist.style.position = Position.Absolute;
                    mist.style.width = Length.Percent(100 * cloud.Item3);
                    mist.style.height = Length.Percent(90 * cloud.Item3);
                    mist.style.left = Length.Percent(100 * cloud.Item1);
                    mist.style.top = Length.Percent(100 * cloud.Item2);
                    mist.style.opacity = .89f;
                    mist.usageHints = UsageHints.DynamicTransform;
                    _menu.Add(mist);
                    mist.schedule.Execute(() => mist.style.translate = new Translate(75 * Mathf.Sin(Time.unscaledTime * .06f + cloud.Item2 * 8), 0)).Every(50);
                }
            }
            var veil = new VisualElement { pickingMode = PickingMode.Ignore };
            veil.style.position = Position.Absolute;
            veil.style.left = veil.style.top = veil.style.right = veil.style.bottom = 0;
            veil.style.backgroundColor = new Color(.04f,.1f,.13f,opening ? .14f : .63f);
            _menu.Add(veil);
        }

        /// <summary>A world on the worlds screen: its newest save and the picture taken then.</summary>
        public struct WorldSlot
        {
            public SaveInfo? Save;
            public Texture2D Picture;
        }

        public void ShowWorlds(List<WorldSlot> slots, System.Action<int> play, System.Action<int> create, System.Action<int> delete, System.Action back, System.Action<int> versions = null, int focus = -1)
        {
            MenuBackdrop(true);
            var veil = new VisualElement { pickingMode = PickingMode.Ignore };
            veil.style.backgroundColor = new Color(.04f,.09f,.12f,.44f);
            veil.style.position = Position.Absolute;
            veil.style.left = veil.style.right = veil.style.top = veil.style.bottom = 0;
            _menu.Add(veil);
            var root = AtlasCanvas(1490, 838);
            AtlasAt(root, Illustration("AtlasTitulo",460,120),515,5,460,120);
            AtlasAt(root, AtlasButton("‹  Voltar", back, Cozy.Madeira, Cozy.Creme), 14, 748, 166, 56);
            var binding = Illustration("AtlasMundos", 1240, 560);
            binding.scaleMode = ScaleMode.StretchToFill;
            AtlasAt(root, binding, 125, 150, 1240, 560);
            var pages = new VisualElement();
            AtlasAt(root, pages, 0, 0, 1490, 730);
            var occupied = new List<int>();
            for (int i = 0; i < slots.Count; i++) if (slots[i].Save.HasValue) occupied.Add(i);
            int empty = slots.FindIndex(slot => !slot.Save.HasValue);
            int spread = Mathf.Max(0, occupied.IndexOf(focus) / 2);
            bool turning = false;
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                foreach (var slot in slots) if (slot.Picture != null) Destroy(slot.Picture);
            });
            void Turn(int step)
            {
                if (turning) return;
                turning = true;
                var sheet = new VisualElement { pickingMode = PickingMode.Position };
                sheet.style.backgroundColor = Cozy.Hex(0xF8E2B5);
                Cozy.Border(sheet, Brass, 2);
                AtlasAt(root, sheet, 745, 184, 560, 480);
                float start = Time.unscaledTime;
                bool flipped = false;
                IVisualElementScheduledItem timer = null;
                timer = sheet.schedule.Execute(() =>
                {
                    float t = Mathf.Clamp01((Time.unscaledTime - start) / .42f);
                    float width = Mathf.Abs(Mathf.Cos(t * Mathf.PI)) * 560;
                    bool second = t >= .5f;
                    if (second && !flipped) { spread += step; Render(); flipped = true; }
                    sheet.style.width = width;
                    sheet.style.left = 745 - ((step > 0) == second ? width : 0);
                    if (t >= 1) { timer.Pause(); sheet.RemoveFromHierarchy(); turning = false; }
                }).Every(16);
            }
            void Render()
            {
                pages.Clear();
                for (int j = 0; j < 2; j++)
                {
                    int number = spread * 2 + j;
                    int x = 445 + 600 * j;
                    if (number >= occupied.Count)
                    {
                        if (empty >= 0 && number == occupied.Count)
                        {
                            AtlasAt(pages, Illustration("CantoInicio1", 460, 230), x-230, 237, 460, 230);
                            AtlasAt(pages, AtlasButton("+ Criar mundo", () => create(empty), Cozy.Mel, Cozy.Tinta), x-130, 515, 260, 58);
                        }
                        continue;
                    }
                    int index = occupied[number];
                    var slot = slots[index];
                    var info = slot.Save.Value;
                    var pic = new Image { image = slot.Picture != null ? slot.Picture : Resources.Load<Texture2D>("CantoInicio0"), scaleMode = ScaleMode.ScaleAndCrop };
                    Cozy.Border(pic, Cozy.Tinta, 4);
                    pic.RegisterCallback<ClickEvent>(_ => play(index));
                    AtlasAt(pages, pic, x-245, 215, 490, 195);
                    AtlasAt(pages, Illustration(j == 0 ? "FaixaMar" : "FaixaAzul", 76, 102), x-218, 177, 76, 102);
                    AtlasAt(pages, Cozy.Icon(j == 0 ? "icons/house" : "icons/arvore", Cozy.Creme, 44), x-202, 200, 44, 44);
                    AtlasLabel(pages, info.Village ?? info.Name, x-245, 421, 490, 50, 32, Cozy.Tinta);
                    AtlasLabel(pages, $"Dia {info.Day}   •   {info.People} moradores", x-240, 471, 480, 36, 21, Cozy.Tinta);
                    string date = info.Saved == System.DateTime.MinValue ? "" : info.Saved.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
                    AtlasLabel(pages, date + (info.Test ? "   •   Mundo de testes" : ""), x-240, 509, 480, 34, 18, Cozy.TintaSuave);
                    AtlasAt(pages, AtlasButton("Jogar", () => play(index), Cozy.Mel, Cozy.Tinta), x-184, 564, 175, 55);
                    if (versions != null)
                        AtlasAt(pages, AtlasButton("Versões", () => versions(index), Cozy.Madeira, Cozy.Creme), x+3, 564, 175, 55);
                    Button remove = AtlasButton("", () => ShowDeleteWorld(slot, () => delete(index)), Cozy.TelhaEscura, Cozy.Creme);
                    remove.tooltip = "Excluir mundo";
                    remove.Add(Cozy.Icon("uiicons/lixeira", Color.white, 24));
                    remove.style.alignItems = Align.Center;
                    AtlasAt(pages, remove, x+202, 571, 44, 44);
                    AtlasLabel(pages, (number+1).ToString(), x-22, 625, 44, 32, 16, Cozy.TintaSuave);
                }
                if (empty >= 0)
                {
                    AtlasAt(pages, Illustration("AtlasAba",102,125),1358,255,102,125);
                    var add = AtlasButton("", () => create(empty), Color.clear, Color.clear);
                    add.tooltip = "Novo mundo"; add.style.fontSize = 46;
                    AtlasAt(pages, add, 1358, 255, 102, 125);
                }
                if (spread > 0) AtlasAt(pages, AtlasButton("‹", () => Turn(-1), Cozy.Madeira, Cozy.Creme), 40, 416, 90, 96);
                if ((spread+1)*2 < occupied.Count) AtlasAt(pages, AtlasButton("›", () => Turn(1), Cozy.Madeira, Cozy.Creme), 1360, 416, 90, 96);
            }
            Render();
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

        Label _genTitle, _genDetail;
        Label _layerLabel;
        CameraRig _rig;
        CameraRig Rig => _rig != null ? _rig : _camera != null ? _rig = _camera.GetComponent<CameraRig>() : null;

        public string WorldGenTitle => _genTitle != null && _genTitle.panel != null ? _genTitle.text : "";

        public void SetWorldGenText(string title, string detail)
        {
            if (_genTitle != null && title != null) _genTitle.text = title;
            if (_genDetail != null && detail != null) _genDetail.text = detail;
            if (title != null && _travelFill != null) _travelFill.style.width = 0;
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
                if (_pauseBack != null) { _pauseBack(); return; }
                _pause.Clear();
                _pause.style.display = DisplayStyle.None;
                SetSpeed(_speedBeforePause);
                return;
            }
            _speedBeforePause = clock.TimeScale > 0f ? clock.TimeScale : 1f;
            SetSpeed(0f);
            ShowPauseCard();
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

        void ShowPauseCard()
        {
            _pauseBack = null;
            _rebinding = null;
            _pause.Clear();
            _pause.style.display = DisplayStyle.Flex;
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.style.width = 442;
            card.style.maxWidth = Length.Percent(94);
            card.style.maxHeight = Length.Percent(92);
            card.style.flexShrink = 1;
            card.style.alignItems = Align.Center;
            card.style.alignSelf = Align.FlexEnd;
            card.style.marginRight = Length.Percent(3.75f);
            Color blue = Cozy.Hex(0x254768);
            Color paper = Cozy.Hex(0xFAE7BA);
            Color gold = Cozy.Hex(0xD5AC6C);
            card.style.paddingLeft = card.style.paddingRight = 10;
            card.style.paddingTop = card.style.paddingBottom = 10;
            card.style.backgroundColor = Cozy.Hex(0x53281E);
            Cozy.Border(card, Cozy.Hex(0xDDA354), 5f);

            var page = new VisualElement { name = "pausa-pergaminho" };
            page.style.width = Length.Percent(100);
            page.style.minHeight = 0;
            page.style.flexShrink = 1;
            page.style.backgroundColor = paper;
            page.style.paddingLeft = page.style.paddingRight = 36;
            page.style.paddingTop = 60;
            page.style.paddingBottom = 16;
            Cozy.Border(page, gold, 2f);
            card.Add(page);

            var marker = Illustration("FaixaAzul", 58, 78);
            marker.name = "pausa-marcador-azul";
            marker.style.position = Position.Absolute;
            marker.style.left = 54;
            marker.style.top = 0;
            var markerPause = Cozy.Icon("icons/pausa", Cozy.Mel, 30);
            markerPause.style.position = Position.Absolute;
            markerPause.style.left = 68;
            markerPause.style.top = 22;
            card.Add(marker);
            card.Add(markerPause);

            var title = Cozy.Title("Jogo pausado", 30f, blue);
            title.style.marginBottom = 14;
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            page.Add(title);

            Button Action(string label, string icon, System.Action action, bool primary = false, bool leave = false)
            {
                Color fill = primary ? blue : paper;
                Color ink = primary ? Cozy.Creme : leave ? Cozy.Hex(0x833824) : Cozy.Tinta;
                var b = new Button(() => action?.Invoke()) { text = "", name = "pausa-acao-" + label.ToLowerInvariant().Replace(' ', '-') };
                b.style.flexDirection = FlexDirection.Row;
                b.style.alignItems = Align.Center;
                b.style.justifyContent = Justify.FlexStart;
                b.style.alignSelf = Align.Stretch;
                b.style.height = primary ? 58 : leave ? 56 : 55;
                b.style.minHeight = primary ? 58 : leave ? 56 : 55;
                b.style.flexShrink = 0;
                b.style.marginLeft = b.style.marginRight = b.style.marginTop = b.style.marginBottom = 0;
                b.style.paddingLeft = primary ? 18 : 8;
                b.style.paddingRight = 12;
                b.style.backgroundColor = fill;
                Cozy.Border(b, primary ? Cozy.Hex(0xD5AC6C) : gold, primary ? 3f : 0f, primary ? 12f : 0f);
                var art = Cozy.Icon("icons/" + icon, ink, primary ? 30 : 27);
                art.style.marginRight = 16;
                b.Add(art);
                var text = Cozy.Text(label, primary ? 24 : 20, ink, bold: true);
                text.pickingMode = PickingMode.Ignore;
                text.style.whiteSpace = WhiteSpace.Normal;
                text.style.flexGrow = 1;
                text.style.unityTextAlign = TextAnchor.MiddleCenter;
                b.Add(text);
                Color hover = Color.Lerp(fill, Cozy.Hex(0xFFFFFF), primary ? 0.10f : 0.18f);
                b.RegisterCallback<PointerEnterEvent>(_ => { if (b.enabledInHierarchy) b.style.backgroundColor = hover; });
                b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = fill);
                b.RegisterCallback<ClickEvent>(_ => Sounds.Ui(primary ? "confirm" : "click", 0.35f));
                return b;
            }

            void Rule(VisualElement parent)
            {
                var rule = new VisualElement { pickingMode = PickingMode.Ignore };
                rule.style.height = 1;
                rule.style.alignSelf = Align.Stretch;
                rule.style.marginTop = 7;
                rule.style.marginBottom = 7;
                rule.style.backgroundColor = gold;
                parent.Add(rule);
            }

            Button resume = Action("Continuar", "play", TogglePause, primary: true);
            resume.style.marginBottom = 10;
            page.Add(resume);

            var choices = new ScrollView(ScrollViewMode.Vertical) { name = "pausa-acoes-secundarias" };
            Cozy.StyleScroll(choices);
            choices.style.alignSelf = Align.Stretch;
            choices.style.flexShrink = 1;
            choices.style.minHeight = 0;
            choices.style.maxHeight = 306;
            choices.Add(Action("Salvar", "disquete", () => { GameBootstrap.Save(); ShowPauseCard(); }));
            choices.Add(Action("Salvar como…", "pincel", () => ShowSaveAs()));
            choices.Add(Action("Versões", "disquete", ShowPausedVersions));
            Rule(choices);
            choices.Add(Action("Como jogar", "pergunta", () => ShowGuide(false)));
            choices.Add(Action("Atalhos", "teclado", () => ShowGuide(true)));
            choices.Add(Action("Configurações", "engrenagem", () => ShowSettings(() => ShowPauseCard(), _pause)));
            page.Add(choices);
            Rule(page);
            Button leave = Action("Salvar e ir ao menu", "porta_saida", SaveAndLeave, leave: true);
            page.Add(leave);
            _pause.Add(card);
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
        public bool Rebinding => _rebinding.HasValue || _guideEscapeFrame == Time.frameCount;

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
            StepDraft(); // GameUI.Refeita.cs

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
            KeepOnTop(_tip, _fps);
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

        /// <summary>Over everything else on the screen, except what is given to stand above it: moved only
        /// when something new was put over it (taking it out and in again lays the whole screen out anew).</summary>
        void KeepOnTop(VisualElement e, VisualElement above)
        {
            int at = _root.childCount - 1;
            if (above != null && at >= 0 && _root[at] == above) at--;
            if (at >= 0 && _root[at] == e) return;
            e.RemoveFromHierarchy();
            _root.Add(e);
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
            if (!GameBootstrap.Playing && !GameBootstrap.Choosing)
            {
                if (_fps != null) _fps.style.display = DisplayStyle.None;
                return;
            }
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
            KeepOnTop(_fps, null);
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
            using (var q = Lookup.Of<Raider>(em))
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
            using var q = Lookup.Of<Hearth.Village.Villager, VillagerBody>(em);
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
