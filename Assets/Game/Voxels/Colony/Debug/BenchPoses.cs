using System.Collections.Generic;

namespace Hearth.Village
{
    /// <summary>Uma pose pedida pela bancada (comando pose): o desenho a repete em quem foi escolhido, sem regra
    /// nenhuma junto. Serve para ver as que ainda não têm mecânica.</summary>
    public static class BenchPoses
    {
        static readonly Dictionary<int, string> s_asked = new Dictionary<int, string>();

        public static bool Any => s_asked.Count > 0;

        public static string Of(int villagerId) => s_asked.TryGetValue(villagerId, out string name) ? name : null;

        /// <summary>null ou "nenhuma": volta ao que ele faz.</summary>
        public static void Ask(int villagerId, string name)
        {
            if (string.IsNullOrEmpty(name) || name == "nenhuma") s_asked.Remove(villagerId);
            else s_asked[villagerId] = name;
        }

        public static void Clear() => s_asked.Clear();
    }
}
