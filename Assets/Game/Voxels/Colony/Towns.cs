using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Village
{
    [System.Serializable]
    public struct VisitingCart
    {
        public bool Active, Passed, Blocked;
        public float Progress, Guard;
        public double LastTravel, AmbushUntil;
        public int3 Cell;
        public RoadFight Fight;
    }

    public struct VisitingStep : IBufferElementData { public OutpostRoad Step; }

    /// <summary>
    /// A neighbouring town, with an abstract economy and buildings streamed into the terrain: it grows with its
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
        /// <summary>One bit per settled lot. A demolished house stays demolished.</summary>
        public int VillageLots;
        /// <summary>-1 hostile .. 1 close friends.</summary>
        public float Relation;
        public float Prosperity;
        public Item Produces1, Produces2;
        public Item Wants1, Wants2;
        public double NextTrader;
        public Entity Trader;
        public VisitingCart Visitor;
        /// <summary>A request the colony can fulfil for coins and goodwill.</summary>
        public Item RequestItem;
        public int RequestCount;
        public int RequestReward;
        public double RequestUntil;
        public double DeliveryAt;
        public bool OnRoad, RouteReady, RoadBlocked, PassedPatrol;
        public double AmbushUntil;
        public RoadFight Fight;
        public int3 CartCell;
        public float RoadProgress;
        public double LastTravel;
        /// <summary>When the cart first found no way on. Zero while it moves.</summary>
        public double BlockedSince;
        public double NextDay;
        /// <summary>A trade treaty: better prices and more traders, for one request answered a week.</summary>
        public bool Treaty;
        /// <summary>When the next answered request is due under the treaty.</summary>
        public double TreatyDue;
        /// <summary>Met: the village knows it (an expedition came near it). Until then it sends no
        /// trader and no request, and the village does not see it.</summary>
        public bool Known;
        /// <summary>BASE-4: of the plan's far ring: found later, bigger, with more houses.</summary>
        public bool Far;
    }

    /// <summary>
    /// A trader who works for a town and comes back, visit after visit: kept as data on the town,
    /// made a villager only while visiting. Deals with them build a friendship of their own; a
    /// good friend may one day ask to live in the village (once).
    /// </summary>
    [InternalBufferCapacity(2)]
    public struct TownTrader : IBufferElementData
    {
        public FixedString32Bytes Name;
        public uint Look;
        public Trait Trait;
        public int Visits;
        /// <summary>0..1, from the deals made with them.</summary>
        public float Friendship;
        /// <summary>Already asked to move to the village.</summary>
        public bool Asked;

        public const float AskFrom = 0.6f;
        public const int AskAfterVisits = 3;

        public static TownTrader Roll(ref Random random)
        {
            var t = new TownTrader { Look = random.NextUInt(), Trait = (Trait)random.NextInt(1, Traits.Count) };
            t.Name.CopyFromTruncated(ColonySetup.RandomName(ref random));
            return t;
        }

        /// <summary>A trader for a town that has none (a new town, or one from an older save).
        /// A second one joins after the first has come a few times.</summary>
        public static void Ensure(EntityManager em, Entity town)
        {
            if (!em.HasBuffer<TownTrader>(town)) em.AddBuffer<TownTrader>(town);
            DynamicBuffer<TownTrader> traders = em.GetBuffer<TownTrader>(town);
            if (traders.Length > 0) return;
            var random = new Random(math.max(1u, math.hash(em.GetComponentData<Town>(town).Location)));
            traders.Add(Roll(ref random));
        }

        public const int SecondJoinsAfter = 3;

        /// <summary>Who visits next: whoever has come the least.</summary>
        public static int Next(DynamicBuffer<TownTrader> traders)
        {
            int best = 0;
            for (int i = 1; i < traders.Length; i++) if (traders[i].Visits < traders[best].Visits) best = i;
            return best;
        }
    }

    /// <summary>On a visiting trader: where it came from and when it leaves.</summary>
    public struct TraderVisit : IComponentData
    {
        public Entity Town;
        /// <summary>Which of the town's traders it is (TownTrader index).</summary>
        public int Person;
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
        /// <summary>Their looks (which also set their attributes) and trait, rolled when they ask,
        /// so the card shows exactly who would arrive.</summary>
        public uint Look;
        public Trait Trait;
        /// <summary>A town's trader asking to move here: the town and which of its traders (-1 for none).</summary>
        public FixedString32Bytes FromTown;
        public int Person;
    }

    /// <summary>What a newcomer looks for before asking to live in the village (the rule
    /// TownSystem.Immigration uses), for the checklist in the town window.</summary>
    public struct ImmigrationCheck
    {
        public int People;
        public float Mood, MoodNeeded;
        public int Food, FoodNeeded;
        public const int MostPeople = 20;

        public bool MoodOk => People > 0 && Mood >= MoodNeeded;
        public bool FoodOk => Food >= FoodNeeded;
        public bool RoomOk => People < MostPeople;
        /// <summary>H1-4: nobody comes to a village whose banner is out of its place.</summary>
        public bool BannerOk;
        public bool All => MoodOk && FoodOk && RoomOk && BannerOk;

        public static ImmigrationCheck Of(EntityManager em)
        {
            var c = new ImmigrationCheck();
            float mood = 0f;
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerNeeds)))
            using (var villagers = q.ToComponentDataArray<Villager>(Allocator.Temp))
            using (var needs = q.ToComponentDataArray<VillagerNeeds>(Allocator.Temp))
                for (int i = 0; i < villagers.Length; i++)
                {
                    if (villagers[i].IsTrader) continue;
                    mood += needs[i].Mood;
                    c.People++;
                }
            c.Mood = c.People > 0 ? mood / c.People : 0f;
            c.MoodNeeded = Mayors.MayorId(em) != 0 ? Mayors.ImmigrationMoodWithMayor : Mayors.ImmigrationMood;
            c.Food = Colony.Stock(em).Food;
            c.FoodNeeded = c.People * 2;
            c.BannerOk = !Banners.Lost(em);
            return c;
        }
    }

    public static class Trade
    {
        static bool Makes(in Town t, Item item) => t.Produces1 == item || t.Produces2 == item;
        static bool Wants(in Town t, Item item) => t.Wants1 == item || t.Wants2 == item;

        /// <summary>Days between traders: about every 2.2 days when relations are bad, 0.9 when
        /// they are friends; a little jitter either way.</summary>
        public static float VisitInterval(in Town t) => math.lerp(2.2f, 0.9f, math.saturate((t.Relation + 1f) * 0.5f)) * (t.Treaty ? 0.75f : 1f);

        /// <summary>How the neighbours feel about the village, in words.</summary>
        public static string Mood(in Town t) => t.Relation < -0.2f ? "desconfiados" : t.Relation < 0.35f ? "cordiais" : "amigos";

        /// <summary>A request that ran out with no answer.</summary>
        public const float UnansweredRequest = 0.08f;

        /// <summary>Friendship from which a town will sign a trade treaty.</summary>
        public const float TreatyFrom = 0.6f;
        public const float TreatyWeek = 7f;

        public static bool CanSignTreaty(in Town t) => !t.Treaty && t.Relation >= TreatyFrom;

        /// <summary>Sign a trade treaty: prices 10% better each way and traders a quarter more often,
        /// for one of their requests answered each week.</summary>
        public static bool SignTreaty(EntityManager em, Entity town)
        {
            Town t = em.GetComponentData<Town>(town);
            if (!CanSignTreaty(t)) return false;
            t.Treaty = true;
            t.TreatyDue = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds + WorldTime.DayLength * TreatyWeek;
            em.SetComponentData(town, t);
            ColonyLog.Post(em, $"Tratado de comércio assinado com {t.Name}: preços melhores e mais visitas, um pedido atendido por semana.", MessageKind.Trade);
            return true;
        }

        /// <summary>A week with no request answered: the treaty lapses, said plainly, without ill will.</summary>
        public static bool CheckTreaty(EntityManager em, Entity town, double now)
        {
            Town t = em.GetComponentData<Town>(town);
            if (!t.Treaty || t.OnRoad || now <= t.TreatyDue) return false;
            t.Treaty = false;
            em.SetComponentData(town, t);
            ColonyLog.Post(em, $"O tratado com {t.Name} se desfez: uma semana sem pedido atendido. Sem ressentimentos; dá para assinar de novo.", MessageKind.Trade);
            return true;
        }

        static float TreatyBuy(in Town t) => t.Treaty ? 0.9f : 1f;
        static float TreatySell(in Town t) => (t.Treaty ? 1.1f : 1f) * (s_coast ? 1.05f : 1f);

        /// <summary>Coast folk sell a little dearer (set by the town system each frame).</summary>
        public static bool s_coast;

        /// <summary>Coins the colony pays the town for one item.</summary>
        public static int BuyPrice(in Town t, Item item)
        {
            float price = ItemCatalog.Value(item) * (Makes(t, item) ? 0.8f : 1.3f) * (1.1f - 0.2f * t.Relation) * TreatyBuy(t);
            return math.max(1, (int)math.round(price));
        }

        public static int BuyPrice(EntityManager em, in Town t, Item item) =>
            math.max(1, (int)math.round(MarketExchange.Price(em, item) * (Makes(t, item) ? 0.8f : 1.3f) * (1.1f - 0.2f * t.Relation) * TreatyBuy(t) * TownStances.BuyFactor(em)));

        /// <summary>Coins the town pays the colony for one item.</summary>
        public static int SellPrice(in Town t, Item item)
        {
            float price = ItemCatalog.Value(item) * (Wants(t, item) ? 1.3f : 0.55f) * (0.9f + 0.2f * t.Relation) * TreatySell(t);
            return math.max(1, (int)math.round(price));
        }

        public static int SellPrice(EntityManager em, in Town t, Item item) =>
            math.max(1, (int)math.round(MarketExchange.Price(em, item) * (Wants(t, item) ? 1.3f : 0.55f) * (0.9f + 0.2f * t.Relation) * TreatySell(t) * TownStances.SellFactor(em)));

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
            int cost = BuyPrice(em, t, item) * count;
            if (money.Coins < cost) return false;
            money.Coins -= cost;
            em.SetComponentData(colony, money);
            StockpileOps.Drop(em, item, count, em.GetComponentData<ColonyBanner>(colony).Cell);
            t.Relation = math.min(1f, t.Relation + 0.01f * count * TownStances.RelationGain(em));
            t.Prosperity += 0.02f * count;
            em.SetComponentData(town, t);
            Befriend(em, town, count);
            return true;
        }

        /// <summary>A deal makes the trader who is here a little more of a friend.</summary>
        static void Befriend(EntityManager em, Entity town, int count)
        {
            Town t = em.GetComponentData<Town>(town);
            if (t.Trader == Entity.Null || !em.Exists(t.Trader) || !em.HasComponent<TraderVisit>(t.Trader) || !em.HasBuffer<TownTrader>(town)) return;
            int who = em.GetComponentData<TraderVisit>(t.Trader).Person;
            DynamicBuffer<TownTrader> traders = em.GetBuffer<TownTrader>(town);
            if (who < 0 || who >= traders.Length) return;
            TownTrader trader = traders[who];
            trader.Friendship = math.min(1f, trader.Friendship + 0.02f * count);
            traders[who] = trader;
        }

        /// <summary>Sell to a present trader, straight from the stockpiles.</summary>
        public static bool Sell(EntityManager em, Entity town, Item item, int count)
        {
            if (!TraderPresent(em, town)) return false;
            if (Take(em, item, count) < count) return false;
            Town t = em.GetComponentData<Town>(town);
            Entity colony = Colony.Ensure(em);
            Treasury money = em.GetComponentData<Treasury>(colony);
            int coins = 0;
            for (int n = 0; n < count; n++)
            {
                // A fine piece sells for more (the best ones go first).
                float factor = Qualities.Applies(item) ? Qualities.ValueFactor(FineStock.TakeBest(FineStock.Of(em), item)) : 1f;
                coins += (int)System.MathF.Round(SellPrice(em, t, item) * factor);
            }
            money.Coins += coins;
            em.SetComponentData(colony, money);
            t.Relation = math.min(1f, t.Relation + 0.01f * count * TownStances.RelationGain(em));
            t.Prosperity += 0.02f * count;
            em.SetComponentData(town, t);
            Befriend(em, town, count);
            return true;
        }

        /// <summary>Reserve the cargo at departure. The town pays only on arrival.</summary>
        public static bool FulfilRequest(EntityManager em, Entity town)
        {
            Town t = em.GetComponentData<Town>(town);
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            if (!t.Known || t.RequestCount <= 0 || t.DeliveryAt > 0 || now > t.RequestUntil) return false;
            if (Take(em, t.RequestItem, t.RequestCount) < t.RequestCount) return false;
            int2 origin = em.GetComponentData<ColonyBanner>(colony).Cell.xz;
            float distance = math.distance((float2)origin, (float2)t.Location);
            double days = math.clamp(distance / 512f, 0.2f, 1.5f);
            t.DeliveryAt = now + days * WorldTime.DayLength;
            t.CartCell = em.GetComponentData<ColonyBanner>(colony).Cell;
            t.OnRoad = true;
            t.PassedPatrol = false;
            t.AmbushUntil = 0;
            t.Fight = default;
            t.RoadBlocked = false;
            t.BlockedSince = 0;
            t.RoadProgress = 0;
            t.LastTravel = now;
            if (!em.HasBuffer<OutpostRoad>(town)) em.AddBuffer<OutpostRoad>(town);
            var cached = em.GetBuffer<OutpostRoad>(town);
            if (cached.Length > 0 && !cached[0].Cell.xz.Equals(origin)) { cached.Clear(); t.RouteReady = false; }
            if (cached.Length > 0)
            {
                t.CartCell = cached[0].Cell;
                t.DeliveryAt = now + TradeTravel.Seconds(cached);
            }
            if (t.Treaty) t.TreatyDue = math.max(t.TreatyDue, t.DeliveryAt);
            em.SetComponentData(town, t);
            ColonyLog.Post(em, $"Caravana a caminho de {t.Name} com {ItemCatalog.CountName(t.RequestItem, t.RequestCount)}.", MessageKind.Trade);
            return true;
        }

        /// <summary>A cart waits this long for a way through before it turns back.</summary>
        public const double BlockedPatience = WorldTime.DayLength;

        /// <summary>The cart on a blocked road comes home: its cargo is set down at the banner and
        /// the request stays open while its deadline lasts. Nothing is paid.</summary>
        public static bool RecallCart(EntityManager em, Entity town, bool gaveUp = false)
        {
            Town t = em.GetComponentData<Town>(town);
            if (!t.OnRoad || !t.RoadBlocked || t.AmbushUntil > 0 || t.RequestCount <= 0) return false;
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            StockpileOps.Drop(em, t.RequestItem, t.RequestCount, em.GetComponentData<ColonyBanner>(colony).Cell);
            ColonyLog.Post(em, gaveUp
                ? $"A carroça para {t.Name} desistiu de esperar e voltou com {ItemCatalog.CountName(t.RequestItem, t.RequestCount)}."
                : $"A carroça para {t.Name} voltou com {ItemCatalog.CountName(t.RequestItem, t.RequestCount)}.", MessageKind.Trade);
            t.OnRoad = false;
            t.RoadBlocked = false;
            t.BlockedSince = 0;
            t.DeliveryAt = 0;
            t.RoadProgress = 0;
            t.PassedPatrol = false;
            if (now > t.RequestUntil) t.RequestCount = 0;
            em.SetComponentData(town, t);
            return true;
        }

        public static bool SettleDelivery(EntityManager em, Entity town, double now)
        {
            Town t = em.GetComponentData<Town>(town);
            if (t.OnRoad || t.DeliveryAt <= 0 || now < t.DeliveryAt || t.RequestCount <= 0) return false;
            t.DeliveryAt = 0;
            Entity colony = Colony.Ensure(em);
            Treasury money = em.GetComponentData<Treasury>(colony);
            money.Coins += t.RequestReward;
            em.SetComponentData(colony, money);
            t.Relation = math.min(1f, t.Relation + 0.15f * TownStances.RelationGain(em));
            t.Prosperity += 0.5f;
            ColonyLog.Post(em, $"Entrega concluída em {t.Name}. +{t.RequestReward} moedas.", MessageKind.Trade);
            t.RequestCount = 0;
            if (t.Treaty) t.TreatyDue = em.GetComponentData<WorldTime>(colony).Seconds + WorldTime.DayLength * TreatyWeek; // the week's request answered
            em.SetComponentData(town, t);
            return true;
        }

        /// <summary>Take items from the stock, all or nothing.</summary>
        public static bool TakeFromStock(EntityManager em, Item item, int count) => Take(em, item, count) >= count;

        /// <summary>Take items out of the village's stockpiles; returns how many (all or nothing).
        /// What nobody carries (a toll, a cost paid on the spot) comes from the village (BASE-3).</summary>
        static int Take(EntityManager em, Item item, int count)
        {
            using var query = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var all = query.ToEntityArray(Allocator.Temp);
            var piles = Settlements.PilesOf(em, all, Settlements.Village(em));
            int have = 0;
            foreach (Entity p in piles) have += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), item);
            if (have < count) return 0;
            int left = count;
            foreach (Entity p in piles)
                left -= StockpileOps.Withdraw(em.GetBuffer<StockpileSlot>(p), item, left);
            return count - left;
        }

        public static bool ArrivalRoute(EntityManager em, int3 banner, float2 direction, Entity visitor,
            out int3 start, out System.Collections.Generic.List<int3> path)
        {
            start = default;
            path = new System.Collections.Generic.List<int3>();
            using var world = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (world.IsEmpty) return false;
            var reader = VoxelReader.Create(em);
            var goals = new System.Collections.Generic.List<int3>();
            for (int radius = 2; radius <= 4 && goals.Count == 0; radius++)
            for (int x = -radius; x <= radius; x += radius)
            for (int z = -radius; z <= radius; z += radius)
                if ((x != 0 || z != 0) && Nav.TryStandNear(ref reader, banner.xz + new int2(x,z), banner.y, 4, out int3 home))
                    goals.Add(home);
            if (goals.Count == 0) return false;
            if (visitor != Entity.Null)
            {
                start = em.GetComponentData<VillagerBody>(visitor).Feet;
                return goals.Contains(start) || Nav.FindPath(ref reader, start, goals, path);
            }
            float2 dir = math.normalizesafe(direction, new float2(1,0));
            for (int i = 0; i < 8; i++)
            {
                float turn = (i % 2 == 0 ? -1 : 1) * ((i + 1) / 2) * math.PI / 4;
                math.sincos(turn, out float sin, out float cos);
                float2 d = new float2(dir.x * cos - dir.y * sin, dir.x * sin + dir.y * cos);
                for (int r = 40; r >= 8; r -= 4)
                {
                    int2 column = (int2)math.round(banner.xz + d * r);
                    if (!Nav.TryStandNear(ref reader, column, banner.y, 14, out start)) continue;
                    if (Nav.FindPath(ref reader, start, goals, path)) return true;
                    break;
                }
            }
            return false;
        }

        public static void WalkIn(EntityManager em, Entity v, System.Collections.Generic.List<int3> path)
        {
            var steps = em.GetBuffer<PathStep>(v);
            steps.Clear();
            foreach (int3 cell in path) steps.Add(new PathStep { Cell = cell });
            em.SetComponentData(v, new PathState { Active = steps.Length > 0 });
            em.SetComponentData(v, new VillagerTask { Kind = TaskKind.MoveOrder, IsArrival = true, Timer = 1f, Target = path.Count > 0 ? path[path.Count - 1] : em.GetComponentData<VillagerBody>(v).Feet });
            em.SetComponentData(v, new VillagerStatus { Text = "chegando à vila" });
        }

        public static bool AcceptImmigrant(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            PendingImmigrant p = em.GetComponentData<PendingImmigrant>(colony);
            if (!p.Active) return false;
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            // Older pending requests (from before looks were rolled up front) fall back to the old formula.
            uint look = p.Look != 0 ? p.Look : (uint)(p.Until * 7919);
            Trait trait = p.Look != 0 ? p.Trait : (Trait)(1 + (int)(p.Until * 31) % (Traits.Count - 1));
            var roll = new Random(math.max(1u, math.hash(new uint2(look, (uint)p.Until))));
            float2 direction = roll.NextFloat2Direction();
            Entity v = Entity.Null, origin = Entity.Null;
            if (p.FromTown.Length > 0)
            {
                using var q = em.CreateEntityQuery(typeof(Town));
                using var towns = q.ToEntityArray(Allocator.Temp);
                foreach (var e in towns)
                {
                    var town = em.GetComponentData<Town>(e);
                    if (town.Name != p.FromTown) continue;
                    direction = town.Location - banner.xz;
                    origin = e;
                    if (em.HasComponent<TraderVisit>(town.Trader) && em.GetComponentData<TraderVisit>(town.Trader).Person == p.Person
                        && em.GetComponentData<Villager>(town.Trader).Look == look) v = town.Trader;
                    break;
                }
            }
            if (!ArrivalRoute(em, banner, direction, v, out var start, out var path))
            {
                ColonyLog.Post(em, $"{p.Name} não encontrou entrada. Libere um caminho até o estandarte.", MessageKind.Villager, banner);
                return false;
            }
            if (v == Entity.Null) v = ColonySetup.SpawnVillager(em, p.Name.ToString(), start, Profession.Worker, look);
            else
            {
                var town = em.GetComponentData<Town>(origin);
                town.Trader = Entity.Null;
                em.SetComponentData(origin, town);
                em.RemoveComponent<TraderVisit>(v);
            }
            WalkIn(em, v, path);
            Villager newcomer = em.GetComponentData<Villager>(v);
            newcomer.IsTrader = false;
            newcomer.Trait = trait;
            em.SetComponentData(v, newcomer);
            if (!em.HasComponent<VillagerLife>(v)) em.AddComponentData(v, new VillagerLife());
            if (!em.HasBuffer<Bond>(v)) em.AddBuffer<Bond>(v);
            Lives.GiveSurname(em, v); // H3-4: a trader who moves in arrives without marks, with a surname
            ColonyLog.Post(em, $"{p.Name} está chegando à vila.", MessageKind.Villager, start, v);
            if (p.Person >= 0 && p.FromTown.Length > 0)
            {
                // A trader who moved here: their town finds someone else for the road.
                using var q = em.CreateEntityQuery(typeof(Town));
                using var towns = q.ToEntityArray(Allocator.Temp);
                foreach (Entity town in towns)
                {
                    if (em.GetComponentData<Town>(town).Name != p.FromTown || !em.HasBuffer<TownTrader>(town)) continue;
                    DynamicBuffer<TownTrader> traders = em.GetBuffer<TownTrader>(town);
                    if (p.Person < traders.Length)
                    {
                        var random = new Random(math.max(1u, look ^ 0xA5A5A5u));
                        traders[p.Person] = TownTrader.Roll(ref random);
                    }
                }
            }
            em.SetComponentData(colony, new PendingImmigrant { Person = -1 });
            return true;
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
        /// <summary>Tests: the towns are met from the start (in a game they are found by expeditions).</summary>
        public static bool MeetAtStart;

        EntityQuery _towns, _villagers;
        Random _random = new Random(77);
        double _nextImmigrant, _nextSurvey;

        protected override void OnCreate()
        {
            _towns = GetEntityQuery(typeof(Town));
            _caravans = GetEntityQuery(typeof(Town), typeof(OutpostRoad));
            _villagers = GetEntityQuery(typeof(Villager));
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<VoxelWorldConfig>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            Trade.s_coast = ColonyOrigin.Of(em) == ColonySetup.Origin.Coast;
            if (!em.HasComponent<PendingImmigrant>(colony)) em.AddComponent<PendingImmigrant>(colony);
            if (_towns.IsEmpty) CreateTowns(now);
            if (SystemAPI.HasSingleton<VoxelWorldState>() && SystemAPI.HasSingleton<BlockRegistry>())
            {
                var state = SystemAPI.GetSingletonEntity<VoxelWorldState>();
                if (!em.HasBuffer<TradeRoadEdit>(state)) em.AddBuffer<TradeRoadEdit>(state);
            }
            AdvanceCaravans(now);

            bool survey = now >= _nextSurvey && SystemAPI.HasSingleton<VoxelWorldState>();
            if (survey) _nextSurvey = now + 2;
            using NativeArray<Entity> towns = _towns.ToEntityArray(Allocator.Temp);
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                // Its houses stand there whether or not anyone from here has met it: the player
                // sees a neighbour's village by taking the camera to it.
                if (survey && TownLots.HasVacancy(t))
                {
                    Entity state = SystemAPI.GetSingletonEntity<VoxelWorldState>();
                    TownLots.Settle(em, state, SystemAPI.GetSingleton<VoxelWorldConfig>(), ref t);
                    em.SetComponentData(e, t);
                }
                if (!t.Known) continue; // nobody from here has found the way yet: no trade, no growth
                if (!t.OnRoad && t.DeliveryAt > 0 && Trade.SettleDelivery(em, e, now)) t = em.GetComponentData<Town>(e);
                if (Trade.CheckTreaty(em, e, now)) t = em.GetComponentData<Town>(e);
                if (now >= t.NextDay)
                {
                    t.NextDay = now + WorldTime.DayLength;
                    t.Population += t.Prosperity > 1f ? 2 : 1;
                    t.Prosperity = math.max(0f, t.Prosperity * 0.9f);
                    t.Relation = math.clamp(t.Relation + 0.01f * TownStances.RelationGain(em), -1f, 1f);
                    if (t.RequestCount <= 0 && _random.NextFloat() < 0.6f)
                    {
                        t.RequestItem = _random.NextBool() ? t.Wants1 : t.Wants2;
                        t.RequestCount = _random.NextInt(6, 16);
                        t.RequestReward = TownPaths.Reward(t.RequestItem, t.RequestCount, TownPaths.Has(em, TownPath.Commerce));
                        t.RequestUntil = now + WorldTime.DayLength * 2;
                        ColonyLog.Post(em, $"{t.Name} pede {t.RequestCount} {ItemCatalog.Name(t.RequestItem).ToLowerInvariant()}.", MessageKind.Trade);
                    }
                    else if (t.RequestCount > 0 && t.DeliveryAt <= 0 && now > t.RequestUntil)
                    {
                        // Left unanswered: they take it a little to heart.
                        t.RequestCount = 0;
                        t.Relation = math.clamp(t.Relation - Trade.UnansweredRequest * TownStances.UnansweredFactor(em), -1f, 1f);
                        ColonyLog.Post(em, $"{t.Name} ficou sem resposta ao pedido.", MessageKind.Trade);
                    }
                }
                if (t.Visitor.Active || ((t.Trader == Entity.Null || !em.Exists(t.Trader)) && now >= t.NextTrader && t.Relation > -0.5f))
                {
                    if (!t.Visitor.Active && t.RouteReady && em.HasBuffer<OutpostRoad>(e))
                    {
                        if (!em.HasBuffer<VisitingStep>(e)) em.AddBuffer<VisitingStep>(e);
                        var incoming = em.GetBuffer<VisitingStep>(e);
                        incoming.Clear();
                        var route = em.GetBuffer<OutpostRoad>(e);
                        for (int j=route.Length-1;j>=0;j--) incoming.Add(new VisitingStep { Step = route[j] });
                        t.Visitor = new VisitingCart { Active=true, Guard=1, Cell=incoming[0].Step.Cell, LastTravel=now };
                        ColonyLog.Post(em,$"Uma caravana saiu de {t.Name} com escolta.",MessageKind.Trade,t.Visitor.Cell);
                    }
                    if (t.Visitor.Active && !t.Visitor.Blocked && t.Visitor.AmbushUntil == 0 &&
                        math.cmax(math.abs(t.Visitor.Cell.xz - em.GetComponentData<ColonyBanner>(colony).Cell.xz)) <= 6)
                    {
                        var reader = VoxelReader.Create(em);
                        if (Nav.IsStandable(ref reader,t.Visitor.Cell))
                        {
                            t.Trader = SendTrader(e,t,now,t.Visitor.Cell);
                            t.Visitor = default;
                            em.GetBuffer<VisitingStep>(e).Clear();
                        }
                    }
                    if (t.Trader != Entity.Null && em.Exists(t.Trader))
                    {
                        float commerce = (TownPaths.Has(em, TownPath.Commerce) ? 0.7f : 1f)       // the path of Comércio
                        * (ColonyOrigin.Of(em) == ColonySetup.Origin.Coast ? 0.8f : 1f)        // coast folk
                        * TownStances.VisitFactor(em);                                          // the village's stance
                        t.NextTrader = now + WorldTime.DayLength * Trade.VisitInterval(t) * commerce * _random.NextFloat(0.85f, 1.15f);
                    }
                }
                if (t.Trader != Entity.Null && em.Exists(t.Trader))
                {
                    TraderVisit visit = em.GetComponentData<TraderVisit>(t.Trader);
                    if (visit.Arrived && !visit.Leaving && now >= visit.LeaveAt)
                    {
                        visit.Leaving = true;
                        em.SetComponentData(t.Trader, visit);
                        em.SetComponentData(t.Trader, new VillagerTask());
                        ColonyLog.Post(em, $"{em.GetComponentData<Villager>(t.Trader).Name} foi embora para {t.Name}.", MessageKind.Trade);
                        MaybeAskToMove(colony, e, t, visit.Person, now);
                    }
                }
                em.SetComponentData(e, t);
            }
            Immigration(colony, now);
            Travel(colony, now);
            Spending.Deliver(em);
        }

        double _nextTravellerDay;

        /// <summary>Once a day, maybe someone passes through (more often in a pretty village).</summary>
        void Travel(Entity colony, double now)
        {
            EntityManager em = EntityManager;
            if (_nextTravellerDay == 0) _nextTravellerDay = now + WorldTime.DayLength * 0.5;
            if (now < _nextTravellerDay) return;
            _nextTravellerDay = now + WorldTime.DayLength;
            using (var q = em.CreateEntityQuery(typeof(Traveller)))
                if (!q.IsEmpty) return; // one at a time
            if (Banners.Lost(em)) return; // H1-4: no traveller comes while the banner is out
            float chance = Travellers.ChancePerDay(Travellers.Beauty(em)) + (TownPaths.Has(em, TownPath.Commerce) ? 0.15f : 0f);
            if (_random.NextFloat() >= chance) return;
            SendTraveller(now);
        }

        /// <summary>A traveller walks in from a random side; with a travellers' bed free they stay
        /// the night, otherwise they leave at dusk.</summary>
        public Entity SendTraveller(double now)
        {
            EntityManager em = EntityManager;
            int3 banner = SystemAPI.GetSingleton<ColonyBanner>().Cell;
            VoxelReader reader = VoxelReader.Create(em);
            float angle = _random.NextFloat(0f, 2f * math.PI);
            float2 dir = new float2(math.cos(angle), math.sin(angle));
            int3 start = default;
            bool found = false;
            for (int r = 36; r >= 8 && !found; r -= 4)
                found = Nav.TryStandNear(ref reader, (int2)math.round(banner.xz + dir * r), banner.y, 14, out start);
            if (!found) return Entity.Null;
            var random = new Random(math.max(1u, (uint)(now * 17) | 1));
            Entity v = ColonySetup.SpawnVillager(em, ColonySetup.RandomName(ref random), start, Profession.Worker, random.NextUInt(), trader: true);
            Entity bed = Travellers.FreeBed(em);
            double leave = Travellers.LeaveAt(now, bed != Entity.Null);
            em.AddComponentData(v, new Traveller { LeaveAt = leave, Exit = start, Bed = bed });
            Balloons.Cue(em, v, BalloonCueKind.Arrived);
            em.SetComponentData(v, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
            ColonyLog.Post(em, $"Um viajante, {em.GetComponentData<Villager>(v).Name}, está passando pela vila.", MessageKind.Trade, start, v);
            return v;
        }

        public int RouteSearches { get; private set; }
        public double SearchMilliseconds { get; private set; }
        double _nextCaravanTick;
        EntityQuery _caravans;

        static bool Stop(in CartSurface surface, int2 at, int near, int radius, out int3 cell)
        {
            for (int r = 0; r <= radius; r++)
            for (int x = -r; x <= r; x++)
            for (int z = -r; z <= r; z++)
            {
                if (math.max(math.abs(x), math.abs(z)) != r) continue;
                int2 column = at + new int2(x,z);
                int y = surface.Height(column, near, near != CartSurface.Blocked);
                if (y == CartSurface.Blocked) continue;
                cell = new int3(column.x, y, column.y);
                return true;
            }
            cell = default;
            return false;
        }

        static void Visit(EntityManager em, Entity e, Entity colony, ref Town t, double now,
            in CartSurface surface, NativeHashSet<int2> changed)
        {
            ref var cart = ref t.Visitor;
            var road = em.GetBuffer<VisitingStep>(e).Reinterpret<OutpostRoad>();
            double elapsed = now - cart.LastTravel;
            cart.LastTravel = now;
            if (!cart.Passed && (cart.AmbushUntil > 0 || RoadFight.Dangerous(em,colony,cart.Cell)))
            {
                if (cart.Fight.Repelled(em,cart.Cell,Entity.Null,now,ref cart.AmbushUntil,true,ref cart.Guard))
                {
                    cart.Passed = true;
                    cart.AmbushUntil = 0;
                    t.Relation = math.min(1f,t.Relation + 0.03f);
                }
                else if (now >= cart.AmbushUntil)
                {
                    ColonyLog.Post(em,$"A caravana de {t.Name} perdeu a carga. A visita foi cancelada.",MessageKind.Danger,cart.Cell);
                    cart = default;
                    road.Clear();
                    t.NextTrader = now + WorldTime.DayLength;
                }
                return;
            }
            if (cart.Blocked && changed.IsEmpty) return;
            float next = TradeTravel.Advance(road,cart.Progress,elapsed);
            for (int j=(int)cart.Progress+1;j<=(int)math.ceil(next);j++)
            {
                if (Passable(surface,road,j)) continue;
                int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
                using var input = new NativeArray<CartRouteRequest>(1,Allocator.TempJob);
                var requests = input;
                using var paths = new NativeArray<int3>(CartRouteJob.MaxRoute,Allocator.TempJob);
                using var lengths = new NativeArray<int>(1,Allocator.TempJob);
                requests[0] = new CartRouteRequest { Start=cart.Cell, End=banner, Legs=true };
                new CartRouteJob { Surface=surface, Requests=requests, Paths=paths, Lengths=lengths }.Schedule(1,1).Complete();
                if (lengths[0]<2 || !paths[lengths[0]-1].Equals(banner))
                {
                    if (!cart.Blocked) ColonyLog.Post(em,$"A caravana de {t.Name} está sem passagem.",MessageKind.Trade,cart.Cell);
                    cart.Blocked=true;
                    return;
                }
                road.Clear();
                for (int k=0;k<lengths[0];k++) road.Add(new OutpostRoad { Cell=paths[k], Ferry=surface.Ferry(paths[k]) });
                cart.Progress=0;
                cart.Blocked=false;
                return;
            }
            cart.Blocked=false;
            cart.Progress=next;
            cart.Cell=road[(int)next].Cell;
        }

        void AdvanceCaravans(double now)
        {
            if (_caravans.IsEmpty || !SystemAPI.HasSingleton<BlockRegistry>() || !SystemAPI.HasSingleton<VoxelWorldState>()) return;
            var changes = SystemAPI.GetSingletonBuffer<TradeRoadEdit>();
            if (now < _nextCaravanTick && changes.Length == 0) return;
            _nextCaravanTick = now + 0.25;
            var em = EntityManager;
            var world = SystemAPI.GetSingleton<VoxelWorldState>();
            var surface = new CartSurface
            {
                Config = SystemAPI.GetSingleton<VoxelWorldConfig>(), Map = SystemAPI.GetSingleton<WorldMapData>().Map,
                Blocks = SystemAPI.GetSingleton<BlockRegistry>().Value, Edits = world.Deltas,
                Loaded = world.LoadedSubchunks, WaterKept = world.WaterKept,
                Cells = SystemAPI.GetBufferLookup<VoxelCell>(true), Water = SystemAPI.GetBufferLookup<WaterCell>(true)
            };
            Entity colony = SystemAPI.GetSingletonEntity<ColonyBanner>();
            using var towns = _caravans.ToEntityArray(Allocator.Temp);
            using var changed = new NativeHashSet<int2>(math.max(1,changes.Length), Allocator.Temp);
            foreach (var edit in changes) changed.Add(edit.Cell.xz);
            changes.Clear();
            using var requests = new NativeList<CartRouteRequest>(towns.Length, Allocator.TempJob);
            using var waiting = new NativeList<Entity>(towns.Length, Allocator.Temp);
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (t.Visitor.Active)
                {
                    Visit(em,e,colony,ref t,now,surface,changed);
                    em.SetComponentData(e,t);
                }
                var road = em.GetBuffer<OutpostRoad>(e);
                if (t.RoadBlocked && t.OnRoad && t.AmbushUntil <= 0 && t.BlockedSince > 0
                    && now - t.BlockedSince >= Trade.BlockedPatience && Trade.RecallCart(em, e, true))
                    continue;
                if (t.RoadBlocked)
                {
                    // A failed search has no complete road. Watch the corridor and its approaches.
                    int2 from = road.Length > 0 ? road[0].Cell.xz : t.CartCell.xz;
                    bool retry = false;
                    foreach (var cell in changed)
                        if (math.all(cell >= math.min(from,t.Location)-8) && math.all(cell <= math.max(from,t.Location)+8))
                        { retry = true; break; }
                    if (!retry) continue;
                }
                if (!changed.IsEmpty && road.Length > 0)
                {
                    if (!t.OnRoad && changed.Contains(road[0].Cell.xz) && !ClearStop(surface,road[0]))
                    {
                        road.Clear();
                        t.RouteReady = false;
                        em.SetComponentData(e,t);
                    }
                    for (int j = 1; j < road.Length; j++)
                    {
                        if (!changed.Contains(road[j].Cell.xz) && !changed.Contains(road[j-1].Cell.xz)) continue;
                        if (Passable(surface,road,j)) continue;
                        if (t.OnRoad && j <= (int)t.RoadProgress) continue;
                        road.ResizeUninitialized(j);
                        t.RouteReady = false;
                        em.SetComponentData(e,t);
                        break;
                    }
                }
                if (!t.OnRoad && road.Length > 0 && t.RouteReady) continue;
                if (!t.OnRoad && road.Length == 0) t.CartCell = em.GetComponentData<ColonyBanner>(colony).Cell;
                // A restored or just dispatched cart cannot spend a tick before time advances.
                if (t.OnRoad && now <= t.LastTravel && t.RouteReady) continue;
                if (t.OnRoad && !t.PassedPatrol && (t.AmbushUntil > 0 || RoadFight.Dangerous(em, colony, t.CartCell)))
                {
                    t.LastTravel = now;
                    if (t.Fight.Repelled(em, t.CartCell, Entity.Null, now, ref t.AmbushUntil))
                        t.PassedPatrol = true;
                    else if (now >= t.AmbushUntil)
                    {
                        t.PassedPatrol = true;
                        int kept = t.RequestCount / 2;
                        t.RequestReward = t.RequestReward * kept / t.RequestCount;
                        t.RequestCount = kept;
                        ColonyLog.Post(em, $"Caravana de {t.Name} saqueada. Restam {kept} unidades.", MessageKind.Danger, t.CartCell);
                        if (kept == 0)
                        {
                            t.OnRoad = false;
                            t.DeliveryAt = 0;
                            t.RoadProgress = 0;
                        }
                    }
                    if (t.PassedPatrol) t.AmbushUntil = 0;
                    em.SetComponentData(e, t);
                    continue;
                }
                t.AmbushUntil = 0;
                if (road.Length == 0 || !t.RouteReady)
                {
                    int3 origin = road.Length == 0 ? t.CartCell : road[road.Length-1].Cell;
                    if (Stop(surface, origin.xz, origin.y, 0, out var start)
                        && Stop(surface, t.Location, CartSurface.Blocked, 8, out var end))
                    {
                        waiting.Add(e);
                        requests.Add(new CartRouteRequest { Start = start, End = end, Legs = true });
                    }
                    else BlockRoad(em, e, now, t);
                    continue;
                }
                float advance = TradeTravel.Advance(road,t.RoadProgress,now-t.LastTravel);
                bool blocked = false;
                for (int j = (int)t.RoadProgress + 1; j <= (int)math.ceil(advance); j++)
                {
                    if (Passable(surface,road,j)) continue;
                    blocked = true;
                    break;
                }
                if (blocked)
                {
                    road.ResizeUninitialized((int)t.RoadProgress + 1);
                    t.RouteReady = false;
                    t.LastTravel = now;
                    em.SetComponentData(e,t);
                    continue;
                }
                t.CartCell = road[(int)advance].Cell;
                t.LastTravel = now;
                t.RoadProgress = advance;
                if (advance < road.Length - 1 && t.DeliveryAt <= now) t.DeliveryAt = now + 1;
                if (advance >= road.Length - 1)
                {
                    t.RoadProgress = 0;
                    t.OnRoad = false;
                    t.DeliveryAt = now;
                }
                em.SetComponentData(e, t);
            }
            if (waiting.Length == 0) return;
            using var paths = new NativeArray<int3>(waiting.Length * CartRouteJob.MaxRoute, Allocator.TempJob);
            using var lengths = new NativeArray<int>(waiting.Length, Allocator.TempJob);
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            RouteSearches += waiting.Length;
            new CartRouteJob { Surface = surface, Requests = requests.AsArray(), Paths = paths, Lengths = lengths }
                .Schedule(waiting.Length, 1).Complete();
            SearchMilliseconds += (System.Diagnostics.Stopwatch.GetTimestamp()-started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            for (int i = 0; i < waiting.Length; i++)
            {
                Entity e = waiting[i];
                Town t = em.GetComponentData<Town>(e);
                if (lengths[i] == 0) { BlockRoad(em, e, now, t); continue; }
                var road = em.GetBuffer<OutpostRoad>(e);
                for (int j = road.Length > 0 ? 1 : 0; j < lengths[i]; j++)
                {
                    int3 cell = paths[i * CartRouteJob.MaxRoute + j];
                    road.Add(new OutpostRoad { Cell = cell, Ferry = surface.Ferry(cell) });
                }
                t.RouteReady = road[road.Length-1].Cell.Equals(requests[i].End);
                t.RoadBlocked = false;
                t.BlockedSince = 0;
                if (t.OnRoad)
                {
                    t.RoadProgress = math.min(t.RoadProgress, road.Length-1);
                    t.CartCell = road[(int)t.RoadProgress].Cell;
                    t.LastTravel = now;
                    t.DeliveryAt = now + TradeTravel.Seconds(road,(int)t.RoadProgress);
                }
                em.SetComponentData(e, t);
            }
        }

        static bool ClearStop(in CartSurface surface, OutpostRoad stop) =>
            stop.Ferry ? surface.Ferry(stop.Cell) : surface.Standable(stop.Cell);

        static bool Passable(in CartSurface surface, DynamicBuffer<OutpostRoad> road, int j) =>
            ClearStop(surface,road[j]) &&
            surface.TradeStep(road[j-1].Cell,road[j].Cell);

        static void BlockRoad(EntityManager em, Entity e, double now, Town t)
        {
            if (t.OnRoad && !t.RoadBlocked) ColonyLog.Post(em, $"Caminho para {t.Name} bloqueado. A carroça aguarda passagem.", MessageKind.Trade, t.CartCell);
            if (t.OnRoad && t.BlockedSince == 0) t.BlockedSince = now;
            t.RoadBlocked = true;
            t.RouteReady = false;
            em.SetComponentData(e, t);
        }

        void CreateTowns(double now)
        {
            EntityManager em = EntityManager;
            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int3 banner = SystemAPI.GetSingleton<ColonyBanner>().Cell;
            using (var maps = em.CreateEntityQuery(typeof(WorldMapData)))
            {
                if (!maps.IsEmpty)
                {
                    TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                    if (ctx.Map.HasPlan)
                    {
                        // BASE-4: the plan's towns, near ring first, each made by the land round it.
                        var planned = TownKinds.Lay(ctx, config.Seed);
                        for (int k = 0; k < planned.Count; k++)
                        {
                            TownKinds.Planned town = planned[k];
                            TownKinds.Goods g = TownKinds.GoodsOf(town.Kind);
                            Make(town.Name, TownKinds.Description(town.Kind), town.Location, g.P1, g.P2, g.W1, g.W2,
                                now + WorldTime.DayLength * (0.25 + 0.65 * k), town.Far);
                        }
                        return;
                    }
                }
            }
            // A test world (no plan): as many towns as its width had, spread round the banner, at
            // least a third of the world away, inside the land.
            int count = WorldSizes.Towns(config);
            for (int k = 0; k < count && k < TownTemplates.Length; k++)
            {
                int2 at = TownSite(banner.xz, size, k, count, config.Seed);
                (string name, string description, Item p1, Item p2, Item w1, Item w2) t = TownTemplates[k];
                Make(t.name, t.description, at, t.p1, t.p2, t.w1, t.w2, now + WorldTime.DayLength * (0.25 + 0.65 * k), false);
            }
        }

        static readonly (string, string, Item, Item, Item, Item)[] TownTemplates =
        {
            ("Pedravale", "vila de mineiros nas montanhas", Item.Stone, Item.Pickaxe, Item.Bread, Item.Log),
            ("Ribeirão do Sol", "aldeia de lavradores à beira do rio", Item.Grain, Item.Flour, Item.Log, Item.Table),
            ("Bosque Alto", "vila de lenhadores entre os pinheiros", Item.Log, Item.Chair, Item.Stone, Item.Bread),
        };

        /// <summary>Where the k-th of the towns stands in a test world (no plan): round the banner,
        /// evenly apart with a little jitter, about two fifths of the world away, kept inside the land.</summary>
        public static int2 TownSite(int2 banner, int2 worldSize, int k, int count, ulong seed)
        {
            var random = Random.CreateFromIndex((uint)(seed ^ (seed >> 32)) + (uint)k * 7919u);
            float angle = (k + 0.5f) * 2f * math.PI / count + random.NextFloat(-0.4f, 0.4f) + (float)(seed % 628) * 0.01f;
            float distance = math.min(worldSize.x, worldSize.y) * random.NextFloat(0.36f, 0.45f);
            float2 at = banner + new float2(math.cos(angle), math.sin(angle)) * distance;
            return (int2)math.clamp(at, 16f, (float2)worldSize - 17f);
        }

        void Make(string name, string description, int2 location, Item p1, Item p2, Item w1, Item w2, double firstTrader, bool far)
        {
            EntityManager em = EntityManager;
            Entity e = em.CreateEntity(typeof(Town),typeof(OutpostRoad));
            em.SetName(e, name);
            var t = new Town
            {
                Location = location,
                Population = far ? _random.NextInt(TownKinds.FarPopulation.x, TownKinds.FarPopulation.y) : _random.NextInt(TownKinds.NearPopulation.x, TownKinds.NearPopulation.y),
                Far = far,
                Relation = 0.1f,
                Known = MeetAtStart,
                Produces1 = p1, Produces2 = p2, Wants1 = w1, Wants2 = w2,
                NextTrader = firstTrader,
                NextDay = firstTrader,
            };
            t.Name.CopyFromTruncated(name);
            t.Description.CopyFromTruncated(description);
            em.SetComponentData(e, t);
            TownTrader.Ensure(em, e);
        }

        /// <summary>A trader walks in from the side of the map facing its town.</summary>
        Entity SendTrader(Entity town, in Town t, double now, int3 start)
        {
            EntityManager em = EntityManager;
            // The town's own trader: the same name and face as last time.
            TownTrader.Ensure(em, town);
            DynamicBuffer<TownTrader> traders = em.GetBuffer<TownTrader>(town);
            if (traders.Length == 1 && traders[0].Visits >= TownTrader.SecondJoinsAfter)
            {
                var roll = new Random(math.max(1u, traders[0].Look * 31u + 7u));
                traders.Add(TownTrader.Roll(ref roll));
            }
            int who = TownTrader.Next(traders);
            TownTrader person = traders[who];
            person.Visits++;
            traders[who] = person;
            Entity trader = ColonySetup.SpawnVillager(em, person.Name.ToString(), start, Profession.Worker, person.Look, trader: true);
            Villager v = em.GetComponentData<Villager>(trader);
            v.Trait = person.Trait;
            em.SetComponentData(trader, v);
            em.AddComponentData(trader, new TraderVisit { Town = town, Person = who, LeaveAt = now + WorldTime.DayLength * 0.45, Exit = start });
            Balloons.Cue(em, trader, BalloonCueKind.Arrived);
            em.SetComponentData(trader, new VillagerNeeds { Food = 1f, Energy = 1f, Mood = 1f, Health = 1f });
            ColonyLog.Post(em, person.Visits > 1 ? $"{person.Name}, de {t.Name}, está voltando com mercadorias." : $"{person.Name}, comerciante de {t.Name}, está a caminho.", MessageKind.Trade);
            return trader;
        }

        /// <summary>A trader who has become a good friend asks, once, to live in the village.</summary>
        void MaybeAskToMove(Entity colony, Entity town, in Town t, int who, double now)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<TownTrader>(town)) return;
            DynamicBuffer<TownTrader> traders = em.GetBuffer<TownTrader>(town);
            if (who < 0 || who >= traders.Length) return;
            TownTrader person = traders[who];
            if (person.Asked || person.Friendship < TownTrader.AskFrom || person.Visits < TownTrader.AskAfterVisits) return;
            if (Banners.Lost(em)) return; // H1-4: not while the banner is out
            if (em.GetComponentData<PendingImmigrant>(colony).Active) return;
            person.Asked = true;
            traders[who] = person;
            em.SetComponentData(colony, new PendingImmigrant
            {
                Name = person.Name, Look = person.Look, Trait = person.Trait, Active = true, Until = now + WorldTime.DayLength,
                FromTown = t.Name, Person = who,
            });
            ColonyLog.Post(em, $"{person.Name}, o comerciante de {t.Name}, gostou tanto da vila que quer morar aqui!", MessageKind.Villager);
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
            if (count == 0 || !ImmigrationCheck.Of(em).All) return;
            var p = new PendingImmigrant
            {
                Until = now + WorldTime.DayLength * 0.5, Active = true,
                Look = _random.NextUInt(1, uint.MaxValue),
                Trait = (Trait)_random.NextInt(1, Traits.Count),
            };
            p.Name.CopyFromTruncated(ColonySetup.RandomName(ref _random));
            em.SetComponentData(colony, p);
            ColonyLog.Post(em, $"{p.Name} gostaria de morar na vila.", MessageKind.Villager);
        }
    }
}
