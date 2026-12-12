using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// A neighbouring town, simulated abstractly (no voxels or citizens): it grows with its
    /// prosperity, produces its speciality, wants other things, and sends a trader now and then.
    /// Relations rise with trade and fulfilled requests.
    /// </summary>
    public struct Town : IComponentData
    {
        public FixedString32Bytes Name;
        public FixedString64Bytes Description;
        /// <summary>Where it lies on the world map (voxel x, z), outside the colony's area.</summary>
        public int2 Location;
        public int Population;
        /// <summary>-1 hostile .. 1 close friends.</summary>
        public float Relation;
        public float Prosperity;
        public Item Produces1, Produces2;
        public Item Wants1, Wants2;
        public double NextTrader;
        public Entity Trader;
        /// <summary>A request the colony can fulfil for coins and goodwill.</summary>
        public Item RequestItem;
        public int RequestCount;
        public int RequestReward;
        public double RequestUntil;
        public double NextDay;
    }

    /// <summary>On a visiting trader: where it came from and when it leaves.</summary>
    public struct TraderVisit : IComponentData
    {
        public Entity Town;
        public double LeaveAt;
        public bool Arrived;
        public bool Leaving;
        public int3 Exit;
    }

    /// <summary>Someone who would like to join the colony; the player accepts or declines.</summary>
    public struct PendingImmigrant : IComponentData
    {
        public FixedString32Bytes Name;
        public double Until;
        public bool Active;
    }

    public static class Trade
    {
        static bool Makes(in Town t, Item item) => t.Produces1 == item || t.Produces2 == item;
        static bool Wants(in Town t, Item item) => t.Wants1 == item || t.Wants2 == item;

        /// <summary>Coins the colony pays the town for one item.</summary>
        public static int BuyPrice(in Town t, Item item)
        {
            float price = ItemCatalog.Value(item) * (Makes(t, item) ? 0.8f : 1.3f) * (1.1f - 0.2f * t.Relation);
            return math.max(1, (int)math.round(price));
        }

        /// <summary>Coins the town pays the colony for one item.</summary>
        public static int SellPrice(in Town t, Item item)
        {
            float price = ItemCatalog.Value(item) * (Wants(t, item) ? 1.3f : 0.55f) * (0.9f + 0.2f * t.Relation);
            return math.max(1, (int)math.round(price));
        }

        public static bool TraderPresent(EntityManager em, Entity town)
        {
            Town t = em.GetComponentData<Town>(town);
            return t.Trader != Entity.Null && em.Exists(t.Trader) && em.GetComponentData<TraderVisit>(t.Trader).Arrived
                   && !em.GetComponentData<TraderVisit>(t.Trader).Leaving;
        }

        /// <summary>Buy from a present trader: coins go, the goods are left at the banner for haulers.</summary>
        public static bool Buy(EntityManager em, Entity town, Item item, int count)
        {
            if (!TraderPresent(em, town)) return false;
            Town t = em.GetComponentData<Town>(town);
            Entity colony = Colony.Ensure(em);
            Treasury money = em.GetComponentData<Treasury>(colony);
            int cost = BuyPrice(t, item) * count;
            if (money.Coins < cost) return false;
            money.Coins -= cost;
            em.SetComponentData(colony, money);
            StockpileOps.Drop(em, item, count, em.GetComponentData<ColonyBanner>(colony).Cell);
            t.Relation = math.min(1f, t.Relation + 0.01f * count);
            t.Prosperity += 0.02f * count;
            em.SetComponentData(town, t);
            return true;
        }

        /// <summary>Sell to a present trader, straight from the stockpiles.</summary>
        public static bool Sell(EntityManager em, Entity town, Item item, int count)
        {
            if (!TraderPresent(em, town)) return false;
            if (Take(em, item, count) < count) return false;
            Town t = em.GetComponentData<Town>(town);
            Entity colony = Colony.Ensure(em);
            Treasury money = em.GetComponentData<Treasury>(colony);
            money.Coins += SellPrice(t, item) * count;
            em.SetComponentData(colony, money);
            t.Relation = math.min(1f, t.Relation + 0.01f * count);
            t.Prosperity += 0.02f * count;
            em.SetComponentData(town, t);
            return true;
        }

        /// <summary>Deliver what a town asked for (sent with a courier: no trader needed).</summary>
        public static bool FulfilRequest(EntityManager em, Entity town)
        {
            Town t = em.GetComponentData<Town>(town);
            if (t.RequestCount <= 0) return false;
            if (Take(em, t.RequestItem, t.RequestCount) < t.RequestCount) return false;
            Entity colony = Colony.Ensure(em);
            Treasury money = em.GetComponentData<Treasury>(colony);
            money.Coins += t.RequestReward;
            em.SetComponentData(colony, money);
            t.Relation = math.min(1f, t.Relation + 0.15f);
            t.Prosperity += 0.5f;
            ColonyLog.Post(em, $"{t.Name} agradece pelas {ItemCatalog.Name(t.RequestItem).ToLowerInvariant()}s (+{t.RequestReward} moedas).");
            t.RequestCount = 0;
            em.SetComponentData(town, t);
            return true;
        }

        /// <summary>Take items out of the stockpiles; returns how many (all or nothing).</summary>
        static int Take(EntityManager em, Item item, int count)
        {
            using var query = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = query.ToEntityArray(Allocator.Temp);
            int have = 0;
            foreach (Entity p in piles) have += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), item);
            if (have < count) return 0;
            int left = count;
            foreach (Entity p in piles)
                left -= StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(p), item, left);
            return count - left;
        }

        public static void AcceptImmigrant(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            PendingImmigrant p = em.GetComponentData<PendingImmigrant>(colony);
            if (!p.Active) return;
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            Entity v = ColonySetup.SpawnVillager(em, p.Name.ToString(), banner + new int3(1, 0, 1), Profession.Worker, (uint)(p.Until * 7919));
            Villager newcomer = em.GetComponentData<Villager>(v);
            newcomer.Trait = (Trait)(1 + (int)(p.Until * 31) % (Traits.Count - 1));
            em.SetComponentData(v, newcomer);
            ColonyLog.Post(em, $"{p.Name} agora mora na vila.");
            em.SetComponentData(colony, new PendingImmigrant());
        }

        public static void DeclineImmigrant(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            em.SetComponentData(colony, new PendingImmigrant());
        }
    }

    /// <summary>Runs the neighbouring towns: daily growth and requests, traders coming and going, immigrants.</summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(VillagerSystem))]
    public partial class TownSystem : SystemBase
    {
        EntityQuery _towns, _villagers;
        Random _random = new Random(77);
        double _nextImmigrant;

        protected override void OnCreate()
        {
            _towns = GetEntityQuery(typeof(Town));
            _villagers = GetEntityQuery(typeof(Villager));
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<VoxelWorldConfig>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (!em.HasComponent<PendingImmigrant>(colony)) em.AddComponent<PendingImmigrant>(colony);
            if (_towns.IsEmpty) CreateTowns(now);

            using NativeArray<Entity> towns = _towns.ToEntityArray(Allocator.Temp);
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (now >= t.NextDay)
                {
                    t.NextDay = now + WorldTime.DayLength;
                    t.Population += t.Prosperity > 1f ? 2 : 1;
                    t.Prosperity = math.max(0f, t.Prosperity * 0.9f);
                    t.Relation = math.clamp(t.Relation + 0.01f, -1f, 1f);
                    if (t.RequestCount <= 0 && _random.NextFloat() < 0.6f)
                    {
                        t.RequestItem = _random.NextBool() ? t.Wants1 : t.Wants2;
                        t.RequestCount = _random.NextInt(6, 16);
                        t.RequestReward = (int)(ItemCatalog.Value(t.RequestItem) * t.RequestCount * 1.6f) + 10;
                        t.RequestUntil = now + WorldTime.DayLength * 2;
                        ColonyLog.Post(em, $"{t.Name} pede {t.RequestCount} {ItemCatalog.Name(t.RequestItem).ToLowerInvariant()}.");
                    }
                    else if (t.RequestCount > 0 && now > t.RequestUntil)
                    {
                        t.RequestCount = 0;
                    }
                }
                if ((t.Trader == Entity.Null || !em.Exists(t.Trader)) && now >= t.NextTrader && t.Relation > -0.5f)
                {
                    t.Trader = SendTrader(e, t, now);
                    t.NextTrader = now + WorldTime.DayLength * _random.NextFloat(1.2f, 2f);
                }
                if (t.Trader != Entity.Null && em.Exists(t.Trader))
                {
                    TraderVisit visit = em.GetComponentData<TraderVisit>(t.Trader);
                    if (visit.Arrived && !visit.Leaving && now >= visit.LeaveAt)
                    {
                        visit.Leaving = true;
                        em.SetComponentData(t.Trader, visit);
                        em.SetComponentData(t.Trader, new VillagerTask());
                        ColonyLog.Post(em, $"O comerciante de {t.Name} foi embora.");
                    }
                }
                em.SetComponentData(e, t);
            }
            Immigration(colony, now);
        }

        void CreateTowns(double now)
        {
            EntityManager em = EntityManager;
            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int3 banner = SystemAPI.GetSingleton<ColonyBanner>().Cell;
            // Two towns on opposite sides of the colony, near the world's edges.
            // The banner is now wherever the player planted it. Towns are still abstract (no
            // voxels); when they get a place on the map, they may spawn anywhere at a minimum
            // distance from the player's banner instead of these fixed offsets.
            int2 dir = banner.x < size.x / 2 ? new int2(1, 0) : new int2(-1, 0);
            Make("Pedravale", "vila de mineiros nas montanhas", banner.xz + dir * size.x / 3 + new int2(0, size.y / 5),
                Item.Stone, Item.Pickaxe, Item.Bread, Item.Plank, now + WorldTime.DayLength * 0.25);
            Make("Ribeirão do Sol", "aldeia de lavradores à beira do rio", banner.xz - dir * size.x / 4 - new int2(0, size.y / 5),
                Item.Grain, Item.Flour, Item.Plank, Item.Table, now + WorldTime.DayLength * 0.9);
        }

        void Make(string name, string description, int2 location, Item p1, Item p2, Item w1, Item w2, double firstTrader)
        {
            EntityManager em = EntityManager;
            Entity e = em.CreateEntity(typeof(Town));
            em.SetName(e, name);
            var t = new Town
            {
                Location = location,
                Population = _random.NextInt(30, 70),
                Relation = 0.1f,
                Produces1 = p1, Produces2 = p2, Wants1 = w1, Wants2 = w2,
                NextTrader = firstTrader,
                NextDay = firstTrader,
            };
            t.Name.CopyFromTruncated(name);
            t.Description.CopyFromTruncated(description);
            em.SetComponentData(e, t);
        }

        /// <summary>A trader walks in from the side of the map facing its town.</summary>
        Entity SendTrader(Entity town, in Town t, double now)
        {
            EntityManager em = EntityManager;
            int3 banner = SystemAPI.GetSingleton<ColonyBanner>().Cell;
            VoxelReader reader = VoxelReader.Create(em);
            float2 dir = math.normalizesafe((float2)(t.Location - banner.xz), new float2(1, 0));
            int3 start = default;
            bool found = false;
            for (int r = 40; r >= 8 && !found; r -= 4)
            {
                var column = (int2)math.round(banner.xz + dir * r);
                found = Nav.TryStandNear(ref reader, column, banner.y, 14, out start);
            }
            if (!found) return Entity.Null;
            var random = new Random((uint)(now * 13) | 1);
            Entity trader = ColonySetup.SpawnVillager(em, ColonySetup.RandomName(ref random), start, Profession.Worker, random.NextUInt(), trader: true);
            em.AddComponentData(trader, new TraderVisit { Town = town, LeaveAt = now + WorldTime.DayLength * 0.45, Exit = start });
            em.SetComponentData(trader, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
            ColonyLog.Post(em, $"Um comerciante de {t.Name} está a caminho.");
            return trader;
        }

        void Immigration(Entity colony, double now)
        {
            EntityManager em = EntityManager;
            PendingImmigrant pending = em.GetComponentData<PendingImmigrant>(colony);
            if (pending.Active)
            {
                if (now > pending.Until) em.SetComponentData(colony, new PendingImmigrant());
                return;
            }
            if (_nextImmigrant == 0) _nextImmigrant = now + WorldTime.DayLength * 1.5;
            if (now < _nextImmigrant) return;
            _nextImmigrant = now + WorldTime.DayLength * 1.5;
            // A happy, well-fed village attracts people.
            float mood = 0f;
            int count = 0;
            using (NativeArray<Entity> villagers = _villagers.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity v in villagers)
                {
                    if (em.GetComponentData<Villager>(v).IsTrader) continue;
                    mood += em.GetComponentData<VillagerNeeds>(v).Mood;
                    count++;
                }
            }
            ColonyStock stock = em.GetComponentData<ColonyStock>(colony);
            int food = stock.Get(Item.Bread) + stock.Get(Item.Berries);
            if (count == 0 || mood / count < 0.55f || food < count * 2 || count >= 20) return;
            var p = new PendingImmigrant { Until = now + WorldTime.DayLength * 0.5, Active = true };
            p.Name.CopyFromTruncated(ColonySetup.RandomName(ref _random));
            em.SetComponentData(colony, p);
            ColonyLog.Post(em, $"{p.Name} gostaria de morar na vila.");
        }
    }
}
