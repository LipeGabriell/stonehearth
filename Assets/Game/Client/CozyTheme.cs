using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>The palette of the Aconchego design system (madeira por fora, pergaminho por dentro,
    /// mel nos títulos) and small helpers to style UI Toolkit elements from code.</summary>
    public static class Cozy
    {
        // The design system's tokens (tokens.json), by name.
        public static readonly Color Barra = Hex(0x241C17);
        public static readonly Color Moldura = Hex(0x3A2A22);
        public static readonly Color Madeira = Hex(0x5A4334);
        public static readonly Color MadeiraClara = Hex(0x7A5A42);
        public static readonly Color Musgo = Hex(0x5F6B45);
        public static readonly Color MusgoClaro = Hex(0x7E8A5C);
        public static readonly Color Fundo = Hex(0x2A2622);
        public static readonly Color Pergaminho = Hex(0xCDB98E);
        public static readonly Color Papel = Hex(0xE8DCC0);
        public static readonly Color Tinta = Hex(0x3B2A1E);
        public static readonly Color TintaSuave = Hex(0x5A4533);
        public static readonly Color Creme = Hex(0xF3E9D2);
        public static readonly Color CremeSuave = Hex(0xC9B99C);
        public static readonly Color Mel = Hex(0xF0C24F);
        public static readonly Color Ambar = Hex(0xF5A623);
        public static readonly Color Broto = Hex(0x7BC96F);
        public static readonly Color Telha = Hex(0xE2735A);
        public static readonly Color TelhaEscura = Hex(0x7E2A1E);
        public static readonly Color Ceu = Hex(0x7FB2C9);
        public static readonly Color Botao = Hex(0x2E2925);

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
            // The design system's panel: wood body in a thick dark frame.
            e.style.backgroundColor = Madeira;
            Border(e, Moldura, 3f, 14f);
            e.style.paddingLeft = e.style.paddingRight = padding + 6f;
            e.style.paddingTop = e.style.paddingBottom = padding * 0.8f + 6f;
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
            Texture2D own = path.StartsWith("uiicons/") || path.StartsWith("itemicons/") ? null : Sprite("uiicons/" + name);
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
                Hearth.Voxels.Construction.Item.Plank => ("icons/planks", Hex(0xD6AA70)),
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
                Hearth.Voxels.Construction.Item.Sword => ("items/shovel", Hex(0xC8D0DA)),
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
                Hearth.Voxels.Construction.Item.Spatula => ("icons/hand", Hex(0xB0885C)),
                Hearth.Voxels.Construction.Item.Smoker => ("icons/campfire", Hex(0xBE8250)),
                Hearth.Voxels.Construction.Item.Chain => ("icons/ore", Hex(0x6E7078)),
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

        public static void Border(VisualElement e, Color color, float width, float radius)
        {
            e.style.borderLeftColor = e.style.borderRightColor = e.style.borderTopColor = e.style.borderBottomColor = color;
            e.style.borderLeftWidth = e.style.borderRightWidth = e.style.borderTopWidth = e.style.borderBottomWidth = width;
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = radius;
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
            Border(button, Moldura, 2f, 4f);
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
            button.style.width = 56;
            button.style.height = 56;
            button.style.paddingLeft = button.style.paddingRight = button.style.paddingTop = button.style.paddingBottom = 0;
            button.style.marginLeft = button.style.marginRight = button.style.marginTop = button.style.marginBottom = 0;
            button.style.backgroundColor = Botao;
            Border(button, Moldura, 3f, 8f);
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
            var banner = new VisualElement();
            banner.style.alignItems = Align.Center;
            banner.style.justifyContent = Justify.Center;
            banner.style.paddingLeft = banner.style.paddingRight = 34f;
            banner.style.paddingTop = 6f;
            banner.style.paddingBottom = 10f;
            if (!SliceBackground(banner, "ui/banner", 40)) banner.style.backgroundColor = Terracotta;
            banner.Add(Text(text, size, Paper, bold: true));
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
            fill.style.borderTopLeftRadius = fill.style.borderBottomLeftRadius = fill.style.borderTopRightRadius = fill.style.borderBottomRightRadius = 5f;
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
            focusable = true;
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
            RegisterCallback<PointerDownEvent>(e => { Focus(); e.StopPropagation(); });
            RegisterCallback<ClickEvent>(e => e.StopPropagation());
            RegisterCallback<FocusInEvent>(_ => { Focused = this; Cozy.Border(this, Cozy.Honey, 2f, 4f); Redraw(); });
            RegisterCallback<FocusOutEvent>(_ => { if (Focused == this) Focused = null; Cozy.Border(this, Cozy.Moldura, 2f, 4f); _bar = false; Redraw(); });
            RegisterCallback<DetachFromPanelEvent>(_ => { if (Focused == this) Focused = null; });
            RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            schedule.Execute(() => { if (Focused == this) { _bar = !_bar; Redraw(); } }).Every(500);
        }

        void OnKey(KeyDownEvent e)
        {
            if (Focused != this) return;
            string before = _value;
            if (e.keyCode == KeyCode.Backspace) { if (_value.Length > 0) _value = _value.Substring(0, _value.Length - 1); }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape) { Blur(); }
            else if (e.keyCode == KeyCode.V && (e.ctrlKey || e.commandKey))
            {
                string paste = (GUIUtility.systemCopyBuffer ?? "").Replace("\n", " ").Replace("\r", "");
                _value = (_value + paste).Length > _max ? (_value + paste).Substring(0, _max) : _value + paste;
            }
            else if (e.character >= ' ' && e.character != (char)127 && !e.ctrlKey && !e.commandKey && _value.Length < _max)
                _value += e.character;
            e.StopPropagation();
            if (_value != before) { _bar = true; Redraw(); Changed?.Invoke(_value); }
        }

        void Redraw() => _text.text = _value + (Focused == this && _bar ? "|" : "");
    }
}
