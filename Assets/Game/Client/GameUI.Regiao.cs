using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        static readonly Color AtlasPaper = Cozy.Hex(0xF6E4BA);
        static readonly Color AtlasInk = Cozy.Hex(0x513225);
        static readonly Color AtlasRule = Cozy.Hex(0xCDA769);
        static readonly Color AtlasGreen = Cozy.Hex(0x216863);

        static VisualElement AtlasPage()
        {
            var page = Cozy.Column();
            page.style.backgroundColor = AtlasPaper;
            Cozy.Border(page, AtlasRule, 3f);
            page.style.paddingTop = page.style.paddingBottom = 12;
            page.style.paddingLeft = page.style.paddingRight = 16;
            return page;
        }

        static VisualElement AtlasTitle(string text, string icon, string fabric)
        {
            var row = Cozy.Row(0);
            var ribbon = Illustration(fabric, 39f, 50f);
            ribbon.Add(Cozy.Icon("uiicons/" + icon, Color.white, 27f));
            ribbon.style.alignItems = Align.Center;
            ribbon.style.paddingTop = 9;
            row.Add(ribbon);
            var label = Cozy.Title(text, 25);
            label.style.color = AtlasInk;
            label.style.marginLeft = 10;
            row.Add(label);
            return row;
        }

        readonly struct AtlasGround
        {
            public readonly int Height, Rise, River, Soil, Woods, Ores, Fauna;
            public AtlasGround(int height, int rise, int river, int soil, int woods, int ores, int fauna)
            {
                Height = height;
                Rise = rise;
                River = river;
                Soil = soil;
                Woods = woods;
                Ores = ores;
                Fauna = fauna;
            }
        }

        readonly Dictionary<int2, (int soil, int woods)> _atlasCover = new();
        static readonly int2[] s_surveyOffsets = { new(12, 0), new(-12, 0), new(0, 12), new(0, -12) };

        AtlasGround SurveyGround(EntityManager em, int2 at, ulong seed)
        {
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 region = Regions.Of(at);
            RegionRatings rating = RegionAt(em, at, seed);
            if (!_atlasCover.TryGetValue(region, out var cover))
            {
                int2 origin = region * Regions.Size;
                int land = 0, sample = 0;
                for (int z = 4; z < Regions.Size; z += 8)
                for (int x = 4; x < Regions.Size; x += 8)
                {
                    TerrainColumn ground = TerrainGenerator.Column(origin.x + x, origin.y + z, ctx);
                    if (!ground.HasWater && !ground.Rocky && !ground.Beach && !ground.SnowCap && ground.Biome != Biome.Desert)
                        land++;
                    sample++;
                }

                int trees = 0, cells = 0;
                int2 first = origin / Flora.Grid, last = (origin + Regions.Size - 1) / Flora.Grid;
                for (int z = first.y; z <= last.y; z += 2)
                for (int x = first.x; x <= last.x; x += 2)
                {
                    if (Flora.TryTreeAlone(new int2(x, z), ctx, out _)) trees++;
                    cells++;
                }
                cover = (math.clamp((int)math.round(5f * land / sample), 0, 5),
                    math.clamp((int)math.ceil(15f * trees / cells), 0, 5));
                _atlasCover.Add(region, cover);
            }

            int h = TerrainGenerator.SurfaceHeight(at.x, at.y, ctx), low = h, high = h;
            foreach (int2 offset in s_surveyOffsets)
            {
                int other = TerrainGenerator.SurfaceHeight(at.x + offset.x, at.y + offset.y, ctx);
                low = math.min(low, other);
                high = math.max(high, other);
            }
            return new AtlasGround(h - WorldMap.SeaLevel, high - low, RiverFrom(em, at), cover.soil, cover.woods, rating.Ores, rating.Fauna);
        }

        sealed class AtlasSurvey
        {
            readonly Label _title, _height, _water;
            readonly VisualElement[][] _marks = new VisualElement[4][];
            static readonly Color[] s_inks = { Cozy.Hex(0x79A54D), Cozy.Hex(0x388069), Cozy.Hex(0x838396), Cozy.Hex(0xBD7146) };

            public AtlasSurvey(VisualElement parent, bool beside = false)
            {
                var holder = beside ? Cozy.Row(0) : Cozy.Column();
                holder.style.alignItems = Align.Stretch;
                var summary = Cozy.Column();
                summary.style.flexGrow = 1;
                if (beside) summary.style.flexBasis = 0; else summary.style.minHeight = 89;
                summary.style.paddingRight = beside ? 8 : 0;
                _title = Cozy.Text("", 20, AtlasGreen, bold: true);
                _height = Cozy.Text("", 14, AtlasInk);
                _height.style.whiteSpace = WhiteSpace.Normal;
                var water = Cozy.Row(5);
                water.Add(Cozy.Icon("uiicons/gota", AtlasGreen, 19));
                _water = Cozy.Text("", 14, AtlasInk);
                _water.style.whiteSpace = WhiteSpace.Normal;
                _water.style.flexShrink = 1;
                water.Add(_water);
                summary.Add(_title);
                summary.Add(_height);
                summary.Add(water);
                holder.Add(summary);

                var resources = Cozy.Column();
                resources.style.flexGrow = 1;
                if (beside) resources.style.flexBasis = 0; else resources.style.minHeight = 112;
                var names = new[] { ("Fertilidade", "planta", "Estimativa pela cobertura de solo da região."),
                    ("Árvores", "arvore", "Densidade estimada de árvores geradas na região."),
                    ("Minério", "ore", "Amostra de veios na região."), ("Fauna", "coelho", "Potencial de caça da região.") };
                for (int i = 0; i < names.Length; i++)
                {
                    var row = Cozy.Row(4);
                    row.tooltip = names[i].Item3;
                    row.Add(Cozy.Icon("uiicons/" + names[i].Item2, s_inks[i], 18));
                    var name = Cozy.Text(names[i].Item1, 13, AtlasInk);
                    name.style.flexGrow = 1;
                    row.Add(name);
                    _marks[i] = new VisualElement[Regions.MaxRating];
                    for (int j = 0; j < _marks[i].Length; j++)
                    {
                        var mark = new VisualElement { pickingMode = PickingMode.Ignore };
                        mark.style.width = 12;
                        mark.style.height = 10;
                        mark.style.marginLeft = 3;
                        Cozy.Border(mark, AtlasRule, 1f);
                        row.Add(mark);
                        _marks[i][j] = mark;
                    }
                    resources.Add(row);
                }
                holder.Add(resources);
                parent.Add(holder);
            }

            public void Show(in AtlasGround data)
            {
                string relief = data.Rise >= 11 ? "Encosta" : data.Rise >= 4 ? "Colinas" : "Planície";
                _title.text = data.River >= 0 && data.River <= 30 ? "Margem do rio" : relief;
                string altitude = data.Height < 0 ? $"{-data.Height} blocos abaixo do mar" : $"{data.Height} blocos acima do mar";
                _height.text = relief + " · " + altitude;
                _water.text = data.River < 0 ? "Nenhum rio próximo" : data.River == 0 ? "À beira do rio" : $"Rio a cerca de {data.River} blocos";
                int[] values = { data.Soil, data.Woods, data.Ores, data.Fauna };
                for (int i = 0; i < values.Length; i++)
                for (int j = 0; j < _marks[i].Length; j++)
                    _marks[i][j].style.backgroundColor = j < values[i] ? s_inks[i] : Cozy.Hex(0xE0C797);
            }

            public void Hint(string hint)
            {
                _title.text = hint;
                _height.text = _water.text = "";
            }
        }

        public void ShowWorldPreview(WorldGenMap map, string region, Func<int2, (int2 point, string description)> moveTo,
            Action go, Action back, string places, int2 initial, PlanPlace? lands)
        {
            _regions.Clear();
            _atlasCover.Clear();
            _riverFrom.Clear();
            EntityManager em = Em;
            using var query = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            ulong seed = query.GetSingleton<VoxelWorldConfig>().Seed;
            int2 selected = initial;
            AtlasGround data = SurveyGround(em, selected, seed);
            bool full = false, collapsed = false;
            float zoom = 1f;
            Vector2 centre = lands.HasValue ? new Vector2(lands.Value.Centre.x, lands.Value.Centre.y) : VoxelPoint(selected);
            VisualElement overview = null, details = null;
            AtlasSurvey survey = null;
            Label hint = null, district = null;
            Action refreshMarkers = null, refreshDetails = null;
            float baseSpan = lands.HasValue ? lands.Value.Radius * 2.25f : math.cmax(map.SizeInVoxels);

            Vector2 VoxelPoint(int2 voxel) => new Vector2(voxel.x, voxel.y);

            void Refresh()
            {
                survey?.Show(data);
                if (district != null) district.text = region.Split('\n')[0];
            }

            void Choose(Vector2 at)
            {
                int2 voxel = math.clamp(new int2(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y)), 0, map.SizeInVoxels - 1);
                if (lands.HasValue && math.distance((float2)voxel, lands.Value.Centre) > lands.Value.Radius)
                {
                    hint.text = "Escolha um ponto dentro do círculo dourado.";
                    return;
                }
                if (!voxel.Equals(selected))
                {
                    var result = moveTo(voxel);
                    selected = result.point;
                    region = result.description;
                    data = SurveyGround(em, selected, seed);
                }
                hint.text = "A posição final será escolhida no terreno.";
                Refresh();
                Sounds.Ui("select", 0.4f);
            }

            VisualElement MapView(bool entire, bool interactive)
            {
                var viewport = new VisualElement();
                viewport.name = entire ? "visao-mundo" : "visao-fundacao";
                viewport.style.backgroundColor = Cozy.Hex(0x263E3D);
                Cozy.Border(viewport, Cozy.Honey, 2f);
                viewport.style.overflow = Overflow.Hidden;
                var picture = new Image { name = entire ? "mapa-mundo" : "mapa-fundacao",
                    image = map.Texture, scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
                picture.style.position = Position.Absolute;
                viewport.Add(picture);
                var overlay = new VisualElement { pickingMode = PickingMode.Ignore };
                overlay.style.position = Position.Absolute;
                overlay.style.left = overlay.style.top = overlay.style.right = overlay.style.bottom = 0;
                viewport.Add(overlay);
                Vector2 anchor = default;
                float scale = 1;

                void PositionMap()
                {
                    Rect r = viewport.contentRect;
                    if (r.width <= 0 || r.height <= 0) return;
                    Vector2 focus = entire ? VoxelPoint(map.SizeInVoxels) * 0.5f : centre;
                    scale = entire ? Mathf.Min(r.width / map.SizeInVoxels.x, r.height / map.SizeInVoxels.y)
                        : Mathf.Min(r.width, r.height) / baseSpan * zoom;
                    anchor = r.size * 0.5f + new Vector2(-focus.x, focus.y) * scale;
                    picture.style.left = anchor.x;
                    picture.style.top = anchor.y - map.SizeInVoxels.y * scale;
                    picture.style.width = map.SizeInVoxels.x * scale;
                    picture.style.height = map.SizeInVoxels.y * scale;
                    overlay.MarkDirtyRepaint();
                }

                Vector2 Point(float x, float z) => anchor + new Vector2(x, -z) * scale;
                Vector2 World(Vector2 p) => new Vector2((p.x - anchor.x) / scale, (anchor.y - p.y) / scale);
                var flag = Cozy.Icon("uiicons/flag", Color.white, entire ? 19f : 32f);
                flag.pickingMode = PickingMode.Ignore;
                flag.style.position = Position.Absolute;
                overlay.Add(flag);
                overlay.generateVisualContent += mesh =>
                {
                    Painter2D paint = mesh.painter2D;
                    if (lands.HasValue)
                    {
                        Vector2 centreAt = Point(lands.Value.Centre.x, lands.Value.Centre.y);
                        paint.BeginPath();
                        paint.Arc(centreAt, lands.Value.Radius * scale, 0, 360);
                        paint.strokeColor = Cozy.Honey;
                        paint.lineWidth = entire ? 2 : 3;
                        paint.Stroke();
                    }
                    Vector2 pin = Point(selected.x + .5f, selected.y + .5f);
                    paint.BeginPath();
                    paint.Arc(pin, entire ? 4 : 6, 0, 360);
                    paint.fillColor = AtlasInk;
                    paint.Fill();
                    paint.strokeColor = Cozy.Honey;
                    paint.lineWidth = 2;
                    paint.Stroke();
                };

                void PositionFlag()
                {
                    Vector2 pin = Point(selected.x + .5f, selected.y + .5f);
                    flag.style.left = pin.x;
                    flag.style.top = pin.y - (entire ? 18 : 31);
                    overlay.MarkDirtyRepaint();
                }
                viewport.RegisterCallback<GeometryChangedEvent>(_ => { PositionMap(); PositionFlag(); });
                if (interactive)
                {
                    void Zoom(float factor, Vector2 pivot)
                    {
                        Vector2 before = World(pivot);
                        zoom = Mathf.Clamp(zoom * factor, .65f, 8f);
                        PositionMap();
                        centre += before - World(pivot);
                        centre = Vector2.Max(Vector2.zero, Vector2.Min(VoxelPoint(map.SizeInVoxels), centre));
                        PositionMap();
                        PositionFlag();
                    }
                    viewport.RegisterCallback<WheelEvent>(e =>
                    {
                        Zoom(e.delta.y < 0 ? 1.2f : 1 / 1.2f, e.localMousePosition - viewport.contentRect.position);
                        e.StopPropagation();
                    });
                    var controls = Cozy.Column();
                    controls.style.position = Position.Absolute;
                    controls.style.right = controls.style.top = 9;
                    controls.Add(TravelButton("+", () => Zoom(1.25f, viewport.contentRect.size * .5f)));
                    controls.Add(TravelButton("−", () => Zoom(.8f, viewport.contentRect.size * .5f)));
                    controls.Add(TravelButton("⌖", () => { centre = VoxelPoint(selected); zoom = 1; PositionMap(); PositionFlag(); }));
                    viewport.Add(controls);
                    var compass = Cozy.Text("N ↑", 15, Cozy.Creme, bold: true);
                    compass.pickingMode = PickingMode.Ignore;
                    compass.style.position = Position.Absolute;
                    compass.style.left = compass.style.top = 8;
                    viewport.Add(compass);
                    Vector2 down = default, start = default;
                    bool dragged = false;
                    viewport.RegisterCallback<PointerDownEvent>(e =>
                    {
                        if (e.button != 0 || e.target != viewport) return;
                        down = e.localPosition;
                        start = centre;
                        dragged = false;
                        viewport.CapturePointer(e.pointerId);
                    });
                    viewport.RegisterCallback<PointerMoveEvent>(e =>
                    {
                        if (!viewport.HasPointerCapture(e.pointerId)) return;
                        Vector2 delta = (Vector2)e.localPosition - down;
                        if (!dragged && delta.sqrMagnitude < 25) return;
                        dragged = true;
                        centre = Vector2.Max(Vector2.zero, Vector2.Min(VoxelPoint(map.SizeInVoxels), start - new Vector2(delta.x, -delta.y) / scale));
                        PositionMap();
                        PositionFlag();
                    });
                    viewport.RegisterCallback<PointerUpEvent>(e =>
                    {
                        if (!viewport.HasPointerCapture(e.pointerId)) return;
                        viewport.ReleasePointer(e.pointerId);
                        if (!dragged) { Choose(World((Vector2)e.localPosition - viewport.contentRect.position)); refreshMarkers?.Invoke(); }
                    });
                }
                else if (!full)
                {
                    viewport.RegisterCallback<PointerDownEvent>(e =>
                    {
                        if (e.button != 0) return;
                        Choose(World((Vector2)e.localPosition - viewport.contentRect.position));
                        centre = VoxelPoint(selected);
                        refreshDetails?.Invoke();
                        refreshMarkers?.Invoke();
                    });
                }
                if (entire) refreshMarkers += PositionFlag;
                else
                {
                    refreshDetails = PositionMap;
                    refreshMarkers += PositionFlag;
                }
                return viewport;
            }

            void Draw()
            {
                MenuBackdrop();
                refreshMarkers = refreshDetails = null;
                overview = details = null;
                survey = null;
                district = null;
                var stage = new VisualElement();
                stage.style.position = Position.Absolute;
                stage.style.left = stage.style.right = full ? 0 : 22;
                stage.style.top = stage.style.bottom = full ? 0 : 24;
                if (full)
                {
                    details = MapView(false, true);
                    details.style.flexGrow = 1;
                    stage.Add(details);
                }
                if (!full)
                {
                    var title = Shadowed(Cozy.Title("Escolher região", 42));
                    title.style.alignSelf = Align.Center;
                    title.style.marginBottom = 8;
                    stage.Add(title);
                }
                var book = Cozy.Row(0);
                book.style.alignItems = Align.Stretch;
                if (full)
                {
                    book.style.position = Position.Absolute;
                    book.style.left = 16;
                    book.style.top = 16;
                    book.style.maxWidth = Length.Percent(64);
                    book.style.width = 415;
                    book.style.maxHeight = Length.Percent(80);
                }
                else
                {
                    book.style.flexGrow = 1;
                    book.style.backgroundColor = Cozy.Hex(0x753E2B);
                    Cozy.Border(book, AtlasInk, 5f);
                    book.style.paddingLeft = book.style.paddingRight = 8;
                    book.style.paddingTop = book.style.paddingBottom = 8;
                }
                var left = AtlasPage();
                left.style.flexGrow = 1;
                left.style.flexBasis = 0;
                if (!full)
                {
                    left.style.marginRight = 3;
                    left.Add(AtlasTitle("Mapa do mundo", "mapa", "FaixaAzul"));
                }
                else
                {
                    var heading = AtlasTitle("Terras da vila", "flag", "FaixaVinho");
                    heading.Add(Cozy.Grow());
                    heading.Add(TravelButton(collapsed ? "Abrir ficha" : "Recolher", () => { collapsed = !collapsed; Draw(); }));
                    left.Add(heading);
                }

                var body = new ScrollView();
                body.style.flexGrow = full ? 0 : 1;
                left.Add(body);
                var world = full ? Cozy.Column() : Cozy.Row(0);
                world.style.alignItems = Align.FlexStart;
                overview = MapView(true, false);
                overview.style.width = full ? 140 : Length.Percent(55);
                overview.style.height = full ? 140 : 236;
                world.Add(overview);
                if (!full && !string.IsNullOrEmpty(places))
                {
                    var landmarks = Cozy.Column();
                    landmarks.style.flexGrow = 1;
                    landmarks.style.paddingLeft = 8;
                    foreach (string place in places.Split(" · ", StringSplitOptions.RemoveEmptyEntries))
                    {
                        string icon = place switch
                        {
                            "Pântano" => "folha", "Maciço gelado" => "neve", "Floresta ancestral" => "arvore",
                            "Vulcão" => "campfire", "Deserto" => "sol", _ => "house"
                        };
                        var line = Cozy.Row(4);
                        line.Add(Cozy.Icon("uiicons/" + icon, Color.white, 22));
                        var label = Cozy.Text(place, 15, AtlasInk);
                        label.style.flexShrink = 1;
                        label.style.whiteSpace = WhiteSpace.Normal;
                        line.Add(label);
                        landmarks.Add(line);
                    }
                    world.Add(landmarks);
                }
                body.Add(world);
                district = Cozy.Text("", 15, AtlasGreen, bold: true);
                district.style.whiteSpace = WhiteSpace.Normal;
                district.style.marginTop = 8;
                body.Add(district);
                if (!full) body.Add(Cozy.Text("Círculo dourado · Terras da vila", 16, AtlasGreen, bold: true));
                if (full) survey = new AtlasSurvey(body);
                hint = Cozy.Text("A posição final será escolhida no terreno.", 13, AtlasInk);
                hint.style.whiteSpace = WhiteSpace.Normal;
                body.Add(hint);
                if (full && collapsed) body.style.display = DisplayStyle.None;
                book.Add(left);

                if (!full)
                {
                    var right = AtlasPage();
                    right.style.flexGrow = 1;
                    right.style.flexBasis = 0;
                    right.style.marginLeft = 3;
                    var heading = AtlasTitle("Terras da vila", "flag", "FaixaVinho");
                    heading.Add(Cozy.Grow());
                    heading.Add(TravelButton("Tela cheia", () => { full = true; Draw(); }));
                    right.Add(heading);
                    details = MapView(false, true);
                    details.style.flexGrow = 1;
                    details.style.minHeight = 88;
                    details.style.marginBottom = 8;
                    right.Add(details);
                    survey = new AtlasSurvey(right, beside: true);
                    book.Add(right);
                }
                Refresh();
                stage.Add(book);
                var footer = Cozy.Row(0);
                footer.style.justifyContent = Justify.SpaceBetween;
                footer.style.marginTop = 8;
                if (full)
                {
                    footer.style.position = Position.Absolute;
                    footer.style.left = footer.style.right = footer.style.bottom = 16;
                }
                footer.Add(TravelButton(full ? "Voltar ao livro" : "Voltar ao menu", () => { if (full) { full = false; Draw(); } else back(); }));
                footer.Add(TravelButton("Explorar região", go, Cozy.Sage, 17));
                stage.Add(footer);
                _menu.Add(stage);
            }

            Draw();
        }
    }
}

