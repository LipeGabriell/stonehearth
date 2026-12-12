using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>The cozy palette and small helpers to style UI Toolkit elements from code.</summary>
    public static class Cozy
    {
        public static readonly Color Cream = Hex(0xF5ECDA);
        public static readonly Color CreamDark = Hex(0xE9DCC2);
        public static readonly Color Paper = Hex(0xFBF6EC);
        public static readonly Color Wood = Hex(0xA9825A);
        public static readonly Color WoodDark = Hex(0x7A5A3E);
        public static readonly Color Ink = Hex(0x4B3B2C);
        public static readonly Color InkSoft = Hex(0x7D6A57);
        public static readonly Color Sage = Hex(0x93AF7F);
        public static readonly Color SageDark = Hex(0x6E8C5C);
        public static readonly Color Terracotta = Hex(0xD38B6A);
        public static readonly Color Honey = Hex(0xE6B867);
        public static readonly Color Sky = Hex(0x8DB4C8);
        public static readonly Color Berry = Hex(0xB76E86);
        public static readonly Color Shadow = new Color(0.29f, 0.22f, 0.15f, 0.35f);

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
            if (!SliceBackground(e, "ui/panel", 36))
            {
                e.style.backgroundColor = Cream;
                Border(e, Wood, 3f, 12f);
            }
            e.style.paddingLeft = e.style.paddingRight = padding + 6f;
            e.style.paddingTop = e.style.paddingBottom = padding * 0.8f + 6f;
            return e;
        }

        /// <summary>A white icon from Resources/Sprites, tinted with a palette colour.</summary>
        public static VisualElement Icon(string path, Color tint, float size = 20f)
        {
            var icon = new VisualElement();
            icon.style.width = icon.style.height = size;
            icon.style.flexShrink = 0;
            Texture2D t = Sprite(path);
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

        /// <summary>The picture of an item: a coloured sprite, or a tinted silhouette.</summary>
        public static VisualElement ItemIcon(Hearth.Voxels.Construction.Item item, float size = 22f)
        {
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
                Hearth.Voxels.Construction.Item.Axe => ("items/axe", Color.white),
                Hearth.Voxels.Construction.Item.Pickaxe => ("items/pickaxe", Color.white),
                Hearth.Voxels.Construction.Item.Hoe => ("items/shovel", Color.white),
                Hearth.Voxels.Construction.Item.Saw => ("items/saw", Color.white),
                Hearth.Voxels.Construction.Item.Ladle => ("items/spoon", Color.white),
                Hearth.Voxels.Construction.Item.Bed => ("items/bed", Color.white),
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
            button.style.color = Ink;
            button.style.fontSize = size;
            button.style.paddingLeft = button.style.paddingRight = 12f;
            button.style.paddingTop = button.style.paddingBottom = 5f;
            button.style.marginLeft = button.style.marginRight = 3f;
            button.style.marginTop = button.style.marginBottom = 2f;
            button.style.unityFontStyleAndWeight = FontStyle.Bold;
            button.style.borderLeftWidth = button.style.borderRightWidth = button.style.borderTopWidth = button.style.borderBottomWidth = 0;
            Color tint = ButtonTint(fill);
            if (!SliceBackground(button, "ui/button", 20, tint))
            {
                button.style.backgroundColor = fill;
                Border(button, WoodDark, 2f, 8f);
            }
            button.userData = tint;
            button.RegisterCallback<ClickEvent>(_ => Sounds.Ui("click", 0.3f));
            button.RegisterCallback<PointerEnterEvent>(_ => Paint(button, Color.Lerp(button.userData is Color c ? c : tint, Color.white, 0.35f)));
            button.RegisterCallback<PointerLeaveEvent>(_ => Paint(button, button.userData is Color c ? c : tint));
        }

        /// <summary>The sprite is cream: tinting by a colour divided by cream gives that colour.</summary>
        static Color ButtonTint(Color fill) =>
            new Color(Mathf.Clamp01(fill.r / Cream.r), Mathf.Clamp01(fill.g / Cream.g), Mathf.Clamp01(fill.b / Cream.b), 1f);

        static void Paint(Button button, Color tint)
        {
            if (button.style.backgroundImage.value.texture != null) button.style.unityBackgroundImageTintColor = tint;
            else button.style.backgroundColor = tint;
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
            if (!SliceBackground(bar, "ui/bar_back", 14, WoodDark))
            {
                bar.style.backgroundColor = CreamDark;
                Border(bar, WoodDark, 1f, 5f);
            }
            var fill = new VisualElement { name = "fill" };
            fill.style.height = Length.Percent(100);
            fill.style.width = Length.Percent(50);
            fill.style.minWidth = 8f;
            if (!SliceBackground(fill, "ui/bar_fill", 14, color))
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
    }
}
