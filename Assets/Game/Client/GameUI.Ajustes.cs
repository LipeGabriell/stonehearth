using System;
using Hearth.Village;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        static readonly (string Title, string Icon, string Cloth)[] SettingsTabs =
        {
            ("Imagem", "olho", "Azul"), ("Ambiente", "folha", "Mar"),
            ("Som e brilho", "sol", "Sol"), ("Atalhos", "teclado", "Vinho"),
            ("Avançado", "engrenagem", "Azul"),
        };

        static readonly Color SettingsInk = Cozy.Hex(0x513225);
        static readonly Color SettingsJade = Cozy.Hex(0x216863);
        static readonly Color SettingsPaper = Cozy.Hex(0xFFF2D0);
        static readonly Color SettingsEdge = Cozy.Hex(0xBC9055);

        public void ShowSettings(Action back, VisualElement host = null)
        {
            if (host == null)
            {
                MenuBackdrop();
                host = _menu;
            }
            else host.Clear();

            var root = new VisualElement { name = "livro-configuracoes" };
            root.style.width = 1490;
            root.style.height = 838;
            root.style.flexShrink = 0;
            host.Add(root);
            void Fit()
            {
                float ratio = Mathf.Min(host.contentRect.width * .97f / 1490f, host.contentRect.height * .97f / 838f);
                if (ratio > 0f) root.style.scale = new Scale(new Vector3(ratio, ratio, 1f));
            }
            EventCallback<GeometryChangedEvent> resize = _ => Fit();
            host.RegisterCallback(resize);
            root.RegisterCallback<DetachFromPanelEvent>(_ => host.UnregisterCallback(resize));
            Fit();

            GameSettings.Draft draft = GameSettings.CurrentDraft;
            KeyMap keys = KeyMap.Load(KeyBindings.Map.Save());
            int category = 0;
            int comparison = 0;
            bool turning = false;
            GameAction? waiting = null;
            TypeBox keyCapture = null;
            string status = "";
            int captureFrame = -1;
            Label statusLabel = null;
            var page = new VisualElement { pickingMode = PickingMode.Ignore };
            var tabs = new VisualElement { pickingMode = PickingMode.Ignore };

            AtlasLabel(root, "Configurações", 435, 7, 620, 111, 65, Cozy.Creme);
            var book = Illustration("AtlasLivro", 1330, 568);
            book.scaleMode = ScaleMode.StretchToFill;
            AtlasAt(root, book, 80, 133, 1330, 568);
            // A página fica na frente dos marcadores, escondendo a base de cada tecido.
            AtlasAt(root, tabs, 0, 0, 1490, 838);
            AtlasAt(root, page, 0, 0, 1490, 700);
            AtlasAt(root, AtlasButton("‹  Voltar", back, Cozy.Madeira, Cozy.Creme), 24, 767, 155, 48);
            AtlasAt(root, AtlasButton("Restaurar padrões", () =>
            {
                draft = GameSettings.DefaultDraft;
                keys.Reset();
                waiting = null;
                status = "Padrões prontos para aplicar";
                Redraw();
            }, Cozy.Madeira, Cozy.Creme), 1086, 767, 225, 48);
            AtlasAt(root, AtlasButton("Aplicar", () =>
            {
                GameSettings.Commit(draft);
                ApplyKeyDraft(keys);
                draft = GameSettings.CurrentDraft;
                status = "Alterações aplicadas";
                statusLabel.text = status;
            }, Cozy.Mel, Cozy.Tinta), 1325, 767, 140, 48);

            void Changed()
            {
                status = "Alterações por aplicar";
                if (statusLabel != null) statusLabel.text = status;
            }

            void DrawTabs()
            {
                tabs.Clear();
                for (int i = 0; i < SettingsTabs.Length; i++)
                {
                    int target = i;
                    bool active = target == category;
                    var tab = AtlasButton("", () => Turn(target), Color.clear, Cozy.Creme);
                    tab.name = "categoria-configuracoes-" + i;
                    tab.tooltip = SettingsTabs[i].Title;
                    tab.style.paddingLeft = tab.style.paddingRight = tab.style.paddingTop = tab.style.paddingBottom = 0;
                    var cloth = Illustration("Faixa" + SettingsTabs[i].Cloth, 163, 72);
                    cloth.scaleMode = ScaleMode.StretchToFill;
                    AtlasAt(tab, cloth, 0, 0, 163, 72);
                    var icon = Cozy.Icon("icons/" + SettingsTabs[i].Icon, Cozy.Creme, 27);
                    icon.pickingMode = PickingMode.Ignore;
                    AtlasAt(tab, icon, 68, 8, 27, 27);
                    var text = SettingsLabel(SettingsTabs[i].Title, 16, Cozy.Creme);
                    text.style.unityTextAlign = TextAnchor.MiddleCenter;
                    AtlasAt(tab, text, 4, 35, 155, 24);
                    if (active) AtlasAt(tab, SettingsBlock(Cozy.Mel), 9, 3, 145, 3);
                    AtlasAt(tabs, tab, 324 + i * 171, active ? 682 : 689, 163, 72);
                }
            }

            void Turn(int target)
            {
                if (turning || target == category) return;
                turning = true;
                waiting = null;
                Sounds.Ui("book", .42f);
                var sheet = SettingsBlock(SettingsPaper);
                sheet.pickingMode = PickingMode.Position;
                Cozy.Border(sheet, SettingsEdge, 2);
                AtlasAt(root, sheet, 744, 159, 608, 512);
                float start = Time.unscaledTime;
                bool flipped = false;
                IVisualElementScheduledItem timer = null;
                timer = sheet.schedule.Execute(() =>
                {
                    float t = Mathf.Clamp01((Time.unscaledTime - start) / .34f);
                    float width = Mathf.Abs(Mathf.Cos(t * Mathf.PI)) * 608;
                    if (t >= .5f && !flipped)
                    {
                        category = target;
                        flipped = true;
                        Redraw();
                    }
                    sheet.style.width = width;
                    sheet.style.left = 744 - (flipped ? width : 0f);
                    sheet.style.opacity = t < .5f ? 1f : Mathf.Lerp(.9f, .15f, (t - .5f) * 2f);
                    if (t >= 1f)
                    {
                        timer.Pause();
                        sheet.RemoveFromHierarchy();
                        turning = false;
                    }
                }).Every(16);
            }

            void Redraw()
            {
                page.Clear();
                DrawTabs();

                var left = new VisualElement();
                var right = new VisualElement();
                AtlasAt(page, left, 142, 163, 535, 502);
                AtlasAt(page, right, 800, 163, 540, 502);
                SettingsHeading(left, category == 3 ? "Teclado e mouse" : "Prévia do vale",
                    category == 3 ? "teclado" : "bussola", "Mar");
                SettingsHeading(right, SettingsTabs[category].Title, SettingsTabs[category].Icon, SettingsTabs[category].Cloth);

                if (category == 3) DrawInputPreview(left);
                else if (category == 4)
                {
                    SettingsNote(left, "Mostrar FPS", 11, 132, 505, 32, 24, SettingsJade);
                    SettingsNote(left, "O contador aparece durante a partida. Use F3 para alternar.", 11, 169, 500, 62);
                    SettingsNote(left, "Bancada de testes", 11, 260, 505, 32, 24, SettingsJade);
                    SettingsNote(left, "Abre com F10. Mundos em que a bancada for usada ficam marcados como mundos de teste.", 11, 306, 510, 70);
                }

                VisualElement preview = new VisualElement();
                if (category < 3) AtlasAt(left, preview, 10, 98, 511, 371);
                void RefreshPreview() { if (category < 3) { preview.Clear(); DrawPreview(preview); } }
                RefreshPreview();

                var rows = new ScrollView(ScrollViewMode.Vertical);
                Cozy.StyleScroll(rows);
                rows.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                rows.verticalScrollerVisibility = ScrollerVisibility.Auto;
                AtlasAt(right, rows, 7, 91, 528, 378);
                statusLabel = SettingsLabel(status, 16, SettingsJade);
                AtlasAt(right, statusLabel, 10, 468, 513, 27);

                VisualElement Row(string label, string help = null)
                {
                    var row = new VisualElement { tooltip = help ?? label };
                    row.style.height = 50;
                    row.style.flexShrink = 0;
                    row.style.flexDirection = FlexDirection.Row;
                    row.style.alignItems = Align.Center;
                    row.style.borderBottomColor = SettingsEdge;
                    row.style.borderBottomWidth = 1f;
                    var name = SettingsLabel(label, 19, SettingsInk);
                    name.style.flexGrow = 1;
                    name.tooltip = help ?? label;
                    row.Add(name);
                    rows.Add(row);
                    return row;
                }

                Label qualityLabel = null;
                void MarkCustom()
                {
                    draft.Picture = GameSettings.Quality.Custom;
                    if (qualityLabel != null) qualityLabel.text = "Personalizada";
                }

                void Choice(string title, string[] items, int selected, Action<int> choose, int focus = -1, string help = null)
                {
                    var row = Row(title, help);
                    int current = selected;
                    Label label = SettingsLabel(items[current], 16, SettingsJade);
                    label.style.width = 150;
                    label.style.unityTextAlign = TextAnchor.MiddleCenter;
                    void Step(int step)
                    {
                        current = (current + step + items.Length) % items.Length;
                        choose(current);
                        label.text = items[current];
                        if (focus >= 0) comparison = focus;
                        Changed();
                        RefreshPreview();
                    }
                    row.Add(SettingsControl("‹", () => Step(-1), 37, "Anterior: " + title));
                    row.Add(label);
                    row.Add(SettingsControl("›", () => Step(1), 37, "Próxima: " + title));
                }

                void Toggle(string title, bool selected, Action<bool> choose, string help = null)
                {
                    var row = Row(title, help);
                    bool active = selected;
                    Button toggle = null;
                    void Paint()
                    {
                        toggle.text = active ? "Ligado" : "Desligado";
                        toggle.style.backgroundColor = active ? SettingsJade : SettingsPaper;
                        toggle.style.color = active ? Cozy.Creme : SettingsInk;
                    }
                    toggle = SettingsControl("", () =>
                    {
                        active = !active;
                        choose(active);
                        Paint();
                        Changed();
                        RefreshPreview();
                    }, 124, title);
                    Paint();
                    row.Add(toggle);
                }

                void Slide(string title, float low, float high, float value, Action<float> set, string help = null)
                {
                    var row = Row(title, help);
                    var slider = new Slider(low, high) { value = value, tooltip = title };
                    slider.style.width = 170;
                    var percent = SettingsLabel($"{Mathf.RoundToInt(value * 100)}%", 16, SettingsJade);
                    percent.style.width = 51;
                    percent.style.unityTextAlign = TextAnchor.MiddleRight;
                    slider.RegisterValueChangedCallback(e =>
                    {
                        set(e.newValue);
                        percent.text = $"{Mathf.RoundToInt(e.newValue * 100)}%";
                        Changed();
                        if (category == 2 && title == "Brilho") RefreshPreview();
                    });
                    row.Add(slider);
                    row.Add(percent);
                }

                if (category == 0)
                {
                    var row = Row("Qualidade");
                    qualityLabel = SettingsLabel(GameSettings.Name(draft.Picture), 14, SettingsJade);
                    qualityLabel.style.marginRight = 9;
                    row.Add(qualityLabel);
                    for (int i = 0; i < 3; i++)
                    {
                        var quality = (GameSettings.Quality)i;
                        row.Add(SettingsControl(GameSettings.Name(quality), () =>
                        {
                            GameSettings.SetPreset(ref draft, quality);
                            comparison = 0;
                            Changed();
                            Redraw();
                        }, 59, GameSettings.Name(quality)));
                    }
                    Slide("Escala de renderização", .5f, 1f, draft.RenderScale, x => { draft.RenderScale = x; MarkCustom(); });
                    Choice("Bordas suaves", new[] { "Desligadas", "2×", "4×" }, draft.Antialias == 4 ? 2 : draft.Antialias == 2 ? 1 : 0,
                        i => { draft.Antialias = 1 << i; MarkCustom(); }, 0);
                    Choice("Distância de visão", new[] { "Perto", "Média", "Longe", "Muito longe" }, draft.ViewDistance, i => draft.ViewDistance = i, 1);
                    Choice("Sombras", new[] { "Desligadas", "Perto", "Média", "Longe" }, draft.Shadows,
                        i => { draft.Shadows = i; MarkCustom(); }, 2);
                    Choice("Limite de FPS", new[] { "Sem limite", "30", "60", "120" },
                        draft.FrameCap switch { 30 => 1, 60 => 2, 120 => 3, _ => 0 },
                        i => draft.FrameCap = i switch { 1 => 30, 2 => 60, 3 => 120, _ => 0 });
                    Toggle("Sincronia vertical", draft.VSync, b => draft.VSync = b, "Sincroniza os quadros com o monitor.");
                }
                else if (category == 1)
                {
                    Toggle("Plantas ao vento", draft.PlantSway, b => { draft.PlantSway = b; MarkCustom(); });
                    Toggle("Rastros do vento", draft.WindStreaks, b => { draft.WindStreaks = b; MarkCustom(); });
                    Choice("Partículas", new[] { "Nenhuma", "Poucas", "Todas" }, draft.Particles, i => { draft.Particles = i; MarkCustom(); });
                    Toggle("Nuvens", draft.Clouds, b => { draft.Clouds = b; MarkCustom(); });
                    Toggle("Sombras das nuvens", draft.CloudShadows, b => { draft.CloudShadows = b; MarkCustom(); });
                }
                else if (category == 2)
                {
                    Slide("Volume geral", 0, 1, draft.Volume, x => draft.Volume = x);
                    Slide("Música", 0, 1, draft.Music, x => draft.Music = x);
                    Slide("Ambiente", 0, 1, draft.Ambience, x => draft.Ambience = x);
                    Slide("Efeitos", 0, 1, draft.Effects, x => draft.Effects = x);
                    Slide("Interface", 0, 1, draft.Interface, x => draft.Interface = x);
                    Slide("Brilho", .7f, 1.3f, draft.Brightness, x => draft.Brightness = x);
                }
                else if (category == 3)
                {
                    var labels = new System.Collections.Generic.Dictionary<GameAction, Button>();
                    foreach (GameAction action in Enum.GetValues(typeof(GameAction)))
                    {
                        GameAction binding = action;
                        var row = Row(KeyMap.Label(action));
                        var button = SettingsControl(keys.LabelOf(binding), () =>
                        {
                            if (waiting == binding) { EndCapture(); return; }
                            waiting = binding;
                            captureFrame = Time.frameCount;
                            statusLabel.text = "Pressione uma tecla ou clique novamente para cancelar.";
                            keyCapture.Type();
                            UpdateBindingLabels();
                        }, 170, "Trocar tecla de " + KeyMap.Label(action));
                        row.Add(button);
                        labels.Add(binding, button);
                    }

                    keyCapture = Cozy.Field("", 1);
                    keyCapture.style.opacity = 0;
                    keyCapture.pickingMode = PickingMode.Ignore;
                    AtlasAt(right, keyCapture, 0, 0, 1, 1);
                    right.RegisterCallback<KeyDownEvent>(e =>
                    {
                        if (!waiting.HasValue || TypeBox.Focused != keyCapture) return;
                        e.StopImmediatePropagation();
                        if (e.keyCode == KeyCode.Escape) right.schedule.Execute(EndCapture).StartingIn(20);
                    }, TrickleDown.TrickleDown);
                    right.schedule.Execute(() =>
                    {
                        if (!waiting.HasValue || Time.frameCount <= captureFrame) return;
                        if (TypeBox.Focused != keyCapture) { EndCapture(); return; }
                        var key = KeyBindings.AnyPressed();
                        if (!key.HasValue) return;
                        // Estas teclas também têm comandos fixos no jogo e não podem ser reutilizadas.
                        if (key.Value is Key.UpArrow or Key.DownArrow or Key.LeftArrow or Key.RightArrow
                            or Key.PageUp or Key.PageDown or Key.Home or Key.F3 or Key.F9 or Key.F10)
                        {
                            statusLabel.text = "Essa tecla já tem um comando fixo. Escolha outra.";
                            return;
                        }
                        GameAction? swapped = keys.Set(waiting.Value, key.Value.ToString());
                        Changed();
                        EndCapture();
                        if (swapped.HasValue) statusLabel.text = "Teclas trocadas com " + KeyMap.Label(swapped.Value);
                        UpdateKeyboardKeys(left, keys);
                    }).Every(16);

                    void EndCapture()
                    {
                        waiting = null;
                        keyCapture.Blur();
                        statusLabel.text = status;
                        UpdateBindingLabels();
                    }

                    void UpdateBindingLabels()
                    {
                        foreach (var pair in labels)
                            pair.Value.text = waiting == pair.Key ? "Aperte uma tecla…" : keys.LabelOf(pair.Key);
                    }
                }
                else
                {
                    if (Hearth.Fighting.TacticsRules.On) Toggle("Chamados na luta", draft.FightCalls, b => draft.FightCalls = b);
                    Toggle("Mostrar FPS", draft.ShowFps, b => draft.ShowFps = b);
                    Toggle("Bancada de testes", draft.Bench, b => draft.Bench = b);
                }
            }

            void DrawPreview(VisualElement parent)
            {
                if (category == 0)
                {
                    int baseline = comparison == 1 ? 4 : comparison == 2 ? 0 : 1;
                    int selected = comparison == 1 ? draft.ViewDistance : comparison == 2 ? draft.Shadows : draft.Antialias;
                    var a = SettingsPicture(parent, 0, 0, 250, 221, "CantoInicio1");
                    var b = SettingsPicture(parent, 261, 0, 250, 221, "CantoInicio1");
                    if (comparison == 1)
                    {
                        SettingsTint(a, new Color(.63f, .71f, .65f, .60f));
                        SettingsTint(b, new Color(.63f, .71f, .65f, .6f - .19f * selected));
                    }
                    else if (comparison == 2)
                    {
                        SettingsShadow(b, 5 + 13 * selected, .23f * Mathf.Clamp01(selected));
                    }
                    else
                    {
                        SettingsTint(a, new Color(.64f, .55f, .43f, .26f));
                        SettingsTint(b, new Color(.64f, .55f, .43f, (.95f - Mathf.Clamp01(draft.RenderScale * selected / 4f)) * .23f));
                    }
                    string title = comparison == 1 ? "Distância de visão" : comparison == 2 ? "Sombras" : "Qualidade de imagem";
                    string before = comparison == 1 ? $"{baseline * 16} blocos" : comparison == 2 ? "Sem sombras" : "Baixa";
                    string after = comparison == 1 ? $"{new[] { 64, 96, 144, 192 }[selected]} blocos"
                        : comparison == 2 ? new[] { "Sem sombras", "Perto", "Média", "Longe" }[selected]
                        : GameSettings.Name(draft.Picture);
                    SettingsNote(parent, before, 0, 227, 250, 34, 18);
                    SettingsNote(parent, after, 261, 227, 250, 34, 18);
                    SettingsNote(parent, title, 0, 271, 511, 29, 22, SettingsJade);
                    SettingsNote(parent, "Comparação ilustrada", 0, 303, 511, 23, 15);
                    string[] comparisons = { "Qualidade", "Distância", "Sombras" };
                    for (int i = 0; i < comparisons.Length; i++)
                    {
                        int selectedComparison = i;
                        var option = SettingsControl(comparisons[i], () =>
                        {
                            comparison = selectedComparison;
                            parent.Clear();
                            DrawPreview(parent);
                        }, 157, "Comparar " + comparisons[i]);
                        if (i == comparison)
                        {
                            option.style.backgroundColor = SettingsJade;
                            option.style.color = Cozy.Creme;
                        }
                        AtlasAt(parent, option, i * 166, 333, 157, 35);
                    }
                }
                else if (category == 1)
                {
                    var scene = SettingsPicture(parent, 0, 0, 511, 263, "CantoInicio0");
                    SettingsWeather(scene, draft);
                    SettingsNote(parent, "Vento e clima", 0, 278, 511, 38, 26, SettingsJade);
                    SettingsNote(parent, "Nesta cena de prévia, a chuva demonstra a quantidade de partículas escolhida.", 0, 322, 511, 48);
                }
                else
                {
                    var day = SettingsPicture(parent, 0, 0, 250, 221, "CantoInicio1");
                    var night = SettingsPicture(parent, 261, 0, 250, 221, "CantoInicio1");
                    SettingsTint(day, draft.Brightness < 1f ? new Color(.19f, .13f, .11f, 1f - draft.Brightness) : new Color(1f, .94f, .74f, draft.Brightness - 1f));
                    SettingsTint(night, new Color(.05f, .10f, .26f, .68f - (draft.Brightness - 1f) * .63f));
                    SettingsNote(parent, "Dia", 0, 227, 250, 34, 18);
                    SettingsNote(parent, "Noite", 261, 227, 250, 34, 18);
                    SettingsNote(parent, "Brilho do vale", 0, 286, 511, 35, 26, SettingsJade);
                    SettingsNote(parent, "O brilho afeta a iluminação do jogo. Os volumes de cada faixa são independentes.", 0, 325, 511, 44);
                }
            }

            void DrawInputPreview(VisualElement left)
            {
                SettingsNote(left, "Mover a câmera", 11, 95, 284, 31, 22, SettingsJade);
                var keyboard = SettingsBlock(Cozy.Madeira);
                Cozy.Border(keyboard, SettingsEdge, 2, 9);
                AtlasAt(left, keyboard, 11, 132, 234, 145);
                for (int i = 0; i < 4; i++)
                {
                    var label = SettingsLabel("", 19, SettingsInk);
                    label.name = "tecla-camera-" + i;
                    label.style.backgroundColor = SettingsPaper;
                    label.style.unityTextAlign = TextAnchor.MiddleCenter;
                    Cozy.Border(label, SettingsEdge, 2, 5);
                    AtlasAt(keyboard, label, i == 0 ? 86 : 25 + (i - 1) * 61, i == 0 ? 20 : 77, 55, 46);
                }
                var mouse = SettingsBlock(Cozy.Madeira);
                Cozy.Border(mouse, SettingsEdge, 2, 30);
                AtlasAt(left, mouse, 331, 110, 92, 150);
                AtlasAt(mouse, SettingsBlock(SettingsPaper), 45, 10, 2, 61);
                AtlasAt(mouse, SettingsBlock(Cozy.Mel), 41, 29, 10, 28);
                AtlasAt(mouse, SettingsBlock(SettingsPaper), 10, 71, 69, 2);
                SettingsNote(left, "Zoom com a roda", 273, 278, 235, 31, 19, SettingsJade);
                SettingsNote(left, "Gire e incline com o botão direito e arraste.", 273, 317, 232, 63);
                SettingsNote(left, "Selecione uma tecla na página direita para trocá-la.", 11, 403, 500, 50);
                UpdateKeyboardKeys(left, keys);
            }

            Redraw();
        }

        static void UpdateKeyboardKeys(VisualElement page, KeyMap map)
        {
            GameAction[] movement = { GameAction.CameraForward, GameAction.CameraLeft, GameAction.CameraBack, GameAction.CameraRight };
            for (int i = 0; i < movement.Length; i++)
                page.Q<Label>("tecla-camera-" + i).text = map.LabelOf(movement[i]);
        }

        static Label SettingsLabel(string text, int size, Color color)
        {
            var label = Cozy.Text(text, size, color, bold: true);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.unityTextAlign = TextAnchor.MiddleLeft;
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        static void SettingsNote(VisualElement parent, string text, int x, int y, int width, int height, int size = 18, Color? color = null) =>
            AtlasAt(parent, SettingsLabel(text, size, color ?? SettingsInk), x, y, width, height);

        static VisualElement SettingsBlock(Color color)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.backgroundColor = color;
            return box;
        }

        static Button SettingsControl(string text, Action choose, float width, string tip)
        {
            var btn = new Button(() => { Sounds.Ui("click", .35f); choose(); }) { text = text, tooltip = tip };
            btn.style.backgroundImage = StyleKeyword.None;
            btn.style.backgroundColor = SettingsPaper;
            btn.style.color = SettingsJade;
            btn.style.width = width;
            btn.style.height = 34;
            btn.style.flexShrink = 0;
            btn.style.fontSize = 15;
            btn.style.unityFontStyleAndWeight = FontStyle.Bold;
            btn.style.paddingLeft = btn.style.paddingRight = 1;
            btn.style.marginLeft = btn.style.marginRight = 1;
            Cozy.Border(btn, SettingsEdge, 2);
            return btn;
        }

        static void SettingsHeading(VisualElement parent, string text, string icon, string cloth)
        {
            AtlasAt(parent, Illustration("Faixa" + cloth, 61, 67), 5, 0, 61, 67);
            AtlasAt(parent, Cozy.Icon("icons/" + icon, Cozy.Creme, 37), 17, 10, 37, 37);
            SettingsNote(parent, text, 81, 10, 450, 49, 32);
            AtlasAt(parent, SettingsBlock(SettingsEdge), 82, 61, 443, 2);
        }

        static VisualElement SettingsPicture(VisualElement parent, int x, int y, int w, int h, string image)
        {
            var frame = SettingsBlock(SettingsInk);
            frame.style.overflow = Overflow.Hidden;
            Cozy.Border(frame, SettingsInk, 3);
            AtlasAt(parent, frame, x, y, w, h);
            var shot = Illustration(image, w, h);
            shot.scaleMode = ScaleMode.ScaleAndCrop;
            AtlasAt(frame, shot, 0, 0, w - 6, h - 6);
            return frame;
        }

        static void SettingsTint(VisualElement frame, Color tint)
        {
            var veil = SettingsBlock(tint);
            veil.style.position = Position.Absolute;
            veil.style.left = veil.style.right = veil.style.top = veil.style.bottom = 0;
            frame.Add(veil);
        }

        static void SettingsShadow(VisualElement frame, int depth, float alpha)
        {
            for (int i = 0; i < 3; i++)
            {
                var shadow = SettingsBlock(new Color(.04f, .07f, .11f, alpha));
                shadow.style.rotate = new Rotate(new Angle(-13f));
                AtlasAt(frame, shadow, 3 + i * 73, 121 + i * 20, 47 + depth * 2, depth);
            }
        }

        static void SettingsWeather(VisualElement scene, GameSettings.Draft draft)
        {
            var cloud = Illustration("NuvemInicio", 240, 132);
            if (draft.Clouds) AtlasAt(scene, cloud, 250, -34, 240, 132);
            var shade = SettingsBlock(new Color(.03f, .08f, .16f, .20f));
            if (draft.Clouds && draft.CloudShadows) AtlasAt(scene, shade, 215, 135, 156, 44);

            var trees = new VisualElement[3];
            for (int i = 0; i < trees.Length; i++)
            {
                var tree = Cozy.Icon("icons/arvore", Cozy.Creme, 47 + i * 7);
                trees[i] = tree;
                tree.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(89), 0);
                AtlasAt(scene, tree, 39 + i * 31, 124 + i * 15, 47 + i * 7, 47 + i * 7);
            }
            var gusts = new VisualElement[draft.WindStreaks ? 4 : 0];
            for (int i = 0; i < gusts.Length; i++)
            {
                gusts[i] = SettingsBlock(new Color(.78f, .92f, .83f, .6f));
                AtlasAt(scene, gusts[i], 0, 93 + i * 29, 30 + i * 7, 2);
            }
            var rain = new VisualElement[draft.Particles == 0 ? 0 : draft.Particles == 1 ? 9 : 25];
            for (int i = 0; i < rain.Length; i++)
            {
                rain[i] = SettingsBlock(new Color(.67f, .84f, .93f, .66f));
                rain[i].style.rotate = new Rotate(new Angle(19f));
                AtlasAt(scene, rain[i], 0, 0, 2, 10 + i % 4 * 3);
            }
            scene.schedule.Execute(() =>
            {
                float now = Time.unscaledTime;
                if (draft.Clouds) cloud.style.left = 210f + 52f * Mathf.Sin(now / 4f);
                if (draft.Clouds && draft.CloudShadows) shade.style.left = 215f + 52f * Mathf.Sin(now / 4f);
                if (draft.PlantSway)
                    for (int i = 0; i < trees.Length; i++)
                        trees[i].style.rotate = new Rotate(new Angle(8f * Mathf.Sin(now * 2.7f + i)));
                for (int i = 0; i < gusts.Length; i++)
                    gusts[i].style.left = Mathf.Repeat(now * (76 + i * 8) + i * 153, 575) - 55;
                for (int i = 0; i < rain.Length; i++)
                    rain[i].style.translate = new Translate(Mathf.Repeat(i * 71 + now * 49, 515), Mathf.Repeat(i * 43 + now * (220 + i * 4), 280) - 16);
            }).Every(45);
        }
    }
}

