using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        Label _bannerStatus;
        VisualElement _foundationCard, _foundationActions;
        AtlasSurvey _foundationSurvey;
        int3? _surveyedBanner;
        Matrix4x4 _cradleProjection;
        Vector2 _cradlePanelSize;
        VisualElement _cradleShade, _cradleLabel, _spotTag, _hoverTag;
        readonly Dictionary<int2, RegionRatings> _regions = new Dictionary<int2, RegionRatings>();
        int2? _shownRegion;
        string _statusOverride;
        /// <summary>The lands' edge on the ground (world points round the cradle), made once per world.</summary>
        readonly List<Vector3> _cradleEdge = new List<Vector3>();
        readonly List<Vector2> _cradleScreen = new List<Vector2>();
        bool _cradleEdgeMade;
        /// <summary>The nearest river from a spot (by its map cell), in blocks; -1: none within reach.</summary>
        readonly Dictionary<int2, int> _riverFrom = new Dictionary<int2, int>();
        const int RiverLook = 200;

        /// <summary>The banner's spot is being chosen.</summary>
        public bool ChoosingBanner { get; private set; }
        /// <summary>The ratings of the region under the spot shown (tests read them).</summary>
        public RegionRatings? ShownRegion => _shownRegion.HasValue && _regions.TryGetValue(_shownRegion.Value, out RegionRatings r) ? r : (RegionRatings?)null;

        public void ShowBannerChoice(System.Action backToMenu)
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            _menu.pickingMode = PickingMode.Ignore;
            _menu.style.backgroundColor = new Color(0, 0, 0, 0);
            _hud.style.display = DisplayStyle.None;
            _regions.Clear();
            _atlasCover.Clear();
            _surveyedBanner = null;
            _cradleProjection = default;
            _cradlePanelSize = default;
            _riverFrom.Clear();
            _shownRegion = null;
            _statusOverride = null;
            _cradleEdge.Clear();
            _cradleEdgeMade = false;
            ChoosingBanner = true;

            // Outside the lands, darker; their edge in mel.
            _cradleShade = new VisualElement { pickingMode = PickingMode.Ignore };
            _cradleShade.style.position = Position.Absolute;
            _cradleShade.style.left = _cradleShade.style.right = _cradleShade.style.top = _cradleShade.style.bottom = 0;
            _cradleShade.generateVisualContent += PaintCradle;
            _menu.Add(_cradleShade);
            _cradleLabel = TagPanel();
            _cradleLabel.Add(Cozy.Txt("Terras da vila", 14f, Cozy.Mel));
            _menu.Add(_cradleLabel);
            _spotTag = TagPanel();
            _menu.Add(_spotTag);
            _hoverTag = TagPanel();
            _menu.Add(_hoverTag);

            _spotTag.pickingMode = PickingMode.Position;
            _spotTag.style.backgroundColor = AtlasGreen;
            _spotTag.style.width = 212;
            _spotTag.Add(Cozy.Text("Local escolhido", 17f, Cozy.Creme, bold: true));
            _spotTag.Add(Cozy.Btn("Fincar estandarte", () =>
            {
                if (ToolController.Instance?.PlantChosenBanner() == false && _bannerStatus != null)
                    _bannerStatus.text = "Escolha novamente um ponto em chão firme.";
            }, Cozy.BtnKind.Primary, "uiicons/flag"));

            _foundationCard = AtlasPage();
            _foundationCard.style.position = Position.Absolute;
            _foundationCard.style.left = 16f;
            _foundationCard.style.top = Length.Percent(17);
            _foundationCard.style.width = 336f;
            _foundationCard.style.maxWidth = Length.Percent(58);
            var title = AtlasTitle("Fundar a vila", "flag", "FaixaVinho");
            title.Add(Cozy.Grow());
            var survey = Cozy.Column();
            Button collapse = null;
            collapse = TravelButton("‹", () =>
            {
                bool opening = survey.style.display.value == DisplayStyle.None;
                survey.style.display = opening ? DisplayStyle.Flex : DisplayStyle.None;
                collapse.text = opening ? "‹" : "›";
                collapse.tooltip = opening ? "Recolher ficha" : "Abrir ficha";
            });
            collapse.tooltip = "Recolher ficha";
            title.Add(collapse);
            _foundationCard.Add(title);
            _foundationSurvey = new AtlasSurvey(survey);
            _bannerStatus = Cozy.Text("Clique em chão firme para escolher onde fincar o estandarte.", 14f, AtlasInk);
            _bannerStatus.style.whiteSpace = WhiteSpace.Normal;
            _bannerStatus.style.marginTop = 8;
            survey.Add(_bannerStatus);
            _foundationCard.Add(survey);
            _menu.Add(_foundationCard);

            _foundationActions = Cozy.Row(6);
            _foundationActions.style.position = Position.Absolute;
            _foundationActions.style.left = _foundationActions.style.right = _foundationActions.style.top = 16;
            _foundationActions.pickingMode = PickingMode.Ignore;
            _foundationActions.Add(TravelButton("Voltar ao menu", backToMenu));
            _foundationActions.Add(TravelButton("Voltar às terras", () => GameBootstrap.Instance?.RecenterBanner()));
            _foundationActions.Add(Cozy.Grow());
            long seed = GameBootstrap.Instance != null ? GameBootstrap.Instance.Seed : 0;
            string seedName = SeedOf(SeedText) == seed ? SeedText : seed.ToString();
            _foundationActions.Add(Shadowed(Cozy.Text($"Semente {seedName}", 13f, Cozy.Creme)));
            var another = TravelButton("Outro mapa", () =>
            {
                Sounds.Ui("confirm", 0.4f);
                GameBootstrap.Instance?.RerollMap();
            });
            another.tooltip = "Mantém os aldeões escolhidos.";
            _foundationActions.Add(another);
            _menu.Add(_foundationActions);

            UpdateBannerChoice();
        }

        /// <summary>A small dark tag that stands over the world (the "hud" of the mockups).</summary>
        static VisualElement TagPanel()
        {
            var tag = Cozy.Column();
            tag.pickingMode = PickingMode.Ignore;
            tag.style.position = Position.Absolute;
            tag.style.backgroundColor = Cozy.Barra;
            Cozy.Border(tag, Cozy.Moldura, 3f);
            tag.style.paddingLeft = tag.style.paddingRight = 10;
            tag.style.paddingTop = tag.style.paddingBottom = 6;
            tag.style.display = DisplayStyle.None;
            return tag;
        }

        public void SetBannerStatus(string text)
        {
            _statusOverride = text;
            ChoosingBanner = false;
            _menu.Clear();
            var status = Shadowed(Cozy.Text(text, 21, Cozy.Creme, bold: true));
            status.style.position = Position.Absolute;
            status.style.bottom = 34;
            status.style.alignSelf = Align.Center;
            _menu.Add(status);
        }

        public void ShowFoundationArrival(EntityManager em, Entity pile)
        {
            _menu.Clear();
            var title = AtlasPage();
            title.style.position = Position.Absolute;
            title.style.left = title.style.top = 18;
            title.Add(AtlasTitle("Vila fundada", "flag", "FaixaAzul"));
            title.Add(Cozy.Text(VillageName.Of(em), 24f, AtlasGreen, bold: true));
            _menu.Add(title);

            if (!em.Exists(pile)) return;
            var provisions = AtlasPage();
            provisions.style.position = Position.Absolute;
            provisions.style.left = provisions.style.right = provisions.style.bottom = 18;
            var row = Cozy.Row(8);
            row.style.flexWrap = Wrap.Wrap;
            row.Add(Cozy.Text("Provisões", 18f, AtlasInk, bold: true));
            var coin = Cozy.Row(3);
            coin.tooltip = "Moedas";
            coin.Add(Cozy.Icon("uiicons/coins", Color.white, 30));
            coin.Add(Cozy.Text(em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins.ToString(), 15, AtlasInk));
            row.Add(coin);
            var totals = new Dictionary<Item, int>();
            foreach (StockpileSlot slot in em.GetBuffer<StockpileSlot>(pile, true))
            {
                if (slot.Count <= 0) continue;
                totals[slot.Item] = totals.TryGetValue(slot.Item, out int count) ? count + slot.Count : slot.Count;
            }
            foreach (var item in totals)
            {
                var entry = Cozy.Row(3);
                entry.tooltip = ItemCatalog.Name(item.Key);
                entry.Add(Cozy.ItemIcon(item.Key, 30));
                entry.Add(Cozy.Text("×" + item.Value, 15, AtlasInk));
                row.Add(entry);
            }
            provisions.Add(row);
            _menu.Add(provisions);
        }

        static Label Shadowed(Label label)
        {
            label.style.textShadow = new TextShadow { offset = new Vector2(1, 1), blurRadius = 2, color = new Color(0, 0, 0, 0.7f) };
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.marginTop = 4;
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        /// <summary>A world point on the panel (the camera's whole view is the whole panel); false behind the camera.</summary>
        bool WorldToPanel(Vector3 world, out Vector2 panel)
        {
            panel = default;
            if (_camera == null || _root == null) return false;
            Vector3 s = _camera.WorldToScreenPoint(world);
            if (s.z <= 0f) return false;
            panel = ScreenOnPanel(s);
            return true;
        }

        Vector2 ScreenOnPanel(Vector3 s)
        {
            float w = _root.layout.width > 0f ? _root.layout.width : 1600f, h = _root.layout.height > 0f ? _root.layout.height : 900f;
            return new Vector2(s.x / Mathf.Max(1, _camera.pixelWidth) * w, (1f - s.y / Mathf.Max(1, _camera.pixelHeight)) * h);
        }

        /// <summary>The lands' edge on the ground, once: points round the cradle at the surface.</summary>
        void MakeCradleEdge(EntityManager em)
        {
            _cradleEdgeMade = true;
            _cradleEdge.Clear();
            using var q = em.CreateEntityQuery(typeof(WorldMapData));
            if (q.IsEmpty) return;
            if (!WorldPlan.TryFind(q.GetSingleton<WorldMapData>().Map.Plan, PlaceKind.Cradle, out PlanPlace cradle)) return;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            const int Points = 144;
            for (int i = 0; i < Points; i++)
            {
                float a = i * 2f * math.PI / Points;
                float2 p = cradle.Centre + new float2(math.sin(a), math.cos(a)) * cradle.Radius;
                int x = (int)math.floor(p.x), z = (int)math.floor(p.y);
                float y = TerrainGenerator.SurfaceHeight(x, z, ctx) + 1f;
                _cradleEdge.Add(new Vector3(p.x, y, p.y));
            }
        }

        /// <summary>
        /// The edge on the panel this frame: in the camera's space, cut at a plane just in front
        /// of it (a ring round the camera would turn inside out behind it), then projected.
        /// </summary>
        void ProjectCradleEdge()
        {
            _cradleScreen.Clear();
            if (_camera == null || _cradleEdge.Count == 0) return;
            Matrix4x4 view = _camera.worldToCameraMatrix, proj = _camera.projectionMatrix;
            float near = _camera.nearClipPlane + 0.5f;
            int n = _cradleEdge.Count;
            Vector3 Eye(int i) => view.MultiplyPoint3x4(_cradleEdge[i]);
            void Put(Vector3 v)
            {
                Vector4 c = proj * new Vector4(v.x, v.y, v.z, 1f);
                if (c.w <= 1e-5f) return;
                var s = new Vector3((c.x / c.w * 0.5f + 0.5f) * _camera.pixelWidth, (c.y / c.w * 0.5f + 0.5f) * _camera.pixelHeight, 1f);
                _cradleScreen.Add(ScreenOnPanel(s));
            }
            for (int i = 0; i < n; i++)
            {
                Vector3 a = Eye(i), b = Eye((i + 1) % n);
                // The camera looks down -z: a point is in front while -z >= near.
                bool aIn = -a.z >= near, bIn = -b.z >= near;
                if (aIn) Put(a);
                if (aIn != bIn)
                {
                    float t = (near + a.z) / (a.z - b.z);
                    Put(Vector3.Lerp(a, b, t));
                }
            }
        }

        void PaintCradle(MeshGenerationContext ctx)
        {
            if (_cradleScreen.Count < 3) return;
            Rect r = _cradleShade.contentRect;
            Painter2D p = ctx.painter2D;
            p.BeginPath();
            p.MoveTo(new Vector2(0, 0));
            p.LineTo(new Vector2(r.width, 0));
            p.LineTo(new Vector2(r.width, r.height));
            p.LineTo(new Vector2(0, r.height));
            p.ClosePath();
            p.MoveTo(_cradleScreen[0]);
            for (int i = 1; i < _cradleScreen.Count; i++) p.LineTo(_cradleScreen[i]);
            p.ClosePath();
            p.fillColor = new Color(0.08f, 0.06f, 0.05f, 0.45f);
            p.Fill(FillRule.OddEven);
            p.BeginPath();
            p.MoveTo(_cradleScreen[0]);
            for (int i = 1; i < _cradleScreen.Count; i++) p.LineTo(_cradleScreen[i]);
            p.ClosePath();
            p.strokeColor = Cozy.Mel;
            p.lineWidth = 3f;
            p.lineJoin = LineJoin.Miter;
            p.Stroke();
        }

        /// <summary>Blocks from a spot to the nearest river on the world's map (-1: none within RiverLook).</summary>
        int RiverFrom(EntityManager em, int2 at)
        {
            int2 key = WorldMap.CellOf(at);
            if (_riverFrom.TryGetValue(key, out int known)) return known;
            int best = -1;
            using (var q = em.CreateEntityQuery(typeof(WorldMapData)))
            {
                if (!q.IsEmpty)
                {
                    WorldMap map = q.GetSingleton<WorldMapData>().Map;
                    int reach = RiverLook / WorldMap.CellSize;
                    float bestD = float.MaxValue;
                    for (int dz = -reach; dz <= reach; dz++)
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        int2 c = key + new int2(dx, dz);
                        if (!map.InBounds(c) || !map.IsRiver(map.Index(c))) continue;
                        float d = math.distance(WorldMap.CellCentre(c), (float2)at);
                        if (d < bestD) bestD = d;
                    }
                    if (bestD <= RiverLook) best = (int)math.round(bestD / 10f) * 10;
                }
            }
            _riverFrom[key] = best;
            return best;
        }

        RegionRatings RegionAt(EntityManager em, int2 at, ulong seed)
        {
            int2 region = Regions.Of(at);
            if (!_regions.TryGetValue(region, out RegionRatings r))
            {
                r = Regions.Rate(region, VoxelWorldBootstrap.TerrainContextOf(em), seed);
                _regions[region] = r;
            }
            _shownRegion = region;
            return r;
        }

        /// <summary>A tag beside a spot on the ground (or hidden when it is off the screen).</summary>
        bool PlaceTag(VisualElement tag, int3 spot)
        {
            if (!WorldToPanel(new Vector3(spot.x + 0.5f, spot.y + 1f, spot.z + 0.5f), out Vector2 at))
            {
                tag.style.display = DisplayStyle.None;
                return false;
            }
            tag.style.display = DisplayStyle.Flex;
            tag.style.left = at.x + 46f;
            tag.style.top = at.y - 30f;
            return true;
        }

        /// <summary>Atualiza a ficha quando o foco muda e a borda quando a câmera se move.</summary>
        void UpdateBannerChoice()
        {
            if (!ChoosingBanner) return;
            if (!GameBootstrap.Choosing)
            {
                ChoosingBanner = false;
                return;
            }
            ToolController tools = ToolController.Instance;
            EntityManager em = Em;
            using var query = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (query.IsEmpty) return;
            ulong seed = query.GetSingleton<VoxelWorldConfig>().Seed;

            if (!_cradleEdgeMade) MakeCradleEdge(em);
            Matrix4x4 projection = _camera.projectionMatrix * _camera.worldToCameraMatrix;
            Vector2 panelSize = _root.layout.size;
            if (_cradleProjection != projection || _cradlePanelSize != panelSize)
            {
                _cradleProjection = projection;
                _cradlePanelSize = panelSize;
                ProjectCradleEdge();
                _cradleShade.MarkDirtyRepaint();
            }

            int top = -1;
            float width = panelSize.x > 0f ? panelSize.x : 1600f, height = panelSize.y > 0f ? panelSize.y : 900f;
            for (int i = 0; i < _cradleScreen.Count; i++)
            {
                Vector2 p = _cradleScreen[i];
                if (p.x < 0f || p.x > width - 140f || p.y < 92f || p.y > height) continue;
                if (top < 0 || p.y < _cradleScreen[top].y) top = i;
            }
            _cradleLabel.style.display = top >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (top >= 0)
            {
                _cradleLabel.style.left = _cradleScreen[top].x - 8f;
                _cradleLabel.style.top = _cradleScreen[top].y - 40f;
            }

            int3? chosen = tools != null ? tools.BannerChosen : null;
            if (chosen.HasValue && PlaceTag(_spotTag, chosen.Value))
            {
                float x = _spotTag.style.left.value.value;
                if (x > width - 225f) x -= 270f;
                _spotTag.style.left = Mathf.Clamp(x, 8f, Mathf.Max(8f, width - 220f));
                _spotTag.style.top = Mathf.Clamp(_spotTag.style.top.value.value, 74f, Mathf.Max(74f, height - 96f));
            }
            else _spotTag.style.display = DisplayStyle.None;

            int3? hover = tools != null ? tools.BannerHover : null;
            string why = tools != null ? tools.BannerWhy : null;
            if (hover.HasValue && why != null && PlaceTag(_hoverTag, hover.Value))
            {
                if (_hoverTag.userData as string != why)
                {
                    _hoverTag.userData = why;
                    _hoverTag.Clear();
                    _hoverTag.Add(Cozy.Chip(why, Cozy.ChipKind.Alarm));
                }
            }
            else _hoverTag.style.display = DisplayStyle.None;

            Vector3 focus = Rig != null ? Rig.Focus : Vector3.zero;
            int3 probe = chosen ?? new int3(Mathf.FloorToInt(focus.x / 4f) * 4, 0, Mathf.FloorToInt(focus.z / 4f) * 4);
            if (!_surveyedBanner.HasValue || !_surveyedBanner.Value.Equals(probe))
            {
                _surveyedBanner = probe;
                _foundationSurvey.Show(SurveyGround(em, probe.xz, seed));
                _bannerStatus.text = chosen.HasValue ? "Confirme no marcador do estandarte."
                    : "Clique em chão firme para escolher onde fincar o estandarte.";
            }
        }
    }
}
