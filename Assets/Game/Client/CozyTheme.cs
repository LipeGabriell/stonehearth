using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>The palette of the Aconchego design system (madeira por fora, pergaminho por dentro,
    /// mel nos títulos) and small helpers to style UI Toolkit elements from code.</summary>
    public static partial class Cozy
    {
        // Os tokens, com os valores do guia do Astra (specs/interface/padroes.json, 22/12): contorno,
        // madeira, fundo, texto, secundário, título, seleção, ganho e falta. Os outros do guia
        // (linha clara, cabeçalho, botão, rótulo) estão em CozyGuia.cs.
        public static readonly Color Barra = Hex(0x241912);
        public static readonly Color Moldura = Hex(0x241912);
        public static readonly Color Madeira = Hex(0x543B2D);
        public static readonly Color MadeiraClara = Hex(0x724F36);
        public static readonly Color Musgo = Hex(0x5F6B45);
        public static readonly Color MusgoClaro = Hex(0x7E8A5C);
        public static readonly Color Fundo = Hex(0x342922);
        public static readonly Color Pergaminho = Hex(0xCDB98E);
        public static readonly Color Papel = Hex(0xE8DCC0);
        public static readonly Color Tinta = Hex(0x3E291E);
        public static readonly Color TintaSuave = Hex(0x5A4533);
        public static readonly Color Creme = Hex(0xFFEFCE);
        public static readonly Color CremeSuave = Hex(0xD9BEA0);
        public static readonly Color Mel = Hex(0xFFD279);
        public static readonly Color Ambar = Hex(0xFFCB61);
        public static readonly Color Broto = Hex(0xB7DB8D);
        public static readonly Color Telha = Hex(0xFFA283);
        public static readonly Color TelhaEscura = Hex(0x7E2A1E);
        public static readonly Color Ceu = Hex(0x7FB2C9);
        public static readonly Color Botao = Hex(0x5C402F);

        // The older names, now meaning their place on the dark wood (the whole HUD follows).
        /// <summary>A panel's body.</summary>
        public static readonly Color Cream = Madeira;
        /// <summary>A plain button.</summary>
        public static readonly Color CreamDark = MadeiraClara;
        /// <summary>An inset (lists, cards on wood).</summary>
        public static readonly Color Paper = Fundo;
        public static readonly Color Wood = Hex(0xA9825A);
        /// <summary>Headings and names: the design system's mel.</summary>
        public static readonly Color WoodDark = Mel;
        /// <summary>Text on wood.</summary>
        public static readonly Color Ink = Creme;
        public static readonly Color InkSoft = CremeSuave;
        public static readonly Color Sage = Hex(0x93AF7F);
        public static readonly Color SageDark = Broto;
        public static readonly Color Terracotta = Telha;
        public static readonly Color Honey = Mel;
        public static readonly Color Sky = Ceu;
        public static readonly Color Berry = Hex(0xB76E86);
        public static readonly Color Shadow = new Color(0.1f, 0.07f, 0.05f, 0.45f);

        /// <summary>Text on this fill: dark ink on light fills (mel, pergaminho), cream on wood.</summary>
        public static Color TextOn(Color fill) => 0.2126f * fill.r + 0.7152f * fill.g + 0.0722f * fill.b > 0.5f ? Tinta : Creme;

        static Font s_title, s_body;
        /// <summary>Baloo 2 (titles) and Nunito (text): rounded, SIL OFL, in Resources/Fonts.</summary>
        public static Font TitleFont => s_title != null ? s_title : (s_title = Resources.Load<Font>("Fonts/Baloo2-ExtraBold"));
        public static Font BodyFont => s_body != null ? s_body : (s_body = Resources.Load<Font>("Fonts/Nunito-Bold"));

        /// <summary>A title: Baloo 2 in mel (window titles, names, category headings).</summary>
        public static Label Title(string text, float size = 20f, Color? color = null)
        {
            Label label = Text(text, size, color ?? Mel, bold: false);
            if (TitleFont != null) label.style.unityFontDefinition = FontDefinition.FromFont(TitleFont);
            label.style.textShadow = new TextShadow { offset = new Vector2(0, 2), blurRadius = 0, color = new Color(0, 0, 0, 0.35f) };
            return label;
        }

        public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        /// <summary>A sprite from Resources/Sprites (Kenney CC0 packs, recoloured to this palette); null if missing.</summary>
        public static Texture2D Sprite(string path)
        {
            if (!s_sprites.TryGetValue(path, out Texture2D t))
            {
                t = Resources.Load<Texture2D>("Sprites/" + path);
                s_sprites[path] = t;
            }
            return t;
        }

        static readonly System.Collections.Generic.Dictionary<string, Texture2D> s_sprites = new System.Collections.Generic.Dictionary<string, Texture2D>();

        /// <summary>Use a sprite as a nine-sliced background (corners stay crisp when stretched).</summary>
        public static bool SliceBackground(VisualElement e, string path, int slice, Color? tint = null)
        {
            Texture2D t = Sprite(path);
            if (t == null) return false;
            e.style.backgroundImage = new StyleBackground(t);
            e.style.unitySliceLeft = e.style.unitySliceRight = e.style.unitySliceTop = e.style.unitySliceBottom = slice;
            e.style.unitySliceScale = 0.5f; // the sprites are the double-size versions
            e.style.unityBackgroundImageTintColor = tint ?? Color.white;
            e.style.backgroundColor = new Color(0, 0, 0, 0);
            return true;
        }

        public static T Panel<T>(T e, float padding = 10f) where T : VisualElement
        {
            // A seção do guia: madeira, contorno de 4 px e a linha clara de 3 px por dentro.
            Moldura4(e);
            e.style.paddingLeft = e.style.paddingRight = padding + 9f;
            e.style.paddingTop = e.style.paddingBottom = padding * 0.8f + 9f;
            return e;
        }

        /// <summary>An icon from Resources/Sprites: a white silhouette tinted with a palette colour, or,
        /// where the interface has its own coloured drawing of the same name (Sprites/uiicons/{name},
        /// drawn by Tools/voxart/uiicons.py), that drawing as it is. The mood faces and the health
        /// heart are drawn in greys and still take the tint.</summary>
        public static VisualElement Icon(string path, Color tint, float size = 20f)
        {
            var icon = new VisualElement();
            icon.style.width = icon.style.height = size;
            icon.style.flexShrink = 0;
            Texture2D t = Sprite(path);
            string name = path.Substring(path.LastIndexOf('/') + 1);
            if (path.StartsWith("icones/") || path.StartsWith("marcas/")) tint = Color.white; // os do guia e as marcas vão como são
            Texture2D own = path.StartsWith("uiicons/") || path.StartsWith("itemicons/") || path.StartsWith("icones/") || path.StartsWith("marcas/") ? null : Sprite("uiicons/" + name);
            if (own != null)
            {
                t = own;
                if (name != "heart" && !name.StartsWith("mood_")) tint = Color.white;
            }
            if (t != null)
            {
                icon.style.backgroundImage = new StyleBackground(t);
                icon.style.unityBackgroundImageTintColor = tint;
            }
            else
            {
                icon.style.backgroundColor = tint;
                Border(icon, WoodDark, 1f, 3f);
            }
            icon.pickingMode = PickingMode.Ignore;
            return icon;
        }

        /// <summary>The picture of an item: its own drawing (Sprites/itemicons/{item}.png, made from
        /// its voxel model) when there is one; otherwise a coloured sprite, or a tinted silhouette.</summary>
        public static VisualElement ItemIcon(Hearth.Voxels.Construction.Item item, float size = 22f)
        {
            string own = "itemicons/" + item.ToString().ToLowerInvariant();
            if (Sprite(own) != null) return Icon(own, Color.white, size);
            (string path, Color tint) = item switch
            {
                Hearth.Voxels.Construction.Item.Log => ("icons/lumber", Hex(0x8A6239)),
                Hearth.Voxels.Construction.Item.Stone => ("icons/ore", Hex(0x9A9AA2)),
                Hearth.Voxels.Construction.Item.Grain => ("icons/wheat", Honey),
                Hearth.Voxels.Construction.Item.Flour => ("items/flour", Color.white),
                Hearth.Voxels.Construction.Item.Bread => ("items/bread", Color.white),
                Hearth.Voxels.Construction.Item.Berries => ("icons/apple", Berry),
                Hearth.Voxels.Construction.Item.Apple => ("icons/apple", Hex(0xC8433A)),
                Hearth.Voxels.Construction.Item.Orange => ("icons/apple", Hex(0xEE9432)),
                Hearth.Voxels.Construction.Item.Coal => ("icons/ore", Hex(0x4A484F)),
                Hearth.Voxels.Construction.Item.CopperOre => ("icons/ore", Hex(0x5CA68E)),
                Hearth.Voxels.Construction.Item.IronOre => ("icons/ore", Hex(0xB05E46)),
                Hearth.Voxels.Construction.Item.GoldOre => ("icons/ore", Hex(0xECBE42)),
                Hearth.Voxels.Construction.Item.Axe => ("items/axe", Color.white),
                Hearth.Voxels.Construction.Item.Pickaxe => ("items/pickaxe", Color.white),
                Hearth.Voxels.Construction.Item.Hoe => ("items/shovel", Color.white),
                Hearth.Voxels.Construction.Item.Saw => ("items/saw", Color.white),
                Hearth.Voxels.Construction.Item.Ladle => ("items/spoon", Color.white),
                Hearth.Voxels.Construction.Item.Bed => ("items/bed", Color.white),
                Hearth.Voxels.Construction.Item.Chest => ("icons/pouch", Hex(0x966842)),
                Hearth.Voxels.Construction.Item.Wheelbarrow => ("icons/hand", Hex(0xB08052)),
                Hearth.Voxels.Construction.Item.Stew => ("icons/apple", Hex(0xB06840)),
                Hearth.Voxels.Construction.Item.ApplePie => ("icons/apple", Hex(0xD69E5C)),
                Hearth.Voxels.Construction.Item.IronBar => ("icons/ore", Hex(0x969CA6)),
                Hearth.Voxels.Construction.Item.CopperBar => ("icons/ore", Hex(0xC47852)),
                Hearth.Voxels.Construction.Item.IronPickaxe => ("items/pickaxe", Hex(0xC8D0DA)),
                Hearth.Voxels.Construction.Item.IronAxe => ("items/axe", Hex(0xC8D0DA)),
                Hearth.Voxels.Construction.Item.WoodenSword => ("uiicons/espadas", Hex(0xB47D47)),
                Hearth.Voxels.Construction.Item.Sword => ("uiicons/espadas", Hex(0xC8D0DA)),
                Hearth.Voxels.Construction.Item.StoneBrick => ("icons/ore", Hex(0x969CA3)),
                Hearth.Voxels.Construction.Item.Hammer => ("items/hammer", Color.white),
                Hearth.Voxels.Construction.Item.Chisel => ("items/hammer", Hex(0xB4B8BD)),
                Hearth.Voxels.Construction.Item.TinOre => ("icons/ore", Hex(0xA8B6AA)),
                Hearth.Voxels.Construction.Item.SilverOre => ("icons/ore", Hex(0xD6DEE8)),
                Hearth.Voxels.Construction.Item.BronzeBar => ("icons/ore", Hex(0xC49252)),
                Hearth.Voxels.Construction.Item.DarkStone => ("icons/ore", Hex(0x76767E)),
                Hearth.Voxels.Construction.Item.Sandstone => ("icons/ore", Hex(0xD8B88A)),
                Hearth.Voxels.Construction.Item.Mushroom => ("icons/apple", Hex(0xBE7860)),
                Hearth.Voxels.Construction.Item.Lantern => ("icons/campfire", Hex(0xE6B867)),
                Hearth.Voxels.Construction.Item.Carrot => ("icons/apple", Hex(0xE58A3E)),
                Hearth.Voxels.Construction.Item.Turnip => ("icons/apple", Hex(0xD9C8DC)),
                Hearth.Voxels.Construction.Item.Corn => ("icons/wheat", Hex(0xF0C850)),
                Hearth.Voxels.Construction.Item.Pumpkin => ("icons/apple", Hex(0xE08A34)),
                Hearth.Voxels.Construction.Item.Flax => ("icons/wheat", Hex(0x8AA6D8)),
                Hearth.Voxels.Construction.Item.Dye => ("icons/pouch", Hex(0xC0466E)),
                Hearth.Voxels.Construction.Item.Sapling => ("icons/lumber", Hex(0x75A95B)),
                Hearth.Voxels.Construction.Item.FishingRod => ("icons/lumber", Hex(0xAC8152)),
                Hearth.Voxels.Construction.Item.Fish => ("icons/apple", Hex(0x8DB4C8)),
                Hearth.Voxels.Construction.Item.RoastFish => ("icons/apple", Hex(0xC98A4E)),
                Hearth.Voxels.Construction.Item.Honey => ("icons/pouch", Hex(0xE6B867)),
                Hearth.Voxels.Construction.Item.Wax => ("icons/pouch", Hex(0xF0DA9C)),
                Hearth.Voxels.Construction.Item.Candle => ("icons/campfire", Hex(0xFAF6EE)),
                Hearth.Voxels.Construction.Item.Herbs => ("icons/wheat", Hex(0x6E8C5C)),
                Hearth.Voxels.Construction.Item.HerbalTea => ("icons/heart", Hex(0xA07846)),
                Hearth.Voxels.Construction.Item.Egg => ("icons/apple", Hex(0xF5ECDA)),
                Hearth.Voxels.Construction.Item.Wool => ("icons/pouch", Hex(0xEFE2CC)),
                Hearth.Voxels.Construction.Item.Crook => ("icons/lumber", Hex(0x8F6942)),
                Hearth.Voxels.Construction.Item.Meat => ("icons/apple", Hex(0xB86E5E)),
                Hearth.Voxels.Construction.Item.Milk => ("icons/pouch", Hex(0xFAF6EE)),
                Hearth.Voxels.Construction.Item.Cheese => ("icons/apple", Hex(0xF0C860)),
                Hearth.Voxels.Construction.Item.Plough => ("icons/farm", Hex(0x845E3E)),
                // H4-1 (provisório: silhuetas tingidas até a arte própria).
                Hearth.Voxels.Construction.Item.Crystal => ("icons/ore", Hex(0x96D6E6)),
                Hearth.Voxels.Construction.Item.GlowMushroom => ("icons/apple", Hex(0x60D6C4)),
                Hearth.Voxels.Construction.Item.CrawlerGland => ("icons/pouch", Hex(0x96AA5C)),
                Hearth.Voxels.Construction.Item.BlindFish => ("icons/apple", Hex(0xCED2D6)),
                Hearth.Voxels.Construction.Item.StoneHeart => ("icons/heart", Hex(0x787480)),
                Hearth.Voxels.Construction.Item.Relic => ("icons/award", Hex(0xD4B060)),
                Hearth.Voxels.Construction.Item.Tablet => ("icons/book", Hex(0x969084)),
                Hearth.Voxels.Construction.Item.CrystalLamp => ("uiicons/vela", Hex(0x96D6E6)),
                Hearth.Voxels.Construction.Item.Pedestal => ("uiicons/bloco", Color.white),
                Hearth.Voxels.Construction.Item.CrystalLens => ("icons/ore", Hex(0xAAE2EC)),
                Hearth.Voxels.Construction.Item.SilverBar => ("icons/ore", Hex(0xD6DEE8)),
                Hearth.Voxels.Construction.Item.GoldBar => ("icons/ore", Hex(0xECBE42)),
                Hearth.Voxels.Construction.Item.SilverBell => ("icons/award", Hex(0xD6DEE8)),
                Hearth.Voxels.Construction.Item.Jewel => ("icons/crown", Hex(0xF0C850)),
                Hearth.Voxels.Construction.Item.Cart => ("icons/hand", Hex(0x966840)), // PROVISÓRIO: ícone próprio da carroça
                Hearth.Voxels.Construction.Item.Harness => ("icons/hand", Hex(0x7A5638)), // PROVISÓRIO
                // H4-2 (provisório: silhuetas tingidas até a arte própria).
                Hearth.Voxels.Construction.Item.Mortar => ("icons/hand", Hex(0x96928C)),
                Hearth.Voxels.Construction.Item.Flask => ("icons/pouch", Hex(0xC8DCE2)),
                Hearth.Voxels.Construction.Item.AlchemyBench => ("icons/lumber", Hex(0x9C764E)),
                Hearth.Voxels.Construction.Item.HealingPotion => ("icons/heart", Hex(0xD64646)),
                Hearth.Voxels.Construction.Item.FeverTonic => ("icons/heart", Hex(0xECA03C)),
                Hearth.Voxels.Construction.Item.SightElixir => ("icons/heart", Hex(0x60D6C4)),
                Hearth.Voxels.Construction.Item.CrawlerOil => ("icons/pouch", Hex(0x96AA5C)),
                Hearth.Voxels.Construction.Item.VigorTonic => ("icons/heart", Hex(0xF0D246)),
                Hearth.Voxels.Construction.Item.StoneskinPotion => ("icons/heart", Hex(0x8C8896)),
                Hearth.Voxels.Construction.Item.Fertilizer => ("icons/pouch", Hex(0x785A3C)),
                Hearth.Voxels.Construction.Item.MilitiaSpear => ("uiicons/espadas", Hex(0x967048)),
                Hearth.Voxels.Construction.Item.WeaponRack => ("icons/lumber", Hex(0x8C6440)),
                Hearth.Voxels.Construction.Item.MayorDesk => ("itemicons/table", Hex(0x96683E)),
                // H4-3 (provisório: silhuetas tingidas até a arte própria).
                Hearth.Voxels.Construction.Item.ThickPelt => ("icons/pouch", Hex(0xD6CEBE)),
                Hearth.Voxels.Construction.Item.FurCoat => ("icons/pouch", Hex(0xB08C68)),
                Hearth.Voxels.Construction.Item.Tent => ("icons/flag", Hex(0xD6C4A0)),
                Hearth.Voxels.Construction.Item.Ice => ("icons/ore", Hex(0xC4E4F2)),
                Hearth.Voxels.Construction.Item.GlacialCrystal => ("icons/ore", Hex(0x5C96E6)),
                Hearth.Voxels.Construction.Item.Snowflower => ("uiicons/folha", Hex(0xECF0FC)),
                Hearth.Voxels.Construction.Item.GiantBearPelt => ("icons/pouch", Hex(0xE8E2D6)),
                Hearth.Voxels.Construction.Item.IceBox => ("icons/pouch", Hex(0x966842)),
                Hearth.Voxels.Construction.Item.ColdChamber => ("uiicons/bloco", Hex(0x969CA3)),
                Hearth.Voxels.Construction.Item.WarmthElixir => ("icons/heart", Hex(0xEC6E3C)),
                Hearth.Voxels.Construction.Item.FurRug => ("uiicons/folha", Hex(0xE8E2D6)),
                // H4-6 (provisório: silhuetas tingidas até a arte própria).
                Hearth.Voxels.Construction.Item.Obsidian => ("icons/ore", Hex(0x2E263A)),
                Hearth.Voxels.Construction.Item.Sulfur => ("icons/ore", Hex(0xE8D248)),
                Hearth.Voxels.Construction.Item.Ash => ("icons/pouch", Hex(0x96928C)),
                Hearth.Voxels.Construction.Item.BlackIronOre => ("icons/ore", Hex(0x343840)),
                Hearth.Voxels.Construction.Item.BlackSteelBar => ("icons/ore", Hex(0x464A56)),
                Hearth.Voxels.Construction.Item.IgneousCrystal => ("icons/ore", Hex(0xFF8C46)),
                Hearth.Voxels.Construction.Item.IgneousCore => ("icons/heart", Hex(0xFF6028)),
                Hearth.Voxels.Construction.Item.SalamanderHide => ("icons/pouch", Hex(0xC45C34)),
                Hearth.Voxels.Construction.Item.DragonScale => ("icons/award", Hex(0x962C28)),
                Hearth.Voxels.Construction.Item.SalamanderSuit => ("icons/pouch", Hex(0xCC683C)),
                Hearth.Voxels.Construction.Item.ScaleArmor => ("icons/hand", Hex(0xAA362E)),
                Hearth.Voxels.Construction.Item.ObsidianArrow => ("icons/hand", Hex(0x463A5A)),
                Hearth.Voxels.Construction.Item.FirePot => ("icons/pouch", Hex(0xD66E32)),
                Hearth.Voxels.Construction.Item.Catalyst => ("icons/heart", Hex(0xFF783C)),
                Hearth.Voxels.Construction.Item.OfferingPost => ("icons/lumber", Hex(0x8C6440)),
                Hearth.Voxels.Construction.Item.IgneousAltar => ("uiicons/bloco", Hex(0x3C2E46)),
                Hearth.Voxels.Construction.Item.DragonSkull => ("icons/award", Hex(0xDED4BE)),
                Hearth.Voxels.Construction.Item.BlackPickaxe => ("icons/hand", Hex(0x464A56)),
                Hearth.Voxels.Construction.Item.BlackAxe => ("icons/hand", Hex(0x464A56)),
                Hearth.Voxels.Construction.Item.BlackSword => ("uiicons/espadas", Hex(0x464A56)),
                // H4-5 (provisório: silhuetas tingidas até a arte própria).
                Hearth.Voxels.Construction.Item.AncientLog => ("icons/lumber", Hex(0x6E523A)),
                Hearth.Voxels.Construction.Item.Sap => ("icons/pouch", Hex(0xD6AA4A)),
                Hearth.Voxels.Construction.Item.Moonflower => ("uiicons/folha", Hex(0xC4D4F0)),
                Hearth.Voxels.Construction.Item.AncientSapling => ("uiicons/folha", Hex(0x5C9660)),
                Hearth.Voxels.Construction.Item.WhiteAntler => ("icons/award", Hex(0xECE8DE)),
                Hearth.Voxels.Construction.Item.DruidStaff => ("icons/lumber", Hex(0x7C603E)),
                Hearth.Voxels.Construction.Item.Longbow => ("icons/hand", Hex(0x967046)),
                Hearth.Voxels.Construction.Item.MoonTea => ("icons/heart", Hex(0xAABEE6)),
                Hearth.Voxels.Construction.Item.SapBalm => ("icons/heart", Hex(0xDCB054)),
                Hearth.Voxels.Construction.Item.StandingStone => ("uiicons/bloco", Hex(0x84868C)),
                // H4-4 (provisório: silhuetas tingidas até a arte própria).
                Hearth.Voxels.Construction.Item.Peat => ("icons/ore", Hex(0x463426)),
                Hearth.Voxels.Construction.Item.Resin => ("icons/pouch", Hex(0xC48C3C)),
                Hearth.Voxels.Construction.Item.SwampFlower => ("uiicons/folha", Hex(0xEED674)),
                Hearth.Voxels.Construction.Item.ToxicFungus => ("icons/apple", Hex(0x96C452)),
                Hearth.Voxels.Construction.Item.WitchWeed => ("uiicons/folha", Hex(0x925CAA)),
                Hearth.Voxels.Construction.Item.Essence => ("icons/heart", Hex(0x6E3C8C)),
                Hearth.Voxels.Construction.Item.ScaledHide => ("icons/pouch", Hex(0x6E8260)),
                Hearth.Voxels.Construction.Item.Silk => ("icons/pouch", Hex(0xECECE4)),
                Hearth.Voxels.Construction.Item.HerbMask => ("icons/hand", Hex(0x82A06E)),
                Hearth.Voxels.Construction.Item.ScaleVest => ("icons/pouch", Hex(0x607858)),
                Hearth.Voxels.Construction.Item.ContainmentMarker => ("uiicons/bloco", Hex(0xB0ACA4)),
                Hearth.Voxels.Construction.Item.Antidote => ("icons/heart", Hex(0xC8DC78)),
                Hearth.Voxels.Construction.Item.RepellentIncense => ("icons/campfire", Hex(0xBEA078)),
                Hearth.Voxels.Construction.Item.BladePoison => ("icons/hand", Hex(0x78AA46)),
                Hearth.Voxels.Construction.Item.BloodTonic => ("icons/heart", Hex(0xAA323C)),
                // H4-7 (provisório: os ícones de sempre, recoloridos).
                Hearth.Voxels.Construction.Item.SkyIronOre => ("icons/ore", Hex(0x3A3E4E)),
                Hearth.Voxels.Construction.Item.SkyIronBar => ("icons/ore", Hex(0x606884)),
                Hearth.Voxels.Construction.Item.StarShard => ("icons/award", Hex(0xC4D6FF)),
                Hearth.Voxels.Construction.Item.StarBlade => ("icons/hand", Hex(0xAABEEC)),
                Hearth.Voxels.Construction.Item.Astrolabe => ("uiicons/bloco", Hex(0xB89858)),
                Hearth.Voxels.Construction.Item.Snare => ("icons/hand", Hex(0x8A6848)),
                Hearth.Voxels.Construction.Item.Bow => ("icons/hand", Hex(0x8F6942)),
                Hearth.Voxels.Construction.Item.Shield => ("icons/hand", Hex(0x788096)),
                Hearth.Voxels.Construction.Item.Bandage => ("icons/heart", Hex(0xFAF6EE)),
                Hearth.Voxels.Construction.Item.Helmet => ("icons/hand", Hex(0xB4B8BD)),
                Hearth.Voxels.Construction.Item.Vest => ("icons/pouch", Hex(0xC9A47E)),
                Hearth.Voxels.Construction.Item.Trophy => ("icons/award", Hex(0xB2483C)),
                Hearth.Voxels.Construction.Item.Compass => ("icons/award", Hex(0xC49252)),
                Hearth.Voxels.Construction.Item.Clay => ("icons/ore", Hex(0xB27054)),
                Hearth.Voxels.Construction.Item.ClayBrick => ("icons/planks", Hex(0xC67052)),
                Hearth.Voxels.Construction.Item.Vase => ("icons/award", Hex(0xCE7858)),
                Hearth.Voxels.Construction.Item.Pot => ("icons/pouch", Hex(0xAA6A50)),
                Hearth.Voxels.Construction.Item.Cloth => ("icons/pouch", Hex(0xECE0C8)),
                Hearth.Voxels.Construction.Item.Spindle => ("icons/hand", Hex(0xC4A070)),
                Hearth.Voxels.Construction.Item.Smoker => ("icons/campfire", Hex(0xBE8250)),
                Hearth.Voxels.Construction.Item.Chain => ("icons/ore", Hex(0x6E7078)),
                Hearth.Voxels.Construction.Item.Lute => ("icons/hand", Hex(0xA67040)),
                Hearth.Voxels.Construction.Item.Sling => ("icons/hand", Hex(0x96805C)),
                Hearth.Voxels.Construction.Item.Hide => ("icons/pouch", Hex(0xAA805A)),
                Hearth.Voxels.Construction.Item.Leather => ("icons/pouch", Hex(0x805434)),
                Hearth.Voxels.Construction.Item.TanningKnife => ("icons/hand", Hex(0x8C847C)),
                Hearth.Voxels.Construction.Item.Crossbow => ("icons/hand", Hex(0x785C40)),
                Hearth.Voxels.Construction.Item.EngineerSquare => ("items/hammer", Hex(0x96969C)),
                Hearth.Voxels.Construction.Item.Strongbox => ("icons/pouch", Color.white),
                Hearth.Voxels.Construction.Item.MarketStall => ("icons/coins", Color.white),
                Hearth.Voxels.Construction.Item.TrainingDummy => ("uiicons/espadas", Color.white),
                Hearth.Voxels.Construction.Item.ApprenticeBench => ("items/hammer", Color.white),
                Hearth.Voxels.Construction.Item.LampPost => ("uiicons/vela", Color.white),
                Hearth.Voxels.Construction.Item.Loom => ("itemicons/cloth", Color.white),
                Hearth.Voxels.Construction.Item.MasonBench => ("uiicons/bloco", Color.white),
                Hearth.Voxels.Construction.Item.Rug => ("uiicons/folha", Color.white),
                Hearth.Voxels.Construction.Item.FlowerPot => ("itemicons/pot", Color.white),
                Hearth.Voxels.Construction.Item.Lamp => ("uiicons/vela", Color.white),
                Hearth.Voxels.Construction.Item.ClothBanner => ("icons/flag", Color.white),
                Hearth.Voxels.Construction.Item.Oven => ("uiicons/forno", Color.white),
                Hearth.Voxels.Construction.Item.Millstone => ("icons/farm", Color.white),
                Hearth.Voxels.Construction.Item.Forge => ("icons/campfire", Color.white),
                Hearth.Voxels.Construction.Item.Anvil => ("items/hammer", Color.white),
                Hearth.Voxels.Construction.Item.Kiln => ("uiicons/forno", Color.white),
                Hearth.Voxels.Construction.Item.Smelter => ("uiicons/forno", Color.white),
                Hearth.Voxels.Construction.Item.Workbench => ("items/hammer", Hex(0x9C764E)),
                Hearth.Voxels.Construction.Item.Crate => ("icons/pouch", Hex(0xC8A068)),
                Hearth.Voxels.Construction.Item.Table => ("items/table", Color.white),
                _ => ("items/chair", Color.white),
            };
            VisualElement icon = Icon(path, tint, size);
            icon.style.marginRight = 6f;
            return icon;
        }

        /// <summary>The icon of a profession: its tool (a hand for workers).</summary>
        public static VisualElement ProfessionIcon(Hearth.Village.Profession p, float size = 22f)
        {
            if (Hearth.Village.Professions.Tool(p, out Hearth.Voxels.Construction.Item tool))
                return ItemIcon(tool, size);
            VisualElement hand = Icon("icons/hand", Wood, size);
            hand.style.marginRight = 6f;
            return hand;
        }

        /// <summary>A frame of one colour. Pixel art: the corners are always square (the radius
        /// is kept in the calls only for where a rounded look was once asked for).</summary>
        public static void Border(VisualElement e, Color color, float width, float radius = 0f)
        {
            e.style.borderLeftColor = e.style.borderRightColor = e.style.borderTopColor = e.style.borderBottomColor = color;
            e.style.borderLeftWidth = e.style.borderRightWidth = e.style.borderTopWidth = e.style.borderBottomWidth = width;
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = 0f;
        }

        public static Label Text(string text, float size = 14f, Color? color = null, bool bold = false)
        {
            var label = new Label(text);
            label.style.fontSize = size;
            label.style.color = color ?? Ink;
            label.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            label.style.marginLeft = label.style.marginRight = 0;
            label.style.paddingLeft = label.style.paddingRight = 0;
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }

        public static Button Button(string text, System.Action onClick, Color? fill = null, float size = 14f)
        {
            var button = new Button(onClick) { text = text };
            StyleButton(button, fill ?? CreamDark, size);
            return button;
        }

        /// <summary>Wooden-framed button. The fill colour tints the sprite's cream centre.</summary>
        public static void StyleButton(Button button, Color fill, float size = 14f)
        {
            button.style.color = TextOn(fill);
            button.style.fontSize = size;
            button.style.paddingLeft = button.style.paddingRight = 12f;
            button.style.paddingTop = button.style.paddingBottom = 5f;
            button.style.marginLeft = button.style.marginRight = 3f;
            button.style.marginTop = button.style.marginBottom = 2f;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.style.borderLeftWidth = button.style.borderRightWidth = button.style.borderTopWidth = button.style.borderBottomWidth = 0;
            Color tint = ButtonTint(fill);
            button.style.backgroundColor = fill;
            // O botão do guia: contorno de 3 px e a linha clara, que segue o fundo.
            Border(button, BotaoContorno, 3f);
            BrilhoInterno(button);
            button.userData = tint;
            button.RegisterCallback<ClickEvent>(_ => Sounds.Ui("click", 0.3f));
            button.RegisterCallback<PointerEnterEvent>(_ => Paint(button, Color.Lerp(button.userData is Color c ? c : tint, Color.white, 0.35f)));
            button.RegisterCallback<PointerLeaveEvent>(_ => Paint(button, button.userData is Color c ? c : tint));
        }

        /// <summary>Buttons are flat fills now (no sprite): the tint is the fill.</summary>
        static Color ButtonTint(Color fill) => fill;

        static void Paint(Button button, Color tint)
        {
            if (button.style.backgroundImage.value.texture != null) button.style.unityBackgroundImageTintColor = tint;
            else button.style.backgroundColor = tint;
            button.style.color = TextOn(tint);
            foreach (VisualElement child in button.Children())
                if (child is Label l && l.style.color.value != Mel) l.style.color = TextOn(tint);
        }

        /// <summary>A text field on the dark inset, cream text (search boxes, names).</summary>
        public static TextField StyleField(TextField field)
        {
            // The theme leaves text fields with no font (typed text drew as a white block): the
            // body face, on the field and everything in it.
            if (BodyFont != null) field.style.unityFontDefinition = FontDefinition.FromFont(BodyFont);
            field.style.fontSize = 14;
            field.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                VisualElement input = field.Q(TextField.textInputUssName) ?? field.Q(className: "unity-text-field__input");
                if (input == null) return;
                input.style.backgroundColor = Fundo;
                input.style.color = Creme;
                if (BodyFont != null) input.style.unityFontDefinition = FontDefinition.FromFont(BodyFont);
                Border(input, Moldura, 2f, 4f);
                // Unity 6 draws the text in an element of its own inside the input, white by
                // default: clear it, so the light text shows on the dark field.
                input.Query<VisualElement>().ForEach(inner =>
                {
                    if (inner == input) return;
                    inner.style.backgroundColor = new Color(0f, 0f, 0f, 0f);
                    inner.style.color = Creme;
                    if (BodyFont != null) inner.style.unityFontDefinition = FontDefinition.FromFont(BodyFont);
                    inner.style.borderTopWidth = inner.style.borderBottomWidth = inner.style.borderLeftWidth = inner.style.borderRightWidth = 0f;
                });
                field.style.unityTextAlign = TextAnchor.MiddleLeft;
            });
            return field;
        }

        /// <summary>A scroll view in the game's woods: a thin dark track, a light-wood thumb, no arrows.</summary>
        public static void StyleScroll(ScrollView view)
        {
            foreach (Scroller s in new[] { view.verticalScroller, view.horizontalScroller })
            {
                s.style.width = s == view.verticalScroller ? 8 : StyleKeyword.Auto;
                s.style.height = s == view.horizontalScroller ? 8 : StyleKeyword.Auto;
                s.style.borderLeftWidth = s.style.borderRightWidth = s.style.borderTopWidth = s.style.borderBottomWidth = 0;
                s.style.backgroundColor = new Color(0, 0, 0, 0);
                s.lowButton.style.display = DisplayStyle.None;
                s.highButton.style.display = DisplayStyle.None;
                s.slider.style.marginTop = s.slider.style.marginBottom = s.slider.style.marginLeft = s.slider.style.marginRight = 0;
                VisualElement tracker = s.slider.Q(className: "unity-base-slider__tracker");
                if (tracker != null)
                {
                    tracker.style.backgroundColor = Moldura;
                    tracker.style.borderLeftWidth = tracker.style.borderRightWidth = tracker.style.borderTopWidth = tracker.style.borderBottomWidth = 0;
                }
                VisualElement dragger = s.slider.Q(className: "unity-base-slider__dragger");
                if (dragger != null)
                {
                    dragger.style.backgroundColor = MadeiraClara;
                    dragger.style.borderLeftWidth = dragger.style.borderRightWidth = dragger.style.borderTopWidth = dragger.style.borderBottomWidth = 0;
                    dragger.style.borderTopLeftRadius = dragger.style.borderTopRightRadius = dragger.style.borderBottomLeftRadius = dragger.style.borderBottomRightRadius = 0;
                }
                if (s != view.verticalScroller) continue;
                // O trilho por dentro tinha a largura do Unity e passava da barra, por cima da moldura ao lado.
                s.style.minWidth = 0;
                s.slider.style.width = 8;
                s.slider.style.minWidth = 0;
                s.slider.Query<VisualElement>(className: "unity-base-field__input").ForEach(e => { e.style.width = 8; e.style.minWidth = 0; });
                s.slider.Query<VisualElement>(className: "unity-base-slider__drag-container").ForEach(e => { e.style.width = 8; e.style.minWidth = 0; });
                foreach (VisualElement part in new[] { tracker, dragger })
                {
                    if (part == null) continue;
                    part.style.width = 8;
                    part.style.minWidth = 0;
                    part.style.left = 0;
                    part.style.marginLeft = part.style.marginRight = 0;
                }
            }
        }

        /// <summary>A box to type in (see <see cref="TypeBox"/>).</summary>
        public static TypeBox Field(string value, int maxLength, System.Action<string> changed = null)
        {
            var box = new TypeBox(value, maxLength);
            if (changed != null) box.Changed += changed;
            return box;
        }

        /// <summary>True while a TypeBox has the keyboard: shortcuts and the camera's keys wait.</summary>
        public static bool Typing => TypeBox.Focused != null;

        /// <summary>A square button of the bottom bar: dark centre, thick frame, an inner wood line;
        /// the open one is framed in âmbar.</summary>
        public static void StyleBarButton(Button button)
        {
            button.style.width = 69;
            button.style.height = 64;
            button.style.flexShrink = 0;
            button.style.flexDirection = FlexDirection.Column;
            button.style.paddingLeft = button.style.paddingRight = button.style.paddingTop = button.style.paddingBottom = 0;
            button.style.marginLeft = button.style.marginRight = button.style.marginTop = button.style.marginBottom = 0;
            button.style.backgroundColor = Botao;
            Border(button, Moldura, 2f, 8f);
            button.style.borderBottomWidth = 4;
            button.style.alignItems = Align.Center;
            button.style.justifyContent = Justify.Center;
            button.RegisterCallback<ClickEvent>(_ => Sounds.Ui("click", 0.3f));
            button.RegisterCallback<PointerEnterEvent>(_ => button.style.backgroundColor = Color.Lerp(Botao, MadeiraClara, 0.45f));
            button.RegisterCallback<PointerLeaveEvent>(_ => button.style.backgroundColor = Botao);
        }

        public static void SetBarActive(Button button, bool active)
        {
            Color c = active ? Ambar : Moldura;
            button.style.borderLeftColor = button.style.borderRightColor = button.style.borderTopColor = button.style.borderBottomColor = c;
        }

        /// <summary>Mark a toggle-like button as active or not.</summary>
        public static void SetActive(Button button, bool active, Color? activeColor = null)
        {
            Color c = ButtonTint(active ? (activeColor ?? Honey) : CreamDark);
            button.userData = c;
            Paint(button, c);
        }

        /// <summary>A button with an icon on the left of its text.</summary>
        public static Button IconButton(string text, VisualElement icon, System.Action onClick, float size = 14f)
        {
            Button b = Button("", onClick, null, size);
            b.style.flexDirection = FlexDirection.Row;
            b.style.alignItems = Align.Center;
            icon.style.marginRight = 5f;
            b.Add(icon);
            Label label = Text(text, size, Ink, bold: true);
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.pickingMode = PickingMode.Ignore;
            b.Add(label);
            return b;
        }

        /// <summary>A title on the red hanging banner.</summary>
        public static VisualElement Banner(string text, float size = 22f)
        {
            // O título de um diálogo no cabeçalho do guia: mel sobre o fundo escuro, com a linha.
            var banner = new VisualElement();
            banner.style.alignItems = Align.Center;
            banner.style.justifyContent = Justify.Center;
            banner.style.alignSelf = Align.Stretch;
            banner.style.paddingLeft = banner.style.paddingRight = 16f;
            banner.style.paddingTop = banner.style.paddingBottom = 6f;
            banner.style.marginBottom = 8f;
            banner.style.backgroundColor = CabecalhoFundo;
            banner.style.borderBottomWidth = 3;
            banner.style.borderBottomColor = CabecalhoLinha;
            banner.Add(Title(text, Mathf.Max(size, TituloCabecalho)));
            return banner;
        }

        public static VisualElement Row(float gap = 4f)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = gap;
            return row;
        }

        public static VisualElement Column()
        {
            var col = new VisualElement();
            col.style.flexDirection = FlexDirection.Column;
            return col;
        }

        /// <summary>A rounded bar (need meter) whose fill is set by Fill(bar, value).</summary>
        public static VisualElement Bar(Color color, float width = 120f)
        {
            var bar = new VisualElement();
            bar.style.width = width;
            bar.style.height = 14f;
            // The design system's bar: a pill, the dark inset as its track, filled in what it measures.
            bar.style.backgroundColor = Fundo;
            Border(bar, Moldura, 2f, 7f);
            bar.style.overflow = Overflow.Hidden;
            var fill = new VisualElement { name = "fill" };
            fill.style.height = Length.Percent(100);
            fill.style.width = Length.Percent(50);
            fill.style.minWidth = 8f;
            fill.style.backgroundColor = color;
            bar.Add(fill);
            return bar;
        }

        public static void Fill(VisualElement bar, float value) =>
            bar.Q("fill").style.width = Length.Percent(Mathf.Clamp01(value) * 100f);

        public static VisualElement Swatch(Color color, float size = 14f)
        {
            var s = new VisualElement();
            s.style.width = s.style.height = size;
            s.style.backgroundColor = color;
            Border(s, WoodDark, 1f, 3f);
            s.style.marginRight = 6f;
            return s;
        }

        // ------------------------------------------------------------------ the design system's pieces
        // Square and flat, as the pixel-art rule wants: insets, sections, chips, segmented
        // controls, switches, thin bars, buttons in their kinds, the stamp, tiles with the âmbar
        // brackets of the chosen one. Sizes follow the design system (in 1600 x 900 pixels).

        public static readonly Color Alarme = Hex(0xC8201A);
        public static readonly Color AlarmeVivo = Hex(0xFF4A3D);
        /// <summary>The faint line between rows of a list (creme-suave at 14%).</summary>
        public static readonly Color Divisor = new Color(0.79f, 0.73f, 0.61f, 0.14f);
        static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

        /// <summary>A label with no padding or margin of its own (the theme's 2 px would add up).</summary>
        public static Label Txt(string text, float size = 13f, Color? color = null, bool wrap = false)
        {
            Label label = Text(text, size, color ?? Creme, bold: true);
            label.style.paddingTop = label.style.paddingBottom = 0;
            label.style.marginTop = label.style.marginBottom = 0;
            label.style.whiteSpace = wrap ? WhiteSpace.Normal : WhiteSpace.NoWrap;
            return label;
        }

        /// <summary>A heading in Baloo 2 and mel, without the window title's shadow.</summary>
        public static Label Heading(string text, float size = 16f, Color? color = null)
        {
            Label label = Txt(text, size, color ?? Mel);
            if (TitleFont != null) label.style.unityFontDefinition = FontDefinition.FromFont(TitleFont);
            label.style.unityFontStyleAndWeight = FontStyle.Normal;
            return label;
        }

        /// <summary>The inset: lists and grids sit in it (fundo, a 2 px moldura frame).</summary>
        public static VisualElement Inset(float padding = 0f)
        {
            var e = new VisualElement();
            e.style.backgroundColor = Fundo;
            Border(e, Moldura, 2f, 6f);
            e.style.paddingLeft = e.style.paddingRight = e.style.paddingTop = e.style.paddingBottom = padding;
            return e;
        }

        /// <summary>A section's header: a 20 px icon, the title in mel, an optional note on the
        /// right, over a 2 px madeira-clara line.</summary>
        public static VisualElement SectionHead(string title, string icon = null, Color? tint = null, string extra = null)
        {
            var head = Row(0);
            head.style.paddingBottom = 5;
            head.style.marginBottom = 8;
            head.style.borderBottomWidth = 2;
            head.style.borderBottomColor = MadeiraClara;
            if (icon != null)
            {
                VisualElement i = Icon(icon, tint ?? Mel, 20f);
                i.style.marginRight = 8;
                head.Add(i);
            }
            Label t = Heading(title, 16f);
            t.style.flexGrow = 1;
            head.Add(t);
            if (extra != null)
            {
                // Apart from the title, and never squeezed under it.
                Label note = Txt(extra, 12f, CremeSuave);
                note.style.marginLeft = 10;
                note.style.flexShrink = 0;
                head.Add(note);
            }
            return head;
        }

        /// <summary>A section: its header, then what the caller adds.</summary>
        public static VisualElement Section(string title, string icon = null, Color? tint = null, string extra = null)
        {
            VisualElement s = Column();
            s.Add(SectionHead(title, icon, tint, extra));
            return s;
        }

        public enum ChipKind { Plain, Good, Bad, Info, Honey, Outline, Paper, Alarm }

        /// <summary>A state as a tag: fundo with coloured words (good broto, bad telha, neutral
        /// céu), mel for the chosen or the current, outlined for a key to read.</summary>
        public static VisualElement Chip(string text, ChipKind kind = ChipKind.Plain, string icon = null, Color? iconTint = null)
        {
            var chip = Row(0);
            chip.style.height = 24;
            chip.style.paddingLeft = chip.style.paddingRight = 8;
            chip.style.flexShrink = 0;
            (Color fill, Color ink, Color frame) = kind switch
            {
                ChipKind.Good => (Fundo, Broto, Moldura),
                ChipKind.Bad => (Fundo, Telha, Moldura),
                ChipKind.Info => (Fundo, Ceu, Moldura),
                ChipKind.Honey => (Mel, Tinta, Moldura),
                ChipKind.Outline => (Clear, Creme, MadeiraClara),
                ChipKind.Paper => (Papel, Tinta, Moldura),
                ChipKind.Alarm => (Alarme, Creme, Moldura),
                _ => (Fundo, Creme, Moldura),
            };
            chip.style.backgroundColor = fill;
            Border(chip, frame, 2f);
            if (icon != null)
            {
                VisualElement i = Icon(icon, iconTint ?? ink, 16f);
                i.style.marginRight = text.Length > 0 ? 5 : 0;
                chip.Add(i);
            }
            if (text.Length > 0) chip.Add(Txt(text, 12f, ink));
            return chip;
        }

        /// <summary>A count on a dark red (or mel) square: how many wait in a tab or a button.</summary>
        public static Label Count(int n, bool honey = false)
        {
            Label l = Txt(n.ToString(), 11f, honey ? Tinta : Creme);
            l.style.minWidth = 20;
            l.style.height = 20;
            l.style.paddingLeft = l.style.paddingRight = 5;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.backgroundColor = honey ? Mel : TelhaEscura;
            Border(l, Moldura, 2f);
            l.pickingMode = PickingMode.Ignore;
            return l;
        }

        /// <summary>A key on paper (the shortcut of a tool).</summary>
        public static Label Key(string key)
        {
            Label l = Txt(key, 11f, Tinta);
            l.style.minWidth = 20;
            l.style.height = 20;
            l.style.paddingLeft = l.style.paddingRight = 4;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.backgroundColor = Papel;
            Border(l, Moldura, 2f);
            l.pickingMode = PickingMode.Ignore;
            return l;
        }

        /// <summary>A thin bar (fundo, a 2 px frame) filled in the colour of what it measures.</summary>
        public static VisualElement Meter(float value, Color color, float height = 10f, float width = -1f)
        {
            var bar = new VisualElement();
            bar.style.height = height;
            bar.style.flexShrink = 0;
            if (width > 0f) bar.style.width = width;
            else { bar.style.flexGrow = 1; bar.style.minWidth = 40; }
            bar.style.backgroundColor = Fundo;
            Border(bar, Moldura, 2f);
            bar.style.overflow = Overflow.Hidden;
            var fill = new VisualElement { name = "fill" };
            fill.style.height = Length.Percent(100);
            fill.style.width = Length.Percent(Mathf.Clamp01(value) * 100f);
            fill.style.backgroundColor = color;
            fill.pickingMode = PickingMode.Ignore;
            bar.Add(fill);
            return bar;
        }

        public enum BtnKind { Secondary, Primary, Ghost, Danger, Alarm }

        static Color BtnFill(BtnKind kind) => kind switch
        {
            BtnKind.Primary => Mel,
            BtnKind.Ghost => Clear,
            BtnKind.Danger => TelhaEscura,
            BtnKind.Alarm => Alarme,
            _ => MadeiraClara,
        };

        /// <summary>A button of the design system: 36 px (28 small), square, a 2 px moldura frame;
        /// secondary madeira-clara, primary mel, ghost only framed, danger telha-escura.</summary>
        public static Button Btn(string text, System.Action onClick, BtnKind kind = BtnKind.Secondary, string icon = null, bool small = false, Color? iconTint = null)
        {
            var b = new Button(() => onClick?.Invoke()) { text = "" };
            b.style.flexDirection = FlexDirection.Row;
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.style.height = small ? 28 : 36;
            b.style.flexShrink = 0;
            float pad = text.Length == 0 ? 0f : small ? 10f : 14f;
            b.style.paddingLeft = b.style.paddingRight = pad;
            b.style.paddingTop = b.style.paddingBottom = 0;
            b.style.marginLeft = b.style.marginRight = b.style.marginTop = b.style.marginBottom = 0;
            if (text.Length == 0) b.style.width = small ? 28 : 36;
            Color fill = BtnFill(kind);
            Color ink = kind == BtnKind.Primary ? Tinta : Creme;
            b.style.backgroundColor = fill;
            Border(b, kind == BtnKind.Ghost ? MadeiraClara : BotaoContorno, small ? 2f : 3f);
            if (kind != BtnKind.Ghost) BrilhoInterno(b);
            if (icon != null)
            {
                VisualElement i = Icon(icon, iconTint ?? (kind == BtnKind.Primary ? Tinta : Mel), small ? 16f : 18f);
                i.style.marginRight = text.Length > 0 ? 6 : 0;
                b.Add(i);
            }
            if (text.Length > 0)
            {
                Label l = Txt(text, small ? 12f : 14f, ink);
                l.pickingMode = PickingMode.Ignore;
                b.Add(l);
            }
            Color hover = kind == BtnKind.Ghost ? new Color(MadeiraClara.r, MadeiraClara.g, MadeiraClara.b, 0.4f) : Color.Lerp(fill, Color.white, 0.15f);
            b.RegisterCallback<PointerEnterEvent>(_ => { if (b.enabledInHierarchy) b.style.backgroundColor = hover; });
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = fill);
            b.RegisterCallback<ClickEvent>(_ => Sounds.Ui("click", 0.3f));
            return b;
        }

        /// <summary>The stamp: a window's one main action, wide, mel with tinta, a thicker base
        /// like a wooden stamp (it does not tilt).</summary>
        public static Button Stamp(string text, System.Action onClick, bool enabled = true)
        {
            var b = new Button(() => onClick?.Invoke()) { text = "" };
            b.style.height = 44;
            b.style.paddingLeft = b.style.paddingRight = 24;
            b.style.paddingTop = b.style.paddingBottom = 0;
            b.style.marginLeft = b.style.marginRight = b.style.marginTop = b.style.marginBottom = 0;
            b.style.flexShrink = 0;
            b.style.justifyContent = Justify.Center;
            b.style.alignItems = Align.Center;
            b.style.backgroundColor = Mel;
            Border(b, BotaoContorno, 3f);
            b.style.borderBottomWidth = 6;
            BrilhoInterno(b);
            Label l = Heading(text, 18f, Tinta);
            l.pickingMode = PickingMode.Ignore;
            b.Add(l);
            b.SetEnabled(enabled);
            if (!enabled) b.style.opacity = 0.5f;
            Color hover = Color.Lerp(Mel, Color.white, 0.25f);
            b.RegisterCallback<PointerEnterEvent>(_ => { if (b.enabledInHierarchy) b.style.backgroundColor = hover; });
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.backgroundColor = Mel);
            b.RegisterCallback<ClickEvent>(_ => Sounds.Ui("confirm", 0.4f));
            return b;
        }

        /// <summary>A segmented control: the options side by side in an inset, the chosen one in
        /// mel. One exclusive choice (percentages, stances, modes, filters).</summary>
        public static VisualElement Seg(string[] options, int chosen, System.Action<int> pick, bool small = false, string[] tips = null, string[] icons = null)
        {
            var seg = Row(0);
            seg.style.alignSelf = Align.FlexStart;
            seg.style.flexShrink = 0;
            seg.style.backgroundColor = Fundo;
            Border(seg, Moldura, 2f);
            seg.style.paddingLeft = seg.style.paddingRight = seg.style.paddingTop = seg.style.paddingBottom = 3;
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                bool on = i == chosen;
                var b = new Button(() => { if (index != chosen) Sounds.Ui("click", 0.3f); pick(index); }) { text = "" };
                b.style.flexDirection = FlexDirection.Row;
                b.style.alignItems = Align.Center;
                b.style.height = small ? 24 : 30;
                b.style.paddingLeft = b.style.paddingRight = small ? 8 : 12;
                b.style.paddingTop = b.style.paddingBottom = 0;
                b.style.marginLeft = i == 0 ? 0 : 2;
                b.style.marginRight = b.style.marginTop = b.style.marginBottom = 0;
                b.style.borderLeftWidth = b.style.borderRightWidth = b.style.borderTopWidth = b.style.borderBottomWidth = 0;
                b.style.borderTopLeftRadius = b.style.borderTopRightRadius = b.style.borderBottomLeftRadius = b.style.borderBottomRightRadius = 0;
                b.style.backgroundColor = on ? Selecao : Clear;
                if (on) BrilhoInterno(b, SelecaoBrilho, 2f);
                Color ink = on ? SelecaoTinta : CremeSuave;
                if (icons != null && i < icons.Length && icons[i] != null)
                {
                    VisualElement ic = Icon(icons[i], on ? Tinta : Mel, small ? 14f : 16f);
                    ic.style.marginRight = options[i].Length > 0 ? 6 : 0;
                    b.Add(ic);
                }
                Label l = Txt(options[i], small ? 12f : 13f, ink);
                l.pickingMode = PickingMode.Ignore;
                b.Add(l);
                if (tips != null && i < tips.Length) b.tooltip = tips[i];
                if (!on)
                {
                    b.RegisterCallback<PointerEnterEvent>(_ => { b.style.backgroundColor = new Color(MadeiraClara.r, MadeiraClara.g, MadeiraClara.b, 0.5f); l.style.color = Creme; });
                    b.RegisterCallback<PointerLeaveEvent>(_ => { b.style.backgroundColor = Clear; l.style.color = CremeSuave; });
                }
                seg.Add(b);
            }
            return seg;
        }

        /// <summary>An on/off switch (chave): broto when on, the knob to the right.</summary>
        public static VisualElement Switch(bool on, System.Action toggle, bool enabled = true)
        {
            var sw = new VisualElement();
            sw.style.width = 46;
            sw.style.height = 26;
            sw.style.flexShrink = 0;
            sw.style.backgroundColor = on ? Broto : Fundo;
            Border(sw, Moldura, 2f);
            var knob = new VisualElement();
            knob.style.position = Position.Absolute;
            knob.style.top = 3;
            knob.style.left = on ? 23 : 3;
            knob.style.width = knob.style.height = 16;
            knob.style.backgroundColor = on ? Creme : CremeSuave;
            knob.pickingMode = PickingMode.Ignore;
            sw.Add(knob);
            if (enabled && toggle != null)
                sw.RegisterCallback<ClickEvent>(e => { Sounds.Ui("click", 0.3f); toggle(); e.StopPropagation(); });
            else sw.style.opacity = 0.4f;
            return sw;
        }

        /// <summary>The âmbar brackets in two corners: the chosen tile or row (selection is not a
        /// painted background).</summary>
        public static void Brackets(VisualElement e, float length = 14f, float thick = 4f)
        {
            foreach (bool topLeft in new[] { true, false })
            {
                var corner = new VisualElement { pickingMode = PickingMode.Ignore };
                corner.style.position = Position.Absolute;
                corner.style.width = corner.style.height = length;
                if (topLeft)
                {
                    corner.style.left = corner.style.top = -2;
                    corner.style.borderLeftWidth = corner.style.borderTopWidth = thick;
                    corner.style.borderLeftColor = corner.style.borderTopColor = Ambar;
                }
                else
                {
                    corner.style.right = corner.style.bottom = -2;
                    corner.style.borderRightWidth = corner.style.borderBottomWidth = thick;
                    corner.style.borderRightColor = corner.style.borderBottomColor = Ambar;
                }
                e.Add(corner);
            }
        }

        /// <summary>A clickable tile (madeira-clara, a 2 px frame): an icon over a name, a line
        /// under it; the chosen one bracketed, an off one dimmed.</summary>
        public static VisualElement Tile(float width, float height, System.Action onClick, bool chosen = false, bool off = false, Color? fill = null)
        {
            var tile = Column();
            tile.style.width = width;
            if (height > 0f) tile.style.height = height;
            tile.style.flexShrink = 0;
            tile.style.alignItems = Align.Center;
            tile.style.justifyContent = Justify.Center;
            tile.style.paddingLeft = tile.style.paddingRight = 4;
            tile.style.paddingTop = tile.style.paddingBottom = 6;
            // A célula do guia: a escolhida com a moldura mel e a linha clara (não mais os colchetes).
            Color body = fill ?? (chosen ? CelulaEscolhida : Botao);
            tile.style.backgroundColor = body;
            Border(tile, chosen ? Selecao : BotaoContorno, chosen ? 3f : 2f);
            BrilhoInterno(tile, chosen ? CelulaBrilho : BrilhoDe(body), 2f);
            if (off) tile.style.opacity = 0.7f;
            if (onClick != null)
            {
                tile.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); onClick(); });
                Color hover = Color.Lerp(body, Color.white, 0.1f);
                tile.RegisterCallback<PointerEnterEvent>(_ => tile.style.backgroundColor = hover);
                tile.RegisterCallback<PointerLeaveEvent>(_ => tile.style.backgroundColor = body);
            }
            return tile;
        }

        /// <summary>A row of a list in an inset: 44 px high, a faint line above all but the first.</summary>
        public static VisualElement ListRow(bool first, float minHeight = 44f)
        {
            var row = Row(0);
            row.style.minHeight = minHeight;
            row.style.paddingLeft = row.style.paddingRight = 12;
            row.style.paddingTop = row.style.paddingBottom = 4;
            if (!first)
            {
                row.style.borderTopWidth = 1;
                row.style.borderTopColor = Divisor;
            }
            return row;
        }

        /// <summary>A gap that grows (pushes what follows to the far end of a row).</summary>
        public static VisualElement Grow()
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.flexGrow = 1;
            return e;
        }

        /// <summary>Space between two things in a row or a column.</summary>
        public static VisualElement Space(float size)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = e.style.height = size;
            e.style.flexShrink = 0;
            return e;
        }

        /// <summary>A number as the sheets show it, with its sign and a comma (+0,18).</summary>
        public static string Signed(float value, string format = "0.00") =>
            (value >= 0f ? "+" : "−") + Mathf.Abs(value).ToString(format, System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

        /// <summary>A multiplier as a change: 1.10 is "+10%", 0.95 "−5%".</summary>
        public static string Change(float factor)
        {
            int pct = Mathf.RoundToInt((factor - 1f) * 100f);
            return pct == 0 ? "±0%" : (pct > 0 ? "+" : "−") + Mathf.Abs(pct) + "%";
        }
    }

    /// <summary>
    /// A box to type a line in, drawn with the game's own labels (the stock TextField drew its
    /// text as a white block here). Click it and type: letters, digits, spaces and signs;
    /// Backspace erases, Ctrl+V pastes, Enter or Esc or a click elsewhere leaves it. A blinking
    /// bar shows while it has the keyboard.
    /// </summary>
    public sealed class TypeBox : VisualElement
    {
        public static TypeBox Focused { get; private set; }
        public event System.Action<string> Changed;
        readonly Label _text;
        readonly int _max;
        string _value;
        bool _bar;

        public string value
        {
            get => _value;
            set { _value = value ?? ""; Redraw(); }
        }

        public TypeBox(string value, int maxLength)
        {
            _value = value ?? "";
            _max = maxLength;
            // Focusable only once clicked: the panel's keyboard navigation would otherwise hand it
            // the keys that move the camera.
            focusable = false;
            pickingMode = PickingMode.Position;
            style.backgroundColor = Cozy.Fundo;
            Cozy.Border(this, Cozy.Moldura, 2f, 4f);
            style.paddingLeft = style.paddingRight = 8;
            style.paddingTop = style.paddingBottom = 4;
            style.minHeight = 28;
            style.justifyContent = Justify.Center;
            _text = Cozy.Text("", 14f, Cozy.Creme, bold: true);
            _text.style.whiteSpace = WhiteSpace.NoWrap;
            _text.style.overflow = Overflow.Hidden;
            _text.pickingMode = PickingMode.Ignore;
            Add(_text);
            Redraw();
            RegisterCallback<PointerDownEvent>(e => { Type(); e.StopPropagation(); });
            RegisterCallback<ClickEvent>(e => e.StopPropagation());
            RegisterCallback<FocusInEvent>(_ => { Focused = this; Cozy.Border(this, Cozy.Honey, 2f, 4f); Redraw(); });
            RegisterCallback<FocusOutEvent>(_ => { if (Focused == this) Focused = null; Cozy.Border(this, Cozy.Moldura, 2f, 4f); _bar = false; _all = false; focusable = false; Redraw(); });
            RegisterCallback<DetachFromPanelEvent>(_ => { if (Focused == this) Focused = null; });
            RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            schedule.Execute(() => { if (Focused == this) { _bar = !_bar; Redraw(); } }).Every(500);
        }

        /// <summary>Give it the keyboard.</summary>
        public void Type()
        {
            focusable = true;
            Focus();
        }

        /// <summary>Everything selected (Ctrl+A): the next key replaces it, Backspace clears it.</summary>
        bool _all;

        void OnKey(KeyDownEvent e)
        {
            if (Focused != this) return;
            string before = _value;
            bool ctrl = e.ctrlKey || e.commandKey;
            bool wasAll = _all;
            if (ctrl && e.keyCode == KeyCode.A) { _all = _value.Length > 0; Redraw(); e.StopPropagation(); return; }
            if (e.keyCode == KeyCode.None || e.keyCode == KeyCode.LeftShift || e.keyCode == KeyCode.RightShift
                || e.keyCode == KeyCode.LeftControl || e.keyCode == KeyCode.RightControl)
            {
                // (A character comes in its own event; modifiers alone change nothing.)
                if (e.character >= ' ' && e.character != (char)127 && !ctrl)
                {
                    if (wasAll) _value = "";
                    if (_value.Length < _max) _value += e.character;
                    _all = false;
                }
                e.StopPropagation();
                if (_value != before) { _bar = true; Changed?.Invoke(_value); }
                Redraw();
                return;
            }
            if (ctrl && (e.keyCode == KeyCode.C || e.keyCode == KeyCode.X))
            {
                GUIUtility.systemCopyBuffer = _value;
                if (e.keyCode == KeyCode.X) _value = "";
            }
            else if (e.keyCode == KeyCode.Backspace || e.keyCode == KeyCode.Delete)
            {
                if (wasAll) _value = "";
                else if (ctrl) _value = _value.TrimEnd().Contains(" ") ? _value.Substring(0, _value.TrimEnd().LastIndexOf(' ') + 1) : "";
                else if (_value.Length > 0) _value = _value.Substring(0, _value.Length - 1);
            }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape) { Blur(); }
            else if (ctrl && e.keyCode == KeyCode.V)
            {
                string paste = (GUIUtility.systemCopyBuffer ?? "").Replace("\n", " ").Replace("\r", "");
                string start = wasAll ? "" : _value;
                _value = (start + paste).Length > _max ? (start + paste).Substring(0, _max) : start + paste;
            }
            else if (e.character >= ' ' && e.character != (char)127 && !ctrl)
            {
                if (wasAll) _value = "";
                if (_value.Length < _max) _value += e.character;
            }
            else if (!ctrl) { e.StopPropagation(); return; } // a key without a character (arrows…): the selection stays
            _all = false;
            e.StopPropagation();
            if (_value != before) { _bar = true; Changed?.Invoke(_value); }
            Redraw();
        }

        void Redraw()
        {
            _text.text = _value + (Focused == this && _bar && !_all ? "|" : "");
            _text.style.backgroundColor = _all && Focused == this ? new Color(Cozy.Ceu.r, Cozy.Ceu.g, Cozy.Ceu.b, 0.55f) : new Color(0, 0, 0, 0);
        }
    }
}
