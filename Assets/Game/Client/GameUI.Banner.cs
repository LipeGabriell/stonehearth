using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Choosing where the village goes, the way hearth-style colony games open: the player flies
    /// over the new world holding the banner. At the top, a title and what to do; at the top left,
    /// a card about the region under the mouse (or under the camera): its land, and how much game
    /// and ore it holds, 0 to 5 for the whole region; at the bottom, whether the banner can go
    /// where the mouse points.
    /// </summary>
    public partial class GameUI
    {
        Label _regionLand, _bannerStatus;
        VisualElement _faunaPips, _orePips;
        Label _faunaNone, _oreNone, _oreKinds;
        readonly Dictionary<int2, RegionRatings> _regions = new Dictionary<int2, RegionRatings>();
        int2? _shownRegion;
        string _statusOverride;

        /// <summary>The banner's spot is being chosen (the region card is up).</summary>
        public bool ChoosingBanner { get; private set; }
        /// <summary>The ratings on the region card (tests read them).</summary>
        public RegionRatings? ShownRegion => _shownRegion.HasValue && _regions.TryGetValue(_shownRegion.Value, out RegionRatings r) ? r : (RegionRatings?)null;

        public void ShowBannerChoice(System.Action backToMenu)
        {
            _menu.Clear();
            _menu.style.display = DisplayStyle.Flex;
            _menu.pickingMode = PickingMode.Ignore;
            _menu.style.backgroundColor = new Color(0, 0, 0, 0);
            _hud.style.display = DisplayStyle.None;
            _regions.Clear();
            _shownRegion = null;
            _statusOverride = null;
            ChoosingBanner = true;

            // Top: what to do.
            var top = new VisualElement();
            top.style.position = Position.Absolute;
            top.style.top = 16;
            top.style.left = top.style.right = 0;
            top.style.alignItems = Align.Center;
            top.pickingMode = PickingMode.Ignore;
            var title = Cozy.Panel(Cozy.Row(0), 6f);
            title.pickingMode = PickingMode.Ignore;
            var flag = Cozy.Icon("icons/flag", Cozy.Honey, 24);
            flag.style.marginRight = 8f;
            title.Add(flag);
            var heading = Cozy.Title("Fundar vila", 26f);
            heading.pickingMode = PickingMode.Ignore;
            title.Add(heading);
            top.Add(title);
            _menu.Add(top);

            // Top left: the region.
            var card = Cozy.Panel(new VisualElement(), 12f);
            card.style.position = Position.Absolute;
            card.style.left = 16;
            card.style.top = 16;
            card.style.width = 246;
            card.Add(Cozy.Text("Terreno", 12f, Cozy.InkSoft, bold: true));
            _regionLand = Cozy.Title("", 19f);
            _regionLand.style.marginBottom = 8;
            card.Add(_regionLand);
            card.Add(RatingRow("Caça", out _faunaPips, out _faunaNone));
            card.Add(RatingRow("Minérios", out _orePips, out _oreNone));
            _oreKinds = Cozy.Text("", 12f, Cozy.InkSoft);
            card.Add(_oreKinds);
            _menu.Add(card);

            // Bottom: can the banner go here, and the way back.
            var bottom = new VisualElement();
            bottom.style.position = Position.Absolute;
            bottom.style.bottom = 22;
            bottom.style.left = bottom.style.right = Length.Percent(22);
            bottom.style.alignItems = Align.Center;
            bottom.pickingMode = PickingMode.Ignore;
            var status = Cozy.Panel(new VisualElement(), 6f);
            status.pickingMode = PickingMode.Ignore;
            status.style.backgroundColor = Cozy.Moldura;
            _bannerStatus = Cozy.Text("", 15f, Cozy.Creme, bold: true);
            _bannerStatus.style.unityTextAlign = TextAnchor.MiddleCenter;
            _bannerStatus.pickingMode = PickingMode.Ignore;
            status.Add(_bannerStatus);
            bottom.Add(status);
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

        /// <summary>Say something in place of the tool's hint (the banner was planted).</summary>
        public void SetBannerStatus(string text)
        {
            _statusOverride = text;
            if (_bannerStatus != null) _bannerStatus.text = text;
        }

        static Label Shadowed(Label label)
        {
            label.style.textShadow = new TextShadow { offset = new Vector2(1, 1), blurRadius = 2, color = new Color(0, 0, 0, 0.7f) };
            label.style.unityTextAlign = TextAnchor.MiddleCenter;
            label.style.marginTop = 4;
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        static VisualElement RatingRow(string name, out VisualElement pips, out Label none)
        {
            var row = Cozy.Row(6);
            var label = Cozy.Text(name, 14f, Cozy.Ink, bold: true);
            label.style.width = 78;
            row.Add(label);
            pips = Cozy.Row(0);
            pips.tooltip = "Abundância na região.";
            for (int i = 0; i < Regions.MaxRating; i++)
            {
                var pip = new VisualElement();
                pip.style.width = pip.style.height = 12;
                pip.style.marginRight = 4;
                pips.Add(pip);
            }
            row.Add(pips);
            none = Cozy.Text("", 13f, Cozy.InkSoft);
            row.Add(none);
            return row;
        }

        static void ShowRating(VisualElement pips, Label none, int rating, string noneText)
        {
            pips.style.display = rating > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            none.style.display = rating > 0 ? DisplayStyle.None : DisplayStyle.Flex;
            none.text = noneText;
            for (int i = 0; i < pips.childCount; i++)
            {
                VisualElement pip = pips[i];
                bool on = i < rating;
                pip.style.backgroundColor = on ? Cozy.Honey : Cozy.CreamDark;
                Cozy.Border(pip, on ? Cozy.WoodDark : Cozy.Wood, on ? 2f : 1f, 4f);
            }
        }

        static string LandName(in RegionRatings r)
        {
            if (r.Land < 0.25f) return "Mar aberto";
            if (r.Rock > 0.35f) return r.Biome == Biome.Cold ? "Montanhas nevadas" : "Montanhas";
            string land = r.Biome switch
            {
                Biome.Desert => "Deserto",
                Biome.Cold => "Terras frias",
                _ => "Campos e bosques",
            };
            return r.Land < 0.7f ? land + " à beira d'água" : land;
        }

        /// <summary>Per frame while choosing: the region under the mouse (or the camera) on the card,
        /// and the banner tool's verdict at the bottom.</summary>
        void UpdateBannerChoice()
        {
            if (!ChoosingBanner) return;
            if (!GameBootstrap.Choosing && _statusOverride == null)
            {
                ChoosingBanner = false;
                return;
            }
            ToolController tools = ToolController.Instance;
            if (_bannerStatus != null) _bannerStatus.text = _statusOverride ?? (tools != null ? tools.Message : "");

            EntityManager em = Em;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData)))
            {
                if (q.IsEmpty) return;
                ulong seed = q.GetSingleton<VoxelWorldConfig>().Seed;
                int2 at;
                if (tools != null && tools.HasHover && !PointerOverUI) at = tools.HoverVoxel.xz;
                else if (Rig != null) at = new int2((int)math.floor(Rig.Focus.x), (int)math.floor(Rig.Focus.z));
                else return;
                int2 region = Regions.Of(at);
                if (_shownRegion.HasValue && _shownRegion.Value.Equals(region)) return;
                if (!_regions.TryGetValue(region, out RegionRatings r))
                {
                    r = Regions.Rate(region, VoxelWorldBootstrap.TerrainContextOf(em), seed);
                    _regions[region] = r;
                }
                _shownRegion = region;
                _regionLand.text = LandName(r);
                ShowRating(_faunaPips, _faunaNone, r.Fauna, "Sem animais");
                ShowRating(_orePips, _oreNone, r.Ores, "Nenhum");
                // Which ores, from the sample of the veins within reach.
                var kinds = new System.Collections.Generic.List<string>();
                if (r.Coal > 0) kinds.Add("carvão");
                if (r.Copper > 0) kinds.Add("cobre");
                if (r.Iron > 0) kinds.Add("ferro");
                if (r.Gold > 0) kinds.Add("ouro");
                _oreKinds.text = kinds.Count > 0 ? Capital(string.Join(", ", kinds)) : "";
                _oreKinds.style.display = kinds.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }
    }
}
