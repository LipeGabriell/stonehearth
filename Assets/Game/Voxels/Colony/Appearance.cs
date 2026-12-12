namespace Hearth.Village
{
    /// <summary>
    /// A villager's looks apart from their attributes (which come from Villager.Look): a "face"
    /// number with the high bit set holds skin, hair colour, hair style, beard and outfit accent
    /// as chosen fields, so they can be edited without touching the attributes. A face of 0
    /// means "derive from Look" (saves from before faces keep their colours).
    /// </summary>
    public static class Appearance
    {
        const uint Explicit = 1u << 31;

        public const int Skins = 5;
        /// <summary>The first seven are the old colours (derived looks use only those); the last
        /// three are reds: copper, ginger, strawberry.</summary>
        public const int Hairs = 10;
        public const int OldHairs = 7;
        public const int Styles = 5;
        public const int Accents = 5;

        public static bool IsExplicit(uint face) => (face & Explicit) != 0;

        public static uint Make(int skin, int hair, int style, bool beard, int accent) =>
            Explicit | (uint)(Wrap(skin, Skins)) | (uint)(Wrap(hair, Hairs) << 4) | (uint)(Wrap(style, Styles) << 8)
            | (beard ? 1u << 12 : 0u) | (uint)(Wrap(accent, Accents) << 13);

        static int Wrap(int v, int n) => ((v % n) + n) % n;

        // The old derivation from a look (as the drawing always did).
        static int SkinOf(uint look) => (int)(look % Skins);
        static int HairOf(uint look) => (int)((look >> 4) % OldHairs);
        static int StyleOf(uint look) => (int)((look >> 8) % Styles);
        static bool BeardOf(uint look) => (look >> 12) % 4u == 0u;
        static int AccentOf(uint look) => (int)((look >> 17) % Accents);

        public static int Skin(uint face) => IsExplicit(face) ? (int)(face & 15) % Skins : SkinOf(face);
        public static int Hair(uint face) => IsExplicit(face) ? (int)((face >> 4) & 15) % Hairs : HairOf(face);
        public static int Style(uint face) => IsExplicit(face) ? (int)((face >> 8) & 15) % Styles : StyleOf(face);
        public static bool Beard(uint face) => IsExplicit(face) ? ((face >> 12) & 1) == 1 : BeardOf(face);
        public static int Accent(uint face) => IsExplicit(face) ? (int)((face >> 13) & 15) % Accents : AccentOf(face);

        /// <summary>A new villager's face from their look: as before, except that about one in
        /// eight has red hair.</summary>
        public static uint FromLook(uint look)
        {
            bool red = ((look >> 21) & 7u) == 0u;
            int hair = red ? OldHairs + (int)((look >> 24) % 3u) : HairOf(look);
            return Make(SkinOf(look), hair, StyleOf(look), BeardOf(look), AccentOf(look));
        }

        /// <summary>The same face with one field changed (the embark screen's arrows).</summary>
        public static uint With(uint face, int skin = -1, int hair = -1, int style = -1, int accent = -1, int beard = -1) =>
            Make(skin >= 0 ? skin : Skin(face), hair >= 0 ? hair : Hair(face), style >= 0 ? style : Style(face),
                beard >= 0 ? beard == 1 : Beard(face), accent >= 0 ? accent : Accent(face));
    }
}
