using System.Collections.Generic;

namespace Hearth.Fighting
{
    /// <summary>Os cérebros que uma ficha pode citar pelo nome. O código deles decide para onde ir e quem
    /// é o alvo; nunca calcula dano.</summary>
    public static class CombatBrains
    {
        static readonly string[] s_names = { "parado", "territorio" };
        public static IReadOnlyCollection<string> Names => s_names;
        public static BrainKind Of(string name) => (BrainKind)System.Array.IndexOf(s_names, name);
        public static string NameOf(BrainKind k) => s_names[(int)k];
    }
}
