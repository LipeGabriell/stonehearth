using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A harvest festival under way: everyone's spirits are up until it ends.</summary>
    public struct Festival : IComponentData
    {
        public double Until;
    }

    /// <summary>A rare item paid for at a friendly town, on its way.</summary>
    [InternalBufferCapacity(2)]
    public struct RareOrder : IBufferElementData
    {
        public FixedString32Bytes Town;
        public Item Item;
        public double Arrives;
    }

    /// <summary>A master of a trade staying a day: villagers of that trade learn twice as fast.</summary>
    public struct VisitingMaster : IComponentData
    {
        public Profession Trade;
        public double Until;
    }

    /// <summary>
    /// What to spend gold on late in the game: a harvest festival, a rare order from a friendly
    /// town, a visiting master. Each is refused when the treasury cannot pay.
    /// </summary>
    public static class Spending
    {
        public const int FestivalCoins = 80, FestivalFood = 12;

        /// <summary>O ânimo da festa da colheita, com o da Lareira da praça (EXTRA-10).</summary>
        public static int FestivalMood(EntityManager em) => Thoughts.Value(ThoughtKind.Festival) + VillageFires.FestivalMood(em);

        /// <summary>What a festival costs now (half on the path of Aconchego).</summary>
        public static int FestivalPrice(EntityManager em) => TownPaths.Has(em, TownPath.Cozy) ? FestivalCoins / 2 : FestivalCoins;
        public const int MasterCoins = 120;
        public const float RareOrderFriendship = 0.5f;
        public const float RareOrderDays = 2f;

        /// <summary>Pay if the treasury has it; false (and nothing paid) if not.</summary>
        /// <summary>Place a piece that costs coins (a monument): refused without the coins, paid when
        /// placed, never paid for a piece that does not fit.</summary>
        public static bool PlaceBought(EntityManager em, Hearth.Voxels.Mechanics.PartKind kind, int3 at, byte orientation, out Entity part, out string why)
        {
            part = Entity.Null;
            why = null;
            Hearth.Voxels.Mechanics.PlaceError can = Hearth.Voxels.Mechanics.MechanicsApi.CanPlace(em, kind, at, orientation);
            if (can != Hearth.Voxels.Mechanics.PlaceError.None) { why = "não cabe aqui (" + can + ")"; return false; }
            int coins = Hearth.Voxels.Mechanics.PartCatalog.CoinCost(kind);
            if (!TrySpend(em, coins)) { why = $"custa {coins} moedas"; return false; }
            Hearth.Voxels.Mechanics.PlaceError error = Hearth.Voxels.Mechanics.MechanicsApi.TryPlace(em, kind, at, orientation, out part, built: false);
            if (error == Hearth.Voxels.Mechanics.PlaceError.None) return true;
            Entity colony = Colony.Ensure(em);
            Treasury money = em.GetComponentData<Treasury>(colony);
            money.Coins += coins; // it did not fit after all: the coins go back
            em.SetComponentData(colony, money);
            why = "não cabe aqui (" + error + ")";
            return false;
        }

        public static bool TrySpend(EntityManager em, int coins)
        {
            Entity colony = Colony.Ensure(em);
            Treasury money = em.GetComponentData<Treasury>(colony);
            if (coins < 0 || money.Coins < coins) return false;
            money.Coins -= coins;
            em.SetComponentData(colony, money);
            return true;
        }

        static double Now(EntityManager em) => em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;

        public static bool FestivalOn(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<Festival>(colony) && em.GetComponentData<Festival>(colony).Until > Now(em);
        }

        /// <summary>A day of festival: coins and food, and everyone in good spirits.</summary>
        public static bool HoldFestival(EntityManager em, out string why)
        {
            why = null;
            if (FestivalOn(em)) { why = "já tem festa acontecendo"; return false; }
            if (Colony.Stock(em).Food < FestivalFood) { why = $"precisa de {FestivalFood} de comida no estoque"; return false; }
            if (!TrySpend(em, FestivalPrice(em))) { why = $"precisa de {FestivalPrice(em)} moedas"; return false; }
            TakeFood(em, FestivalFood);
            Entity colony = Colony.Ensure(em);
            var festival = new Festival { Until = Now(em) + WorldTime.DayLength };
            if (em.HasComponent<Festival>(colony)) em.SetComponentData(colony, festival);
            else em.AddComponentData(colony, festival);
            ColonyLog.Post(em, "Hoje é dia de festa da colheita.", MessageKind.Goal);
            Governance.OnFestival(em, Now(em)); // H3-3: a promessa "Uma festa"
            return true;
        }

        internal static void TakeFood(EntityManager em, int amount)
        {
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p);
                for (int i = 0; i < slots.Length && amount > 0; i++)
                {
                    if (slots[i].Count <= 0 || !ItemCatalog.IsFood(slots[i].Item)) continue;
                    StockpileSlot s = slots[i];
                    int take = math.min(s.Count, amount);
                    s.Count -= take;
                    slots[i] = s;
                    StockFlows.TakeFrom(em, p, s.Item, FlowCause.Eaten, take);
                    amount -= take;
                }
            }
            // Ofícios: a comida da festa leva os registros que ficaram sem unidade, os piores antes.
            foreach (Entity place in Settlements.Ordered(em))
                foreach (Piece p in Pieces.Of(em, place))
                    if (ItemCatalog.IsFood(p.Item)) Pieces.Trim(em, place, p.Item);
        }

        /// <summary>What a rare order costs: three times the item's worth.</summary>
        public static int RareOrderPrice(Item item) => ItemCatalog.Value(item) * 3;

        /// <summary>How many rare things a friendly town offers at once.</summary>
        public const int RareOffers = 2;

        /// <summary>Something a friendly town does not make: the first of these it can get. O cristal
        /// (EXTRA-10) abre a Chama da capital num mundo sem caverna profunda por perto.</summary>
        public static readonly Item[] Rare = { Item.GoldOre, Item.Crystal, Item.IronBar, Item.Chest, Item.ApplePie };

        /// <summary>Pay a friendly town for a rare item, delivered in a couple of days.</summary>
        public static bool OrderRare(EntityManager em, Entity town, Item item, out string why)
        {
            why = null;
            Town t = em.GetComponentData<Town>(town);
            if (t.Relation < RareOrderFriendship) { why = $"{t.Name} ainda não é amiga o bastante"; return false; }
            if (!TrySpend(em, RareOrderPrice(item))) { why = $"precisa de {RareOrderPrice(item)} moedas"; return false; }
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<RareOrder>(colony)) em.AddBuffer<RareOrder>(colony);
            em.GetBuffer<RareOrder>(colony).Add(new RareOrder { Town = t.Name, Item = item, Arrives = Now(em) + WorldTime.DayLength * RareOrderDays });
            ColonyLog.Post(em, $"Encomenda feita a {t.Name}: {ItemCatalog.Name(item).ToLowerInvariant()}, chega em {RareOrderDays:0} dias.", MessageKind.Trade);
            return true;
        }

        /// <summary>Deliver what has arrived (to the banner's stockpile).</summary>
        public static void Deliver(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<RareOrder>(colony) || !em.HasComponent<ColonyBanner>(colony)) return;
            DynamicBuffer<RareOrder> orders = em.GetBuffer<RareOrder>(colony);
            double now = Now(em);
            for (int i = orders.Length - 1; i >= 0; i--)
            {
                if (orders[i].Arrives > now) continue;
                RareOrder o = orders[i];
                orders.RemoveAt(i);
                StockpileOps.Drop(em, o.Item, 1, em.GetComponentData<ColonyBanner>(colony).Cell, FlowCause.Bought);
                ColonyLog.Post(em, $"Chegou a encomenda de {o.Town}: {ItemCatalog.Name(o.Item).ToLowerInvariant()}.", MessageKind.Trade);
                orders = em.GetBuffer<RareOrder>(colony);
            }
        }

        /// <summary>Invite a master of a trade for a day.</summary>
        public static bool InviteMaster(EntityManager em, Profession trade, out string why)
        {
            why = null;
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<VisitingMaster>(colony) && em.GetComponentData<VisitingMaster>(colony).Until > Now(em)) { why = "já tem um mestre na vila"; return false; }
            if (!TrySpend(em, MasterCoins)) { why = $"precisa de {MasterCoins} moedas"; return false; }
            var master = new VisitingMaster { Trade = trade, Until = Now(em) + WorldTime.DayLength };
            if (em.HasComponent<VisitingMaster>(colony)) em.SetComponentData(colony, master);
            else em.AddComponentData(colony, master);
            ColonyLog.Post(em, $"Um mestre {Professions.Name(trade).ToLowerInvariant()} veio passar o dia: quem é do ofício aprende em dobro.", MessageKind.Goal);
            return true;
        }

        /// <summary>Experience per piece of work: doubled for the trade of a visiting master.</summary>
        public static int ExperienceFor(EntityManager em, Profession trade)
        {
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<VisitingMaster>(colony)) return 1;
            VisitingMaster m = em.GetComponentData<VisitingMaster>(colony);
            return m.Trade == trade && m.Until > Now(em) ? 2 : 1;
        }
    }
}
