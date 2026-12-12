using System.Collections.Generic;
using Hearth.Voxels.Construction;

namespace Hearth.Village
{
    /// <summary>
    /// Items pinned to the corner of the screen with their live count (the resource tracker the
    /// Stonehearth lacked and a mod added). Kept in the player's preferences, not in the save, as
    /// a short text of item numbers ("0,3,12").
    /// </summary>
    public static class ItemPins
    {
        /// <summary>How many items fit in the tracker.</summary>
        public const int Max = 6;

        /// <summary>The pinned items in a preferences text; unknown or repeated ones are dropped.</summary>
        public static List<Item> Parse(string text)
        {
            var pins = new List<Item>();
            if (string.IsNullOrEmpty(text)) return pins;
            foreach (string part in text.Split(','))
            {
                if (!int.TryParse(part.Trim(), out int n) || n < 0 || n >= ItemCatalog.Count) continue;
                var item = (Item)n;
                if (!pins.Contains(item) && pins.Count < Max) pins.Add(item);
            }
            return pins;
        }

        public static string Format(List<Item> pins)
        {
            var parts = new string[pins.Count];
            for (int i = 0; i < pins.Count; i++) parts[i] = ((int)pins[i]).ToString();
            return string.Join(",", parts);
        }

        /// <summary>Pin an item, or unpin it if it is pinned. False when the tracker is full.</summary>
        public static bool Toggle(List<Item> pins, Item item)
        {
            if (pins.Remove(item)) return true;
            if (pins.Count >= Max) return false;
            pins.Add(item);
            return true;
        }
    }
}
