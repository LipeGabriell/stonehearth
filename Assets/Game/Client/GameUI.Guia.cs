using System;
using System.Collections.Generic;
using Hearth.Village;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        static readonly string[] GuideTopics = { "Aldeões", "Câmera", "Construção", "Subterrâneo", "Tempo" };
        static readonly string[] ShortcutTopics = { "Vila", "Câmera", "Construção", "Subterrâneo", "Tempo" };
        static readonly string[] GuideIcons = { "people", "olho", "hammer", "escavar", "sol" };
        static readonly int[][] GuideParagraphs =
        {
            new[] { 3, 4, 9, 14, 15 },
            new[] { 0, 6, 7 },
            new[] { 1, 5, 10, 11, 12, 13 },
            new[] { 2, 8 },
            new[] { 16 },
        };

        static readonly GameAction[][] ShortcutGroups =
        {
            new[] { GameAction.City, GameAction.Citizens, GameAction.Trades, GameAction.Neighbours, GameAction.Diary,
                GameAction.Names, GameAction.Defense },
            new[] { GameAction.CameraForward, GameAction.CameraLeft, GameAction.CameraBack, GameAction.CameraRight,
                GameAction.TurnLeft, GameAction.TurnRight, GameAction.Follow, GameAction.OutpostCamera, GameAction.Minimap },
            new[] { GameAction.Build, GameAction.Place, GameAction.Chop, GameAction.Mine, GameAction.Zones,
                GameAction.Stockpile, GameAction.Field, GameAction.Rotate, GameAction.Ladder, GameAction.BuildingView },
            new[] { GameAction.LayerDown, GameAction.LayerUp, GameAction.Surface },
            new[] { GameAction.Pause, GameAction.SpeedHalf, GameAction.Speed1, GameAction.Speed2, GameAction.Speed3 },
        };

        GameAction? _rebinding;
        int _guideCaptureFrame;
        int _guideEscapeFrame = -1;
        Action<Key?> _guideKeyPressed;

        static string K(GameAction action) => KeyBindings.Label(action);

        void ListenForKey()
        {
            if (!_rebinding.HasValue || Time.frameCount <= _guideCaptureFrame || Keyboard.current == null) return;
            if (Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                _guideEscapeFrame = Time.frameCount;
                _guideKeyPressed?.Invoke(null);
            }
            else if (KeyBindings.AnyPressed() is Key pressed) _guideKeyPressed?.Invoke(pressed);
        }

        void ShowGuide(bool shortcuts)
        {
            _pause.Clear();
            _pauseBack = ShowPauseCard;
            var root = LedgerCanvas(_pause, 1490, 838);
            root.name = "guia-da-vila";
            Texture2D photo = null;
            var draft = KeyMap.Load(KeyBindings.Map.Save());
            string note = "";
            int[] topics = { 0, 0 };

            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            var tabs = new VisualElement { pickingMode = PickingMode.Ignore };
            AtlasLabel(root, "Guia da vila", 435, 12, 620, 105, 62, Cozy.Creme);
            LedgerBook(root, 80, 133, 1330, 568);
            AtlasAt(root, tabs, 0, 0, 1490, 838);
            AtlasAt(root, body, 0, 0, 1490, 838);
            LedgerButton(root, "‹  Voltar", ShowPauseCard, LedgerTeal, 190, 766, 170);
            root.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                _rebinding = null;
                _guideKeyPressed = null;
            });

            GameBootstrap.RequestPicture(texture =>
            {
                if (root.panel == null) { Destroy(texture); return; }
                photo = OwnPicture(root, texture);
                if (!shortcuts) Render();
            });

            _guideKeyPressed = key =>
            {
                if (key.HasValue && _rebinding.HasValue)
                {
                    string binding = key.Value.ToString();
                    GameAction? swapped = draft.Set(_rebinding.Value, binding);
                    note = swapped.HasValue
                        ? $"{KeyMap.KeyLabel(binding)} era de “{KeyMap.Label(swapped.Value)}”. Agora essa ação usa {draft.LabelOf(swapped.Value)}."
                        : "Alterações por aplicar.";
                }
                _rebinding = null;
                Render();
            };

            void Tab(string title, string cloth, string icon, int x, bool keys)
            {
                bool active = shortcuts == keys;
                var button = AtlasButton("", () => { shortcuts = keys; _rebinding = null; Render(); }, Color.clear, Cozy.Creme);
                button.tooltip = title;
                var flag = Illustration("Faixa" + cloth, 162, 76);
                flag.scaleMode = ScaleMode.StretchToFill;
                AtlasAt(button, flag, 0, 0, 162, 76);
                AtlasAt(button, Cozy.Icon("icons/" + icon, Cozy.Creme, 24), 69, 8, 24, 24);
                LedgerHeading(button, title, 5, 36, 152, 26, 18, Cozy.Creme);
                AtlasAt(tabs, button, x, active ? 686 : 692, 162, 76);
            }

            void Render()
            {
                body.Clear();
                tabs.Clear();
                Tab("Como jogar", "Azul", "pergunta", 576, false);
                Tab("Atalhos", "Vinho", "teclado", 752, true);
                var labels = shortcuts ? ShortcutTopics : GuideTopics;
                int page = shortcuts ? 1 : 0;
                int topic = topics[page];

                var left = new VisualElement();
                var right = new VisualElement();
                AtlasAt(body, left, 135, 162, 555, 505);
                AtlasAt(body, right, 785, 162, 565, 505);
                SettingsHeading(left, shortcuts ? "Atalhos" : "Como jogar", shortcuts ? "teclado" : "pergunta", shortcuts ? "Vinho" : "Azul");
                SettingsHeading(right, labels[topic], GuideIcons[topic], "Mar");
                for (int i = 0; i < labels.Length; i++)
                {
                    int index = i;
                    Color tone = i == topic ? (shortcuts ? LedgerRed : Cozy.Hex(0x254768)) : Cozy.Hex(0xE9CD98);
                    var category = AtlasButton(labels[i] + "   ›", () => { topics[page] = index; _rebinding = null; Render(); },
                        tone, i == topic ? Cozy.Creme : SettingsInk);
                    category.style.unityTextAlign = TextAnchor.MiddleLeft;
                    category.style.paddingLeft = 27;
                    AtlasAt(left, category, 13, 105 + i * 65, 514, 53);
                }

                var list = new ScrollView(ScrollViewMode.Vertical);
                Cozy.StyleScroll(list);
                list.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                if (shortcuts)
                {
                    AtlasAt(right, list, 10, 87, 530, 346);
                    foreach (GameAction action in ShortcutGroups[topic])
                    {
                        var row = Cozy.Row(8);
                        row.style.alignItems = Align.Center;
                        row.style.minHeight = 47;
                        row.style.flexShrink = 0;
                        row.style.borderBottomWidth = 1;
                        row.style.borderBottomColor = SettingsEdge;
                        var label = SettingsLabel(KeyMap.Label(action), 18, SettingsInk);
                        label.style.flexGrow = 1;
                        row.Add(label);
                        bool waiting = _rebinding == action;
                        var chip = SettingsLabel(waiting ? "Aguardando…" : draft.LabelOf(action), 16, Cozy.Creme);
                        chip.style.minWidth = 108;
                        chip.style.height = 27;
                        chip.style.backgroundColor = Cozy.Hex(0x254768);
                        chip.style.unityTextAlign = TextAnchor.MiddleCenter;
                        row.Add(chip);
                        row.Add(Cozy.Button(waiting ? "Cancelar" : "Trocar", () =>
                        {
                            _rebinding = waiting ? (GameAction?)null : action;
                            _guideCaptureFrame = Time.frameCount;
                            note = "";
                            Render();
                        }, Cozy.CreamDark, 15));
                        list.Add(row);
                    }
                    var status = SettingsLabel(note.Length > 0 ? note : "Escolha Trocar e pressione a nova tecla.", 17, LedgerTeal);
                    status.style.whiteSpace = WhiteSpace.Normal;
                    AtlasAt(right, status, 10, 439, 530, 62);
                    LedgerButton(body, "Restaurar padrões", () =>
                    {
                        draft.Reset();
                        _rebinding = null;
                        note = "Padrões prontos para aplicar.";
                        Render();
                    }, LedgerTeal, 1064, 766, 229);
                    LedgerButton(body, "Aplicar", () =>
                    {
                        ApplyKeyDraft(draft);
                        _rebinding = null;
                        note = "Alterações aplicadas.";
                        Render();
                    }, Cozy.Mel, 1315, 766, 147);
                }
                else
                {
                    LedgerPhoto(right, photo, 9, 86, 529, 191);
                    AtlasAt(right, list, 12, 289, 526, 208);
                    string[] lines = GuideText();
                    foreach (int index in GuideParagraphs[topic])
                    {
                        var text = SettingsLabel(lines[index], 19, SettingsInk);
                        text.style.whiteSpace = WhiteSpace.Normal;
                        text.style.marginBottom = 12;
                        list.Add(text);
                    }
                }
            }
            Render();
        }

        static void ApplyKeyDraft(KeyMap draft)
        {
            KeyBindings.Map.Reset();
            foreach (GameAction action in Enum.GetValues(typeof(GameAction)))
                KeyBindings.Map.Set(action, draft.Get(action));
            KeyBindings.Save();
        }

        static string[] GuideText() => new[]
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
    }
}
