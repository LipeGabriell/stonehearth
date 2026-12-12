using Hearth.Voxels.Construction;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>How well a piece of furniture was made (the Stonehearth's quality tiers).</summary>
    public enum Quality : byte
    {
        Common = 0,
        Fine = 1,
        Excellent = 2,
        Masterpiece = 3,
    }

    /// <summary>
    /// Furniture comes out common, fine, excellent or a masterpiece, more often the better the
    /// maker: a beginner seldom makes a fine piece, an expert often does. A better piece is worth
    /// more and makes its room nicer.
    /// </summary>
    public static class Qualities
    {
        public static string Name(Quality q) => q switch
        {
            Quality.Fine => "fina",
            Quality.Excellent => "excelente",
            Quality.Masterpiece => "obra-prima",
            _ => "comum",
        };

        /// <summary>Only furniture is made in qualities (food and goods are just made).</summary>
        public static bool Applies(Item item) => ItemCatalog.IsFurniture(item);

        public static float ValueFactor(Quality q) => q switch
        {
            Quality.Fine => 1.5f,
            Quality.Excellent => 2f,
            Quality.Masterpiece => 3f,
            _ => 1f,
        };

        /// <summary>Beauty a placed piece adds on top of its kind's.</summary>
        public static float BeautyBonus(Quality q) => 0.5f * (int)q;

        /// <summary>The quality of one piece from the maker's experience band (0 beginner, 1
        /// experienced, 2 expert) and a roll in [0, 1).</summary>
        public static Quality Roll(int level, float roll)
        {
            switch (level)
            {
                case 0: return roll < 0.05f ? Quality.Fine : Quality.Common;
                case 1: return roll < 0.05f ? Quality.Excellent : roll < 0.30f ? Quality.Fine : Quality.Common;
                default: return roll < 0.03f ? Quality.Masterpiece : roll < 0.18f ? Quality.Excellent : roll < 0.58f ? Quality.Fine : Quality.Common;
            }
        }
    }

    /// <summary>Better-than-common furniture in the stock: how many of an item there are at a
    /// quality (the rest of that item are common). On the colony.</summary>
    [InternalBufferCapacity(4)]
    public struct FineGoods : IBufferElementData
    {
        public Item Item;
        public Quality Quality;
        public int Count;
    }

    /// <summary>On a placed piece of furniture made better than common.</summary>
    public struct PartQuality : IComponentData
    {
        public Quality Quality;
    }

    public static class FineStock
    {
        public static DynamicBuffer<FineGoods> Of(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<FineGoods>(colony)) em.AddBuffer<FineGoods>(colony);
            return em.GetBuffer<FineGoods>(colony);
        }

        public static void Add(DynamicBuffer<FineGoods> goods, Item item, Quality q, int count = 1)
        {
            if (q == Quality.Common || count <= 0) return;
            for (int i = 0; i < goods.Length; i++)
            {
                if (goods[i].Item != item || goods[i].Quality != q) continue;
                FineGoods g = goods[i];
                g.Count += count;
                goods[i] = g;
                return;
            }
            goods.Add(new FineGoods { Item = item, Quality = q, Count = count });
        }

        public static int Count(DynamicBuffer<FineGoods> goods, Item item, Quality q)
        {
            foreach (FineGoods g in goods) if (g.Item == item && g.Quality == q) return g.Count;
            return 0;
        }

        /// <summary>Take the best piece of an item the stock has (common when there is no better one).</summary>
        public static Quality TakeBest(DynamicBuffer<FineGoods> goods, Item item)
        {
            int best = -1;
            for (int i = 0; i < goods.Length; i++)
                if (goods[i].Item == item && goods[i].Count > 0 && (best < 0 || goods[i].Quality > goods[best].Quality)) best = i;
            if (best < 0) return Quality.Common;
            FineGoods g = goods[best];
            g.Count--;
            Quality q = g.Quality;
            if (g.Count <= 0) goods.RemoveAt(best);
            else goods[best] = g;
            return q;
        }
    }
}
