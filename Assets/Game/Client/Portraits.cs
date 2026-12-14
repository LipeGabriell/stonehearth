using System.Collections.Generic;
using Hearth.Village;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Pixel-art busts of the villagers for the interface, drawn from the same looks as their 3D
    /// body (skin, hair colour and style, the shirt and hat of their profession) so the face in a
    /// card matches the one walking around. Each bust is a small texture with point filtering,
    /// cached by looks and profession.
    /// </summary>
    public static class Portraits
    {
        public const int Width = 32, Height = 34;

        static readonly Dictionary<(uint, Profession, bool), Texture2D> s_cache = new();

        public static Texture2D Get(uint look, Profession profession, bool trader = false)
        {
            var key = (look, profession, trader);
            if (s_cache.TryGetValue(key, out Texture2D texture) && texture != null) return texture;
            // The voxel-art bust, from the same models as the 3D villager; the pixel drawing only
            // if the voxel art is missing.
            texture = VoxPortrait.Get(look, profession, trader) ?? Draw(look, profession, trader);
            s_cache[key] = texture;
            return texture;
        }

        /// <summary>A square frame holding the bust, as used in cards and lists.</summary>
        public static UnityEngine.UIElements.VisualElement Element(uint look, Profession profession, float size, bool trader = false)
        {
            var frame = new UnityEngine.UIElements.VisualElement();
            frame.style.width = size;
            frame.style.height = size;
            frame.style.flexShrink = 0;
            // The design system's portrait: céu behind the bust, a square moldura frame.
            frame.style.backgroundColor = Cozy.Ceu;
            Cozy.Border(frame, Cozy.Moldura, 2f);
            var image = new UnityEngine.UIElements.VisualElement();
            image.style.position = UnityEngine.UIElements.Position.Absolute;
            image.style.left = size * 0.04f;
            image.style.right = size * 0.04f;
            image.style.top = size * 0.02f;
            image.style.bottom = 0;
            image.style.backgroundImage = Get(look, profession, trader);
            image.pickingMode = UnityEngine.UIElements.PickingMode.Ignore;
            frame.Add(image);
            return frame;
        }

        static Color32[] s_pixels;

        static Texture2D Draw(uint look, Profession profession, bool trader)
        {
            s_pixels = new Color32[Width * Height];
            Color skin = VillagerLooks.Skin(look);
            Color hair = VillagerLooks.Hair(look);
            int style = VillagerLooks.HairStyle(look);
            Color shirt = VillagerLooks.Shirt(profession, trader);
            Color hat = trader ? VillagerLooks.TraderHat : VillagerLooks.Hat(profession);

            // Shoulders and shirt, with sleeve seams and an open collar.
            Rect(5, 0, 26, 6, shirt);
            Rect(7, 7, 24, 8, shirt);
            Rect(5, 0, 26, 0, Dark(shirt, 0.82f));
            Rect(9, 0, 9, 5, Dark(shirt, 0.85f));
            Rect(22, 0, 22, 5, Dark(shirt, 0.85f));
            if (trader) Rect(5, 2, 8, 8, Cozy.Hex(0x9B7449)); // a pack strap
            Rect(13, 8, 18, 8, Dark(skin, 0.9f));
            Rect(14, 7, 17, 7, Dark(skin, 0.9f));
            Rect(15, 6, 16, 6, Dark(skin, 0.9f));
            // The outfit of the trade, as on the 3D body.
            if (!trader) switch (profession)
            {
                case Profession.Farmer:
                    Rect(11, 0, 20, 4, VillagerLooks.Denim);
                    Rect(11, 4, 12, 8, VillagerLooks.Denim);
                    Rect(19, 4, 20, 8, VillagerLooks.Denim);
                    break;
                case Profession.Carpenter:
                    Rect(10, 0, 21, 5, Cozy.Hex(0x9C6B48));
                    break;
                case Profession.Cook:
                    Rect(10, 0, 21, 6, Cozy.Paper);
                    break;
                case Profession.Miner:
                    Rect(6, 0, 10, 7, Cozy.Hex(0x4E4A48));
                    Rect(21, 0, 25, 7, Cozy.Hex(0x4E4A48));
                    break;
                case Profession.Woodcutter:
                    Rect(5, 2, 26, 2, Dark(shirt, 0.7f));
                    Rect(5, 5, 26, 5, Dark(shirt, 0.7f));
                    break;
            }
            // Neck and head, shaded on the right and under the chin.
            Rect(13, 9, 18, 10, Dark(skin, 0.84f));
            Rect(8, 11, 23, 26, skin);
            Rect(22, 11, 23, 26, Dark(skin, 0.9f));
            Rect(8, 11, 23, 11, Dark(skin, 0.9f));

            // Hair (the same five styles as the 3D body).
            bool hatOn = hat.a > 0f;
            if (style == 4)
            {
                Rect(8, 25, 23, 27, hair); // cropped
            }
            else
            {
                Rect(7, 24, 24, 27, hair);
                Rect(8, 23, 13, 23, hair);
                Rect(17, 23, 23, 23, hair);
                Rect(7, 18, 7, 27, hair);
                Rect(24, 18, 24, 27, hair);
            }
            if (style == 1)
            {
                Rect(6, 9, 8, 26, hair);
                Rect(23, 9, 25, 26, hair);
                Rect(6, 9, 8, 9, Dark(hair, 0.85f));
                Rect(23, 9, 25, 9, Dark(hair, 0.85f));
            }
            else if (style == 2 && !hatOn)
            {
                Rect(13, 28, 18, 30, hair);
                Rect(14, 31, 17, 31, hair);
            }
            else if (style == 3)
            {
                Rect(25, 13, 27, 21, hair); // ponytail, seen beside the head
                Rect(25, 13, 27, 13, Dark(hair, 0.85f));
            }
            Rect(8, 27, 23, 27, Color.Lerp(hair, Color.white, 0.15f)); // a little shine

            // Face: tall dark eyes with a light, brows, rosy cheeks, a small smile (or a beard).
            Color eye = Cozy.Ink;
            Rect(11, 17, 12, 19, eye);
            Rect(19, 17, 20, 19, eye);
            Set(12, 19, Cozy.Paper);
            Set(19, 19, Cozy.Paper);
            Color brow = Color.Lerp(hair, Cozy.Ink, 0.3f);
            Rect(10, 21, 12, 21, brow);
            Rect(19, 21, 21, 21, brow);
            Color blush = Color.Lerp(skin, Cozy.Berry, 0.35f);
            Rect(9, 15, 10, 15, blush);
            Rect(21, 15, 22, 15, blush);
            if (VillagerLooks.Beard(look))
            {
                Rect(9, 11, 22, 14, hair);
                Rect(8, 13, 8, 17, hair);
                Rect(23, 13, 23, 17, hair);
                Rect(14, 14, 17, 14, VillagerLooks.Mouth);
            }
            else
            {
                Rect(15, 14, 16, 14, VillagerLooks.Mouth);
                Set(14, 15, VillagerLooks.Mouth);
                Set(17, 15, VillagerLooks.Mouth);
            }

            // Hat of the profession.
            if (trader)
            {
                Rect(4, 27, 27, 27, hat);
                Rect(9, 28, 22, 31, hat);
                Rect(9, 28, 22, 28, Cozy.Honey);
            }
            else switch (profession)
            {
                case Profession.Farmer:
                    Rect(3, 27, 28, 28, hat);
                    Rect(9, 29, 22, 31, hat);
                    Rect(9, 29, 22, 29, Dark(hat, 0.8f));
                    break;
                case Profession.Miner:
                    Rect(7, 25, 24, 30, hat);
                    Rect(6, 25, 25, 25, Dark(hat, 0.8f));
                    Rect(9, 30, 22, 31, hat);
                    Rect(14, 27, 17, 28, Cozy.Honey);
                    break;
                case Profession.Woodcutter:
                    Rect(7, 25, 24, 30, hat);
                    Rect(7, 25, 24, 26, Dark(hat, 0.8f));
                    Rect(14, 31, 17, 31, Cozy.Paper);
                    break;
                case Profession.Carpenter:
                    Rect(7, 26, 24, 29, hat);
                    Rect(18, 26, 28, 26, Dark(hat, 0.8f));
                    break;
                case Profession.Cook:
                    Rect(8, 26, 23, 27, hat);
                    Rect(10, 28, 21, 30, hat);
                    Rect(9, 31, 22, 31, hat);
                    Rect(8, 26, 23, 26, Dark(hat, 0.9f));
                    break;
            }

            Outline(Color.Lerp(Cozy.Ink, Color.black, 0.25f));
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                name = "Portrait",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            texture.SetPixels32(s_pixels);
            texture.Apply(false, true);
            return texture;
        }

        static Color Dark(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

        static void Set(int x, int y, Color c)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height) return;
            s_pixels[x + y * Width] = c;
        }

        static void Rect(int x0, int y0, int x1, int y1, Color c)
        {
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                Set(x, y, c);
        }

        /// <summary>A one-pixel dark line around the figure (not along the bottom edge).</summary>
        static void Outline(Color c)
        {
            var copy = (Color32[])s_pixels.Clone();
            for (int y = 1; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                if (copy[x + y * Width].a != 0) continue;
                bool edge = false;
                for (int k = 0; k < 4 && !edge; k++)
                {
                    int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0);
                    int ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= Width || ny >= Height) continue;
                    edge = copy[nx + ny * Width].a != 0;
                }
                if (edge) s_pixels[x + y * Width] = c;
            }
        }

        // ------------------------------------------------------------------ attribute icons

        static readonly string[][] StatArt =
        {
            new[] { // mind: an open book
                "............", ".dddd..dddd.", "dwwwwddwwwwd", "dw##wddw##wd", "dwwwwddwwwwd", "dw##wddw##wd",
                "dwwwwddwwwwd", "dw##wddw##wd", "dwwwwddwwwwd", ".dddd##dddd.", ".....##.....", "............" },
            new[] { // body: a heart
                "............", ".ddd....ddd.", "d###d..d###d", "d#w########d", "d#w########d", "d##########d",
                ".d########d.", "..d######d..", "...d####d...", "....d##d....", ".....dd.....", "............" },
            new[] { // spirit: a little star
                ".....dd.....", ".....##.....", "....d##d....", "dddd#ww#dddd", "d####ww####d", ".d########d.",
                "..d######d..", "..d##dd##d..", ".d##d..d##d.", ".dd......dd.", "............", "............" },
        };

        public static readonly Color[] StatColors =
        {
            Cozy.Sky, Cozy.Terracotta, Cozy.Honey,
        };

        static readonly Texture2D[] s_statIcons = new Texture2D[3];

        public static Texture2D StatIcon(int stat)
        {
            if (s_statIcons[stat] != null) return s_statIcons[stat];
            string[] art = StatArt[stat];
            Color main = StatColors[stat];
            Color dark = Color.Lerp(Dark(main, 0.55f), Cozy.Ink, 0.4f);
            Color light = Color.Lerp(main, Color.white, 0.6f);
            int size = art.Length;
            var pixels = new Color32[size * size];
            for (int row = 0; row < size; row++)
            for (int x = 0; x < size; x++)
            {
                char ch = art[row][x];
                Color c = ch switch { '#' => main, 'd' => dark, 'w' => light, _ => Color.clear };
                pixels[x + (size - 1 - row) * size] = c;
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Stat icon",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return s_statIcons[stat] = texture;
        }

        /// <summary>A main stat's icon and value, with its name and effect as a tooltip.</summary>
        public static UnityEngine.UIElements.VisualElement StatChip(int stat, int value, float size = 16f)
        {
            var chip = Cozy.Row(0);
            chip.style.marginRight = 8;
            var icon = new UnityEngine.UIElements.VisualElement();
            icon.style.width = icon.style.height = size;
            icon.style.backgroundImage = StatIcon(stat);
            icon.style.marginRight = 3;
            chip.Add(icon);
            chip.Add(Cozy.Text(value.ToString(), size * 0.95f, Cozy.Ink, bold: true));
            chip.tooltip = $"{VillagerStats.Name(stat)} {value}: {VillagerStats.Effect(stat)}";
            return chip;
        }
    }
}
