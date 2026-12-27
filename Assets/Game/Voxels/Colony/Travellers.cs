using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// On a traveller passing through (a visitor like the traders, IsTrader set so the village does
    /// not count them): when they leave, where they leave by, and how the stay is going.
    /// </summary>
    public struct Traveller : IComponentData
    {
        public double LeaveAt;
        public int3 Exit;
        /// <summary>The travellers' bed they sleep in tonight (Null: none, they leave at dusk).</summary>
        public Entity Bed;
        public bool Shopped;
        public bool Slept;
        public bool Leaving;
    }

    /// <summary>
    /// Travellers (the Stonehearth's since 1.1): now and then someone passes through, more often
    /// when the village is pretty; they buy what is on the market stall and, with a bed set aside
    /// for travellers, stay the night, sometimes leaving a little present in the morning.
    /// </summary>
    public static class Travellers
    {
        /// <summary>BedOwner.OwnerId of a bed set aside for travellers (villagers leave it alone).</summary>
        public const int BedForTravellers = -1;
        public const int MostBought = 3;

        /// <summary>What a stall takes at first: dishes, bread and furniture.</summary>
        public static ulong ForSale
        {
            get
            {
                ulong bits = Stockpile.Bit(Item.Bread);
                for (int i = 0; i < ItemCatalog.Count; i++)
                    if (ItemCatalog.IsDish((Item)i) || ItemCatalog.IsFurniture((Item)i)) bits |= Stockpile.Bit((Item)i);
                return bits;
            }
        }

        /// <summary>The chance someone passes through on a given day: a quarter, more in a pretty
        /// village (each point of beauty of the placed decorations and furniture adds a little).</summary>
        public static float ChancePerDay(float beauty) => math.min(0.85f, 0.25f + 0.04f * beauty);

        /// <summary>The beauty of everything placed and built in the village.</summary>
        public static float Beauty(EntityManager em)
        {
            float sum = 0f;
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
                if (MechanicsSystem.IsBuilt(em, e))
                {
                    MechanicalPart part = em.GetComponentData<MechanicalPart>(e);
                    sum += PartCatalog.Beauty(part.Kind, part.OpeningStyle);
                }
            return sum;
        }

        /// <summary>When a traveller arriving now goes on: with a bed, tomorrow at eight; without,
        /// this evening, before night falls (and never before they have had a little while here).</summary>
        public static double LeaveAt(double now, bool hasBed)
        {
            double dayStart = math.floor(now / WorldTime.DayLength) * WorldTime.DayLength;
            double leave = hasBed
                ? dayStart + WorldTime.DayLength * (1.0 + 8.0 / 24.0)
                : dayStart + WorldTime.DayLength * ((WorldTime.NightStarts - 1.0) / 24.0);
            return math.max(leave, now + WorldTime.DayLength * 0.15);
        }

        public static bool IsTravellersBed(EntityManager em, Entity bed) =>
            em.HasComponent<BedOwner>(bed) && em.GetComponentData<BedOwner>(bed).OwnerId == BedForTravellers;

        /// <summary>A free travellers' bed, if the village set one aside.</summary>
        public static Entity FreeBed(EntityManager em, Entity except = default)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicalPart), typeof(BedOwner));
            using var beds = q.ToEntityArray(Allocator.Temp);
            using var tq = em.CreateEntityQuery(typeof(Traveller));
            using var travellers = tq.ToComponentDataArray<Traveller>(Allocator.Temp);
            foreach (Entity bed in beds)
            {
                if (!IsTravellersBed(em, bed) || !MechanicsSystem.IsBuilt(em, bed)) continue;
                bool taken = false;
                foreach (Traveller t in travellers) taken |= t.Bed == bed && bed != except;
                if (!taken) return bed;
            }
            return Entity.Null;
        }

        /// <summary>A built market stall's storage, if there is one with something on it.</summary>
        public static Entity StallWithGoods(EntityManager em, out int3 at) => StallWithGoods(em, out at, out _);

        /// <summary>A stall with something on its shelf, the middle of its counter, and the cell before the
        /// counter where a customer stands.</summary>
        public static Entity StallWithGoods(EntityManager em, out int3 at, out int3 front)
        {
            at = default;
            front = default;
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                Entity container = em.GetComponentData<Stockpile>(p).Container;
                if (container == Entity.Null || !em.Exists(container) || !em.HasComponent<MechanicalPart>(container)) continue;
                MechanicalPart part = em.GetComponentData<MechanicalPart>(container);
                if (part.Kind != PartKind.MarketStall) continue;
                bool any = false;
                foreach (StockpileSlot s in em.GetBuffer<StockpileSlot>(p)) any |= s.Count > 0;
                if (!any) continue;
                at = part.Anchor + Directions.RotateOffset(new int3(1, 0, 2), part.Orientation);
                front = part.Anchor + Directions.RotateOffset(new int3(1, 0, 3), part.Orientation);
                return p;
            }
            return Entity.Null;
        }

        /// <summary>Buy from a stall: up to MostBought items, the dearest first; the coins go to the
        /// treasury. Returns the coins paid and says what was bought.</summary>
        public static int Buy(EntityManager em, Entity stall, out FixedString128Bytes bought)
        {
            bought = default;
            if (stall == Entity.Null || !em.Exists(stall)) return 0;
            MarketExchange.Ensure(em); // Add quote buffers before borrowing the stockpile buffer.
            ContainerUse.Touch(em.GetComponentData<Stockpile>(stall).Container);
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(stall);
            int paid = 0, taken = 0;
            float spirit = 3f;
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerTask)))
            using (var sellers = q.ToEntityArray(Allocator.Temp))
                foreach (Entity seller in sellers)
                {
                    VillagerTask task = em.GetComponentData<VillagerTask>(seller);
                    if (task.Kind != TaskKind.TendStall || task.Entity != em.GetComponentData<Stockpile>(stall).Container) continue;
                    spirit = em.GetComponentData<Villager>(seller).Stats.Spirit;
                    break;
                }
            while (taken < MostBought)
            {
                int best = -1;
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].Count > 0 && (best < 0 || MarketExchange.AskPrice(em, slots[i].Item, StockpileOps.AverageUnitCost(slots, slots[i].Item)) > MarketExchange.AskPrice(em, slots[best].Item, StockpileOps.AverageUnitCost(slots, slots[best].Item)))) best = i;
                if (best < 0) break;
                StockpileSlot s = slots[best];
                float cost = StockpileOps.AverageUnitCost(slots, s.Item);
                float limit = MarketExchange.Price(em, s.Item) * (1f + 0.05f + 0.07f * spirit);
                int ask = MarketExchange.AskPrice(em, s.Item, cost);
                if (ask > limit)
                    ColonyLog.Post(em, $"Um viajante reclamou do preço de {ItemCatalog.Name(s.Item).ToLowerInvariant()}: pediu {ask}, mas o mercado indica {limit:0} moedas.", MessageKind.Trade, em.GetComponentData<Stockpile>(stall).Min);
                if (ask > limit && limit < cost)
                    break;
                s.Count--;
                slots[best] = s;
                StockFlows.TakeFrom(em, stall, s.Item, FlowCause.Sold, 1);
                int unitPrice = ask <= limit ? ask : math.max(1, (int)math.floor(limit));
                // Ofícios: sai a melhor peça do lugar, e o preço vale a qualidade dela.
                if (CraftQualities.AppliesTo(s.Item))
                    unitPrice = math.max(1, (int)math.round(unitPrice * CraftQualities.Price(Pieces.Use(em, Settlements.Of(em, (float3)em.GetComponentData<Stockpile>(stall).Min), s.Item))));
                paid += unitPrice;
                if (ask > unitPrice)
                    ColonyLog.Post(em, $"O vendedor negociou {ItemCatalog.Name(s.Item).ToLowerInvariant()} de {ask} para {unitPrice} moedas.", MessageKind.Trade, em.GetComponentData<Stockpile>(stall).Min);
                if (bought.Length > 0) bought.Append(", ");
                bought.Append(ItemCatalog.Name(s.Item).ToLowerInvariant());
                taken++;
            }
            if (paid > 0)
            {
                Entity colony = Colony.Ensure(em);
                Treasury money = em.GetComponentData<Treasury>(colony);
                money.Coins += paid;
                em.SetComponentData(colony, money);
            }
            return paid;
        }

        static readonly Item[] Gifts = { Item.Apple, Item.Orange, Item.Berries, Item.Coal, Item.CopperOre, Item.Bread };

        /// <summary>A little present in the morning, half the time.</summary>
        public static bool Gift(ref Random random, out Item item, out int count)
        {
            item = Gifts[random.NextInt(Gifts.Length)];
            count = random.NextInt(2, 5);
            return random.NextFloat() < 0.5f;
        }
    }
}
