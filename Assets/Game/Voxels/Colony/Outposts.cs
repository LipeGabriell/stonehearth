using System;
using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    // Stored on the cart, independent of village raids and their victory conditions.
    [System.Serializable]
    public struct RoadFight
    {
        public float Health, Heading;
        public double LastHit, StrikeUntil;
        // Two blocks off the cart whichever way it heads (its shaft reaches 1.2): nothing overlaps.
        public static float3 Position(int3 cell) => VillagerBody.Centre(cell) + new float3(0,0,2f);

        // Where a helper stands: beside the orc, within a blade's reach, clear of the cart.
        static readonly int3[] HelpSpots = { new int3(1,0,3), new int3(-1,0,3), new int3(0,0,3) };

        public static Entity SendHelp(EntityManager em, int3 cell)
        {
            var system = em.World.GetExistingSystemManaged<VillagerSystem>();
            if (system == null) return Entity.Null;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerTask), typeof(VillagerBody), typeof(VillagerNeeds));
            using var people = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float distance = float.MaxValue;
            foreach (var e in people)
            {
                if (!VillagerSystem.CanDirect(em, e)) continue;
                var v = em.GetComponentData<Villager>(e);
                if (!Professions.Fights(v.Profession) || v.Retired || em.GetComponentData<VillagerNeeds>(e).Health <= 0.2f) continue;
                if (em.GetComponentData<VillagerTask>(e).Kind is TaskKind.TendStall or TaskKind.Craft or TaskKind.Sleep or TaskKind.Eat or TaskKind.HelpUp) continue;
                float d = math.distancesq(em.GetComponentData<VillagerBody>(e).Position, Position(cell));
                if (d >= distance) continue;
                best = e;
                distance = d;
            }
            if (best == Entity.Null) return Entity.Null;
            VoxelReader reader = VoxelReader.Create(em);
            int3 stand = cell;
            bool found = false;
            foreach (int3 spot in HelpSpots)
            {
                for (int dy = 0; dy <= 2 && !found; dy++)
                {
                    int3 feet = cell + spot + new int3(0, dy == 2 ? -1 : dy, 0);
                    if (!Nav.IsStandable(ref reader, feet)) continue;
                    stand = feet;
                    found = true;
                }
                if (found) break;
            }
            return system.OrderMove(best, stand, true) ? best : Entity.Null;
        }

        public static bool Dangerous(EntityManager em, Entity colony, int3 cell)
        {
            if (!em.HasComponent<OrcCamp>(colony)) return false;
            var camp = em.GetComponentData<OrcCamp>(colony);
            return camp.Built && !camp.Cleared && math.distancesq((float2)cell.xz, camp.Location) <= 144 &&
                (!em.HasComponent<DefenseRules>(colony) || em.GetComponentData<DefenseRules>(colony).Difficulty != Difficulty.Peaceful);
        }

        // Range, armour and the weapon equipped matter. A wounded escort withdraws
        // instead of going down where the village's healers cannot reach them.
        public bool Repelled(EntityManager em, int3 cell, Entity escort, double now, ref double until)
        {
            float guard = 0;
            return Repelled(em,cell,escort,now,ref until,false,ref guard);
        }

        public bool Repelled(EntityManager em, int3 cell, Entity escort, double now, ref double until, bool visiting, ref float guard)
        {
            if (until == 0)
            {
                until = now + WorldTime.DayLength / 24;
                Health = Combat.AmbushHealth;
                LastHit = now;
                ColonyLog.Post(em, "Emboscada! Envie combatentes à carroça antes que o orc leve a carga.", MessageKind.Danger, cell);
                return false;
            }
            if (Health <= 0) Health = Combat.AmbushHealth;
            float dt = (float)math.clamp(math.min(now, until) - LastHit, 0.0, 1.0);
            LastHit = now;
            if (dt <= 0) return false;
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody), typeof(VillagerNeeds));
            using var people = q.ToEntityArray(Allocator.Temp);
            Entity target = Entity.Null;
            float nearest = Combat.MeleeReach;
            float3 at = Position(cell);
            float damage = 0;
            foreach (Entity e in people)
            {
                if ((e != escort && em.HasComponent<Away>(e)) || em.HasComponent<KnockedOut>(e) || em.HasComponent<Captive>(e) || em.HasComponent<Travelling>(e)) continue;
                var v = em.GetComponentData<Villager>(e);
                if (v.IsTrader || v.Retired || !Professions.Fights(v.Profession) || em.GetComponentData<VillagerNeeds>(e).Health <= 0.2f) continue;
                float3 delta = em.GetComponentData<VillagerBody>(e).Position - at;
                // The escort walks with the cart: at the orc as soon as it shows itself.
                float distance = e == escort ? math.min(math.length(delta), 1f) : math.length(delta);
                if (distance > Combat.Reach(v.Profession, v.IronSword)) continue;
                damage += Combat.Hit(Combat.Attack(v.Profession, v.IronSword), Combat.RaiderDefense(RaiderKind.Raider));
                if (distance > nearest) continue;
                nearest = distance;
                target = e;
                Heading = math.atan2(delta.x, delta.z);
            }
            if (visiting && guard > 0)
            {
                // The caravan guard holds the line for eight seconds. A lone guard cannot win.
                float duration = math.min(dt,guard * 8);
                guard = math.max(0,guard-duration/8);
                Health -= duration;
                target = Entity.Null;
                StrikeUntil = now + 0.25;
            }
            Health -= damage * dt;
            if (Health <= 0)
            {
                ColonyLog.Post(em, "O orc caiu. A carroça pode seguir viagem.", MessageKind.Trade, cell);
                return true;
            }
            if (target != Entity.Null)
            {
                var equipment = em.HasComponent<Equipment>(target) ? em.GetComponentData<Equipment>(target) : default;
                var v = em.GetComponentData<Villager>(target);
                var needs = em.GetComponentData<VillagerNeeds>(target);
                needs.Health = math.max(0.2f, needs.Health - dt * Combat.WoundRate(Combat.RaiderAttack(RaiderKind.Raider),
                    Combat.Defense(v.Profession, equipment), v.Stats.MaxHealth));
                em.SetComponentData(target, needs);
                StrikeUntil = now + 0.6;
            }
            return false;
        }
    }

    /// <summary>Where an outpost stands in its life (H2-1).</summary>
    public enum OutpostPhase : byte
    {
        /// <summary>The marker is planned; the founders load the cart at the village's gate.</summary>
        Loading,
        /// <summary>The founders and the cart are on their way; on arrival a founder raises the marker.</summary>
        Travelling,
        /// <summary>A settlement (BASE-3) of its own: people live and work there.</summary>
        Founded,
        /// <summary>Abandoned: the marker is down, the area is nobody's, what was built stays.</summary>
        Ruin,
        /// <summary>No founder left on the way: the planned marker is gone; only the cart is left, where it stopped.</summary>
        Lost,
        /// <summary>Taken by the orcs (H2-4): the marker is down, their pole stands there, the area
        /// is still live (its anchor stays) but nobody's; a garrison keeps it until it is retaken
        /// or emptied (then a ruin).</summary>
        Taken,
    }

    /// <summary>What the outpost's cart is doing (it goes alone until H2-2 gives it a driver).</summary>
    public enum CartLeg : byte { Parked, Loading, Going, Unloading }

    /// <summary>The end of the supply line the cart is at, or going to.</summary>
    public enum CartEnd : byte { Village, Post }

    /// <summary>
    /// An outpost (H2-1), from the planned marker on: the marker, the settlement it became
    /// (<see cref="Place"/>), its supply cart and the rules the player set for it.
    /// </summary>
    public struct Outpost : IComponentData
    {
        /// <summary>The marker's cell (where it stands, or will).</summary>
        public int3 Site;
        /// <summary>The cart's stop at the village, by the banner.</summary>
        public int3 Gate;
        public int3 CartCell;
        public double NextRoute, LastTravel;
        /// <summary>When the cart's current leg (loading, unloading) began: it waits at most OutpostRules.LoadWait.</summary>
        public double LegSince;
        /// <summary>Since when the road has been cut (0: it is not).</summary>
        public double BlockedSince;
        /// <summary>Since when no founder is on the way or at the marker (0: someone is).</summary>
        public double NoFounderSince;
        public float Progress;
        /// <summary>Seconds of work done raising the marker.</summary>
        public float Raise;
        public OutpostPhase Phase;
        public CartLeg Leg;
        /// <summary>Where the cart is (parked, loading, unloading) or where it is going.</summary>
        public CartEnd CartAt;
        /// <summary>For drawing: 0 standing, 1 going to the post, 2 going to the village.</summary>
        public byte Trip;
        /// <summary>The settlement (or, abandoned, the ruin) it became; Null before it is founded.</summary>
        public Entity Place;
        public FixedString64Bytes Name;
        /// <summary>Supply rule: food taken until the post has this much per resident.</summary>
        public int FoodPerResident;
        /// <summary>Departures from the village on day TripsDay (at most OutpostRules.MostTripsPerDay).</summary>
        public int TripsDay, TripsToday;
        public bool BringPickaxe, BringAxe;
        public bool RouteBlocked;
        /// <summary>The post has been told it ran out of food (until it has some again).</summary>
        public bool Hungry;
        /// <summary>The marker's spot was taken or flooded before the founders got there.</summary>
        public bool SiteBlocked;
        /// <summary>The cart carries the founding load: unloaded whole, however long it takes.</summary>
        public bool FoundingLoad;
        /// <summary>The cart's last trip is done (ruin, lost): it is no longer drawn or used.</summary>
        public bool CartRetired;
        /// <summary>A carroça da linha (H2-2): ocupada enquanto o posto dura; volta a ser livre quando ele acaba.</summary>
        public Entity Cart;
        /// <summary>Someone has lived there: once nobody does, it is abandoned.</summary>
        public bool Peopled;
        /// <summary>H3-1 (cities): off until then. Only TownRank reads it (SatelliteCount).</summary>
        public bool Satellite;
        public Entity Escort;
        public RoadFight Fight;
        public double AmbushUntil;
        public bool PassedPatrol;
        public int LostCargo;
    }

    /// <summary>What is in the outpost's cart, item by item.</summary>
    [InternalBufferCapacity(8)]
    public struct OutpostCargo : IBufferElementData
    {
        public Item Item;
        public int Count;
    }

    /// <summary>What is still to be put in the cart at the end it is loading at.</summary>
    [InternalBufferCapacity(8)]
    public struct OutpostManifest : IBufferElementData
    {
        public Item Item;
        public int Count;
    }

    /// <summary>The founding group, until the post is founded.</summary>
    [InternalBufferCapacity(6)]
    public struct OutpostFounder : IBufferElementData
    {
        public Entity Villager;
    }

    /// <summary>A villager on the road to (ToPost) or from the post by order or hunger: their home
    /// changes when they get there.</summary>
    [InternalBufferCapacity(2)]
    public struct OutpostTraveller : IBufferElementData
    {
        public Entity Villager;
        public bool ToPost;
    }

    /// <summary>Supply rules for one item: keep this many at the post; never bring it back.</summary>
    [InternalBufferCapacity(4)]
    public struct OutpostRule : IBufferElementData
    {
        public Item Item;
        public int Keep;
        public bool NoBring;
    }

    [InternalBufferCapacity(0)]
    [System.Serializable]
    public struct OutpostRoad : IBufferElementData
    {
        public int3 Cell;
        public bool Ferry;
    }

    /// <summary>The numbers of an outpost (H2-1).</summary>
    public static partial class OutpostRules
    {
        public const int MostPosts = StreamRules.MaxOutposts;
        /// <summary>Blocks (across) a marker keeps from the banner and from another marker.</summary>
        public const float MinDistance = 150f;
        public const int FewestFounders = 2, MostFounders = 6;
        public const int MostResidents = 6, FewestResidents = 1;
        public const int FoundingLogs = 12, FoundingFoodPerPerson = 5;
        /// <summary>The cart holds this many stacks ("pilhas")...</summary>
        public const int CartStacks = 24;
        /// <summary>...each up to a stockpile slot's worth of one item.</summary>
        public const int StackSize = Stockpile.SlotCapacity;
        /// <summary>Seconds of work to raise the marker.</summary>
        public const float RaiseSeconds = 10f;
        /// <summary>The post's first stockpile, beside the marker (blocks a side).</summary>
        public const int FirstPile = 3;
        public const int DefaultFoodPerResident = 5, MostFoodPerResident = 30;
        /// <summary>A pick or an axe goes when the post has fewer than this.</summary>
        public const int ToolsKept = 2;
        /// <summary>Stacks waiting at the post that send the cart off even with nothing to take.</summary>
        public const int BringBackStacks = 12;
        public const int MostTripsPerDay = 2;
        /// <summary>The cart waits this long to be loaded or unloaded, then goes with what it has (1 hour).</summary>
        public const double LoadWait = WorldTime.DayLength / 24.0;
        /// <summary>The village always keeps this much food.</summary>
        public const int VillageFoodReserve = 4;
        /// <summary>Hungrier than this, with nothing to eat at the post: the resident walks home.</summary>
        public const float LeaveHunger = 0.15f;
        /// <summary>"Passei fome no posto". PROVISIONAL value: the spec gives no number.</summary>
        public const sbyte StarvedAtPostMood = -10;
        public const float StarvedAtPostDays = 3f;
        /// <summary>A lookout on watch at the post sees orc bands on the road this near the marker (blocks).</summary>
        public const float LookoutReach = 60f;
        /// <summary>A planned marker with no founder on the way is given up after this.</summary>
        public const double NoFounderPatience = WorldTime.DayLength;
        /// <summary>A cut road (no way round): after this the cart heads back with its load.</summary>
        public const double BlockedPatience = WorldTime.DayLength;
        /// <summary>The cart's pace, blocks a second (as before; the founders keep to it).</summary>
        public const float CartSpeed = CartRules.NaturalSpeed; // H2-2: na verdade, o passo de cada trecho
        public const double RetryRoute = WorldTime.DayLength / 12.0;
        /// <summary>A founder this near the marker (blocks) is there.</summary>
        public const float ArriveReach = 12f;
        /// <summary>A taken or flooded marker may be moved this far (blocks).</summary>
        public const float MoveMarkerReach = 30f;
        /// <summary>The cart's stop at the village: this many blocks (at least, at most) from the banner.</summary>
        public const int GateNear = 3, GateFar = 6;

        public static readonly string[] Names =
        {
            "Pedra Alta", "Vau do Corvo", "Clareira Funda", "Toca do Urso", "Morro Ventoso", "Lapa Fria",
            "Campo Raso", "Bosque Velho", "Fonte Clara", "Penhasco Rubro", "Vale Quieto", "Rocha Torta",
        };

        /// <summary>The tools the supply rule carries (and that stay at the post).</summary>
        public static bool IsTool(Item item) => item is Item.Pickaxe or Item.IronPickaxe or Item.Axe or Item.IronAxe;
    }

    [Serializable]
    public sealed class OutpostSave
    {
        public GameSave.V3 site, gate, cartCell;
        public double nextRoute, lastTravel, legSince, blockedSince, noFounderSince;
        public float progress, raise;
        public int phase, leg, cartAt, trip;
        /// <summary>The settlement or ruin it became: index into the saved settlements (0: none).</summary>
        public int place;
        public string name;
        public int foodPerResident, tripsDay, tripsToday;
        public bool bringPickaxe, bringAxe, routeBlocked, hungry, siteBlocked, foundingLoad, cartRetired, satellite, peopled;
        public int escort, lostCargo;
        /// <summary>O número da carroça da linha (H2-2; 0: nenhuma).</summary>
        public int cart;
        public RoadFight fight;
        public double ambushUntil;
        public bool passedPatrol;
        public List<int> founders = new List<int>();
        public List<Traveller> travellers = new List<Traveller>();
        public List<GameSave.V3> road = new List<GameSave.V3>();
        public List<Goods> cargo = new List<Goods>();
        public List<Goods> manifest = new List<Goods>();
        public List<Rule> rules = new List<Rule>();

        [Serializable] public sealed class Goods { public int item, count; }
        [Serializable] public sealed class Traveller { public int villager; public bool toPost; }
        [Serializable] public sealed class Rule { public int item, keep; public bool noBring; }
    }

    /// <summary>
    /// Outposts (H2-1): founding one where the player plants its marker, sending and calling
    /// people, the supply rules, abandoning. The cart, arrivals, hunger and the lookout are
    /// <see cref="OutpostSystem"/>'s; loading and unloading the cart is the villagers' work.
    /// </summary>
    public static class Outposts
    {
        public static int2 Region(in Outpost post) => Regions.Of(post.Site.xz);

        public static bool CanCartStep(int3 from, int3 to) =>
            math.csum(math.abs(from.xz - to.xz)) == 1 && math.abs(from.y - to.y) <= 1;

        /// <summary>Satellite cities (H3-1) are off: nothing makes one in the game. Kept for TownRank
        /// (the Regional Centre needs two) and its tests.</summary>
        public static int SatelliteCount(EntityManager em)
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Outpost>());
            using var posts = q.ToComponentDataArray<Outpost>(Allocator.Temp);
            int n = 0;
            foreach (Outpost post in posts) if (post.Satellite && !post.RouteBlocked) n++;
            return n;
        }

        /// <summary>Every outpost entity (with its buffers), founded or not, ruins too.</summary>
        public static List<Entity> All(EntityManager em)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Outpost>(), ComponentType.ReadOnly<OutpostCargo>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(e);
            list.Sort((a, b) => a.Index.CompareTo(b.Index));
            return list;
        }

        /// <summary>Planned, on the way, founded or taken by the orcs (H2-4): what counts against the limit.</summary>
        public static bool Standing(in Outpost p) => p.Phase is OutpostPhase.Loading or OutpostPhase.Travelling or OutpostPhase.Founded or OutpostPhase.Taken;

        public static int StandingCount(EntityManager em)
        {
            int n = 0;
            foreach (Entity e in All(em)) if (Standing(em.GetComponentData<Outpost>(e))) n++;
            return n;
        }

        /// <summary>The outpost a settlement (or ruin) is, or Null.</summary>
        public static Entity OfPlace(EntityManager em, Entity place)
        {
            if (place == Entity.Null) return Entity.Null;
            foreach (Entity e in All(em)) if (em.GetComponentData<Outpost>(e).Place == place) return e;
            return Entity.Null;
        }

        /// <summary>What the player calls a settlement that is an outpost (or its ruin).</summary>
        public static string NameOf(EntityManager em, Entity place)
        {
            Entity post = OfPlace(em, place);
            if (post == Entity.Null) return "Posto";
            Outpost p = em.GetComponentData<Outpost>(post);
            string name = p.Name.ToString();
            if (string.IsNullOrEmpty(name)) name = "Posto";
            return p.Phase == OutpostPhase.Ruin ? "Ruína de " + name : p.Phase == OutpostPhase.Taken ? name + " (dos orcs)" : name;
        }

        public static string Name(EntityManager em, Entity post)
        {
            string name = em.GetComponentData<Outpost>(post).Name.ToString();
            return string.IsNullOrEmpty(name) ? "Posto" : name;
        }

        public static void Rename(EntityManager em, Entity post, string name)
        {
            if (!em.HasComponent<Outpost>(post) || string.IsNullOrWhiteSpace(name)) return;
            Outpost p = em.GetComponentData<Outpost>(post);
            p.Name = default;
            p.Name.CopyFromTruncated(name.Trim());
            em.SetComponentData(post, p);
        }

        static FixedString64Bytes NextName(EntityManager em)
        {
            var used = new HashSet<string>();
            foreach (Entity e in All(em)) used.Add(em.GetComponentData<Outpost>(e).Name.ToString());
            FixedString64Bytes name = default;
            foreach (string n in OutpostRules.Names)
                if (!used.Contains(n)) { name.CopyFromTruncated(n); return name; }
            name.CopyFromTruncated($"Posto {used.Count + 1}");
            return name;
        }

        /// <summary>A warning in the log that pauses the game when it arrives.</summary>
        public static void Pause(EntityManager em, string text, int3 at)
        {
            ColonyLog.Post(em, text, MessageKind.Danger, at);
            using var q = em.CreateEntityQuery(typeof(ColonyMessage));
            if (q.IsEmpty) return;
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(q.GetSingletonEntity());
            if (log.Length == 0) return;
            ColonyMessage msg = log[log.Length - 1];
            msg.PauseOnArrival = true;
            log[log.Length - 1] = msg;
        }

        // ------------------------------------------------------------------ founding

        /// <summary>
        /// Can the marker go here (the feet's cell)? Mapped region, far enough from the banner and
        /// from every other marker, firm dry ground, a cart road to the village. With route false
        /// the road is not looked for (it is the slow part). Why not, for the cursor.
        /// </summary>
        public static bool CanPlace(EntityManager em, int3 feet, out string why, bool route = true, Entity moving = default)
        {
            why = null;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyBanner>(colony)) { why = "finque o estandarte antes"; return false; }
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            if (moving == Entity.Null && StandingCount(em) >= OutpostRules.MostPosts) { why = $"já há {OutpostRules.MostPosts} postos"; return false; }
            if (!Journeys.Known(em, colony, Regions.Of(feet.xz))) { why = "região não mapeada"; return false; }
            if (math.distance((float2)feet.xz, banner.xz) < OutpostRules.MinDistance) { why = "perto demais da vila"; return false; }
            foreach (Entity e in All(em))
            {
                if (e == moving) continue;
                Outpost p = em.GetComponentData<Outpost>(e);
                if (Standing(p) && math.distance((float2)feet.xz, p.Site.xz) < OutpostRules.MinDistance) { why = "perto demais de outro posto"; return false; }
            }
            if (!Firm(em, feet)) { why = "chão alagado ou sem firmeza"; return false; }
            if (!route) return true;
            OutpostSystem system = em.World.GetExistingSystemManaged<OutpostSystem>();
            if (system == null || !system.CartRoute(Gate(em, feet), feet, null)) { why = "sem caminho para a carroça"; return false; }
            return true;
        }

        /// <summary>Firm, dry ground to stand the marker on.</summary>
        static bool Firm(EntityManager em, int3 feet)
        {
            VoxelReader reader = VoxelReader.Create(em);
            if (reader.IsLoaded(feet))
                return Nav.IsStandable(ref reader, feet) && reader.Water(feet) == 0 && reader.Water(feet - new int3(0, 1, 0)) == 0;
            OutpostSystem system = em.World.GetExistingSystemManaged<OutpostSystem>();
            return system != null && system.DryGround(feet);
        }

        /// <summary>The cart's stop at the village: dry ground a few blocks from the banner, on the side of the marker.</summary>
        public static int3 Gate(EntityManager em, int3 toward)
        {
            Entity colony = Colony.Ensure(em);
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            VoxelReader world = VoxelReader.Create(em);
            int3 gate = banner;
            int score = int.MaxValue;
            for (int z = -OutpostRules.GateFar; z <= OutpostRules.GateFar; z++)
            for (int x = -OutpostRules.GateFar; x <= OutpostRules.GateFar; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) < OutpostRules.GateNear) continue;
                int2 column = banner.xz + new int2(x, z);
                int distance = math.csum(math.abs(column - toward.xz));
                if (distance >= score || !Nav.TryStandNear(ref world, column, banner.y, 2, out int3 candidate)) continue;
                if (world.Water(candidate) != 0) continue;
                gate = candidate;
                score = distance;
            }
            return gate;
        }

        /// <summary>Can this villager be sent off (founding, moving to a post)?</summary>
        public static bool CanSend(EntityManager em, Entity v)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v) || !em.HasComponent<VillagerBody>(v)
                || em.HasComponent<Away>(v) || em.HasComponent<Captive>(v) || em.HasComponent<KnockedOut>(v) || em.HasComponent<Child>(v)
                || em.HasComponent<OnJourney>(v)) return false;
            Villager who = em.GetComponentData<Villager>(v);
            return !who.IsTrader && !who.Retired && who.Id > 0 && !Moving(em, v);
        }

        /// <summary>On an outpost's list of founders or travellers (already sent somewhere).</summary>
        public static bool Moving(EntityManager em, Entity v)
        {
            foreach (Entity e in All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                if (p.Phase is OutpostPhase.Loading or OutpostPhase.Travelling)
                    foreach (OutpostFounder f in em.GetBuffer<OutpostFounder>(e, true)) if (f.Villager == v) return true;
                foreach (OutpostTraveller t in em.GetBuffer<OutpostTraveller>(e, true)) if (t.Villager == v) return true;
            }
            return false;
        }

        /// <summary>Stacks a load takes in the cart.</summary>
        public static int Stacks(int count) => (count + OutpostRules.StackSize - 1) / OutpostRules.StackSize;

        public static int Stacks(IEnumerable<(Item Item, int Count)> load)
        {
            int n = 0;
            foreach (var (_, count) in load) n += Stacks(count);
            return n;
        }

        /// <summary>Why a founding load will not do (null when it will): logs and food enough, room in the cart, in the village's stock.</summary>
        public static string LoadBlocked(EntityManager em, int founders, IReadOnlyList<(Item Item, int Count)> cargo)
        {
            if (founders < OutpostRules.FewestFounders || founders > OutpostRules.MostFounders)
                return $"o grupo tem de {OutpostRules.FewestFounders} a {OutpostRules.MostFounders} moradores";
            var total = new Dictionary<Item, int>();
            foreach (var (item, count) in cargo)
            {
                if (count <= 0) continue;
                total.TryGetValue(item, out int n);
                total[item] = n + count;
            }
            int logs = total.TryGetValue(Item.Log, out int l) ? l : 0, food = 0;
            foreach (var pair in total) if (ItemCatalog.IsFood(pair.Key)) food += pair.Value;
            if (logs < OutpostRules.FoundingLogs) return $"faltam {OutpostRules.FoundingLogs - logs} toras na carga";
            int needFood = OutpostRules.FoundingFoodPerPerson * founders;
            if (food < needFood) return $"faltam {needFood - food} de comida na carga";
            int stacks = 0;
            foreach (var pair in total) stacks += Stacks(pair.Value);
            if (stacks > OutpostRules.CartStacks) return $"a carroça leva {OutpostRules.CartStacks} pilhas";
            ColonyStock stock = Settlements.Stock(em, Settlements.Village(em));
            foreach (var pair in total)
                if (stock.Get(pair.Key) < pair.Value) return $"a vila não tem {pair.Value} de {ItemCatalog.Name(pair.Key).ToLowerInvariant()}";
            return null;
        }

        /// <summary>
        /// Plant the marker (planned): the founders load the cart at the village's gate with this
        /// load, then go with it. False, and why, when something is missing.
        /// </summary>
        public static bool Plan(EntityManager em, int3 site, IReadOnlyList<Entity> founders, IReadOnlyList<(Item Item, int Count)> cargo,
            out Entity post, out string why)
        {
            post = Entity.Null;
            if (!CanPlace(em, site, out why)) return false;
            Entity village = Settlements.Village(em);
            foreach (Entity v in founders)
                if (!CanSend(em, v) || Settlements.HomeOf(em, v) != village) { why = "alguém do grupo não pode ir"; return false; }
            why = LoadBlocked(em, founders.Count, cargo);
            if (why != null) return false;
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            int3 gate = Gate(em, site);
            // H2-2: a linha ocupa uma carroça da vila enquanto durar.
            Entity cart = Carts.Free(em, gate);
            if (cart == Entity.Null) { why = "sem carroça livre"; return false; }
            post = em.CreateEntity(typeof(Outpost), typeof(OutpostCargo), typeof(OutpostManifest), typeof(OutpostFounder),
                typeof(OutpostTraveller), typeof(OutpostRule), typeof(OutpostRoad));
            em.SetName(post, "Outpost");
            em.SetComponentData(post, new Outpost
            {
                Site = site, Gate = gate, CartCell = gate, Phase = OutpostPhase.Loading, Leg = CartLeg.Loading, CartAt = CartEnd.Village,
                LegSince = now, Name = NextName(em), FoodPerResident = OutpostRules.DefaultFoodPerResident,
                BringPickaxe = true, BringAxe = true, FoundingLoad = true, Cart = cart,
            });
            TakeCart(em, post, cart, gate);
            DynamicBuffer<OutpostManifest> manifest = em.GetBuffer<OutpostManifest>(post);
            foreach (var (item, count) in cargo) if (count > 0) Add(manifest, item, count);
            DynamicBuffer<OutpostFounder> group = em.GetBuffer<OutpostFounder>(post);
            foreach (Entity v in founders) group.Add(new OutpostFounder { Villager = v });
            ColonyLog.Post(em, $"Marco de {Name(em, post)} planejado: o grupo carrega a carroça no portão.", MessageKind.Goal, site);
            return true;
        }

        static void Add(DynamicBuffer<OutpostManifest> list, Item item, int count)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Item != item) continue;
                OutpostManifest m = list[i];
                m.Count += count;
                list[i] = m;
                return;
            }
            list.Add(new OutpostManifest { Item = item, Count = count });
        }

        /// <summary>A founded post at once, these villagers its residents, the cart parked at the
        /// gate: only for tests (in the game a post is always founded by the walk and the marker).</summary>
        public static Entity FoundForTests(EntityManager em, int3 site, IReadOnlyList<Entity> residents)
        {
            Entity place = Settlements.Found(em, site);
            if (place == Entity.Null) return Entity.Null;
            int3 gate = Gate(em, site);
            Entity post = em.CreateEntity(typeof(Outpost), typeof(OutpostCargo), typeof(OutpostManifest), typeof(OutpostFounder),
                typeof(OutpostTraveller), typeof(OutpostRule), typeof(OutpostRoad));
            em.SetName(post, "Outpost");
            em.SetComponentData(post, new Outpost
            {
                Site = site, Gate = gate, CartCell = gate, Phase = OutpostPhase.Founded, Leg = CartLeg.Parked, CartAt = CartEnd.Village,
                Place = place, Name = NextName(em), FoodPerResident = OutpostRules.DefaultFoodPerResident, BringPickaxe = true, BringAxe = true,
            });
            Entity cart = Carts.Free(em, gate);
            if (cart == Entity.Null) cart = Carts.Make(em, gate);
            Outpost made = em.GetComponentData<Outpost>(post);
            made.Cart = cart;
            em.SetComponentData(post, made);
            TakeCart(em, post, cart, gate);
            if (residents != null) foreach (Entity v in residents) Settlements.SetHome(em, v, place);
            return post;
        }

        /// <summary>A carroça passa a ser da linha e vai para o portão (onde se carrega).</summary>
        static void TakeCart(EntityManager em, Entity post, Entity cart, int3 gate)
        {
            Carts.Claim(em, cart, post);
            Cart c = em.GetComponentData<Cart>(cart);
            c.Cell = gate;
            em.SetComponentData(cart, c);
        }

        /// <summary>A linha acabou: a carroça fica livre onde está (H2-2).</summary>
        public static void FreeCart(EntityManager em, Entity post)
        {
            if (!em.Exists(post) || !em.HasComponent<Outpost>(post)) return;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Cart == Entity.Null) return;
            if (em.Exists(p.Cart) && em.HasComponent<Cart>(p.Cart) && em.GetComponentData<Cart>(p.Cart).Owner == post) Carts.Release(em, p.Cart);
            p.Cart = Entity.Null;
            em.SetComponentData(post, p);
        }

        /// <summary>The marker's spot was taken or flooded: put it elsewhere, near (OutpostRules.MoveMarkerReach).</summary>
        public static bool MoveMarker(EntityManager em, Entity post, int3 feet, out string why)
        {
            why = null;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Travelling) { why = "o marco já foi erguido"; return false; }
            if (math.distance((float2)feet.xz, p.Site.xz) > OutpostRules.MoveMarkerReach) { why = $"a até {OutpostRules.MoveMarkerReach:0} blocos do marco"; return false; }
            if (!CanPlace(em, feet, out why, route: false, moving: post)) return false;
            p.Site = feet;
            p.SiteBlocked = false;
            p.Raise = 0f;
            em.SetComponentData(post, p);
            return true;
        }

        // ------------------------------------------------------------------ people

        /// <summary>Those who live at the post now (their home), without those already on their way out.</summary>
        public static List<Entity> Residents(EntityManager em, Entity post)
        {
            var list = new List<Entity>();
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded || p.Place == Entity.Null) return list;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<Home>());
            using var all = q.ToEntityArray(Allocator.Temp);
            DynamicBuffer<OutpostTraveller> travellers = em.GetBuffer<OutpostTraveller>(post, true);
            foreach (Entity v in all)
            {
                if (em.GetComponentData<Home>(v).Settlement != p.Place) continue;
                bool leaving = false;
                foreach (OutpostTraveller t in travellers) if (t.Villager == v && !t.ToPost) leaving = true;
                if (!leaving) list.Add(v);
            }
            list.Sort((a, b) => em.GetComponentData<Villager>(a).Id.CompareTo(em.GetComponentData<Villager>(b).Id));
            return list;
        }

        /// <summary>Residents plus those on their way in.</summary>
        public static int Headcount(EntityManager em, Entity post)
        {
            int n = Residents(em, post).Count;
            foreach (OutpostTraveller t in em.GetBuffer<OutpostTraveller>(post, true)) if (t.ToPost) n++;
            return n;
        }

        /// <summary>Why this villager cannot be sent to the post now (null: they can).</summary>
        public static string SendBlocked(EntityManager em, Entity post, Entity v)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Phase != OutpostPhase.Founded) return "o posto ainda não foi fundado";
            if (Headcount(em, post) >= OutpostRules.MostResidents) return $"o posto já tem {OutpostRules.MostResidents} moradores";
            if (!CanSend(em, v)) return "não pode viajar agora";
            if (Settlements.HomeOf(em, v) != Settlements.Village(em)) return "não mora na vila";
            if (!Marks.MayBeSentTo(em, v, p.Place)) return "passou fome lá e não volta";
            return null;
        }

        /// <summary>Mandar morador: the villager travels to the post; it becomes their home when they get there.</summary>
        public static bool Send(EntityManager em, Entity post, Entity v, out string why)
        {
            why = SendBlocked(em, post, v);
            if (why != null) return false;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (!Travel.Send(em, new List<Entity> { v }, p.Site, TravelFaction.Village, Name(em, post), TravelErrand.None, out _, out why)) return false;
            em.GetBuffer<OutpostTraveller>(post).Add(new OutpostTraveller { Villager = v, ToPost = true });
            return true;
        }

        /// <summary>Why this resident cannot be called back (null: they can).</summary>
        public static string RecallBlocked(EntityManager em, Entity post, Entity v)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            List<Entity> residents = Residents(em, post);
            if (!residents.Contains(v)) return "não mora no posto";
            if (residents.Count <= OutpostRules.FewestResidents) return "é o último morador: abandone o posto";
            if (p.Escort == v && p.Leg == CartLeg.Going) return "escoltando a carroça";
            if (em.HasComponent<OnJourney>(v) || em.HasComponent<Captive>(v) || em.HasComponent<KnockedOut>(v)) return "não pode viajar agora";
            return null;
        }

        /// <summary>Chamar de volta: the resident travels to the village; it is their home again when they get there.</summary>
        public static bool Recall(EntityManager em, Entity post, Entity v, out string why)
        {
            why = RecallBlocked(em, post, v);
            if (why != null) return false;
            return GoHome(em, post, v, out why);
        }

        /// <summary>A resident heads for the village (called back, hungry, the post abandoned).</summary>
        internal static bool GoHome(EntityManager em, Entity post, Entity v, out string why)
        {
            why = null;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<ColonyBanner>(colony)) { why = "sem estandarte"; return false; }
            int3 banner = em.GetComponentData<ColonyBanner>(colony).Cell;
            if (!Travel.Send(em, new List<Entity> { v }, banner, TravelFaction.Village, "a vila", TravelErrand.None, out _, out why)) return false;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.Escort == v)
            {
                p.Escort = Entity.Null;
                em.SetComponentData(post, p);
            }
            em.GetBuffer<OutpostTraveller>(post).Add(new OutpostTraveller { Villager = v, ToPost = false });
            return true;
        }

        public static bool CanEscort(EntityManager em, Entity post, Entity v)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v) || !Professions.Fights(em.GetComponentData<Villager>(v).Profession)
                || em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v)) return false;
            Outpost p = em.GetComponentData<Outpost>(post);
            return p.Phase == OutpostPhase.Founded && em.HasComponent<Home>(v) && em.GetComponentData<Home>(v).Settlement == p.Place;
        }

        public static bool SetEscort(EntityManager em, Entity post, Entity v)
        {
            if (!em.HasComponent<Outpost>(post)) return false;
            var p = em.GetComponentData<Outpost>(post);
            if (p.Leg == CartLeg.Going || (v != Entity.Null && !CanEscort(em, post, v))) return false;
            p.Escort = v;
            em.SetComponentData(post, p);
            return true;
        }

        /// <summary>
        /// Abandonar: the marker falls, the settlement and its anchor go (the area is nobody's),
        /// the residents walk home, the cart comes home with what it has. Before founding: the
        /// founders are called back and the plan is given up.
        /// </summary>
        public static void Abandon(EntityManager em, Entity post, bool hungry = false)
        {
            if (!em.Exists(post) || !em.HasComponent<Outpost>(post)) return;
            Outpost p = em.GetComponentData<Outpost>(post);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            if (p.Phase is OutpostPhase.Loading or OutpostPhase.Travelling)
            {
                foreach (OutpostFounder f in em.GetBuffer<OutpostFounder>(post, true))
                    if (Travel.InGroup(em, f.Villager, out Entity group, out _)) Travel.Recall(em, group);
                em.GetBuffer<OutpostFounder>(post).Clear();
                p.Phase = OutpostPhase.Lost;
                p.NoFounderSince = now;
                em.GetBuffer<OutpostManifest>(post).Clear();
                em.SetComponentData(post, p);
                CartHome(em, post);
                ColonyLog.Post(em, $"A fundação de {Name(em, post)} foi cancelada.", MessageKind.Villager, p.Site);
                return;
            }
            if (p.Phase != OutpostPhase.Founded) return;
            foreach (Entity v in Residents(em, post)) GoHome(em, post, v, out _);
            // The area becomes a ruin (no anchor) once those leaving are on the road (OutpostSystem):
            // until then its ground stays loaded for them to walk out on.
            p = em.GetComponentData<Outpost>(post);
            p.Phase = OutpostPhase.Ruin;
            p.Escort = Entity.Null;
            em.GetBuffer<OutpostManifest>(post).Clear();
            em.SetComponentData(post, p);
            CartHome(em, post);
            ColonyLog.Post(em, hungry ? $"{Name(em, post)} ficou sem moradores e foi abandonado. As construções ficam."
                                      : $"{Name(em, post)} foi abandonado. As construções ficam.", MessageKind.Danger, p.Site);
        }

        /// <summary>The cart heads home with what it has (abandoned, lost, called back), unless it is already on its way there.</summary>
        public static void CartHome(EntityManager em, Entity post)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            if (p.CartRetired) return;
            if (p.CartAt == CartEnd.Village && p.Leg != CartLeg.Going)
            {
                // At the village: unload what it has, then it is done.
                p.Leg = CartLeg.Unloading;
                p.FoundingLoad = false;
                em.GetBuffer<OutpostManifest>(post).Clear();
                em.SetComponentData(post, p);
                return;
            }
            if (p.Leg == CartLeg.Going && p.CartAt == CartEnd.Village) return;
            p.Leg = CartLeg.Going;
            p.CartAt = CartEnd.Village;
            p.Trip = 2;
            p.FoundingLoad = false;
            p.NextRoute = 0;
            em.GetBuffer<OutpostRoad>(post).Clear();
            em.GetBuffer<OutpostManifest>(post).Clear();
            em.SetComponentData(post, p);
        }

        // ------------------------------------------------------------------ supply rules

        public static void SetFoodPerResident(EntityManager em, Entity post, int food)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            p.FoodPerResident = math.clamp(food, 0, OutpostRules.MostFoodPerResident);
            em.SetComponentData(post, p);
        }

        public static void SetTool(EntityManager em, Entity post, Item tool, bool bring)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            if (tool == Item.Pickaxe) p.BringPickaxe = bring;
            if (tool == Item.Axe) p.BringAxe = bring;
            em.SetComponentData(post, p);
        }

        public static OutpostRule RuleFor(EntityManager em, Entity post, Item item)
        {
            foreach (OutpostRule r in em.GetBuffer<OutpostRule>(post, true)) if (r.Item == item) return r;
            return new OutpostRule { Item = item };
        }

        /// <summary>"Manter N no posto" and "não trazer" for an item (both off: the rule goes).</summary>
        public static void SetRule(EntityManager em, Entity post, Item item, int keep, bool noBring)
        {
            DynamicBuffer<OutpostRule> rules = em.GetBuffer<OutpostRule>(post);
            for (int i = rules.Length - 1; i >= 0; i--) if (rules[i].Item == item) rules.RemoveAt(i);
            if (keep > 0 || noBring) rules.Add(new OutpostRule { Item = item, Keep = math.max(0, keep), NoBring = noBring });
        }

        /// <summary>Is this item brought back to the village (not food, not a tool, not kept, not marked)?</summary>
        public static bool Brought(in OutpostRule rule) =>
            !ItemCatalog.IsFood(rule.Item) && !OutpostRules.IsTool(rule.Item) && !rule.NoBring;

        /// <summary>Days of food at the post: what the stock feeds ÷ residents ÷ what one eats a day.</summary>
        public static float FoodDays(EntityManager em, Entity post)
        {
            Outpost p = em.GetComponentData<Outpost>(post);
            int residents = Residents(em, post).Count;
            if (residents == 0 || p.Place == Entity.Null) return 0f;
            ColonyStock stock = Settlements.Stock(em, p.Place);
            float meals = 0f;
            foreach (Item food in ItemCatalog.Foods) meals += stock.Get(food) * ItemCatalog.FoodValue(food);
            return meals / residents / VillagerRules.FoodPerDay;
        }

        /// <summary>The cart's state in a few words, for the list.</summary>
        public static string CartStatus(in Outpost p)
        {
            if (p.CartRetired) return "sem carroça";
            if (p.AmbushUntil > 0) return "emboscada!";
            if (p.RouteBlocked) return "sem caminho";
            return (p.Leg, p.CartAt) switch
            {
                (CartLeg.Parked, CartEnd.Village) => "na vila",
                (CartLeg.Parked, _) => "no posto",
                (CartLeg.Loading, CartEnd.Village) => "carregando na vila",
                (CartLeg.Loading, _) => "carregando no posto",
                (CartLeg.Unloading, CartEnd.Village) => "descarregando na vila",
                (CartLeg.Unloading, _) => "descarregando no posto",
                (CartLeg.Going, CartEnd.Village) => "voltando à vila",
                _ => "a caminho do posto",
            };
        }

        // ------------------------------------------------------------------ save

        public static List<OutpostSave> Capture(EntityManager em, List<Entity> settlementOrder)
        {
            var result = new List<OutpostSave>();
            int Id(Entity v) => em.Exists(v) && em.HasComponent<Villager>(v) ? em.GetComponentData<Villager>(v).Id : 0;
            foreach (Entity e in All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(e);
                var dto = new OutpostSave
                {
                    site = new GameSave.V3(p.Site), gate = new GameSave.V3(p.Gate), cartCell = new GameSave.V3(p.CartCell),
                    nextRoute = p.NextRoute, lastTravel = p.LastTravel, legSince = p.LegSince, blockedSince = p.BlockedSince,
                    noFounderSince = p.NoFounderSince, progress = p.Progress, raise = p.Raise,
                    phase = (int)p.Phase, leg = (int)p.Leg, cartAt = (int)p.CartAt, trip = p.Trip,
                    place = p.Place == Entity.Null || settlementOrder == null ? 0 : math.max(0, settlementOrder.IndexOf(p.Place)),
                    name = p.Name.ToString(), foodPerResident = p.FoodPerResident, tripsDay = p.TripsDay, tripsToday = p.TripsToday,
                    bringPickaxe = p.BringPickaxe, bringAxe = p.BringAxe, routeBlocked = p.RouteBlocked, hungry = p.Hungry,
                    siteBlocked = p.SiteBlocked, foundingLoad = p.FoundingLoad, cartRetired = p.CartRetired, satellite = p.Satellite, peopled = p.Peopled,
                    escort = Id(p.Escort), lostCargo = p.LostCargo, fight = p.Fight, ambushUntil = p.AmbushUntil, passedPatrol = p.PassedPatrol,
                    cart = Carts.IdOf(em, p.Cart),
                };
                foreach (OutpostFounder f in em.GetBuffer<OutpostFounder>(e, true)) if (Id(f.Villager) > 0) dto.founders.Add(Id(f.Villager));
                foreach (OutpostTraveller t in em.GetBuffer<OutpostTraveller>(e, true))
                    if (Id(t.Villager) > 0) dto.travellers.Add(new OutpostSave.Traveller { villager = Id(t.Villager), toPost = t.ToPost });
                foreach (OutpostRoad step in em.GetBuffer<OutpostRoad>(e, true)) dto.road.Add(new GameSave.V3(step.Cell));
                foreach (OutpostCargo c in em.GetBuffer<OutpostCargo>(e, true)) dto.cargo.Add(new OutpostSave.Goods { item = (int)c.Item, count = c.Count });
                foreach (OutpostManifest m in em.GetBuffer<OutpostManifest>(e, true)) dto.manifest.Add(new OutpostSave.Goods { item = (int)m.Item, count = m.Count });
                foreach (OutpostRule r in em.GetBuffer<OutpostRule>(e, true)) dto.rules.Add(new OutpostSave.Rule { item = (int)r.Item, keep = r.Keep, noBring = r.NoBring });
                result.Add(dto);
            }
            return result;
        }

        /// <summary>The outposts back (after the villagers and the settlements: they refer to both).</summary>
        public static void Restore(EntityManager em, List<OutpostSave> saved, List<Entity> settlements)
        {
            using (var posts = em.CreateEntityQuery(typeof(Outpost))) em.DestroyEntity(posts);
            if (saved == null || saved.Count == 0) return;
            var byId = new Dictionary<int, Entity>();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>()))
            using (var people = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in people)
                {
                    int id = em.GetComponentData<Villager>(v).Id;
                    if (id > 0) byId[id] = v;
                }
            Entity Find(int id) => id > 0 && byId.TryGetValue(id, out Entity v) ? v : Entity.Null;
            foreach (OutpostSave dto in saved)
            {
                if (dto == null) continue;
                Entity e = em.CreateEntity(typeof(Outpost), typeof(OutpostCargo), typeof(OutpostManifest), typeof(OutpostFounder),
                    typeof(OutpostTraveller), typeof(OutpostRule), typeof(OutpostRoad));
                em.SetName(e, "Outpost");
                var p = new Outpost
                {
                    Site = dto.site.I, Gate = dto.gate.I, CartCell = dto.cartCell.I, NextRoute = dto.nextRoute, LastTravel = dto.lastTravel,
                    LegSince = dto.legSince, BlockedSince = dto.blockedSince, NoFounderSince = dto.noFounderSince,
                    Progress = dto.progress, Raise = dto.raise, Phase = (OutpostPhase)dto.phase, Leg = (CartLeg)dto.leg,
                    CartAt = (CartEnd)dto.cartAt, Trip = (byte)dto.trip,
                    Place = settlements != null && dto.place > 0 && dto.place < settlements.Count ? settlements[dto.place] : Entity.Null,
                    FoodPerResident = dto.foodPerResident, TripsDay = dto.tripsDay, TripsToday = dto.tripsToday,
                    BringPickaxe = dto.bringPickaxe, BringAxe = dto.bringAxe, RouteBlocked = dto.routeBlocked, Hungry = dto.hungry,
                    SiteBlocked = dto.siteBlocked, FoundingLoad = dto.foundingLoad, CartRetired = dto.cartRetired, Satellite = dto.satellite, Peopled = dto.peopled,
                    Escort = Find(dto.escort), LostCargo = dto.lostCargo, Fight = dto.fight, AmbushUntil = dto.ambushUntil, PassedPatrol = dto.passedPatrol,
                    Cart = Carts.ById(em, dto.cart),
                };
                p.Name.CopyFromTruncated(dto.name ?? "");
                em.SetComponentData(e, p);
                if (p.Cart != Entity.Null) Carts.Claim(em, p.Cart, e);
                foreach (int id in dto.founders) if (Find(id) != Entity.Null) em.GetBuffer<OutpostFounder>(e).Add(new OutpostFounder { Villager = Find(id) });
                foreach (OutpostSave.Traveller t in dto.travellers)
                    if (Find(t.villager) != Entity.Null) em.GetBuffer<OutpostTraveller>(e).Add(new OutpostTraveller { Villager = Find(t.villager), ToPost = t.toPost });
                foreach (GameSave.V3 step in dto.road) em.GetBuffer<OutpostRoad>(e).Add(new OutpostRoad { Cell = step.I });
                foreach (OutpostSave.Goods g in dto.cargo)
                    if (ItemCatalog.IsDefined((Item)g.item)) em.GetBuffer<OutpostCargo>(e).Add(new OutpostCargo { Item = (Item)g.item, Count = g.count });
                foreach (OutpostSave.Goods g in dto.manifest)
                    if (ItemCatalog.IsDefined((Item)g.item)) em.GetBuffer<OutpostManifest>(e).Add(new OutpostManifest { Item = (Item)g.item, Count = g.count });
                foreach (OutpostSave.Rule r in dto.rules)
                    if (ItemCatalog.IsDefined((Item)r.item)) em.GetBuffer<OutpostRule>(e).Add(new OutpostRule { Item = (Item)r.item, Keep = r.keep, NoBring = r.noBring });
            }
        }
    }
}
