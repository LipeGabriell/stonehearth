using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>One daily closing quote for a good in the shared world market.</summary>
    public struct MarketQuote : IBufferElementData
    {
        public Item Item;
        public float Price;
        public int Day;
    }

    /// <summary>Player's desired sale margin for a good, in whole percent.</summary>
    public struct MarketMargin : IBufferElementData
    {
        public Item Item;
        public short Percent;
    }

    /// <summary>A dated global-market close; the newest 30 closes are kept per good.</summary>
    public struct MarketHistory : IBufferElementData
    {
        public Item Item;
        public float Price;
        public int Day;
    }

    /// <summary>
    /// Shared commodity quotations. Prices follow town supply and demand, then local trade
    /// applies each town's own relationship and speciality modifiers.
    /// </summary>
    public static class MarketExchange
    {
        public const int HistoryDays = 30;
        public const short DefaultMargin = 15;

        public static void Ensure(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<MarketQuote>(colony)) em.AddBuffer<MarketQuote>(colony);
            if (!em.HasBuffer<MarketMargin>(colony)) em.AddBuffer<MarketMargin>(colony);
            if (!em.HasBuffer<MarketHistory>(colony)) em.AddBuffer<MarketHistory>(colony);
            DynamicBuffer<MarketQuote> quotes = em.GetBuffer<MarketQuote>(colony);
            if (quotes.Length == ItemCatalog.Count - 1) return; // All current items, excluding legacy planks.
            for (int i = 0; i < ItemCatalog.Count; i++)
            {
                Item item = (Item)i;
                if (!ItemCatalog.IsDefined(item) || FindQuote(quotes, item) >= 0) continue;
                float price = math.max(1, ItemCatalog.Value(item));
                quotes.Add(new MarketQuote { Item = item, Price = price, Day = 1 });
                em.GetBuffer<MarketHistory>(colony).Add(new MarketHistory { Item = item, Price = price, Day = 1 });
            }
        }

        static int FindQuote(DynamicBuffer<MarketQuote> quotes, Item item)
        {
            for (int i = 0; i < quotes.Length; i++) if (quotes[i].Item == item) return i;
            return -1;
        }

        public static float Price(EntityManager em, Item item)
        {
            Ensure(em);
            DynamicBuffer<MarketQuote> quotes = em.GetBuffer<MarketQuote>(Colony.Ensure(em));
            int i = FindQuote(quotes, item);
            return i >= 0 ? quotes[i].Price : math.max(1, ItemCatalog.Value(item));
        }

        public static int Margin(EntityManager em, Item item)
        {
            Ensure(em);
            DynamicBuffer<MarketMargin> margins = em.GetBuffer<MarketMargin>(Colony.Ensure(em));
            for (int i = 0; i < margins.Length; i++) if (margins[i].Item == item) return margins[i].Percent;
            return DefaultMargin;
        }

        public static void SetMargin(EntityManager em, Item item, int percent)
        {
            Ensure(em);
            DynamicBuffer<MarketMargin> margins = em.GetBuffer<MarketMargin>(Colony.Ensure(em));
            for (int i = 0; i < margins.Length; i++)
            {
                if (margins[i].Item != item) continue;
                MarketMargin value = margins[i]; value.Percent = (short)math.clamp(percent, 0, 200); margins[i] = value;
                return;
            }
            margins.Add(new MarketMargin { Item = item, Percent = (short)math.clamp(percent, 0, 200) });
        }

        public static int AskPrice(EntityManager em, Item item, float materialCost) =>
            math.max(1, (int)math.ceil(math.max(0.01f, materialCost) * (1f + Margin(em, item) / 100f)));

        /// <summary>Replacement cost of the least expensive known recipe, priced at today's quotes.</summary>
        public static float MaterialCost(EntityManager em, Item item)
        {
            float best = float.MaxValue;
            foreach (RecipeDef recipe in Recipes.All)
            {
                if (recipe.Out != item || recipe.OutCount <= 0) continue;
                float cost = Price(em, recipe.In1) * recipe.N1;
                if (recipe.N2 > 0) cost += Price(em, recipe.In2) * recipe.N2;
                best = math.min(best, cost / recipe.OutCount);
            }
            return best < float.MaxValue ? best : Price(em, item);
        }

        public static float[] History(EntityManager em, Item item, int days = HistoryDays)
        {
            Ensure(em);
            DynamicBuffer<MarketHistory> history = em.GetBuffer<MarketHistory>(Colony.Ensure(em));
            int count = 0;
            for (int i = 0; i < history.Length; i++) if (history[i].Item == item) count++;
            int take = math.min(count, math.max(1, days));
            var result = new float[take];
            int skip = count - take, at = 0;
            for (int i = 0; i < history.Length; i++)
            {
                if (history[i].Item != item) continue;
                if (skip-- > 0) continue;
                result[at++] = history[i].Price;
            }
            return result;
        }

        public static void CloseDay(EntityManager em, int day)
        {
            Ensure(em);
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<MarketQuote> quotes = em.GetBuffer<MarketQuote>(colony);
            DynamicBuffer<MarketHistory> history = em.GetBuffer<MarketHistory>(colony);
            using var townsQuery = em.CreateEntityQuery(typeof(Town));
            using var towns = townsQuery.ToComponentDataArray<Town>(Unity.Collections.Allocator.Temp);
            for (int i = 0; i < quotes.Length; i++)
            {
                MarketQuote quote = quotes[i];
                if (quote.Day >= day) continue;
                int supply = 0, demand = 0;
                foreach (Town other in towns)
                {
                    if (other.Produces1 == quote.Item || other.Produces2 == quote.Item) supply++;
                    if (other.Wants1 == quote.Item || other.Wants2 == quote.Item) demand++;
                }
                float pressure = math.clamp((demand - supply) * 0.025f, -0.12f, 0.12f);
                float anchor = math.max(1, ItemCatalog.Value(quote.Item));
                quote.Price = math.clamp(math.lerp(quote.Price, anchor * (1f + pressure), 0.22f), anchor * 0.5f, anchor * 2f);
                quote.Day = day;
                quotes[i] = quote;
                history.Add(new MarketHistory { Item = quote.Item, Price = quote.Price, Day = day });
            }
            // Oldest first: drop a close once more than HistoryDays newer ones follow it.
            for (int i = 0; i < history.Length; i++)
            {
                int count = 0;
                for (int j = i; j < history.Length; j++) if (history[j].Item == history[i].Item) count++;
                if (count > HistoryDays) history.RemoveAt(i--);
            }
        }
    }

    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(TownSystem))]
    public partial class MarketSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            MarketExchange.Ensure(em);
            int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            DynamicBuffer<MarketQuote> quotes = em.GetBuffer<MarketQuote>(Colony.Ensure(em));
            if (quotes.Length > 0 && quotes[0].Day < day) MarketExchange.CloseDay(em, day);
        }
    }
}
