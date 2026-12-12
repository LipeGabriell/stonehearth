using System.Collections.Generic;
using System.Text;

namespace Hearth.Voxels.Construction
{
    /// <summary>The materials a plan needs, and what the stock has of each (the preview's bill).</summary>
    public sealed class PlanCost
    {
        public readonly List<(Item Item, int Need, int Have)> Lines = new List<(Item, int, int)>();

        public void Clear() => Lines.Clear();

        public void Add(Item item, int count)
        {
            for (int i = 0; i < Lines.Count; i++)
                if (Lines[i].Item == item) { Lines[i] = (item, Lines[i].Need + count, Lines[i].Have); return; }
            Lines.Add((item, count, 0));
        }

        public void Have(in ColonyStock stock)
        {
            for (int i = 0; i < Lines.Count; i++) Lines[i] = (Lines[i].Item, Lines[i].Need, stock.Get(Lines[i].Item));
        }

        public int Need(Item item)
        {
            foreach (var l in Lines) if (l.Item == item) return l.Need;
            return 0;
        }

        /// <summary>Everything in the stock already?</summary>
        public bool Covered
        {
            get
            {
                foreach (var l in Lines) if (l.Have < l.Need) return false;
                return true;
            }
        }

        /// <summary>"120 tábuas (tem 80) · 40 pedras (tem 200)".</summary>
        public string Describe()
        {
            var text = new StringBuilder();
            foreach (var l in Lines)
            {
                if (text.Length > 0) text.Append(" · ");
                text.Append(l.Need).Append(' ').Append(ItemCatalog.Name(l.Item).ToLowerInvariant()).Append(" (tem ").Append(l.Have).Append(')');
            }
            return text.ToString();
        }
    }
}
