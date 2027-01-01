using System;
using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        static readonly Color PrepJade = Cozy.Hex(0x216863);
        static readonly Color PrepCream = Cozy.Hex(0xFFF2D0);
        static readonly Color PrepGoldLine = Cozy.Hex(0xC39860);
        static readonly Color PrepTan = Cozy.Hex(0xEACB95);
        static readonly Color PrepSelected = Cozy.Hex(0xD3E1BD);
        static readonly string[] PrepSections = { "Tamanho", "Relevo", "Dificuldade", "Origem", "Provisões" };
        static readonly string[] PrepTitles = { "Tamanho do mundo", "Relevo", "Dificuldade", "Origem da vila", "Provisões iniciais" };
        static readonly string[] PrepMarks = { "mapa", "layers", "espadas", "house", "pouch" };
        static readonly string[] PrepRibbons = { "Mar", "Sol", "Vinho", "Azul", "Mar" };
        static readonly Difficulty[] PrepDifficulties = { Difficulty.Peaceful, Difficulty.Normal, Difficulty.Challenging };
        static readonly ColonySetup.Origin[] PrepOrigins = (ColonySetup.Origin[])Enum.GetValues(typeof(ColonySetup.Origin));
        static readonly ColonySetup.StartKit[] PrepKits = (ColonySetup.StartKit[])Enum.GetValues(typeof(ColonySetup.StartKit));

        public ColonySetup.StartKit ChosenKit = ColonySetup.StartKit.Balanced;
        public ColonySetup.Origin ChosenOrigin = ColonySetup.Origin.Valley;
        public WorldSize ChosenWorldSize = WorldSize.Medium;
        public byte ChosenStyle = TerrainStyles.Highlands;
        public Difficulty ChosenDifficulty = Difficulty.Normal;
        int _prepSection;

        VisualElement PreparativosLivro(string title)
        {
            MenuBackdrop(true);
            var shade = new VisualElement { pickingMode = PickingMode.Ignore };
            shade.style.position = Position.Absolute;
            shade.style.left = shade.style.right = shade.style.top = shade.style.bottom = 0;
            shade.style.backgroundColor = new Color(.04f, .09f, .12f, .35f);
            _menu.Add(shade);

            var root = AtlasCanvas(1600, 900);
            AtlasLabel(root, title, 325, 21, 950, 100, 65, Cozy.Creme);
            var book = Illustration("AtlasLivro", 1410, 638);
            book.scaleMode = ScaleMode.StretchToFill;
            AtlasAt(root, book, 95, 139, 1410, 638);
            return root;
        }

        static Label PrepText(VisualElement parent, string text, int x, int y, int w, int h, int size,
            Color ink, TextAnchor align = TextAnchor.MiddleLeft, bool bold = true)
        {
            var label = Cozy.Text(text, size, ink, bold);
            label.style.unityTextAlign = align;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.overflow = Overflow.Hidden;
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.tooltip = text;
            label.pickingMode = PickingMode.Ignore;
            AtlasAt(parent, label, x, y, w, h);
            return label;
        }

        static VisualElement PrepRect(VisualElement parent, float x, float y, float w, float h, Color fill,
            Color edge, float line = 0)
        {
            var rect = new VisualElement { pickingMode = PickingMode.Ignore };
            rect.style.backgroundColor = fill;
            Cozy.Border(rect, edge, line);
            AtlasAt(parent, rect, x, y, w, h);
            return rect;
        }

        static void PrepIcon(VisualElement parent, string name, int x, int y, int size)
        {
            var icon = Cozy.Icon("icons/" + name, Color.white, size);
            icon.pickingMode = PickingMode.Ignore;
            AtlasAt(parent, icon, x, y, size, size);
        }

        static Button PrepButton(VisualElement parent, string text, string icon, Action action,
            int x, int y, int w, int h, Color fill, Color ink, int size = 20)
        {
            Button button = AtlasButton(icon == null ? text : "", action, fill, ink);
            button.tooltip = text;
            button.style.fontSize = size;
            AtlasAt(parent, button, x, y, w, h);
            if (icon != null)
            {
                int side = Mathf.Min(h - 10, 30);
                PrepIcon(button, icon, string.IsNullOrEmpty(text) ? (w - side) / 2 - 2 : 9, (h - side) / 2 - 2, side);
                if (!string.IsNullOrEmpty(text))
                    PrepText(button, text, side + 14, 0, w - side - 19, h - 5, size, ink, TextAnchor.MiddleCenter);
            }
            return button;
        }

        static void PrepHeading(VisualElement page, int x, int y, string title, string icon, string color)
        {
            AtlasAt(page, Illustration("Faixa" + color, 60, 83), x, y, 60, 83);
            PrepIcon(page, icon, x + 11, y + 14, 39);
            PrepText(page, title, x + 76, y + 17, 486, 49, 33, Cozy.Tinta);
            PrepRect(page, x + 76, y + 69, 485, 2, PrepGoldLine, Color.clear);
        }

        static string PrepDifficultyName(Difficulty value)
        {
            return value switch
            {
                Difficulty.Peaceful => "Pacífico",
                Difficulty.Challenging => "Desafiador",
                _ => "Normal",
            };
        }

        string PrepCategoryValue(int section) => section switch
        {
            0 => WorldSizes.Name(ChosenWorldSize),
            1 => TerrainStyles.Name(ChosenStyle),
            2 => PrepDifficultyName(ChosenDifficulty),
            3 => ColonySetup.OriginName(ChosenOrigin),
            _ => ColonySetup.KitName(ChosenKit),
        };

        public void ShowNewWorld(Action<long> next, Action back)
        {
            var root = PreparativosLivro("Criar mundo");
            PrepHeading(root, 172, 151, "Minha partida", "book", "Azul");

            PrepIcon(root, "sapling", 173, 263, 34);
            PrepText(root, "Semente", 214, 250, 114, 55, 23, Cozy.Tinta);
            _newSeed = SeedOf(s_seedText);
            var seed = Cozy.Field(s_seedText, 24, typed => { s_seedText = typed; _newSeed = SeedOf(typed); });
            seed.tooltip = "A mesma palavra ou número gera o mesmo mapa.";
            AtlasAt(root, seed, 328, 253, 251, 48);
            PrepButton(root, "Sortear", "dado", () =>
            {
                s_seedText = RandomSeedText();
                _newSeed = SeedOf(s_seedText);
                seed.value = s_seedText;
                PrepAnimate(seed, .25f, t => seed.style.scale = new Scale(Vector3.one * (1 + .04f * Mathf.Sin(t * Mathf.PI))));
            }, 588, 253, 162, 48, PrepTan, Cozy.Tinta);
            if (back != null) PrepButton(root, "Voltar", "esq", back, 75, 809, 169, 56, Cozy.Madeira, Cozy.Creme);
            PrepButton(root, "Escolher aldeões", "people", () => next(_newSeed),
                1227, 809, 289, 56, Cozy.Mel, Cozy.Tinta, 23);

            var categories = new VisualElement();
            AtlasAt(root, categories, 173, 320, 578, 378);
            var page = new VisualElement();
            AtlasAt(root, page, 833, 151, 607, 581);
            var details = new VisualElement();

            bool turning = false;

            void DrawCategories()
            {
                categories.Clear();
                for (int i = 0; i < PrepSections.Length; i++)
                {
                    int section = i;
                    bool selected = section == _prepSection;
                    int y = 73 * i;
                    Button row = PrepButton(categories, "", null, () => TurnTo(section),
                        0, y, 578, 61, selected ? PrepJade : PrepTan, Cozy.Tinta);
                    row.tooltip = $"{PrepSections[i]} · {PrepCategoryValue(i)}";
                    Cozy.Border(row, selected ? PrepJade : PrepGoldLine, 2);
                    Color ink = selected ? Cozy.Creme : Cozy.Tinta;
                    PrepIcon(row, PrepMarks[i], 12, 11, 34);
                    PrepText(row, PrepSections[i], 62, 0, 192, 56, 23, ink);
                    PrepText(row, PrepCategoryValue(i), 223, 0, 295, 56, 21,
                        selected ? Cozy.Mel : PrepJade, TextAnchor.MiddleRight);
                    PrepIcon(row, "dir", 531, 18, 20);
                }
            }

            void TurnTo(int section)
            {
                if (turning || section == _prepSection) return;
                turning = true;
                categories.SetEnabled(false);
                page.SetEnabled(false);
                bool swapped = false;
                Sounds.Ui("book", .35f);
                PrepAnimate(page, .36f, t =>
                {
                    page.style.scale = new Scale(new Vector3(Mathf.Max(.03f, Mathf.Abs(Mathf.Cos(Mathf.PI * t))), 1, 1));
                    if (t < .5f || swapped) return;
                    swapped = true;
                    _prepSection = section;
                    DrawCategories();
                    DrawPage();
                }, () =>
                {
                    turning = false;
                    categories.SetEnabled(true);
                    page.SetEnabled(true);
                });
            }

            void DrawPage()
            {
                page.Clear();
                int section = _prepSection;
                PrepHeading(page, 13, 0, PrepTitles[section], PrepMarks[section], PrepRibbons[section]);

                void Options<T>(IReadOnlyList<T> values, T current, Func<T, string> name, Action<T> select, Func<T, int, VisualElement> art)
                {
                    int stride = 603 / values.Count;
                    var cards = new List<(Button Card, VisualElement Art, VisualElement Strip, Label Name, VisualElement Tick)>();
                    void Mark(T selected, bool animate)
                    {
                        for (int i = 0; i < cards.Count; i++)
                        {
                            bool active = EqualityComparer<T>.Default.Equals(values[i], selected);
                            var option = cards[i];
                            Cozy.Border(option.Card, active ? PrepJade : PrepGoldLine, active ? 4 : 2);
                            option.Strip.style.backgroundColor = active ? PrepJade : PrepTan;
                            option.Name.style.color = active ? Cozy.Creme : Cozy.Tinta;
                            option.Tick.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
                            if (active && animate)
                                PrepAnimate(option.Art, .34f, t => option.Art.style.translate = new Translate(0, -8 * Mathf.Sin(t * Mathf.PI)));
                        }
                    }

                    for (int i = 0; i < values.Count; i++)
                    {
                        T value = values[i];
                        int width = stride - 10;
                        Button item = PrepButton(page, "", null, () =>
                        {
                            select(value);
                            Mark(value, true);
                            DrawCategories();
                            DrawDetails();
                        }, 5 + i * stride, 108, width, 242, PrepCream, Cozy.Tinta);
                        item.tooltip = name(value);
                        VisualElement picture = art(value, width);
                        AtlasAt(item, picture, 6, 14, width - 18, 170);
                        VisualElement strip = PrepRect(item, 2, 191, width - 8, 45, PrepTan, Color.clear);
                        Label caption = PrepText(item, name(value), 2, 191, width - 9, 43, 20, Cozy.Tinta, TextAnchor.MiddleCenter);
                        VisualElement tick = PrepRect(item, width - 40, 2, 32, 31, PrepJade, Color.clear);
                        PrepIcon(tick, "check", 4, 3, 24);
                        cards.Add((item, picture, strip, caption, tick));
                    }
                    Mark(current, false);
                }

                switch (section)
                {
                    case 0:
                        Options(WorldSizes.Playable, ChosenWorldSize, WorldSizes.Name, v => ChosenWorldSize = v,
                            PrepSizeArt);
                        break;
                    case 1:
                        Options(new[] { TerrainStyles.Highlands, TerrainStyles.Natural, TerrainStyles.Geo }, ChosenStyle,
                            TerrainStyles.Name, v => ChosenStyle = v,
                            (v, w) => PrepTerrain(v == TerrainStyles.Highlands ? 1 : v == TerrainStyles.Geo ? 6 : 2, 12, w - 18, 170, .96f));
                        break;
                    case 2:
                        Options(PrepDifficulties, ChosenDifficulty, PrepDifficultyName, v => ChosenDifficulty = v, PrepDifficultyArt);
                        break;
                    case 3:
                        Options(PrepOrigins, ChosenOrigin, v => v == ColonySetup.Origin.Mountain ? "Montanhas" :
                            v == ColonySetup.Origin.Coast ? "Costa" : "Vale", v => ChosenOrigin = v, PrepOriginArt);
                        break;
                    case 4:
                        Options(PrepKits, ChosenKit, ColonySetup.KitName, v => ChosenKit = v, PrepKitArt);
                        break;
                }
                AtlasAt(page, details, 9, 366, 583, 203);
                DrawDetails();
            }

            void DrawDetails()
            {
                details.Clear();
                PrepText(details, PrepCategoryValue(_prepSection), 0, 0, 580, 48, 29, PrepJade);
                void Explanation(string text)
                {
                    var note = Cozy.Text(text, 21, Cozy.TintaSuave);
                    note.style.whiteSpace = WhiteSpace.Normal;
                    note.pickingMode = PickingMode.Ignore;
                    AtlasAt(details, note, 0, 48, 578, 63);
                }
                switch (_prepSection)
                {
                    case 0:
                        Explanation(WorldSizes.Description(ChosenWorldSize));
                        int near = WorldPlanRules.NearTowns(ChosenWorldSize);
                        int far = WorldPlanRules.FarTowns(ChosenWorldSize);
                        int total = near + far;
                        for (int i = 0; i < total; i++) PrepIcon(details, i < near ? "house" : "tower", i * 40, 102, 33);
                        string distant = far == 1 ? "distante" : "distantes";
                        PrepText(details, $"{near} próximas e {far} {distant}", 40 * total + 8, 96, 280, 46, 20, Cozy.TintaSuave);
                        break;
                    case 1:
                        bool high = ChosenStyle == TerrainStyles.Highlands;
                        bool geo = ChosenStyle == TerrainStyles.Geo;
                        Explanation(high ? "Mais espaço plano para construir." : geo ? "Rios até o mar, cachoeiras, serras e estradas entre as vilas." : "Encostas mais suaves e desníveis menores.");
                        if (geo)
                        {
                            PrepIcon(details, "hourglass", 0, 112, 38);
                            PrepText(details, ChosenWorldSize == WorldSize.Large ? "Criar este mundo leva até 2 minutos." : "Criar este mundo leva até meio minuto.", 54, 106, 526, 51, 20, Cozy.TintaSuave);
                        }
                        if (high)
                        {
                            PrepIcon(details, "escada", 0, 92, 42);
                            PrepText(details, "Penhascos altos exigem escadas.", 54, 88, 526, 51, 20, Cozy.TintaSuave);
                        }
                        break;
                    case 2:
                        Explanation(ChosenDifficulty switch
                        {
                            Difficulty.Peaceful => "Sem ataques de orcs.",
                            Difficulty.Challenging => "Grupos maiores atacam após avistarem moradores.",
                            _ => "Patrulhas que avistam moradores podem chamar reforços.",
                        });
                        break;
                    case 3:
                        Explanation(ColonySetup.OriginDescription(ChosenOrigin));
                        PrepText(details, "Bônus inicial", 0, 104, 170, 41, 21, Cozy.Tinta);
                        var extras = ColonySetup.OriginContents(ChosenOrigin, out int coins);
                        PrepSupplies(details, extras, coins, 173, 105, 4);
                        break;
                    default:
                        Explanation(ColonySetup.KitDescription(ChosenKit));
                        var supplies = ColonySetup.KitContents(ChosenKit, ChosenOrigin, out int totalCoins);
                        PrepSupplies(details, supplies, totalCoins, 0, 86, 6);
                        break;
                }
            }

            DrawCategories();
            DrawPage();
        }

        static void PrepAnimate(VisualElement host, float seconds, Action<float> frame, Action done = null)
        {
            float start = Time.unscaledTime;
            frame(0);
            IVisualElementScheduledItem timer = null;
            timer = host.schedule.Execute(() =>
            {
                float t = Mathf.Clamp01((Time.unscaledTime - start) / seconds);
                frame(t);
                if (t < 1) return;
                timer.Pause();
                done?.Invoke();
            }).Every(16);
        }

        static void PrepSupplies(VisualElement parent, List<(Item item, int count)> items, int coins, int x, int y, int columns)
        {
            var totals = new Dictionary<Item, int>();
            foreach ((Item item, int count) in items)
                totals[item] = (totals.TryGetValue(item, out int current) ? current : 0) + count;

            int index = 0;
            void Entry(VisualElement icon, int count, string name)
            {
                int left = x + index % columns * 95;
                int top = y + index / columns * 38;
                var chip = new VisualElement { tooltip = $"{count} · {name}" };
                AtlasAt(parent, chip, left, top, 91, 38);
                AtlasAt(chip, icon, 0, 1, 36, 36);
                PrepText(chip, count.ToString(), 41, 0, 50, 38, 21, Cozy.Tinta);
                index++;
            }
            if (coins > 0) Entry(Cozy.Icon("icons/coins", Color.white, 36), coins, "Moedas");
            foreach (var item in totals) Entry(Cozy.ItemIcon(item.Key, 36), item.Value, ItemCatalog.Name(item.Key));
        }


        static VisualElement PrepTerrain(int mode, int count, int width, int height, float size)
        {
            var view = new VisualElement { pickingMode = PickingMode.Ignore };
            view.generateVisualContent += mesh =>
            {
                Painter2D pen = mesh.painter2D;
                float tile = Mathf.Min(width * .47f, 136f) * size / count;
                float ground = height * .57f;
                Vector2 Point(float x, float y, float z) =>
                    new Vector2(width * .5f + (x - y) * tile, ground + (x + y - count) * tile * .47f - z * tile * .88f);

                void Face(Color color, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
                {
                    pen.fillColor = color;
                    pen.BeginPath();
                    pen.MoveTo(a);
                    pen.LineTo(b);
                    pen.LineTo(c);
                    pen.LineTo(d);
                    pen.ClosePath();
                    pen.Fill();
                }

                void Cube(float x, float y, float z, float side, float top, Color surface, Color wall)
                {
                    Vector2 a = Point(x, y, top), b = Point(x + side, y, top);
                    Vector2 c = Point(x + side, y + side, top), d = Point(x, y + side, top);
                    Face(wall * new Color(.74f, .74f, .74f, 1), b, c, Point(x + side, y + side, z), Point(x + side, y, z));
                    Face(wall, c, d, Point(x, y + side, z), Point(x + side, y + side, z));
                    Face(surface, a, b, c, d);
                }

                Color earth = Cozy.Hex(0x95633B);
                Color grass = Cozy.Hex(0xA3B84D);
                for (int layer = 0; layer < count * 2 - 1; layer++)
                {
                    for (int x = Mathf.Max(0, layer - count + 1); x <= Mathf.Min(layer, count - 1); x++)
                    {
                        int y = layer - x;
                        float u = x / (float)count, v = y / (float)count;
                        bool river = mode == 0 && Mathf.Abs(u - .5f - .17f * Mathf.Sin(v * 6)) < .085f;
                        bool coast = mode == 5 && u > .45f + .24f * v;
                        // Vales e rios: o rio desce em cachoeira entre encostas em degraus.
                        float bank = Mathf.Abs(u - .5f - .15f * Mathf.Sin(v * 5f));
                        bool valley = mode == 6 && bank < .085f, upper = v < .42f;
                        bool water = river || coast || valley;
                        bool crop = mode == 3 && u < .66f && v > .39f;
                        float top = mode switch
                        {
                            1 => 1 + (v < .62f ? 2 : 0) + (v < .27f && u < .73f ? 2 : 0),
                            2 => 1 + Mathf.Floor(Mathf.Max(0, 3 - 3 * (u + v) * .74f)),
                            4 => 1 + Mathf.Floor(Mathf.Max(0, 9 - 16 * Vector2.Distance(new Vector2(u, v), new Vector2(.34f, .36f)))),
                            6 => valley ? (upper ? 2.5f : .5f) : (upper ? 3 : 1) + Mathf.Floor(Mathf.Clamp((bank - .17f) * 9f, 0, upper ? 3 : 2)),
                            _ => water ? .5f : 1,
                        };
                        int grain = (x * 81 + y * 97 + x * y * 61) % 101;
                        Color surface = water ? Cozy.Hex(0x56BACA) :
                            mode == 5 && u > .34f + .24f * v ? Cozy.Hex(0xE7C68C) :
                            top >= 7 ? Cozy.Hex(0xE4DCC2) :
                            mode == 4 && top > 3 ? Cozy.Hex(0x8F9184) :
                            crop ? Cozy.Hex(0x986337) : Color.Lerp(grass, Cozy.Hex(0x91A33A), grain / 101f);
                        Cube(x, y, -.8f, 1, top, surface, water ? Cozy.Hex(0x367B93) : earth);
                        if (crop)
                            Cube(x + .19f, y + .19f, top, .56f, top + .6f, Cozy.Hex(0xE5B643), Cozy.Hex(0xC89437));
                        else if (!water && top < 4 && grain < 8 && (mode != 5 || u < .32f))
                        {
                            Cube(x + .37f, y + .37f, top, .24f, top + 1.05f, earth, earth);
                            Cube(x + .05f, y + .05f, top + .8f, .9f, top + 2.04f, Cozy.Hex(0x7CA74C), Cozy.Hex(0x4C7F44));
                        }
                    }
                }
            };
            return view;
        }

        static VisualElement PrepPicture(Texture2D texture, string fallback, int size)
        {
            if (texture == null) return Cozy.Icon(fallback, Color.white, size);
            return new Image { image = texture, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
        }

        static VisualElement PrepSizeArt(WorldSize size, int width)
        {
            var art = new VisualElement { pickingMode = PickingMode.Ignore };
            var terrain = PrepTerrain(0, 8 + (int)size * 3, width - 18, 135, .68f + (int)size * .15f);
            AtlasAt(art, terrain, 0, 1, width - 18, 135);
            PrepText(art, $"{WorldSizes.Towns(size)} vilas", 0, 135, width - 18, 31, 19,
                Cozy.TintaSuave, TextAnchor.MiddleCenter);
            return art;
        }

        static VisualElement PrepDifficultyArt(Difficulty difficulty, int width)
        {
            var art = new VisualElement { pickingMode = PickingMode.Ignore };
            int center = (width - 18) / 2;
            if (difficulty == Difficulty.Peaceful)
            {
                AtlasAt(art, PrepTerrain(3, 10, width - 18, 107, .95f), 0, 62, width - 18, 107);
                AtlasAt(art, Portraits.Element(Appearance.FromLook(3227), Profession.Farmer, 111), center - 55, 4, 111, 111);
            }
            else
            {
                Texture2D orc = VoxPortrait.Animal("orc");
                if (difficulty == Difficulty.Challenging)
                {
                    AtlasAt(art, PrepPicture(orc, "marcas/orcs", 80), center - 78, 25, 80, 100);
                    AtlasAt(art, PrepPicture(orc, "marcas/orcs", 80), center - 2, 25, 80, 100);
                }
                AtlasAt(art, PrepPicture(orc, "marcas/orcs", 117), center - 59, 32, 118, 126);
            }
            return art;
        }

        static VisualElement PrepOriginArt(ColonySetup.Origin origin, int width)
        {
            var art = new VisualElement { pickingMode = PickingMode.Ignore };
            int center = (width - 18) / 2;
            int mode = origin == ColonySetup.Origin.Mountain ? 4 : origin == ColonySetup.Origin.Coast ? 5 : 3;
            Profession job = origin == ColonySetup.Origin.Valley ? Profession.Farmer :
                origin == ColonySetup.Origin.Coast ? Profession.Fisher : Profession.Mason;
            AtlasAt(art, PrepTerrain(mode, 11, width - 18, 145, .94f), 0, 24, width - 18, 145);
            AtlasAt(art, Portraits.Element(Appearance.FromLook(2157u + (uint)origin * 731u), job, 98),
                center - 64, 9, 98, 98);
            VisualElement item = origin switch
            {
                ColonySetup.Origin.Mountain => Cozy.ItemIcon(Item.Stone, 51),
                ColonySetup.Origin.Coast => Cozy.Icon("icons/coins", Color.white, 51),
                _ => Cozy.ItemIcon(Item.Grain, 51),
            };
            AtlasAt(art, item, center + 18, 93, 51, 51);
            return art;
        }

        static VisualElement PrepKitArt(ColonySetup.StartKit kit, int width)
        {
            var art = new VisualElement { pickingMode = PickingMode.Ignore };
            int center = (width - 18) / 2;
            Item container = kit switch
            {
                ColonySetup.StartKit.Workshop => Item.Workbench,
                ColonySetup.StartKit.Purse => Item.Chest,
                _ => Item.Crate,
            };
            AtlasAt(art, Cozy.ItemIcon(container, 100), center - 50, 6, 100, 100);
            (Item left, Item right) = kit switch
            {
                ColonySetup.StartKit.Plenty => (Item.Apple, Item.Bread),
                ColonySetup.StartKit.Workshop => (Item.Saw, Item.Pickaxe),
                _ => (Item.Bread, Item.Axe),
            };
            bool purse = kit == ColonySetup.StartKit.Purse;
            AtlasAt(art, purse ? Cozy.Icon("icons/coins", Color.white, 45) : Cozy.ItemIcon(left, 45),
                center - 46, 98, 45, 45);
            AtlasAt(art, purse ? Cozy.Icon("icons/coins", Color.white, 45) : Cozy.ItemIcon(right, 45),
                center + 1, 110, 45, 45);
            return art;
        }


        const int PrepPartySize = 4;
        const int PrepCardsPerSpread = 6;
        List<ColonySetup.Candidate> _embarkList;
        readonly HashSet<int> _embarkChosen = new HashSet<int>();
        readonly HashSet<int> _embarkLocked = new HashSet<int>();
        HashSet<int> _embarkRedrawing;
        int _embarkSpread;

        /// <summary>Escolhe os primeiros quatro aldeões e preserva os bloqueados durante o sorteio.</summary>
        public void ShowEmbark(List<ColonySetup.Candidate> candidates, Action<List<ColonySetup.Candidate>> confirm,
            Action reroll, Action back = null)
        {
            HashSet<int> flipping = _embarkRedrawing;
            _embarkRedrawing = null;
            if (flipping != null && !ReferenceEquals(_embarkList, candidates))
            {
                var old = _embarkList;
                // O Bootstrap ainda gera todo o conjunto. As posições protegidas são
                // recolocadas antes de qualquer carta ser desenhada.
                for (int i = 0; i < old.Count; i++)
                {
                    if (i >= candidates.Count) candidates.Add(old[i]);
                    else if (!flipping.Contains(i)) candidates[i] = old[i];
                }

                var names = new HashSet<string>();
                for (int i = 0; i < candidates.Count; i++)
                    if (!flipping.Contains(i)) names.Add(candidates[i].Name);

                foreach (int index in flipping)
                {
                    var candidate = candidates[index];
                    bool unchanged = index < old.Count && candidate.Look == old[index].Look && candidate.Name == old[index].Name;
                    if (unchanged || names.Contains(candidate.Name))
                        candidates[index] = PrepRollCandidate(candidates);
                    names.Add(candidates[index].Name);
                }
            }
            else if (!ReferenceEquals(_embarkList, candidates))
            {
                _embarkChosen.Clear();
                _embarkLocked.Clear();
                _embarkSpread = 0;
            }
            _embarkList = candidates;

            VisualElement root = PreparativosLivro("Escolher aldeões");
            var cards = new VisualElement();
            AtlasAt(root, cards, 0, 0, 1600, 770);
            var interaction = new VisualElement();
            AtlasAt(root, interaction, 0, 785, 1600, 111);
            var tiles = new Dictionary<int, VisualElement>();
            var lockMarks = new Dictionary<int, Button>();
            var ticks = new Dictionary<int, Button>();
            var replacements = new Dictionary<int, Button>();
            bool turning = false;

            if (back != null)
                PrepButton(interaction, "Voltar", "esq", back, 74, 24, 169, 56, Cozy.Madeira, Cozy.Creme);

            Button roll = PrepButton(interaction, "", null, () =>
            {
                var free = new HashSet<int>();
                for (int i = 0; i < candidates.Count; i++)
                    if (!_embarkLocked.Contains(i)) free.Add(i);
                Turn(free, true);
            }, 276, 24, 288, 56, Cozy.Madeira, Cozy.Creme);
            PrepIcon(roll, "dado", 13, 10, 30);
            Label rollText = PrepText(roll, "", 51, 0, 223, 51, 22, Cozy.Creme, TextAnchor.MiddleCenter);

            var party = new VisualElement();
            AtlasAt(interaction, party, 620, 23, 415, 58);
            Button start = PrepButton(interaction, "", null, () =>
            {
                if (_embarkChosen.Count != PrepPartySize) return;
                var selected = new List<ColonySetup.Candidate>();
                for (int i = 0; i < candidates.Count; i++)
                    if (_embarkChosen.Contains(i)) selected.Add(candidates[i]);
                confirm(selected);
            }, 1191, 24, 325, 56, Cozy.Mel, Cozy.Tinta, 22);

            void RefreshSelection()
            {
                foreach (var entry in tiles)
                {
                    int index = entry.Key;
                    bool selected = _embarkChosen.Contains(index);
                    bool protectedCandidate = _embarkLocked.Contains(index);
                    entry.Value.style.backgroundColor = selected ? PrepSelected : PrepCream;
                    Cozy.Border(entry.Value, selected ? PrepJade : PrepGoldLine, 3);

                    var tick = ticks[index];
                    tick.style.backgroundColor = selected ? PrepJade : PrepCream;
                    tick.tooltip = selected ? "Remover do grupo" : "Selecionar aldeão";
                    tick.Clear();
                    if (selected) PrepIcon(tick, "check", 0, 0, 24);

                    var padlock = lockMarks[index];
                    padlock.style.backgroundColor = protectedCandidate ? Cozy.Mel : PrepCream;
                    padlock.tooltip = protectedCandidate ? "Desbloquear aldeão" : "Bloquear aldeão no sorteio";
                    DrawPrepLock(padlock, protectedCandidate);

                    var replacement = replacements[index];
                    replacement.SetEnabled(!protectedCandidate);
                    replacement.tooltip = protectedCandidate ? "Aldeão protegido no sorteio" : "Trocar aldeão";
                    replacement.Clear();
                    if (!protectedCandidate) PrepIcon(replacement, "dado", 8, 5, 25);
                    PrepText(replacement, protectedCandidate ? "Protegido" : "Trocar", protectedCandidate ? 0 : 35, 0,
                        protectedCandidate ? 146 : 109, 34, 18, Cozy.Tinta, TextAnchor.MiddleCenter);
                }

                party.Clear();
                int filled = 0;
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (!_embarkChosen.Contains(i)) continue;
                    var candidate = candidates[i];
                    var slot = PrepRect(party, filled++ * 65, 0, 55, 55, PrepCream, PrepGoldLine, 3);
                    slot.tooltip = candidate.Name;
                    AtlasAt(slot, Portraits.Element(PrepFace(candidate), PrepJob(candidate), 49), 0, 0, 49, 49);
                }
                while (filled < PrepPartySize)
                    PrepRect(party, filled++ * 65, 0, 55, 55, Cozy.Madeira, PrepGoldLine, 3);
                PrepText(party, $"{_embarkChosen.Count} de {PrepPartySize}", 275, 0, 138, 55, 25, Cozy.Creme);
                int missing = PrepPartySize - _embarkChosen.Count;
                start.SetEnabled(missing == 0);
                start.text = missing == 0 ? "Escolher região" : missing == 1 ? "Escolha mais 1 aldeão" : $"Escolha mais {missing} aldeões";
                start.tooltip = start.text;
                int unprotected = candidates.Count - _embarkLocked.Count;
                roll.SetEnabled(unprotected > 0);
                rollText.text = $"Sortear livres ({unprotected})";
                roll.tooltip = unprotected > 0 ? "Sortear aldeões livres" : "Todos os aldeões estão protegidos.";
            }

            void Toggle(int index)
            {
                if (turning) return;
                if (!_embarkChosen.Remove(index))
                {
                    if (_embarkChosen.Count == PrepPartySize) return;
                    _embarkChosen.Add(index);
                }
                Sounds.Ui("select", .35f);
                RefreshSelection();
            }

            void Turn(HashSet<int> indices, bool all)
            {
                if (turning || indices.Count == 0) return;
                turning = true;
                cards.SetEnabled(false);
                interaction.SetEnabled(false);
                Sounds.Ui("book", .35f);
                PrepAnimate(root, .21f, t =>
                {
                    foreach (int index in indices)
                        if (tiles.TryGetValue(index, out VisualElement tile))
                            tile.style.scale = new Scale(new Vector3(Mathf.Max(.02f, Mathf.Cos(t * Mathf.PI * .5f)), 1, 1));
                }, () =>
                {
                    foreach (int index in indices) _embarkChosen.Remove(index);
                    _embarkRedrawing = indices;
                    if (all) reroll?.Invoke();

                    // Mantém o sorteio disponível aos chamadores que não redesenham a tela.
                    if (_embarkRedrawing == null) return;
                    if (root.panel == null) { _embarkRedrawing = null; return; }
                    foreach (int index in indices) candidates[index] = PrepRollCandidate(candidates);
                    ShowEmbark(candidates, confirm, reroll, back);
                });
            }

            void Customize(int index)
            {
                if (turning) return;
                cards.SetEnabled(false);
                interaction.SetEnabled(false);
                var shade = PrepRect(root, 0, 0, 1600, 900, new Color(.09f, .06f, .04f, .7f), Color.clear);
                shade.pickingMode = PickingMode.Position;
                var panel = PrepRect(shade, 484, 231, 632, 438, PrepCream, PrepGoldLine, 5);
                PrepHeading(panel, 24, 0, "Personalizar aldeão", "pincel", "Mar");
                var preview = new VisualElement();
                AtlasAt(panel, preview, 22, 104, 192, 220);
                void Draw()
                {
                    preview.Clear();
                    var candidate = candidates[index];
                    AtlasAt(preview, Portraits.Element(PrepFace(candidate), PrepJob(candidate), 186), 0, 0, 186, 186);
                    PrepText(preview, candidate.Name, 0, 186, 186, 31, 21, Cozy.Tinta, TextAnchor.MiddleCenter);
                }
                Draw();
                var field = Cozy.Field(candidates[index].Name, 20, typed =>
                {
                    if (string.IsNullOrWhiteSpace(typed)) return;
                    var candidate = candidates[index];
                    candidate.Name = typed.Trim();
                    candidates[index] = candidate;
                    Draw();
                });
                field.tooltip = "Nome do aldeão";
                AtlasAt(panel, field, 224, 100, 365, 47);

                void Style(string label, Func<uint, uint> change, int x, int y)
                {
                    PrepButton(panel, label, null, () =>
                    {
                        var candidate = candidates[index];
                        candidate.Face = change(PrepFace(candidate));
                        candidates[index] = candidate;
                        Draw();
                    }, x, y, 176, 47, PrepTan, Cozy.Tinta, 17);
                }
                Style("Cor do cabelo", f => Appearance.With(f, hair: Appearance.Hair(f) + 1), 224, 162);
                Style("Penteado", f => Appearance.With(f, style: Appearance.Style(f) + 1), 413, 162);
                Style("Roupa", f => Appearance.With(f, accent: Appearance.Accent(f) + 1), 224, 220);
                Style("Pele", f => Appearance.With(f, skin: Appearance.Skin(f) + 1), 413, 220);
                Style("Barba", f => Appearance.With(f, beard: Appearance.Beard(f) ? 0 : 1), 224, 278);
                PrepButton(panel, "Concluir", "check", () =>
                {
                    shade.RemoveFromHierarchy();
                    cards.SetEnabled(true);
                    interaction.SetEnabled(true);
                    RenderTiles();
                }, 409, 352, 180, 51, Cozy.Mel, Cozy.Tinta);
            }

            void RenderTiles()
            {
                cards.Clear();
                tiles.Clear();
                lockMarks.Clear();
                ticks.Clear();
                replacements.Clear();

                int first = _embarkSpread * PrepCardsPerSpread;
                int end = Mathf.Min(first + PrepCardsPerSpread, candidates.Count);
                for (int i = first; i < end; i++)
                {
                    int index = i;
                    int slot = i - first;
                    int x = 169 + slot / 3 * 677;
                    int y = 188 + slot % 3 * 176;
                    var candidate = candidates[i];
                    var tile = PrepRect(cards, x, y, 584, 160, PrepCream, PrepGoldLine, 3);
                    tile.pickingMode = PickingMode.Position;
                    tile.RegisterCallback<ClickEvent>(_ => Toggle(index));
                    tiles.Add(index, tile);

                    var portrait = Portraits.Element(PrepFace(candidate), PrepJob(candidate), 130);
                    portrait.pickingMode = PickingMode.Ignore;
                    AtlasAt(tile, portrait, 6, 14, 130, 130);

                    PrepText(tile, candidate.Name, 144, 9, 204, 46, 26, Cozy.Tinta);
                    var statRow = Cozy.Row(0);
                    for (int j = 0; j < VillagerStats.Count; j++)
                    {
                        var chip = Portraits.StatChip(j, candidate.Stats[j], 20);
                        chip.style.marginRight = 9;
                        chip.Q<Label>().style.color = Cozy.Tinta;
                        statRow.Add(chip);
                    }
                    AtlasAt(tile, statRow, 351, 21, 171, 33);
                    var trait = PrepText(tile, Traits.Name(candidate.Trait), 144, 59, 151, 31, 18, PrepJade);
                    trait.pickingMode = PickingMode.Position;
                    trait.tooltip = Traits.Description(candidate.Trait);
                    string work = candidate.Veteran
                        ? $"Veterano · {Professions.Name(candidate.Profession)} {Professions.LevelName(candidate.Experience)}"
                        : $"Aptidão · {Professions.Name(candidate.Stats.BestProfession())}";
                    var aptitude = PrepText(tile, work, 302, 59, 259, 31, 17, Cozy.TintaSuave);
                    aptitude.pickingMode = PickingMode.Position;

                    Button Isolated(string label, string icon, Action action, int bx, int by, int w, int h, Color fill)
                    {
                        Button button = PrepButton(tile, label, icon, action, bx, by, w, h, fill, Cozy.Tinta, 17);
                        button.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
                        return button;
                    }

                    ticks[index] = Isolated("", null, () => Toggle(index), 532, 15, 31, 31, PrepCream);
                    Isolated("Personalizar", "pincel", () => Customize(index), 144, 103, 192, 39, PrepTan);
                    replacements[index] = Isolated("", null, () => Turn(new HashSet<int> { index }, false),
                        347, 103, 152, 39, PrepTan);
                    lockMarks[index] = Isolated("", null, () =>
                    {
                        if (!_embarkLocked.Remove(index)) _embarkLocked.Add(index);
                        RefreshSelection();
                    }, 515, 103, 48, 39, PrepCream);
                }

                if (_embarkSpread > 0)
                    PrepButton(cards, "", "esq", () => { _embarkSpread--; RenderTiles(); },
                        111, 413, 48, 62, Cozy.Madeira, Cozy.Creme).tooltip = "Aldeões anteriores";
                if (end < candidates.Count)
                    PrepButton(cards, "", "dir", () => { _embarkSpread++; RenderTiles(); },
                        1436, 413, 48, 62, Cozy.Madeira, Cozy.Creme).tooltip = "Mais aldeões";
                RefreshSelection();
            }

            RenderTiles();
            if (flipping == null) return;

            turning = true;
            cards.SetEnabled(false);
            interaction.SetEnabled(false);
            PrepAnimate(root, .23f, t =>
            {
                foreach (int index in flipping)
                    if (tiles.TryGetValue(index, out VisualElement tile))
                        tile.style.scale = new Scale(new Vector3(Mathf.Max(.02f, Mathf.Sin(t * Mathf.PI * .5f)), 1, 1));
            }, () =>
            {
                turning = false;
                cards.SetEnabled(true);
                interaction.SetEnabled(true);
                RefreshSelection();
            });
        }

        static ColonySetup.Candidate PrepRollCandidate(List<ColonySetup.Candidate> candidates) =>
            ColonySetup.RollOne((uint)UnityEngine.Random.Range(1, int.MaxValue), candidates);

        static uint PrepFace(ColonySetup.Candidate candidate) =>
            candidate.Face == 0 ? Appearance.FromLook(candidate.Look) : candidate.Face;

        static Profession PrepJob(ColonySetup.Candidate candidate) => candidate.Veteran ? candidate.Profession : Profession.Worker;

        static void DrawPrepLock(Button button, bool locked)
        {
            button.Clear();
            if (locked)
            {
                PrepIcon(button, "cadeado", 7, 2, 27);
                return;
            }
            PrepRect(button, 19, 4, 13, 13, Color.clear, Cozy.TintaSuave, 2);
            PrepRect(button, 29, 12, 5, 7, PrepCream, Color.clear);
            PrepRect(button, 11, 15, 20, 15, PrepTan, Cozy.TintaSuave, 2);
            PrepRect(button, 19, 20, 3, 5, Cozy.TintaSuave, Color.clear);
        }


        static string Capitalised(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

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
            var traitText = Cozy.Text(Traits.Name(trait), 12f, Cozy.Hex(0xACDBA2), bold: true);
            traitText.tooltip = Traits.Description(trait);
            traitText.pickingMode = PickingMode.Position;
            info.Add(traitText);
            var chips = Cozy.Row(0);
            chips.style.marginTop = 4;
            for (int s = 0; s < VillagerStats.Count; s++) chips.Add(Portraits.StatChip(s, stats[s], 17f));
            info.Add(chips);
            var suits = Cozy.Text("Leva jeito para " + Professions.Name(stats.BestProfession()).ToLowerInvariant(), 12f, Cozy.Hex(0xC7DBCC));
            suits.style.marginTop = 3;
            info.Add(suits);
            row.Add(info);
            return row;
        }

    }
}
