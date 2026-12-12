using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>What the citizens list can be sorted by (its column headers).</summary>
    public enum CitizenSortKey : byte
    {
        Name = 0,
        /// <summary>By trade, then the most experienced first.</summary>
        Profession = 1,
        /// <summary>What they are doing now.</summary>
        Status = 2,
        Mood = 3,
    }

    /// <summary>One line of the citizens list, as the sorting sees it.</summary>
    public struct CitizenRow
    {
        public Entity Entity;
        public string Name;
        public Profession Profession;
        public int Experience;
        public string Status;
        /// <summary>Held up by something (no food, no tool…): sorting by status puts them first.</summary>
        public bool Stuck;
        public float Mood;
    }

    /// <summary>Order of the citizens list: by a column, ascending or descending, names breaking ties.</summary>
    public static class CitizenSort
    {
        public static int Compare(in CitizenRow a, in CitizenRow b, CitizenSortKey key, bool descending)
        {
            int c = key switch
            {
                CitizenSortKey.Profession => a.Profession != b.Profession
                    ? ((int)a.Profession).CompareTo((int)b.Profession)
                    : b.Experience.CompareTo(a.Experience),
                CitizenSortKey.Status => a.Stuck != b.Stuck ? (a.Stuck ? -1 : 1)
                    : string.Compare(a.Status, b.Status, System.StringComparison.CurrentCultureIgnoreCase),
                CitizenSortKey.Mood => a.Mood.CompareTo(b.Mood),
                _ => string.Compare(a.Name, b.Name, System.StringComparison.CurrentCultureIgnoreCase),
            };
            if (descending) c = -c;
            if (c == 0) c = string.Compare(a.Name, b.Name, System.StringComparison.CurrentCultureIgnoreCase);
            if (c == 0) c = a.Entity.Index.CompareTo(b.Entity.Index);
            return c;
        }

        /// <summary>Sort rows in place.</summary>
        public static void Sort(System.Collections.Generic.List<CitizenRow> rows, CitizenSortKey key, bool descending) =>
            rows.Sort((a, b) => Compare(a, b, key, descending));
    }
}
