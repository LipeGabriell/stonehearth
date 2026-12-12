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
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("HearthTheme");
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1600, 900);
            settings.match = 0.5f;
            settings.sortingOrder = 10;
            _document = gameObject.AddComponent<UIDocument>();
            _document.panelSettings = settings;
            _root = _document.rootVisualElement;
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

        public void ShowMenu(System.Action<long> newGame, System.Action loadGame = null)
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            _hud.style.display = DisplayStyle.None;
            _menu.pickingMode = PickingMode.Position;
            _menu.style.backgroundColor = new Color(0.16f, 0.13f, 0.1f, 0.35f);
            _menu.style.alignItems = Align.Center;
            _menu.style.justifyContent = Justify.Center;

            var card = Cozy.Panel(new VisualElement(), 28f);
            card.style.width = 520;
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Banner("Aconchego", 44f));
            var subtitle = Cozy.Text("uma vila voxel tranquila", 18f, Cozy.InkSoft);
            subtitle.style.marginTop = 8;
            card.Add(subtitle);
            var spacer = new VisualElement();
            spacer.style.height = 18;
            card.Add(spacer);
            long seed = System.DateTime.Now.Ticks % 100000;
            var seedRow = Cozy.Row(10);
            var seedLabel = Cozy.Text($"Semente do mundo: {seed}", 16f);
            seedRow.Add(seedLabel);
            seedRow.Add(Cozy.Button("Sortear", () =>
            {
                seed = (long)(UnityEngine.Random.value * 100000);
                seedLabel.text = $"Semente do mundo: {seed}";
            }));
            card.Add(seedRow);
            var start = Cozy.Button("Começar uma vila", () => newGame(seed), Cozy.Sage, 22f);
            start.style.marginTop = 14;
            start.style.width = 320;
            start.style.height = 52;
            card.Add(start);
            if (loadGame != null)
            {
                var load = Cozy.Button("Continuar a vila salva", loadGame, Cozy.Honey, 18f);
                load.style.width = 320;
                load.style.height = 44;
                card.Add(load);
            }
            var tip = Cozy.Text("WASD move a câmera · botão direito arrastado gira e inclina · roda aproxima", 13f, Cozy.InkSoft);
            tip.style.marginTop = 16;
            tip.style.unityTextAlign = TextAnchor.MiddleCenter;
            card.Add(tip);
            _menu.Add(card);
        }

        /// <summary>Pick the first four villagers among the rolled candidates.</summary>
        public void ShowEmbark(List<ColonySetup.Candidate> candidates, System.Action<List<ColonySetup.Candidate>> confirm, System.Action reroll)
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            var chosen = new HashSet<int>();
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.style.width = 790;
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Banner("Quem vai fundar a vila?", 26f));
            var hint = Cozy.Text("Escolha quatro moradores. Passe o mouse nos atributos para ver o que cada um faz.", 15f, Cozy.InkSoft);
            hint.style.marginTop = 8;
            hint.style.marginBottom = 8;
            card.Add(hint);
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.justifyContent = Justify.Center;
            Button start = null;
            var tiles = new List<VisualElement>();
            for (int i = 0; i < candidates.Count; i++)
            {
                int index = i;
                ColonySetup.Candidate c = candidates[i];
                var tile = Cozy.Row(0);
                tile.style.width = 340;
                tile.style.alignItems = Align.FlexStart;
                tile.style.marginLeft = tile.style.marginRight = tile.style.marginTop = tile.style.marginBottom = 5;
                tile.style.paddingLeft = tile.style.paddingRight = 8;
                tile.style.paddingTop = tile.style.paddingBottom = 8;
                Cozy.Border(tile, Cozy.Wood, 2f, 10f);
                tile.style.backgroundColor = Cozy.Paper;
                VisualElement bust = Portraits.Element(c.Look, Profession.Worker, 76f);
                bust.style.marginRight = 10;
                tile.Add(bust);
                var info = Cozy.Column();
                info.style.flexGrow = 1;
                info.style.flexShrink = 1;
                info.Add(Cozy.Text(c.Name, 18f, Cozy.WoodDark, bold: true));
                VillagerStats stats = c.Stats;
                var trait = Cozy.Text($"{Traits.Name(c.Trait)} · {Traits.Description(c.Trait)}", 12f, Cozy.SageDark, bold: true);
                trait.style.whiteSpace = WhiteSpace.Normal;
                info.Add(trait);
                var chips = Cozy.Row(0);
                chips.style.marginTop = 4;
                for (int s = 0; s < VillagerStats.Count; s++) chips.Add(Portraits.StatChip(s, stats[s], 17f));
                info.Add(chips);
                var suits = Cozy.Text("Leva jeito para " + Professions.Name(stats.BestProfession()).ToLowerInvariant(), 12f, Cozy.InkSoft);
                suits.style.marginTop = 3;
                info.Add(suits);
                tile.Add(info);
                tile.RegisterCallback<ClickEvent>(_ =>
                {
                    if (!chosen.Remove(index) && chosen.Count < 4) chosen.Add(index);
                    for (int t = 0; t < tiles.Count; t++)
                    {
                        bool on = chosen.Contains(t);
                        tiles[t].style.backgroundColor = on ? Cozy.Hex(0xF3DFA8) : Cozy.Paper;
                        Cozy.Border(tiles[t], on ? Cozy.Honey : Cozy.Wood, on ? 3f : 2f, 10f);
                    }
                    start.SetEnabled(chosen.Count == 4);
                    start.text = chosen.Count == 4 ? "Começar com estes quatro" : $"Escolha mais {4 - chosen.Count}";
                    Sounds.Ui("select", 0.35f);
                });
                tiles.Add(tile);
                grid.Add(tile);
            }
            card.Add(grid);
            var buttons = Cozy.Row(8);
            buttons.style.marginTop = 10;
            buttons.Add(Cozy.Button("Sortear outros", reroll, Cozy.CreamDark, 16f));
            start = Cozy.Button("Escolha mais 4", () =>
            {
                var list = new List<ColonySetup.Candidate>();
                foreach (int i in chosen) list.Add(candidates[i]);
                confirm(list);
            }, Cozy.Sage, 18f);
            start.SetEnabled(false);
            buttons.Add(start);
            card.Add(buttons);
            _menu.Add(card);
        }

        public void ShowLoading(string text)
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.Add(Cozy.Text(text, 22f, Cozy.WoodDark, bold: true));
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
        }

        // ------------------------------------------------------------------ HUD

        float _speedBeforePause = 1f;

        public bool Paused => _pause != null && _pause.style.display == DisplayStyle.Flex;

        public void TogglePause()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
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

        void ShowPauseCard(bool help)
        {
            _pause.Clear();
            _pause.style.display = DisplayStyle.Flex;
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.style.width = help ? 640 : 380;
            card.style.alignItems = Align.Center;
            card.Add(Cozy.Banner(help ? "Como jogar" : "Pausa", 26f));
            var space = new VisualElement();
            space.style.height = 12;
            card.Add(space);
            if (help)
            {
                string[] lines =
                {
                    "Câmera: WASD ou setas movem · segure o botão direito e arraste para girar e inclinar · roda aproxima · Q/E giram.",
                    "Barra de baixo: Cidade (I), Moradores (C), Construir (B), Colocar (P), Colher (H), Zonas (Z), Ofícios (K), Vizinhos (T), Diário (J). Velocidade: 1 a 4.",
                    "Subterrâneo: [ e ] (ou Page Down / Page Up, ou Ctrl + roda) cortam a vista em camadas; Home volta à superfície. Cavernas só aparecem depois que um aldeão passa por lá.",
                    "Clique num aldeão: o quadro dele aparece embaixo à esquerda. Ficha mostra mente/corpo/espírito, atributos e necessidades; ali se troca o ofício.",
                    "Profissões precisam da ferramenta no estoque: machado (lenhador), picareta (minerador), enxada (fazendeiro), serrote (carpinteiro), concha (cozinheiro).",
                    "Estoque: arraste no chão. Os aldeões guardam ali o que colhem e buscam ali o que precisam.",
                    "Cortar / Colher / Escavar: arraste sobre árvores, arbustos ou rocha. Campo: arraste na terra para o fazendeiro plantar trigo.",
                    "Casa: escolha o tamanho e clique no chão. Os aldeões trazem tábuas, montam andaimes e constroem.",
                    "Oficinas e móveis: a bancada faz tábuas, ferramentas e móveis; o forno faz pão; o moinho faz farinha. R gira o objeto.",
                    "Ofícios: escolha a receita, faça N agora, repita ou mantenha N no estoque. Faltou insumo? A vila pede sozinha.",
                    "Vizinhos: comerciantes visitam a vila; compre, venda e atenda pedidos para ganhar moedas e amizade.",
                    "Esc ou um clique com o botão direito cancelam a ferramenta. A vila é salva sozinha a cada dia.",
                };
                foreach (string line in lines)
                {
                    var l = Cozy.Text("• " + line, 14f);
                    l.style.marginBottom = 5;
                    l.style.alignSelf = Align.Stretch;
                    card.Add(l);
                }
                card.Add(Cozy.Button("Voltar", () => ShowPauseCard(help: false), Cozy.Honey, 16f));
            }
            else
            {
                foreach ((string label, System.Action action, Color color) in new (string, System.Action, Color)[]
                {
                    ("Continuar", TogglePause, Cozy.Sage),
                    ("Salvar a vila", () => { GameBootstrap.Save(); ShowPauseCard(false); }, Cozy.Honey),
                    ("Como jogar", () => ShowPauseCard(help: true), Cozy.CreamDark),
                    ("Salvar e voltar ao menu", () => { GameBootstrap.Save(); GameBootstrap.ReturnToMenu(); }, Cozy.Terracotta),
                })
                {
                    Button b = Cozy.Button(label, action, color, 18f);
                    b.style.width = 280;
                    b.style.height = 44;
                    card.Add(b);
                }
                var note = Cozy.Text("No menu você pode continuar esta vila ou começar outra.", 12f, Cozy.InkSoft);
                note.style.marginTop = 10;
                note.style.unityTextAlign = TextAnchor.MiddleCenter;
                card.Add(note);
            }
            _pause.Add(card);
        }

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        void SetSpeed(float scale)
        {
            Entity colony = Colony.Ensure(Em);
            ColonyClock clock = Em.GetComponentData<ColonyClock>(colony);
            clock.TimeScale = scale;
            Em.SetComponentData(colony, clock);
            using var waterQuery = Em.CreateEntityQuery(typeof(Hearth.Voxels.WaterSettings));
            if (!waterQuery.IsEmpty)
            {
                var water = waterQuery.GetSingleton<Hearth.Voxels.WaterSettings>();
                water.StepsPerSecond = 8f * Mathf.Max(scale, 0f);
                waterQuery.SetSingleton(water);
            }
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (_root == null || _root.panel == null) return;
            Vector2 mouse = UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.position.ReadValue() : Vector2.zero;
            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(mouse.x, Screen.height - mouse.y));
            VisualElement picked = _root.panel.Pick(panelPos);
            PointerOverUI = picked != null && picked != _root && picked.pickingMode == PickingMode.Position;

            UpdateBannerChoice();
            if (!GameBootstrap.Playing || _hud.style.display == DisplayStyle.None) return;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            UpdateNameTags();
            UpdateBulletins();
            RefreshLayer();
            HandleShortcuts();

            _refresh -= Time.unscaledDeltaTime;
            if (_refresh > 0f) return;
            _refresh = 0.4f;
            RefreshHud();
        }

        // ------------------------------------------------------------------ name tags

        void UpdateNameTags()
        {
            if (_camera == null) return;
            EntityManager em = Em;
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            var seen = new HashSet<Entity>();
            foreach (Entity v in all)
            {
                seen.Add(v);
                if (!_nameTags.TryGetValue(v, out Label tag))
                {
                    Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                    tag = Cozy.Text(villager.Name.ToString() + (villager.IsTrader ? " (comerciante)" : ""), 12f, Cozy.Paper, bold: true);
                    tag.style.position = Position.Absolute;
                    tag.style.textShadow = new TextShadow { offset = new Vector2(1, 1), blurRadius = 2, color = new Color(0, 0, 0, 0.7f) };
                    tag.pickingMode = PickingMode.Ignore;
                    _tags.Add(tag);
                    _nameTags[v] = tag;
                }
                Vector3 world = (Vector3)(float3)em.GetComponentData<VillagerBody>(v).Position + new Vector3(0, CharacterScale.Height + 0.6f, 0);
                Vector3 screen = _camera.WorldToScreenPoint(world);
                bool visible = screen.z > 0 && screen.z < 90f && !ViewSlice.HidesThingAt(world.y - CharacterScale.Height);
                tag.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                Vector2 panel = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screen.x, Screen.height - screen.y));
                tag.style.left = panel.x - 30;
                tag.style.top = panel.y - 10;
            }
            var gone = new List<Entity>();
            foreach (var pair in _nameTags) if (!seen.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (Entity e in gone)
            {
                _nameTags[e].RemoveFromHierarchy();
                _nameTags.Remove(e);
            }
        }
    }
}
