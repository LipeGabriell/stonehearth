using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Choosing where the village goes (BASE-4, Berço A chosen on 19/12): the player flies over
    /// the new world holding the banner. The village's lands (the plan's cradle) are outlined in
    /// mel and everything outside them is darkened; beside the chosen spot a tag says what the
    /// region holds (fauna, ore, the nearest river), beside a refused one why not; at the bottom,
    /// "Onde fica a vila" and the button that plants the banner on the chosen spot.
    /// </summary>
    public partial class GameUI
    {
        Label _bannerStatus;
        Button _plantButton;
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
        /// <summary>A river this near the spot is good news (a green chip).</summary>
        const int RiverNear = 100;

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

            // Bottom: where the village goes, and the banner planted.
            var bottom = new VisualElement();
            bottom.style.position = Position.Absolute;
            bottom.style.bottom = 24;
            bottom.style.left = bottom.style.right = 0;
            bottom.style.alignItems = Align.Center;
            bottom.pickingMode = PickingMode.Ignore;
            var panel = Cozy.Row(0);
            panel.style.marginBottom = 0;
            panel.style.backgroundColor = Cozy.Madeira;
            Cozy.Border(panel, Cozy.Moldura, 3f);
            panel.style.paddingLeft = panel.style.paddingRight = 14;
            panel.style.paddingTop = panel.style.paddingBottom = 10;
            panel.pickingMode = PickingMode.Position;
            var flag = Cozy.Icon("icons/flag", Cozy.Telha, 28f);
            flag.style.marginRight = 12;
            panel.Add(flag);
            Label heading = Cozy.Heading("Onde fica a vila", 18f);
            heading.style.marginRight = 12;
            panel.Add(heading);
            _plantButton = Cozy.Btn("Fincar o estandarte", () => ToolController.Instance?.PlantChosenBanner(), Cozy.BtnKind.Primary);
            panel.Add(_plantButton);
            _bannerStatus = Cozy.Txt("", 14f, Cozy.Creme);
            _bannerStatus.style.display = DisplayStyle.None;
            panel.Add(_bannerStatus);
            bottom.Add(panel);
            _menu.Add(bottom);

            Button back = Cozy.Button("Voltar ao menu", backToMenu, Cozy.CreamDark, 14f);
            back.style.position = Position.Absolute;
            back.style.left = 16;
            back.style.bottom = 16;
            _menu.Add(back);

            // Bottom right: not this map? Another one, from a new seed.
            var reroll = new VisualElement();
            reroll.style.position = Position.Absolute;
            reroll.style.right = 16;
            reroll.style.bottom = 16;
            reroll.style.alignItems = Align.FlexEnd;
            reroll.pickingMode = PickingMode.Ignore;
            long seed = GameBootstrap.Instance != null ? GameBootstrap.Instance.Seed : 0;
            string seedName = SeedOf(SeedText) == seed ? SeedText : seed.ToString();
            reroll.Add(Shadowed(Cozy.Text($"Semente {seedName}", 12f, Cozy.Creme)));
            Button another = Cozy.Button("Outro mapa", () =>
            {
                Sounds.Ui("confirm", 0.4f);
                GameBootstrap.Instance?.RerollMap();
            }, Cozy.Honey, 15f);
            another.tooltip = "Mantém os aldeões escolhidos.";
            another.style.marginTop = 4;
            reroll.Add(another);
            _menu.Add(reroll);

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

        /// <summary>Say something in place of the button (the banner is being planted).</summary>
        public void SetBannerStatus(string text)
        {
            _statusOverride = text;
            if (_bannerStatus == null) return;
            _bannerStatus.text = text;
            _bannerStatus.style.display = DisplayStyle.Flex;
            if (_plantButton != null) _plantButton.style.display = DisplayStyle.None;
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

        /// <summary>What the chosen (or hovered good) spot holds: fauna, ore, the river.</summary>
        void FillSpotTag(EntityManager em, int3 spot, ulong seed)
        {
            RegionRatings r = RegionAt(em, spot.xz, seed);
            int river = RiverFrom(em, spot.xz);
            string key = $"{r.Region}|{r.Fauna}|{r.Ores}|{river}";
            if (_spotTag.userData as string == key) return;
            _spotTag.userData = key;
            _spotTag.Clear();
            Label title = Cozy.Txt("Estandarte aqui", 14f, Cozy.Mel);
            title.style.marginBottom = 6;
            _spotTag.Add(title);
            var chips = Cozy.Row(0);
            chips.style.marginBottom = 0;
            VisualElement fauna = Cozy.Chip($"fauna {r.Fauna}", Cozy.ChipKind.Plain, "icons/coelho", Cozy.Creme);
            fauna.tooltip = "Fauna da região";
            fauna.style.marginRight = 6;
            chips.Add(fauna);
            VisualElement ore = Cozy.Chip($"minério {r.Ores}", Cozy.ChipKind.Plain, "icons/ore", Cozy.Telha);
            ore.tooltip = "Minério da região";
            ore.style.marginRight = 6;
            chips.Add(ore);
            if (river >= 0) chips.Add(Cozy.Chip($"rio a {river} blocos", river <= RiverNear ? Cozy.ChipKind.Good : Cozy.ChipKind.Plain, "icons/gota", Cozy.Ceu));
            _spotTag.Add(chips);
        }

        /// <summary>Per frame while choosing: the lands' outline, the tags by the spots, the button.</summary>
        void UpdateBannerChoice()
        {
            if (!ChoosingBanner) return;
            if (!GameBootstrap.Choosing && _statusOverride == null)
            {
                ChoosingBanner = false;
                return;
            }
            ToolController tools = ToolController.Instance;
            EntityManager em = Em;
            ulong seed;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData)))
            {
                if (q.IsEmpty) return;
                seed = q.GetSingleton<VoxelWorldConfig>().Seed;
            }
            if (!_cradleEdgeMade) MakeCradleEdge(em);
            ProjectCradleEdge();
            _cradleShade.MarkDirtyRepaint();

            // "Terras da vila" over the top of the outline that is on the screen.
            int top = -1;
            float width = _root.layout.width > 0f ? _root.layout.width : 1600f, height = _root.layout.height > 0f ? _root.layout.height : 900f;
            for (int i = 0; i < _cradleScreen.Count; i++)
            {
                Vector2 p = _cradleScreen[i];
                if (p.x < 0f || p.x > width - 140f || p.y < 40f || p.y > height) continue;
                if (top < 0 || p.y < _cradleScreen[top].y) top = i;
            }
            _cradleLabel.style.display = top >= 0 && _statusOverride == null ? DisplayStyle.Flex : DisplayStyle.None;
            if (top >= 0)
            {
                _cradleLabel.style.left = _cradleScreen[top].x - 8f;
                _cradleLabel.style.top = _cradleScreen[top].y - 40f;
            }

            int3? chosen = tools != null ? tools.BannerChosen : null;
            if (_statusOverride != null) chosen = null;
            if (chosen.HasValue && PlaceTag(_spotTag, chosen.Value)) FillSpotTag(em, chosen.Value, seed);
            else if (!chosen.HasValue) _spotTag.style.display = DisplayStyle.None;

            // The spot under the cursor: what it holds while nothing is chosen, or why not.
            int3? hover = tools != null && _statusOverride == null ? tools.BannerHover : null;
            if (hover.HasValue && tools.BannerWhy != null)
            {
                if (PlaceTag(_hoverTag, hover.Value) && _hoverTag.userData as string != tools.BannerWhy)
                {
                    _hoverTag.userData = tools.BannerWhy;
                    _hoverTag.Clear();
                    string why = tools.BannerWhy.TrimEnd('.');
                    _hoverTag.Add(Cozy.Chip(why.Length > 0 ? char.ToLowerInvariant(why[0]) + why.Substring(1) : why, Cozy.ChipKind.Alarm));
                }
            }
            else
            {
                _hoverTag.style.display = DisplayStyle.None;
                if (hover.HasValue && !chosen.HasValue && PlaceTag(_spotTag, hover.Value)) FillSpotTag(em, hover.Value, seed);
                else if (!chosen.HasValue) _spotTag.style.display = DisplayStyle.None;
            }
            if (!chosen.HasValue && !hover.HasValue && Rig != null) RegionAt(em, new int2((int)math.floor(Rig.Focus.x), (int)math.floor(Rig.Focus.z)), seed);

            if (_plantButton != null && _statusOverride == null)
            {
                _plantButton.SetEnabled(chosen.HasValue);
                _plantButton.style.opacity = chosen.HasValue ? 1f : 0.5f;
            }
        }
    }
}
