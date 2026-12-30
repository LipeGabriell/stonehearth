using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// The villagers' own writing, in pixel art: an invented alphabet of 24 square letters (nothing
    /// round, no letter of ours), five by five pixels, and a few pictograms the balloons use (sleep,
    /// a heart, a note, a cry, mood up and down, a snowflake, a star, a coin). Drawn once into one
    /// small texture; a balloon's line is a row of its letters, grouped into made-up words, as the
    /// Sims speak Simlish: something is said, nothing is to be read.
    /// </summary>
    public static class PixelScript
    {
        /// <summary>Pixels a side of a letter.</summary>
        public const int Size = 5;
        public const int Letters = 24;

        public const int Sleep = Letters, Heart = Letters + 1, Note = Letters + 2, Cry = Letters + 3, Up = Letters + 4,
            Down = Letters + 5, Snow = Letters + 6, Star = Letters + 7, Coin = Letters + 8, Ask = Letters + 9,
            Swap = Letters + 10, Back = Letters + 11;

        static readonly string[] Shapes =
        {
            // The letters.
            "#####|#...#|#.#.#|#...#|#####",
            "#....|#....|#####|....#|....#",
            "..#..|..#..|#####|..#..|..#..",
            "#####|..#..|..#..|..#..|#####",
            "#...#|#...#|#####|#...#|#...#",
            "#####|#....|###..|#....|#####",
            "#.#.#|#.#.#|#.#.#|#.#.#|#####",
            "#####|....#|..###|....#|#####",
            "###..|#.#..|#####|..#.#|..###",
            "..###|..#..|#####|#....|#....",
            "#...#|.#.#.|..#..|.#.#.|#...#",
            "#####|#....|#.###|#...#|#####",
            "##.##|#...#|.....|#...#|##.##",
            "#....|##...|#.#..|#..#.|#####",
            "#####|.....|#####|.....|#####",
            "#.#.#|.....|#.#.#|.....|#.#.#",
            "###..|#.#..|###..|#....|#....",
            "..#..|.###.|#####|.###.|..#..",
            "#####|#...#|#...#|#...#|#...#",
            "#...#|#...#|#...#|#...#|#####",
            "#####|#.#.#|#.#.#|#...#|#...#",
            "##...|##...|#####|...##|...##",
            "....#|...##|..#.#|.#..#|#####",
            "#####|#...#|###.#|....#|....#",
            // The pictograms.
            "#####|...#.|..#..|.#...|#####",   // sleep (a Z)
            ".#.#.|#####|#####|.###.|..#..",   // heart
            "..###|..#.#|..#..|###..|###..",   // note
            "..#..|..#..|..#..|.....|..#..",   // cry (!)
            "..#..|.###.|#.#.#|..#..|..#..",   // mood up
            "..#..|..#..|#.#.#|.###.|..#..",   // mood down
            "#.#.#|.###.|##.##|.###.|#.#.#",   // snowflake
            "..#..|#####|.###.|.#.#.|#...#",   // star
            ".###.|#####|##.##|#####|.###.",   // coin
            ".###.|#...#|..##.|.....|..#..",   // ask (?)
            "...#.|#####|.....|#####|.#...",   // swap (two arrows)
            "..#..|.#...|#####|.#...|..#..",   // back (an arrow)
        };

        static Texture2D s_atlas;
        static Sprite[] s_sprites;

        /// <summary>The glyph's sprite (a letter or a pictogram).</summary>
        public static Sprite Glyph(int index)
        {
            if (s_sprites == null) Build();
            return s_sprites[Mathf.Clamp(index, 0, s_sprites.Length - 1)];
        }

        static void Build()
        {
            int count = Shapes.Length, cell = Size + 1;
            s_atlas = new Texture2D(count * cell, cell, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Pixel script", hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[s_atlas.width * s_atlas.height];
            s_sprites = new Sprite[count];
            for (int g = 0; g < count; g++)
            {
                string[] rows = Shapes[g].Split('|');
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    bool on = rows[y][x] == '#';
                    // Texture rows go up from the bottom: the shape's first row is the top.
                    pixels[(Size - 1 - y) * s_atlas.width + g * cell + x] = on ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
                s_sprites[g] = Sprite.Create(s_atlas, new Rect(g * cell, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                s_sprites[g].hideFlags = HideFlags.DontSave;
            }
            s_atlas.SetPixels32(pixels);
            s_atlas.Apply(false, true);
        }

        /// <summary>For tests: the glyph's pixels, row by row from the top.</summary>
        public static string Shape(int index) => Shapes[index];
        public static int Count => Shapes.Length;

        /// <summary>A glyph drawn at pixel size px (in panel units), in ink.</summary>
        public static VisualElement Element(int index, Color ink, float px = 2f)
        {
            var e = new VisualElement();
            e.style.width = e.style.height = Size * px;
            e.style.flexShrink = 0;
            e.style.backgroundImage = new StyleBackground(Glyph(index));
            e.style.unityBackgroundImageTintColor = ink;
            e.pickingMode = PickingMode.Ignore;
            return e;
        }

        /// <summary>A made-up line: words of two to four letters, picked by the seed (the same seed,
        /// the same words). Letter gap one pixel, word gap three.</summary>
        public static VisualElement Line(uint seed, int words, Color ink, float px = 2f)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.pickingMode = PickingMode.Ignore;
            var random = new Unity.Mathematics.Random(seed | 1u);
            for (int w = 0; w < words; w++)
            {
                int letters = random.NextInt(2, 5);
                for (int l = 0; l < letters; l++)
                {
                    VisualElement g = Element(random.NextInt(0, Letters), ink, px);
                    g.style.marginRight = l == letters - 1 ? (w == words - 1 ? 0 : 3 * px) : px;
                    row.Add(g);
                }
            }
            return row;
        }

        /// <summary>How many letters a line of these words has (for the voice: a syllable each two).</summary>
        public static int LettersIn(uint seed, int words)
        {
            var random = new Unity.Mathematics.Random(seed | 1u);
            int n = 0;
            for (int w = 0; w < words; w++)
            {
                int letters = random.NextInt(2, 5);
                n += letters;
                for (int l = 0; l < letters; l++) random.NextInt(0, Letters);
            }
            return n;
        }
    }
}
