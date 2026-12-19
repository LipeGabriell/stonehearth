using System.Collections.Generic;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>How hard the world is (chosen on a new game). Peaceful: no raids at all.</summary>
    public enum Difficulty : byte { Normal, Peaceful, Challenging }

    /// <summary>What the fighters do: hold round the rally point, chase raiders, or fall back.</summary>
    public enum Stance : byte { Defensive, Aggressive, Retreat }

    /// <summary>The village's defence settings, on the colony.</summary>
    public struct DefenseRules : IComponentData
    {
        public Difficulty Difficulty;
        public Stance Stance;
        /// <summary>Where the fighters gather (the banner when unset).</summary>
        public int3 Rally;
        public bool HasRally;
        /// <summary>The village alert: everyone who does not fight goes under a roof.</summary>
        public bool Alert;
    }

    /// <summary>Where the camp's band is: none out, gathering at the totem, or out (on the road, in the village, coming home).</summary>
    public enum BandPhase : byte { None, Gathering, Out }

    /// <summary>
    /// The orc camp (H1-1), one per world, on the colony: a place with warriors, supply and alert
    /// (see <see cref="CampRules"/>). When the alert is high enough and there are warriors and
    /// supply for it, a band gathers at the totem and walks to the village; whoever comes back
    /// brings the loot and the captives home.
    /// </summary>
    public struct OrcCamp : IComponentData
    {
        public int2 Location;
        /// <summary>The totem's cell, once the camp stands on the ground.</summary>
        public int3 Center;
        /// <summary>Bands launched (the camp learns from them: Combat.Strength).</summary>
        public int Raids;
        public int Warriors;
        public float Supply, Alert;
        public bool ChiefAlive;
        /// <summary>The chief dead: when a warrior takes its place.</summary>
        public double ChiefBackAt;
        /// <summary>When the camp next looks at growing a warrior.</summary>
        public double GrowAt;
        public BandPhase Band;
        /// <summary>When the gathering band leaves.</summary>
        public double DepartAt;
        /// <summary>The band out has reached the village (its warning is over).</summary>
        public bool BandArrived;
        /// <summary>No way to the village was found: not before then.</summary>
        public double RetryAt;
        /// <summary>The last time a villager saw the camp, and how many warriors it had then.</summary>
        public double SeenAt;
        public int SeenWarriors;
        public bool Built;
        public bool RequestedLoad;
        public bool Cleared;
        /// <summary>The numbers were set (a camp made in a test without them stays as it was given).</summary>
        public bool Started;
    }

    /// <summary>Set on the colony when raiders overrun and capture the banner: game over.</summary>
    public struct ColonyDefeat : IComponentData
    {
        public double At;
    }

    /// <summary>An orc patrolling around its camp from day 1, giving visible presence in the world.</summary>
    public struct OrcPatrol : IComponentData
    {
        public int2 Home;
        public float Angle;
        /// <summary>It has a villager in sight (a sighting counts once, when it begins).</summary>
        public bool Seeing;
    }

    /// <summary>A band gathering or on its way: when it should reach the village, how many, and whether the chief comes.</summary>
    public struct RaidWarning : IComponentData
    {
        public double ArriveAt;
        public int Strength;
        public bool Chief;
    }

    /// <summary>The orcs: raiders steal and knock down whoever is in their way, climbers and
    /// diggers get through walls, the chief is tough, and the captor (sequestrador) carries a
    /// fallen villager off to the camp.</summary>
    public enum RaiderKind : byte { Raider, Climber, Digger, Chief, Captor }
    public enum RaiderState : byte { Approach, Flee, Gone }

    /// <summary>An orc raider: walks to a stockpile, takes what it can carry and runs for the edge.
    /// Knocked down by the guards, it drops what it took and runs.</summary>
    public struct Raider : IComponentData
    {
        public RaiderKind Kind;
        public RaiderState State;
        public float3 Position;
        public float Heading;
        public float Health, MaxHealth;
        public int3 Home;
        public Item Loot;
        public int LootCount;
        public double StunnedUntil;
        public float WorkTimer;
        public float Stride, CaptureSeconds;
        /// <summary>A shut door or gate in its way that it walks up to and forces.</summary>
        public int3 Gate;
        public bool HasGate;
        public float ForceTimer;
        public double SmashAt;
        public bool Moving;
        public double StrikeUntil;
        public int Next;
        public bool HasPath;
        public double RepathAt;
        /// <summary>A fallen villager it is going for (to finish off, or the captor to carry away).</summary>
        public Entity Prey;
        /// <summary>The villager the captor is carrying off.</summary>
        public Entity Carrying;
        /// <summary>Its steps lead to the prey (not to a pile or home).</summary>
        public bool Hunting;
        /// <summary>The fighter who struck it last (the deed is theirs when it falls).</summary>
        public Entity StruckBy;
        public double PreyRetryAt;

        public int3 Feet => (int3)math.floor(Position + new float3(0f, 0.01f, 0f));
    }

    [InternalBufferCapacity(0)]
    public struct RaiderStep : IBufferElementData
    {
        public int3 Cell;
    }

    /// <summary>Ladders a climber put up against a wall: taken down when the raid is over.</summary>
    [InternalBufferCapacity(0)]
    public struct RaidEdit : IBufferElementData
    {
        public int3 Voxel;
    }

    /// <summary>A villager who fell in a fight: lies there wounded. Treated in time (by the healer,
    /// or anyone with a bandage) they get up; untreated by DiesAt, they die. An orc standing over
    /// them with nobody defending them finishes them off.</summary>
    public struct KnockedOut : IComponentData
    {
        public double DiesAt;
        /// <summary>Seconds an orc has spent finishing them off.</summary>
        public float Finishing;
    }

    /// <summary>A villager carried off by a captor orc: while carried (Carrier set) they go where it
    /// goes; at the camp they wait to be ransomed or rescued, and are killed at KillAt.</summary>
    public struct Captive : IComponentData
    {
        public Entity Carrier;
        public double KillAt;
        public bool AtCamp;
        public bool Warned;
    }

    /// <summary>A placed piece raiders broke: unbuilt again until a villager mends it with a log,
    /// which nobody does while raiders are about.</summary>
    public struct Broken : IComponentData { }

    public static class Wreckage
    {
        public static bool Breakable(PartKind kind) =>
            kind is PartKind.Door or PartKind.Gate or PartKind.Bed or PartKind.Table or PartKind.SideTable or PartKind.Chair;

        public static bool Break(EntityManager em, Entity part)
        {
            if (!em.Exists(part) || !em.HasComponent<MechanicalPart>(part)) return false;
            if (!Breakable(em.GetComponentData<MechanicalPart>(part).Kind) || !MechanicsSystem.IsBuilt(em, part)) return false;
            var mend = new ObjectBuild { Built = false, Cost1 = Item.Log, Need1 = 1 };
            if (em.HasComponent<ObjectBuild>(part)) em.SetComponentData(part, mend);
            else em.AddComponentData(part, mend);
            if (!em.HasComponent<Broken>(part)) em.AddComponent<Broken>(part);
            return true;
        }

        /// <summary>Is mending held back? Nothing is mended while raiders are about.</summary>
        public static bool Waits(EntityManager em, Entity part) => em.HasComponent<Broken>(part) && Defense.RaidersAround(em);

        public static void Mended(EntityManager em, Entity part)
        {
            if (em.HasComponent<Broken>(part)) em.RemoveComponent<Broken>(part);
            SyncBarriers(em);
        }

        /// <summary>Doors and gates that stand whole bar the raiders' way; broken or unfinished ones do not.</summary>
        public static void SyncBarriers(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(MechanicsState));
            if (q.IsEmpty) return;
            MechanicsState state = q.GetSingleton<MechanicsState>();
            state.Barriers.Clear();
            using var parts = em.CreateEntityQuery(typeof(MechanicalPart));
            using var all = parts.ToEntityArray(Allocator.Temp);
            var cells = new NativeList<int3>(16, Allocator.Temp);
            foreach (Entity e in all)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (!PartCatalog.Bars(p.Kind) || !MechanicsSystem.IsBuilt(em, e)) continue;
                cells.Clear();
                PartCatalog.PassableCells(p.Kind, p.Anchor, p.Orientation, cells);
                foreach (int3 cell in cells) if (state.Passable.Contains(cell)) state.Barriers.Add(cell);
            }
            cells.Dispose();
        }
    }

    /// <summary>What a fighter wears (from the smith): each piece makes them harder to knock down.</summary>
    public struct Equipment : IComponentData
    {
        public bool Helmet;
        public bool Vest;
    }

    /// <summary>The numbers of the fights.</summary>
    public static class Combat
    {
        public const float MeleeReach = 1.7f;
        /// <summary>An orc with a guard (not an archer) this close stops to fight instead of walking on.</summary>
        public const float HoldReach = 2.6f;
        public const float BowReach = 7f;
        /// <summary>The sling reaches less far than the bow.</summary>
        public const float SlingReach = 5f;

        /// <summary>Fights from a distance (the bow, the sling) rather than in melee.</summary>
        public static bool Ranged(Profession p) => p == Profession.Archer || p == Profession.Slinger;
        /// <summary>The crossbow reaches further than the bow.</summary>
        public const float CrossbowReach = 9f;

        /// <summary>How far a fighter of this trade hits from.</summary>
        public static float Reach(Profession p, bool better) => better && p == Profession.Archer ? CrossbowReach : Reach(p);
        public static float Reach(Profession p) => p == Profession.Archer ? BowReach : p == Profession.Slinger ? SlingReach : MeleeReach;

        /// <summary>The siege engines: how far they reach (the catapult also not too near) and how hard they hit.</summary>
        public static float EngineReach(PartKind kind) => kind == PartKind.Catapult ? 16f : 12f;
        public static float EngineMinReach(PartKind kind) => kind == PartKind.Catapult ? 4f : 0f;
        public static float EngineAttack(PartKind kind) => kind == PartKind.Catapult ? 3.5f : 4f;
        /// <summary>How long someone who fell lasts untreated (half a day).</summary>
        public const float BleedOutDays = 0.5f;
        /// <summary>Seconds an orc needs over an undefended fallen villager to kill them.</summary>
        public const float FinishSeconds = 5f;
        /// <summary>A fighter this close counts as defending a fallen villager.</summary>
        public const float DefendRadius = 6f;
        /// <summary>How far an orc looks for an undefended fallen villager to finish off.</summary>
        public const float PreyRadius = 12f;
        public const float PickUpSeconds = 2f;
        /// <summary>Days the orcs keep a captive before killing them.</summary>
        public const float CaptiveDays = 1.5f;
        public const int RansomCoins = 90;
        public const float RaiderSpeed = 3.2f;
        /// <summary>Hours of warning before a raid (more with a lookout on watch, up to three times).</summary>
        public const float WarningHours = 6f;
        public const float BannerHoldSeconds = 12f;

        public static float Attack(Profession p, bool ironSword = false) => p switch
        {
            Profession.Guard => ironSword ? 4.5f : 3f,
            Profession.Archer => ironSword ? 2.5f : 2f,
            Profession.Knight => 2f,
            Profession.Slinger => 1.5f,
            _ => 0f,
        };

        /// <summary>How well someone stands blows: armour and the knight's shield on top of their trade.</summary>
        public static float Defense(Profession p, in Equipment gear) =>
            (p == Profession.Knight ? 3f : p == Profession.Guard ? 1.5f : 1f) + (gear.Helmet ? 1.5f : 0f) + (gear.Vest ? 0.75f : 0f);

        public static float RaiderAttack(RaiderKind k) => k == RaiderKind.Chief ? 3f : k == RaiderKind.Captor ? 1.5f : 2f;
        public static float RaiderDefense(RaiderKind k) => k == RaiderKind.Chief ? 2f : k == RaiderKind.Captor ? 1.5f : 1f;
        /// <summary>The orc that waylays a cart is a lone straggler: the road fight keeps its own measure.</summary>
        public const float AmbushHealth = 10f;
        public static float RaiderHealth(RaiderKind k) => k == RaiderKind.Chief ? 60f : k == RaiderKind.Captor ? 30f : 24f;

        /// <summary>Is there a clear line from a fighter's eyes to a raider's chest? Walls, ground and
        /// roofs in between block blows and shots alike.</summary>
        public static bool Sees(ref VoxelReader world, float3 fighter, float3 raider)
        {
            float3 from = fighter + new float3(0f, 2.2f, 0f), to = raider + new float3(0f, 1.5f, 0f);
            int steps = (int)math.ceil(math.distance(from, to) * 2f);
            for (int i = 1; i < steps; i++)
                if (world.IsSolid((int3)math.floor(math.lerp(from, to, i / (float)steps)))) return false;
            return true;
        }

        /// <summary>Damage a second from an attack on a defence.</summary>
        public static float Hit(float attack, float defense) => attack * 2f / (1f + defense);

        /// <summary>Health a villager loses a second to an orc's blows (health runs 0 to 1): a
        /// sturdy villager lasts longer. A guard stands a common orc for about a quarter minute,
        /// and beats it in a few seconds.</summary>
        public static float WoundRate(float attack, float defense, int stamina) => Hit(attack, defense) / (math.max(1, stamina) * WoundSpan);

        /// <summary>Stretches a villager's health over a fight: an average guard holds a common orc for
        /// some twenty seconds and takes eight to bring it down, so one guard is good for two orcs, not six.</summary>
        public const float WoundSpan = 1.2f;

        /// <summary>What each block of height over its target adds to a bow's or sling's reach, and the most it adds.</summary>
        public const float ReachPerBlockOfHeight = 0.5f, MostReachFromHeight = 4f;

        /// <summary>The camp learns from raids it has launched. Civilian growth does not raise danger.</summary>
        public static int Strength(int raids, Difficulty d)
        {
            int s = 1 + raids / 2;
            if (d == Difficulty.Challenging) s = (int)math.ceil(s * 1.5f);
            return math.clamp(s, 1, d == Difficulty.Challenging ? 9 : 6);
        }

        /// <summary>How long a digger takes to open a block: wood soon, stone slowly.</summary>
        public static float DigSeconds(ushort block) => block switch
        {
            BlockIds.Planks or BlockIds.DarkWood or BlockIds.Log or BlockIds.Scaffold => 12f,
            BlockIds.Dirt or BlockIds.Grass or BlockIds.Sand => 8f,
            _ => 36f,
        };

        /// <summary>How many times longer anyone but a digger takes to break through.</summary>
        public const float UnskilledDigging = 4f;
    }

    public static class Defense
    {
        public static bool FacesThreat(EntityManager em, Entity v)
        {
            var who = em.GetComponentData<Villager>(v);
            return Professions.Fights(who.Profession) || (!em.HasComponent<Child>(v) && who.Stats.Courage >= 50);
        }

        public static bool Guard(EntityManager em, Entity v, double now)
        {
            if (!em.HasComponent<VillagerBody>(v) || em.HasComponent<KnockedOut>(v) || !FacesThreat(em, v)) return false;
            var body = em.GetComponentData<VillagerBody>(v);
            if (body.ThreatUntil <= now || body.GuardUntil > now) return false;
            body.GuardUntil = now + 10;
            em.SetComponentData(v, body);
            return true;
        }

        public static float Exposure(EntityManager em, Entity v, double now) =>
            em.GetComponentData<VillagerBody>(v).GuardUntil > now ? 0.5f : 1f;

        public static void WarnVictim(EntityManager em, Entity v, float3 enemy, string attacker, double now)
        {
            var body = em.GetComponentData<VillagerBody>(v);
            if (now < body.ThreatUntil)
            {
                body.ThreatUntil = now + 15;
                em.SetComponentData(v, body);
                return;
            }
            body.ThreatUntil = now + 15;
            em.SetComponentData(v, body);
            bool fights = FacesThreat(em, v);
            var name = em.GetComponentData<Villager>(v).Name;
            ColonyLog.Attack(em, $"{name} está sob ataque de {attacker}! " + (fights ? "Vai reagir." : "Vai tentar fugir."), body.Feet, v);
            if (fights) return;
            var sim = em.World.GetExistingSystemManaged<VillagerSystem>();
            if (sim == null) return;
            var reader = VoxelReader.Create(em);
            float2 away = math.normalizesafe(body.Position.xz - enemy.xz, new float2(1, 0));
            for (int distance = 10; distance >= 3; distance -= 2)
                if (Nav.TryStandNear(ref reader, body.Feet.xz + (int2)math.round(away * distance), body.Feet.y, 2, out var goal))
                {
                    sim.OrderMove(v, goal);
                    return;
                }
        }

        public static DefenseRules Rules(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<DefenseRules>(colony) ? em.GetComponentData<DefenseRules>(colony) : default;
        }

        public static void SetRules(EntityManager em, DefenseRules rules)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<DefenseRules>(colony)) em.SetComponentData(colony, rules);
            else em.AddComponentData(colony, rules);
        }

        public static bool RaidersAround(EntityManager em)
        {
            // A group on the road (BASE-2), or fighting where it met another, is not a raid on the
            // village; nor are the orcs at their camp (H1-1).
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.Exclude<OrcPatrol>(), ComponentType.Exclude<OnJourney>(),
                ComponentType.Exclude<AtCamp>());
            return !q.IsEmpty;
        }

        /// <summary>An orc that is no raid on the village: a patrol, one on the road, one at the camp.</summary>
        public static bool AwayFromTheVillage(EntityManager em, Entity orc) =>
            em.HasComponent<OrcPatrol>(orc) || em.HasComponent<OnJourney>(orc) || em.HasComponent<AtCamp>(orc);

        public static int3 RallyPoint(EntityManager em)
        {
            DefenseRules r = Rules(em);
            if (r.HasRally) return r.Rally;
            using var q = em.CreateEntityQuery(typeof(ColonyBanner));
            return q.IsEmpty ? int3.zero : q.GetSingleton<ColonyBanner>().Cell;
        }

        /// <summary>The cozy way out: pay the orcs a toll in coins while the band gathers, and it
        /// breaks up and goes back to the tents (the camp grows calmer; no supply is spent).</summary>
        public const int TollCoins = 60;

        public static bool PayToll(EntityManager em, out string why)
        {
            why = null;
            Entity colony = Colony.Ensure(em);
            if (!em.HasComponent<RaidWarning>(colony)) { why = "não há ataque a caminho"; return false; }
            OrcCamp camp = em.HasComponent<OrcCamp>(colony) ? em.GetComponentData<OrcCamp>(colony) : default;
            if (camp.Band == BandPhase.Out) { why = "o bando já saiu do acampamento"; return false; }
            Treasury t = em.GetComponentData<Treasury>(colony);
            if (t.Coins < TollCoins) { why = $"faltam moedas ({TollCoins})"; return false; }
            t.Coins -= TollCoins;
            em.SetComponentData(colony, t);
            em.RemoveComponent<RaidWarning>(colony);
            if (em.HasComponent<OrcCamp>(colony))
            {
                using (var q = em.CreateEntityQuery(typeof(Warband), typeof(AtCamp)))
                    em.RemoveComponent<Warband>(q);
                camp.Band = BandPhase.None;
                OrcCamps.AddAlert(ref camp, -CampRules.AlertPerToll);
                em.SetComponentData(colony, camp);
            }
            ColonyLog.Post(em, $"Pagamos o pedágio dos orcs ({TollCoins} moedas): o bando se desfez e voltou às tendas.", MessageKind.Danger);
            return true;
        }

        /// <summary>A villager falls in a fight: wounded on the ground, to be treated before DiesAt.</summary>
        public static void KnockDown(EntityManager em, Entity v, double now)
        {
            if (em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v)) return;
            em.AddComponentData(v, new KnockedOut { DiesAt = now + Combat.BleedOutDays * WorldTime.DayLength });
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(0.05f, math.min(n.Health, 0.1f));
            em.SetComponentData(v, n);
            em.SetComponentData(v, new PathState());
            int hours = (int)math.round(Combat.BleedOutDays * 24f);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} caiu ferido(a)! Precisa ser tratado(a) pelo curandeiro (ou com ataduras) em até {hours} horas, ou morre.", MessageKind.Danger, null, v);
        }

        /// <summary>Can this villager treat a wounded one? The healer always; anyone else with a
        /// bandage in the stockpiles.</summary>
        public static bool CanTreat(EntityManager em, Entity helper) =>
            em.GetComponentData<Villager>(helper).Profession == Profession.Healer || InPiles(em, Item.Bandage) > 0;

        static int InPiles(EntityManager em, Item item)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles) n += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), item);
            return n;
        }

        /// <summary>Treat a fallen villager: they get up (a bandage is used unless the healer did it).
        /// False when the helper had nothing to treat them with.</summary>
        public static bool Treat(EntityManager em, Entity v, Entity helper)
        {
            if (!em.HasComponent<KnockedOut>(v)) return true;
            bool healer = helper != Entity.Null && em.Exists(helper) && em.GetComponentData<Villager>(helper).Profession == Profession.Healer;
            if (!healer && !Trade.TakeFromStock(em, Item.Bandage, 1)) return false;
            HelpUp(em, v);
            Lives.OnRaisedUp(em, v, helper); // H3-4: the scar, and a tie with who helped
            return true;
        }

        /// <summary>Up again, wounds dressed.</summary>
        public static void HelpUp(EntityManager em, Entity v)
        {
            if (!em.HasComponent<KnockedOut>(v)) return;
            em.RemoveComponent<KnockedOut>(v);
            if (em.HasComponent<WorkFirst>(v)) em.RemoveComponent<WorkFirst>(v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(n.Health, 0.35f);
            em.SetComponentData(v, n);
            VillagerBody b = em.GetComponentData<VillagerBody>(v);
            b.Sleeping = false;
            em.SetComponentData(v, b);
        }

        /// <summary>
        /// A villager dies: what they carried drops where they were, their bed and their place as
        /// mayor are free, a partner is widowed, things they had claimed are let go, and the whole
        /// village mourns for days. Then they are gone.
        /// </summary>
        public static void Die(EntityManager em, Entity v, string how)
        {
            if (!em.Exists(v) || !em.HasComponent<Villager>(v)) return;
            Villager me = em.GetComponentData<Villager>(v);
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            int3 at = em.GetComponentData<VillagerBody>(v).Feet;
            if (em.HasComponent<Carrying>(v))
            {
                ExtraLoad.Unload(em, v, at);
                Carrying c = em.GetComponentData<Carrying>(v);
                if (c.Count > 0) StockpileOps.Drop(em, c.Item, c.Count, at);
            }
            using (var q = em.CreateEntityQuery(typeof(BedOwner)))
            using (var beds = q.ToEntityArray(Allocator.Temp))
                foreach (Entity bed in beds)
                    if (em.GetComponentData<BedOwner>(bed).OwnerId == me.Id) em.SetComponentData(bed, new BedOwner());
            if (em.HasComponent<Family>(v))
            {
                Entity partner = ColonyLog.Find(em, em.GetComponentData<Family>(v).PartnerId);
                if (partner != Entity.Null && em.Exists(partner) && em.HasComponent<Family>(partner)) em.RemoveComponent<Family>(partner);
            }
            if (Mayors.MayorId(em) == me.Id) Mayors.Appoint(em, 0);
            Lives.OnDeath(em, v, how); // H3-4: the book, family mourning, friends
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var items = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in items)
                {
                    GroundItem g = em.GetComponentData<GroundItem>(e);
                    if (g.ReservedBy != v) continue;
                    g.ReservedBy = Entity.Null;
                    em.SetComponentData(e, g);
                }
            em.DestroyEntity(v);
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(Thought)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity other in all)
                    if (!em.GetComponentData<Villager>(other).IsTrader) Thoughts.Add(em, other, ThoughtKind.Mourning, now);
            ColonyLog.Post(em, $"{me.Name} morreu: {how}. A vila está de luto.", MessageKind.Danger, at);
        }

        /// <summary>The villagers held at the orc camp.</summary>
        public static List<Entity> Captives(EntityManager em)
        {
            var list = new List<Entity>();
            using var q = em.CreateEntityQuery(typeof(Captive));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all) if (em.GetComponentData<Captive>(v).AtCamp) list.Add(v);
            return list;
        }

        /// <summary>Pay the orcs for a captive: they come home, weak but alive.</summary>
        public static bool PayRansom(EntityManager em, Entity v, out string why)
        {
            why = null;
            if (!em.Exists(v) || !em.HasComponent<Captive>(v) || !em.GetComponentData<Captive>(v).AtCamp) { why = "não está com os orcs"; return false; }
            Entity colony = Colony.Ensure(em);
            Treasury t = em.GetComponentData<Treasury>(colony);
            if (t.Coins < Combat.RansomCoins) { why = $"faltam moedas ({Combat.RansomCoins})"; return false; }
            t.Coins -= Combat.RansomCoins;
            em.SetComponentData(colony, t);
            Release(em, v);
            Lives.OnCaptivesFreed(em, null, new[] { v }); // H3-4
            ColonyLog.Post(em, $"Pagamos o resgate ({Combat.RansomCoins} moedas): {em.GetComponentData<Villager>(v).Name} voltou para casa.", MessageKind.Villager, null, v);
            return true;
        }

        /// <summary>A captive back at the banner, weak.</summary>
        public static void Release(EntityManager em, Entity v)
        {
            if (em.HasComponent<Captive>(v)) em.RemoveComponent<Captive>(v);
            if (em.HasComponent<KnockedOut>(v)) em.RemoveComponent<KnockedOut>(v);
            int3 home = RallyPoint(em);
            VoxelReader reader = VoxelReader.Create(em);
            if (Nav.TryStandNear(ref reader, home.xz + new int2(1, 1), home.y, 6, out int3 feet)) home = feet;
            VillagerBody b = em.GetComponentData<VillagerBody>(v);
            b.Position = VillagerBody.Centre(home);
            b.Sleeping = false;
            em.SetComponentData(v, b);
            em.SetComponentData(v, new PathState());
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = math.max(n.Health, 0.3f);
            n.Food = math.max(n.Food, 0.3f);
            em.SetComponentData(v, n);
        }

        /// <summary>Send every fighter who can go to the camp to bring the captives back. They walk
        /// there as a group on the road (BASE-2); enough of them (against the camp's strength) and
        /// the captives come home with them, and the camp needs longer before it raids again.</summary>
        public static bool SendRescue(EntityManager em, out string why) => SendParty(em, false, out why);
        public static bool ClearCamp(EntityManager em, out string why) => SendParty(em, true, out why);
        public static int ClearanceStrength(EntityManager em) => CampStrength(em) + 3;

        /// <summary>Is there a camp standing to go to (known, not cleared)?</summary>
        public static bool CampStands(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            return em.HasComponent<OrcCamp>(colony) && !em.GetComponentData<OrcCamp>(colony).Cleared;
        }

        /// <summary>A rescue party or a party clearing the camp on the road (there or back).</summary>
        public static bool PartyOut(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(TravelGroup));
            using var groups = q.ToComponentDataArray<TravelGroup>(Allocator.Temp);
            foreach (TravelGroup t in groups) if (t.Faction == TravelFaction.Village && TravelRules.SettlesOnArrival(t.Errand)) return true;
            return false;
        }

        static bool SendParty(EntityManager em, bool clear, out string why)
        {
            why = null;
            Entity colony = Colony.Ensure(em);
            if (!clear && Captives(em).Count == 0) { why = "ninguém está com os orcs"; return false; }
            if (clear)
            {
                if (!em.HasComponent<OrcCamp>(colony) || !em.GetComponentData<OrcCamp>(colony).Built ||
                    em.GetComponentData<OrcCamp>(colony).Cleared)
                { why = "não há acampamento ativo"; return false; }
                if (RaidersAround(em) || em.HasComponent<RaidWarning>(colony))
                { why = "defenda a vila primeiro"; return false; }
            }
            if (!CampStands(em)) { why = "não se sabe onde fica o acampamento"; return false; }
            if (PartyOut(em)) { why = "já há um grupo a caminho"; return false; }
            var party = new List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                    if (Professions.Fights(em.GetComponentData<Villager>(v).Profession) && !em.HasComponent<KnockedOut>(v)
                        && !em.HasComponent<Away>(v) && !em.HasComponent<Captive>(v) && !em.HasComponent<OnJourney>(v)) party.Add(v);
            if (party.Count == 0) { why = "não há lutadores para mandar"; return false; }
            if (clear)
            {
                int strength = 0;
                foreach (Entity member in party) strength += Rescuer(em, member);
                if (strength < ClearanceStrength(em))
                { why = $"força insuficiente ({strength}/{ClearanceStrength(em)})"; return false; }
            }
            OrcCamp camp = em.GetComponentData<OrcCamp>(colony);
            int3 rally = RallyPoint(em);
            int3 to = new int3(camp.Location.x, rally.y, camp.Location.y);
            if (!Travel.Send(em, party, to, TravelFaction.Village, "o acampamento orc",
                    clear ? TravelErrand.ClearCamp : TravelErrand.Rescue, out _, out why))
                return false;
            ColonyLog.Post(em, $"{party.Count} {(party.Count == 1 ? "lutador partiu" : "lutadores partiram")} para o acampamento orc.", MessageKind.Danger);
            return true;
        }

        /// <summary>How strong the camp is against a rescue party (the size of its next raid).</summary>
        public static int CampStrength(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            int raids = em.HasComponent<OrcCamp>(colony) ? em.GetComponentData<OrcCamp>(colony).Raids : 0;
            return Combat.Strength(raids, Rules(em).Difficulty);
        }

        /// <summary>The rescue party has reached the camp (BASE-2: settled as it arrives, then home on
        /// the road). Enough of them for the camp, and every captive is freed and walks home with
        /// them (returned, to join the group); too few, and they turn back beaten and the captives stay.</summary>
        public static List<Entity> SettleAtCamp(EntityManager em, List<Entity> party, bool clear)
        {
            var freed = new List<Entity>();
            int power = 0;
            foreach (Entity e in party) if (em.HasComponent<Villager>(e)) power += Rescuer(em, e);
            int needed = clear ? ClearanceStrength(em) : CampStrength(em);
            List<Entity> captives = Captives(em);
            bool won = power >= needed;
            foreach (Entity e in party)
            {
                if (won || !em.HasComponent<VillagerNeeds>(e)) continue;
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(e);
                n.Health = math.min(n.Health, 0.3f);
                em.SetComponentData(e, n);
            }
            if (clear && won)
            {
                Entity home = Colony.Ensure(em);
                if (em.HasComponent<OrcCamp>(home))
                {
                    OrcCamp baseCamp = em.GetComponentData<OrcCamp>(home);
                    baseCamp.Cleared = true;
                    baseCamp.Band = BandPhase.None;
                    em.SetComponentData(home, baseCamp);
                }
                if (em.HasComponent<RaidWarning>(home)) em.RemoveComponent<RaidWarning>(home);
                using var patrol = em.CreateEntityQuery(typeof(OrcPatrol), typeof(Raider));
                em.DestroyEntity(patrol);
                using var residents = em.CreateEntityQuery(typeof(AtCamp), typeof(Raider));
                em.DestroyEntity(residents);
                ColonyLog.Post(em, "Os orcs abandonaram o acampamento. As rotas próximas estão livres.", MessageKind.Goal);
            }
            if (captives.Count == 0)
            {
                if (clear && !won) ColonyLog.Post(em, "O grupo volta ferido. O acampamento ainda está ocupado.", MessageKind.Danger);
                return freed;
            }
            if (won)
            {
                foreach (Entity c in captives)
                {
                    // Freed at the camp, weak: home on the road with the party.
                    if (em.HasComponent<Captive>(c)) em.RemoveComponent<Captive>(c);
                    if (em.HasComponent<KnockedOut>(c)) em.RemoveComponent<KnockedOut>(c);
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(c);
                    n.Health = math.max(n.Health, 0.3f);
                    n.Food = math.max(n.Food, 0.3f);
                    em.SetComponentData(c, n);
                    VillagerBody b = em.GetComponentData<VillagerBody>(c);
                    b.Sleeping = false;
                    em.SetComponentData(c, b);
                    em.SetComponentData(c, new PathState());
                    freed.Add(c);
                }
                double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                foreach (Entity rescuer in party)
                {
                    Deeds.Add(em, rescuer, DeedKind.Rescued);
                    Thoughts.Add(em, rescuer, ThoughtKind.BroughtCaptivesHome, now);
                }
                Lives.OnCaptivesFreed(em, party, captives); // H3-4
                Milestones.MarkRescue(em);
                TownStances.OnVictory(em);
                ColonyLog.Post(em, $"{captives.Count} {(captives.Count == 1 ? "morador foi solto e volta" : "moradores foram soltos e voltam")} com o grupo.", MessageKind.Goal);
            }
            else ColonyLog.Post(em, $"O resgate falhou: o acampamento era forte demais ({power} contra {needed}). Pague o resgate ou mande mais lutadores.", MessageKind.Danger);
            return freed;
        }

        /// <summary>What a rescuer counts for: two for a knight or a guard, one for an archer, more with armour.</summary>
        static int Rescuer(EntityManager em, Entity v)
        {
            Profession p = em.GetComponentData<Villager>(v).Profession;
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            return (Combat.Ranged(p) ? 1 : 2) + (gear.Helmet ? 1 : 0) + (gear.Vest ? 1 : 0);
        }
    }

    /// <summary>
    /// The orc camp and its raids: scheduled, announced, walked in from the wild; raiders steal and
    /// run, fight the guards who stop them, climb or dig through walls when there is no way in.
    /// Orcs who fall run off; villagers who fall are wounded (see KnockedOut), a captor carries
    /// one away (see Captive), and an orc over someone nobody defends finishes them.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class RaidSystem : SystemBase
    {
        Random _random = new Random(6151);
        readonly List<int3> _goals = new List<int3>();
        readonly List<int3> _path = new List<int3>();
        readonly List<(Entity entity, int3 from, int3 to)> _patrolRoutes = new();

        protected override void OnCreate()
        {
            RequireForUpdate<ColonyBanner>();
            RequireForUpdate<WorldTime>();
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            double now = time.Seconds;
            DefenseRules rules = Defense.Rules(em);
            int3 banner = SystemAPI.GetSingleton<ColonyBanner>().Cell;
            if (em.HasComponent<ColonyDefeat>(colony)) return;

            if (rules.Difficulty != Difficulty.Peaceful &&
                (!em.HasComponent<OrcCamp>(colony) || !em.GetComponentData<OrcCamp>(colony).Cleared))
            {
                FoundCamp(colony, banner, now);
                MaintainCampAndPatrols(colony, banner);
                // The camp's numbers run by the calendar's days.
                CampLife(colony, banner, rules, dt * em.GetComponentData<ColonyClock>(colony).EffectiveCalendarRate, now);
            }
            _patrolRoutes.Clear();
            UpdateRaiders(colony, banner, dt, now);
            if (_patrolRoutes.Count > 0 && !em.HasComponent<ColonyDefeat>(colony)) RoutePatrols();
            CarryCaptives();
            RecoverKnockedOut(now);
            UpdateCaptives(now);
        }

        // ------------------------------------------------------------------ the camp and its band

        readonly List<int3> _route = new List<int3>();
        readonly List<Entity> _members = new List<Entity>();
        double _nextLook;

        /// <summary>The camp is put down once, somewhere round the banner (at most 74 blocks away), on dry land.</summary>
        void FoundCamp(Entity colony, int3 banner, double now)
        {
            EntityManager em = EntityManager;
            if (em.HasComponent<OrcCamp>(colony)) return;
            var cfg = SystemAPI.GetSingleton<VoxelWorldConfig>();
            int2 size = cfg.WorldSizeInColumns * cfg.SubchunkSize.xz;
            var terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            float angle = _random.NextFloat(0f, 6.283f);
            int radius = math.min(74, math.cmin(size) / 3);
            for (int i = 0; i < 24; i++, angle += 2.4f)
            {
                var at = banner.xz + (int2)math.round(new float2(math.cos(angle), math.sin(angle)) * radius);
                if (math.any(at < 5) || math.any(at >= size - 5)) continue;
                if (TerrainGenerator.Column(at.x, at.y, terrain).HasWater) continue;
                em.AddComponentData(colony, OrcCamps.Founded(at, now));
                return;
            }
        }

        /// <summary>
        /// The camp's numbers run on (the alert a little every day, a warriors every two days when
        /// there is supply for it, a new chief six days after the last fell, works near it noticed,
        /// villagers who see it); and its band: gathering when the camp is ready, leaving when the
        /// warning is over, followed until it is home again.
        /// </summary>
        void CampLife(Entity colony, int3 banner, DefenseRules rules, float dt, double now)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<OrcCamp>(colony)) return;
            OrcCamp camp = em.GetComponentData<OrcCamp>(colony);
            if (!camp.Started) return; // a camp set down by hand (tests) keeps what it was given
            float perDay = rules.Difficulty == Difficulty.Challenging ? CampRules.AlertPerDayChallenging : CampRules.AlertPerDay;
            OrcCamps.AddAlert(ref camp, perDay * dt / WorldTime.DayLength / TownStances.RaidSpacing(em));
            if (now >= camp.GrowAt)
            {
                camp.GrowAt = now + CampRules.GrowEveryDays * WorldTime.DayLength;
                if (camp.Supply >= CampRules.GrowSupply && camp.Warriors < CampRules.MostWarriors)
                {
                    camp.Warriors++;
                    OrcCamps.AddSupply(ref camp, -CampRules.WarriorCost);
                }
            }
            if (!camp.ChiefAlive && camp.ChiefBackAt > 0 && now >= camp.ChiefBackAt && camp.Warriors > 0)
            {
                camp.Warriors--;
                camp.ChiefAlive = true;
                camp.ChiefBackAt = 0;
            }
            if (now >= _nextLook || now < _nextLook - 2.0)
            {
                _nextLook = now + 1.0;
                Notice(colony, ref camp);
                Seen(ref camp, now);
            }
            em.SetComponentData(colony, camp);

            switch (camp.Band)
            {
                case BandPhase.None:
                    if (camp.Built && now >= camp.RetryAt && camp.Alert >= CampRules.GatherAlert
                        && camp.Warriors >= CampRules.GatherWarriors && camp.Supply >= CampRules.GatherSupply)
                        Gather(colony, banner, rules, now);
                    break;
                case BandPhase.Gathering:
                    if (now >= camp.DepartAt) Depart(colony, banner, now);
                    break;
                case BandPhase.Out:
                    FollowBand(colony, now);
                    break;
            }
        }

        /// <summary>Works and outposts within reach of the camp raise its alert, once each (roads: H2-2).</summary>
        void Notice(Entity colony, ref OrcCamp camp)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<CampNotice>(colony)) em.AddBuffer<CampNotice>(colony);
            float reach = CampRules.WorkReach * CampRules.WorkReach;
            var cells = new List<int3>();
            using (var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask)))
            using (var sites = q.ToEntityArray(Allocator.Temp))
                foreach (Entity s in sites)
                {
                    if (em.GetComponentData<ConstructionSite>(s).Draft) continue;
                    DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(s, true);
                    if (tasks.Length > 0) cells.Add(tasks[0].Voxel);
                }
            using (var q = em.CreateEntityQuery(typeof(Outpost)))
            using (var posts = q.ToComponentDataArray<Outpost>(Allocator.Temp))
                foreach (Outpost p in posts) cells.Add(p.Site);
            DynamicBuffer<CampNotice> noticed = em.GetBuffer<CampNotice>(colony);
            foreach (int3 cell in cells)
            {
                if (math.distancesq((float2)cell.xz, camp.Location) > reach) continue;
                bool known = false;
                foreach (CampNotice n in noticed) if (n.Cell.Equals(cell)) { known = true; break; }
                if (known) continue;
                noticed.Add(new CampNotice { Cell = cell });
                OrcCamps.AddAlert(ref camp, CampRules.AlertPerWork);
            }
        }

        /// <summary>A villager near the camp sees how many warriors it has (the defence strip shows it).</summary>
        void Seen(ref OrcCamp camp, double now)
        {
            if (!camp.Built) return;
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerBody>(),
                ComponentType.Exclude<Away>(), ComponentType.Exclude<Captive>());
            using var bodies = q.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            foreach (VillagerBody b in bodies)
            {
                if (math.distance(b.Position, VillagerBody.Centre(camp.Center)) > CampRules.SeenReach) continue;
                camp.SeenAt = now;
                camp.SeenWarriors = camp.Warriors;
                return;
            }
        }

        /// <summary>Where the band makes for: ground to stand on by the banner.</summary>
        bool VillageGoal(int3 banner, out int3 goal)
        {
            goal = banner;
            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            VoxelReader reader = VoxelReader.Create(EntityManager);
            if (reader.IsLoaded(banner) && Nav.TryStandNear(ref reader, banner.xz + new int2(1, 1), banner.y, 6, out int3 near)) goal = near;
            return travel != null && travel.GroundAt(goal, out goal);
        }

        /// <summary>Where the orcs coming home make for: ground by the totem.</summary>
        int3 HomeFeet(in OrcCamp camp)
        {
            VoxelReader reader = VoxelReader.Create(EntityManager);
            if (reader.IsLoaded(camp.Center) && Nav.TryStandNear(ref reader, camp.Center.xz + new int2(1, 0), camp.Center.y, CampRules.GatherRing + 1, out int3 near))
                return near;
            return camp.Center;
        }

        /// <summary>
        /// The band gathers at the totem: the warriors nearest it (as many as the camp's strength,
        /// leaving two on guard), the chief every third time; the village is warned now. With no way
        /// to the village (even climbing), nothing gathers and the developers' log says so.
        /// </summary>
        void Gather(Entity colony, int3 banner, DefenseRules rules, double now)
        {
            EntityManager em = EntityManager;
            OrcCamp camp = em.GetComponentData<OrcCamp>(colony);
            float hour = WorldTime.DayLength / 24f;
            int size = math.min(Combat.Strength(camp.Raids, rules.Difficulty), camp.Warriors - CampRules.GuardsLeft);
            var warriors = new List<(Entity e, float d)>();
            Entity chief = Entity.Null;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<AtCamp>(), ComponentType.Exclude<Warband>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = em.GetComponentData<Raider>(e);
                    if (r.Kind == RaiderKind.Chief) chief = e;
                    else warriors.Add((e, math.distance(r.Position, VillagerBody.Centre(camp.Center))));
                }
            warriors.Sort((a, b) => a.d.CompareTo(b.d));
            size = math.min(size, warriors.Count);
            if (size < 1) return;
            bool withChief = chief != Entity.Null && camp.ChiefAlive && (camp.Raids + 1) % CampRules.ChiefEvery == 0;

            TravelSystem travel = World.GetExistingSystemManaged<TravelSystem>();
            int3 from = em.GetComponentData<Raider>(warriors[0].e).Feet;
            if (!VillageGoal(banner, out int3 goal) || !travel.RouteOnFoot(from, goal, _route, climb: true))
            {
                UnityEngine.Debug.LogWarning($"[Orcs] no way on foot (climbing) from the camp at {camp.Center} to the village at {banner}: no band gathers");
                camp.RetryAt = now + CampRules.NoRouteRetryHours * hour;
                em.SetComponentData(colony, camp);
                return;
            }
            // Until it leaves the road by the village.
            int off = _route.Count - 1;
            for (int i = 0; i < _route.Count; i++)
                if (math.distance((float3)_route[i], (float3)goal) <= CampRules.EnterVillageReach) { off = i; break; }
            float blocks = 0f;
            for (int i = 0; i + 1 <= off; i++)
                blocks += Travel.StepLength(_route[math.max(i - 1, 0)], _route[i], _route[i + 1], _route[math.min(i + 2, _route.Count - 1)]);
            double road = blocks / Combat.RaiderSpeed;

            for (int i = 0; i < size; i++) Enlist(warriors[i].e, BandKind(i), now);
            if (withChief) Enlist(chief, RaiderKind.Chief, now);
            double warn = Combat.WarningHours * WatchFactor() * hour;
            camp.Band = BandPhase.Gathering;
            camp.DepartAt = now + warn;
            em.SetComponentData(colony, camp);
            var w = new RaidWarning { ArriveAt = camp.DepartAt + road, Strength = size, Chief = withChief };
            if (em.HasComponent<RaidWarning>(colony)) em.SetComponentData(colony, w);
            else em.AddComponentData(colony, w);
            float hours = (float)((w.ArriveAt - now) / hour);
            ColonyLog.Post(em, $"Os orcs estão se reunindo. Batedores avisam: {w.Strength} {(w.Strength == 1 ? "orc vem" : "orcs vêm")} em umas {hours:0} horas. " +
                (w.Chief ? "O chefe também vem tomar o estandarte. Se conseguir, a vila cai!" : "Guardas a postos, ou pague o pedágio."), MessageKind.Danger, camp.Center);
        }

        /// <summary>What each of the band is, as the raids always were: a raider, a climber, a captor, a digger, and again.</summary>
        static RaiderKind BandKind(int i) => (i % 4) switch
        {
            1 => RaiderKind.Climber,
            2 => RaiderKind.Captor,
            3 => RaiderKind.Digger,
            _ => RaiderKind.Raider,
        };

        /// <summary>A warrior joins the band: it takes up its part and goes to the totem.</summary>
        void Enlist(Entity e, RaiderKind kind, double now)
        {
            EntityManager em = EntityManager;
            Raider r = em.GetComponentData<Raider>(e);
            float whole = r.MaxHealth > 0f ? r.Health / r.MaxHealth : 1f;
            r.Kind = kind;
            r.MaxHealth = Combat.RaiderHealth(kind);
            r.Health = r.MaxHealth * whole;
            r.State = RaiderState.Approach;
            r.HasPath = false;
            em.SetComponentData(e, r);
            em.AddComponent<Warband>(e);
            AtCamp home = em.GetComponentData<AtCamp>(e);
            home.NextAt = now; // to the totem at once
            em.SetComponentData(e, home);
        }

        /// <summary>The warning is over: the band leaves the camp on the road to the village (BASE-2), and the camp spends for it.</summary>
        void Depart(Entity colony, int3 banner, double now)
        {
            EntityManager em = EntityManager;
            OrcCamp camp = em.GetComponentData<OrcCamp>(colony);
            _members.Clear();
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Warband>(), ComponentType.ReadOnly<AtCamp>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) _members.Add(e);
            // The nearest the totem first: the road starts where it stands.
            float3 totem = VillagerBody.Centre(camp.Center);
            _members.Sort((a, b) => math.distance(em.GetComponentData<Raider>(a).Position, totem).CompareTo(math.distance(em.GetComponentData<Raider>(b).Position, totem)));
            string why = "ninguém";
            if (_members.Count == 0 || !VillageGoal(banner, out int3 goal)
                || !Travel.Send(em, _members, goal, TravelFaction.Orcs, "a vila", TravelErrand.Raid, out _, out why))
            {
                UnityEngine.Debug.LogWarning($"[Orcs] the band could not leave the camp at {camp.Center} for {banner} ({why}): it breaks up");
                using (var q = em.CreateEntityQuery(typeof(Warband), typeof(AtCamp))) em.RemoveComponent<Warband>(q);
                if (em.HasComponent<RaidWarning>(colony)) em.RemoveComponent<RaidWarning>(colony);
                camp.Band = BandPhase.None;
                camp.RetryAt = now + CampRules.NoRouteRetryHours * WorldTime.DayLength / 24.0;
                em.SetComponentData(colony, camp);
                return;
            }
            foreach (Entity e in _members)
            {
                em.RemoveComponent<AtCamp>(e);
                Raider r = em.GetComponentData<Raider>(e);
                r.Home = camp.Center;
                r.HasPath = false;
                em.SetComponentData(e, r);
            }
            camp.Band = BandPhase.Out;
            camp.BandArrived = false;
            camp.Raids++;
            OrcCamps.AddAlert(ref camp, -CampRules.AlertPerBand);
            OrcCamps.AddSupply(ref camp, -CampRules.SupplyPerBand);
            em.SetComponentData(colony, camp);
            ColonyLog.Post(em, "O bando saiu do acampamento.", MessageKind.Danger, camp.Center);
        }

        /// <summary>The band out: its arrival at the village (the warning is over, the alarm goes up),
        /// and its end, once nobody of it is left out (home, or fallen).</summary>
        void FollowBand(Entity colony, double now)
        {
            EntityManager em = EntityManager;
            OrcCamp camp = em.GetComponentData<OrcCamp>(colony);
            List<Entity> band = OrcCamps.BandOut(em);
            if (band.Count == 0)
            {
                camp.Band = BandPhase.None;
                camp.BandArrived = false;
                em.SetComponentData(colony, camp);
                if (em.HasComponent<RaidWarning>(colony)) em.RemoveComponent<RaidWarning>(colony);
                return;
            }
            if (camp.BandArrived) return;
            Entity first = Entity.Null;
            bool chief = false, captor = false;
            foreach (Entity e in band)
            {
                Raider r = em.GetComponentData<Raider>(e);
                chief |= r.Kind == RaiderKind.Chief;
                captor |= r.Kind == RaiderKind.Captor;
                if (first == Entity.Null && !em.HasComponent<OnJourney>(e) && r.State == RaiderState.Approach && !ByTheCamp(r.Position)) first = e;
            }
            if (first == Entity.Null) return;
            camp.BandArrived = true;
            em.SetComponentData(colony, camp);
            if (em.HasComponent<RaidWarning>(colony)) em.RemoveComponent<RaidWarning>(colony);
            foreach (Entity e in band)
            {
                if (em.HasComponent<OnJourney>(e)) continue;
                Raider r = em.GetComponentData<Raider>(e);
                r.Home = r.Feet; // as far as it can run without the road
                em.SetComponentData(e, r);
            }
            ColonyLog.Attack(em, chief ? "O chefe orc chegou! Proteja o estandarte." : captor ? "Os orcs chegaram, e um deles é sequestrador: não deixe ninguém caído sem proteção!"
                                      : "Orcs à vista! Proteja os estoques.", em.GetComponentData<Raider>(first).Feet);
        }

        /// <summary>
        /// An orc of the band that runs (hurt, done stealing, with a captive): home to the camp on
        /// the road. By the totem, it is in the camp (OrcCamps.Enter). With no way home even
        /// climbing, it stays where it is and tries again now and then (nothing teleports).
        /// True while this is what it does.
        /// </summary>
        bool GoHome(Entity e, ref Raider r, double now)
        {
            EntityManager em = EntityManager;
            if (!OrcCamps.Has(em, out _, out OrcCamp camp) || !camp.Built) return false;
            int3 home = HomeFeet(camp);
            if (ByTheCamp(r.Position) || math.distance(r.Position.xz, VillagerBody.Centre(home).xz) <= CampRules.EnterCampReach + 1f)
            {
                em.SetComponentData(e, r);
                OrcCamps.Enter(em, e, now);
                r = em.GetComponentData<Raider>(e);
                return true;
            }
            if (now < r.RepathAt) return true;
            r.RepathAt = now + 10.0;
            _members.Clear();
            _members.Add(e);
            em.SetComponentData(e, r);
            if (Travel.Send(em, _members, home, TravelFaction.Orcs, "o acampamento", TravelErrand.Return, out _, out string why))
            {
                r = em.GetComponentData<Raider>(e);
                return true;
            }
            UnityEngine.Debug.LogWarning($"[Orcs] an orc at {r.Feet} has no way home to the camp at {camp.Center} ({why}): it waits");
            return true;
        }

        /// <summary>Is a spot inside the camp (within its palisade's ring), where orcs coming home are in it?</summary>
        bool ByTheCamp(float3 at)
        {
            if (!OrcCamps.Has(EntityManager, out _, out OrcCamp camp) || !camp.Built) return false;
            float3 totem = VillagerBody.Centre(camp.Center);
            return math.distance(at.xz, totem.xz) <= CampRules.PalisadeRadius + 1f && math.abs(at.y - totem.y) <= 4f;
        }

        /// <summary>A villager carried off on the road goes where the captor goes.</summary>
        void CarryCaptives()
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Travelling>());
            if (q.IsEmpty) return;
            using var orcs = q.ToComponentDataArray<Raider>(Allocator.Temp);
            foreach (Raider r in orcs)
            {
                if (r.Carrying == Entity.Null || !em.Exists(r.Carrying) || !em.HasComponent<VillagerBody>(r.Carrying)) continue;
                VillagerBody b = em.GetComponentData<VillagerBody>(r.Carrying);
                b.Position = r.Position;
                em.SetComponentData(r.Carrying, b);
            }
        }

        /// <summary>How many times earlier a raid is seen: by the highest lookout on watch.</summary>
        float WatchFactor()
        {
            EntityManager em = EntityManager;
            float factor = 1f;
            VoxelReader world = VoxelReader.Create(em);
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerTask), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
                if (Lookouts.OnWatch(em, v, out int3 post))
                    factor = math.max(factor, Lookouts.WarningFactor(Lookouts.Height(ref world, post)));
            return factor;
        }

        /// <summary>Archers on watch at a post: how much farther their bows reach from up there.</summary>
        readonly Dictionary<Entity, float> _watchReach = new Dictionary<Entity, float>();
        readonly List<int> _aim = new List<int>();
        readonly List<float> _engineHit = new List<float>();
        readonly List<bool> _better = new List<bool>();

        public Entity Spawn(int3 at, RaiderKind kind)
        {
            EntityManager em = EntityManager;
            Entity e = em.CreateEntity(typeof(Raider), typeof(RaiderStep));
            em.SetName(e, "Raider");
            float hp = Combat.RaiderHealth(kind);
            em.SetComponentData(e, new Raider
            {
                Kind = kind, Position = VillagerBody.Centre(at) + new float3(_random.NextFloat(-0.3f, 0.3f), 0, _random.NextFloat(-0.3f, 0.3f)),
                Health = hp, MaxHealth = hp, Home = at,
            });
            return e;
        }

        // ------------------------------------------------------------------ the camp on the ground

        /// <summary>
        /// The camp on the ground, once its area is loaded: the totem at the free spot nearest its
        /// place, the fire, the depot, the cage, the tents and half a ring of stakes on the
        /// village's side with an opening (all of placeholder blocks, log and stone, until there is
        /// art). Then kept: a tent for every two warriors, the depot's piles by the supply, the orcs
        /// who live there, and two patrols roaming.
        /// </summary>
        void MaintainCampAndPatrols(Entity colony, int3 banner)
        {
            EntityManager em = EntityManager;
            if (!em.HasComponent<OrcCamp>(colony)) return;
            OrcCamp camp = em.GetComponentData<OrcCamp>(colony);
            VoxelReader world = VoxelReader.Create(em);
            if (!camp.Built)
            {
                var ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                int y = TerrainGenerator.SurfaceHeight(camp.Location.x, camp.Location.y, ctx) + 1;
                if (!Nav.TryStandNear(ref world, camp.Location, y, CampRules.CenterSearch, out int3 center))
                {
                    // The camp's ground is kept loaded by its stream anchor (StreamAnchorSystem); only a
                    // world without anchors (bare test worlds) asks for it here, once.
                    if (!camp.RequestedLoad)
                    {
                        camp.RequestedLoad = true;
                        em.SetComponentData(colony, camp);
                        if (SystemAPI.HasSingleton<DataOnlyColumns>()) return;
                        VoxelWorldConfig cfg = SystemAPI.GetSingleton<VoxelWorldConfig>();
                        int2 col = new int2(
                            (int)math.floor((float)camp.Location.x / cfg.SubchunkSize.x),
                            (int)math.floor((float)camp.Location.y / cfg.SubchunkSize.z));
                        VoxelWorldBootstrap.RequestLoadAroundSurface(em, cfg, col - 1, col + 1, 1);
                    }
                    return;
                }
                camp.Built = true;
                camp.RequestedLoad = true;
                camp.Center = center;
                em.SetComponentData(colony, camp);
                if (camp.Started) Lay(camp, banner, ref world);
                ColonyLog.Post(em, "Batedores localizaram um acampamento orc na região.", MessageKind.Danger, center);
            }
            int3 at = camp.Center;
            if (camp.Center.Equals(int3.zero)) at = new int3(camp.Location.x, TerrainGenerator.SurfaceHeight(camp.Location.x, camp.Location.y, VoxelWorldBootstrap.TerrainContextOf(em)) + 1, camp.Location.y);
            if (!world.IsLoaded(at)) return;
            if (camp.Started)
            {
                KeepTents(camp, banner, ref world);
                KeepDepot(camp);
                KeepResidents(camp, ref world);
            }

            using var pq = em.CreateEntityQuery(typeof(OrcPatrol), typeof(Raider));
            int patrols = pq.CalculateEntityCount();
            for (int i = patrols; i < 2; i++)
            {
                float a = _random.NextFloat(0f, 6.283f);
                int2 offset = (int2)math.round(new float2(math.cos(a), math.sin(a)) * 8f);
                if (!Nav.TryStandNear(ref world, camp.Location + offset, at.y, 8, out int3 spot)) continue;
                Entity p = Spawn(spot, RaiderKind.Raider);
                em.AddComponentData(p, new OrcPatrol { Home = camp.Location, Angle = a });
            }
        }

        /// <summary>The camp's frame: forward towards the village, and to the side.</summary>
        static void Frame(in OrcCamp camp, int3 banner, out float2 forward, out float2 side)
        {
            forward = math.normalizesafe((float2)(banner.xz - camp.Center.xz), new float2(1, 0));
            side = new float2(-forward.y, forward.x);
        }

        static int2 Offset(in OrcCamp camp, float2 forward, float2 side, float f, float s) =>
            camp.Center.xz + (int2)math.round(forward * f + side * s);

        /// <summary>Where each tent goes (forward, side), behind the totem.</summary>
        static readonly float2[] TentSpots = { new float2(-6, -4), new float2(-6, 4), new float2(-1, -6), new float2(-1, 6) };

        /// <summary>Ground at a column near a height: feet on something solid with room for a body.</summary>
        static bool GroundAt(ref VoxelReader world, int2 xz, int nearY, out int3 feet)
        {
            for (int d = 0; d <= 4; d++)
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    feet = new int3(xz.x, nearY + d * sign, xz.y);
                    if (world.IsLoaded(feet) && world.IsSolid(feet - new int3(0, 1, 0)) && !world.IsSolid(feet) && !world.IsSolid(feet + new int3(0, 1, 0)))
                        return true;
                    if (d == 0) break;
                }
            feet = default;
            return false;
        }

        void Put(int3 voxel, ushort block, ref VoxelReader world)
        {
            if (!world.IsLoaded(voxel) || world.Block(voxel) != BlockIds.Air) return;
            EntityManager.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>()).Add(new VoxelEditRequest { Voxel = voxel, Block = block });
        }

        void Clear(int3 voxel, ushort block, ref VoxelReader world)
        {
            if (!world.IsLoaded(voxel) || world.Block(voxel) != block) return;
            EntityManager.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>()).Add(new VoxelEditRequest { Voxel = voxel, Block = BlockIds.Air });
        }

        Entity Structure(CampStructureKind kind, int3 cell, int slot = 0)
        {
            Entity e = EntityManager.CreateEntity(typeof(CampStructure));
            EntityManager.SetName(e, "CampStructure");
            EntityManager.SetComponentData(e, new CampStructure { Kind = kind, Cell = cell, Health = CampRules.StructureHealth, Slot = slot });
            return e;
        }

        /// <summary>The structures that stand once (tents and the depot's piles are kept by the warriors and the supply).</summary>
        void Lay(in OrcCamp camp, int3 banner, ref VoxelReader world)
        {
            Frame(camp, banner, out float2 f, out float2 s);
            int3 c = camp.Center;
            Structure(CampStructureKind.Totem, c);
            for (int h = 0; h < 3; h++) Put(c + new int3(0, h, 0), BlockIds.Log, ref world);
            if (GroundAt(ref world, Offset(camp, f, s, 0, 3), c.y, out int3 fire))
            {
                Structure(CampStructureKind.Fire, fire);
                Put(fire, BlockIds.Stone, ref world);
            }
            if (GroundAt(ref world, Offset(camp, f, s, -3, -3), c.y, out int3 depot))
            {
                Structure(CampStructureKind.Depot, depot);
                Put(depot, BlockIds.Stone, ref world);
            }
            if (GroundAt(ref world, Offset(camp, f, s, -3, 3), c.y, out int3 cage))
            {
                Structure(CampStructureKind.Cage, cage);
                for (int dz = -1; dz <= 1; dz += 2)
                for (int dx = -1; dx <= 1; dx += 2)
                    for (int h = 0; h < 2; h++) Put(cage + new int3(dx, h, dz), BlockIds.Log, ref world);
            }
            // Half a ring of stakes facing the village, open in the middle.
            var stakes = new HashSet<int2>();
            int r = CampRules.PalisadeRadius;
            for (int i = 0; i <= 64; i++)
            {
                float a = -math.PI / 2f + math.PI * i / 64f;
                float across = r * math.sin(a);
                if (math.abs(across) <= CampRules.PalisadeOpening / 2f) continue;
                int2 xz = Offset(camp, f, s, r * math.cos(a), across);
                if (!stakes.Add(xz) || !GroundAt(ref world, xz, c.y, out int3 stake)) continue;
                Structure(CampStructureKind.Stake, stake);
                for (int h = 0; h < 2; h++) Put(stake + new int3(0, h, 0), BlockIds.Log, ref world);
            }
        }

        /// <summary>A tent for every two warriors: put up when they grow, taken down when they fall.</summary>
        void KeepTents(in OrcCamp camp, int3 banner, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            int want = OrcCamps.Tents(camp.Warriors);
            var standing = new Dictionary<int, (Entity e, CampStructure s)>();
            using (var q = em.CreateEntityQuery(typeof(CampStructure)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    CampStructure s = em.GetComponentData<CampStructure>(e);
                    if (s.Kind == CampStructureKind.Tent) standing[s.Slot] = (e, s);
                }
            Frame(camp, banner, out float2 f, out float2 side);
            for (int slot = 0; slot < CampRules.MostTents; slot++)
            {
                bool up = standing.TryGetValue(slot, out var tent);
                if (slot < want && !up)
                {
                    float2 spot = TentSpots[slot];
                    if (!GroundAt(ref world, Offset(camp, f, side, spot.x, spot.y), camp.Center.y, out int3 cell)) continue;
                    Structure(CampStructureKind.Tent, cell, slot);
                    foreach (int3 v in TentBlocks(cell)) Put(v, BlockIds.Log, ref world);
                }
                else if (slot >= want && up)
                {
                    foreach (int3 v in TentBlocks(tent.s.Cell)) Clear(v, BlockIds.Log, ref world);
                    em.DestroyEntity(tent.e);
                }
            }
        }

        static IEnumerable<int3> TentBlocks(int3 cell)
        {
            yield return cell;
            yield return cell + new int3(1, 0, 0);
            yield return cell + new int3(0, 1, 0);
        }

        /// <summary>The depot shows its piles: none when supply is scant, one, two when plenty.</summary>
        void KeepDepot(in OrcCamp camp)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(CampStructure));
            using var all = q.ToEntityArray(Allocator.Temp);
            VoxelReader world = VoxelReader.Create(em);
            int want = OrcCamps.Piles(camp.Supply);
            foreach (Entity e in all)
            {
                CampStructure s = em.GetComponentData<CampStructure>(e);
                if (s.Kind != CampStructureKind.Depot || s.Level == want) continue;
                for (int h = 1; h <= 2; h++)
                {
                    int3 v = s.Cell + new int3(0, h, 0);
                    if (h <= want) Put(v, BlockIds.Log, ref world);
                    else Clear(v, BlockIds.Log, ref world);
                }
                s.Level = want;
                em.SetComponentData(e, s);
            }
        }

        /// <summary>The orcs who live in the camp: every warrior not out with the band, and the chief.
        /// One more stands among the tents when a warrior joins; one less when one falls.</summary>
        void KeepResidents(in OrcCamp camp, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            int home = 0, out_ = 0;
            bool chief = false;
            Entity spare = Entity.Null;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<AtCamp>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    if (em.GetComponentData<Raider>(e).Kind == RaiderKind.Chief) { chief = true; continue; }
                    if (em.HasComponent<Warband>(e)) continue;
                    home++;
                    spare = e;
                }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Warband>(), ComponentType.Exclude<AtCamp>()))
            using (var band = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in band)
                {
                    if (em.GetComponentData<Raider>(e).Kind == RaiderKind.Chief) chief = true;
                    else out_++;
                }
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<Warband>(), ComponentType.ReadOnly<AtCamp>()))
            using (var gathering = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in gathering)
                    if (em.GetComponentData<Raider>(e).Kind != RaiderKind.Chief) out_++;
            int want = math.max(0, camp.Warriors - out_);
            if (home > want && spare != Entity.Null) em.DestroyEntity(spare); // one at a time
            else if (home < want) Settle(camp, RaiderKind.Raider, ref world);
            if (!chief && camp.ChiefAlive) Settle(camp, RaiderKind.Chief, ref world);
        }

        void Settle(in OrcCamp camp, RaiderKind kind, ref VoxelReader world)
        {
            int2 xz = camp.Center.xz + new int2(_random.NextInt(-4, 5), _random.NextInt(-4, 5));
            if (!Nav.TryStandNear(ref world, xz, camp.Center.y, 4, out int3 spot)) return;
            Entity e = Spawn(spot, kind);
            EntityManager.AddComponentData(e, new AtCamp { Spot = spot });
        }

        /// <summary>An orc at the camp: the band waits round the totem; the rest by day among the tents, at night round the fire.</summary>
        void CampWalk(Entity e, ref Raider r, Entity colony, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            AtCamp home = em.GetComponentData<AtCamp>(e);
            if (now >= home.NextAt || now < home.NextAt - 2 * CampRules.IdleSeconds)
            {
                home.NextAt = now + CampRules.IdleSeconds * _random.NextFloat(0.5f, 1.5f);
                OrcCamp camp = em.HasComponent<OrcCamp>(colony) ? em.GetComponentData<OrcCamp>(colony) : default;
                int3 around = camp.Center;
                int reach = CampRules.GatherRing;
                if (!em.HasComponent<Warband>(e))
                {
                    bool night = em.GetComponentData<WorldTime>(colony).IsNight;
                    if (night && OrcCamps.Structure(em, CampStructureKind.Fire, out CampStructure fire)) around = fire.Cell;
                    else if (!night) around = RandomTent(around);
                    reach = 3;
                }
                int2 xz = around.xz + new int2(_random.NextInt(-reach, reach + 1), _random.NextInt(-reach, reach + 1));
                if (Nav.TryStandNear(ref world, xz, around.y, 2, out int3 spot)) home.Spot = spot;
                em.SetComponentData(e, home);
                r.HasPath = false;
            }
            GoTo(e, ref r, home.Spot, dt, now, ref world);
        }

        int3 RandomTent(int3 otherwise)
        {
            using var q = EntityManager.CreateEntityQuery(typeof(CampStructure));
            using var all = q.ToComponentDataArray<CampStructure>(Allocator.Temp);
            int tents = 0;
            foreach (CampStructure s in all) if (s.Kind == CampStructureKind.Tent) tents++;
            if (tents == 0) return otherwise;
            int pick = _random.NextInt(tents);
            foreach (CampStructure s in all)
                if (s.Kind == CampStructureKind.Tent && pick-- == 0) return s.Cell;
            return otherwise;
        }

        // ------------------------------------------------------------------ raiders

        void UpdateRaiders(Entity colony, int3 banner, float dt, double now)
        {
            EntityManager em = EntityManager;
            // Orcs on the road (BASE-2) are not in the world: no fight, no walk of their own.
            using var q = em.CreateEntityQuery(ComponentType.ReadWrite<Raider>(), ComponentType.Exclude<Travelling>());
            if (now >= _nextBarrierSync)
            {
                _nextBarrierSync = now + 1.0;
                Wreckage.SyncBarriers(em);
            }
            if (q.IsEmpty)
            {
                CleanUpRaidEdits(colony);
                _toldOfWreckage = false; _toldOfBreach = false;
                return;
            }
            using NativeArray<Entity> raiders = q.ToEntityArray(Allocator.Temp);
            bool hasActiveRaid = false;
            foreach (Entity re in raiders)
                if (!Defense.AwayFromTheVillage(em, re)) { hasActiveRaid = true; break; }
            if (!hasActiveRaid) { CleanUpRaidEdits(colony); _toldOfWreckage = false; _toldOfBreach = false; }
            VoxelReader world = VoxelReader.Create(em);
            world.Barred = true;
            var fighters = new List<(Entity v, float3 at, Profession p, Equipment gear)>();
            _standing.Clear();
            _fallen.Clear();
            using (var vq = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = vq.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Villager villager = em.GetComponentData<Villager>(v);
                    if (villager.IsTrader || em.HasComponent<Away>(v) || em.HasComponent<Captive>(v) || em.HasComponent<Travelling>(v)) continue;
                    float3 at = em.GetComponentData<VillagerBody>(v).Position;
                    if (em.HasComponent<KnockedOut>(v)) { _fallen.Add((v, at)); continue; }
                    _standing.Add((v, at));
                    if (Professions.Fights(villager.Profession))
                        fighters.Add((v, at, villager.Profession, em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default));
                }
            _watchReach.Clear();
            foreach (var f in fighters)
                if (f.p == Profession.Archer && Lookouts.OnWatch(em, f.v, out int3 post))
                    _watchReach[f.v] = Lookouts.ReachBonus(Lookouts.Height(ref world, post));

            // Each fighter fights one raider at a time: the nearest within reach that it can see.
            // Each engine likewise shoots at the nearest in its range.
            _aim.Clear();
            _better.Clear();
            _engineHit.Clear();
            var spots = new NativeArray<float3>(raiders.Length, Allocator.Temp);
            for (int i = 0; i < raiders.Length; i++) spots[i] = em.GetComponentData<Raider>(raiders[i]).Position;
            foreach (var f in fighters)
            {
                bool better = em.GetComponentData<Villager>(f.v).IronSword;
                float reach = Combat.Reach(f.p, better) + (_watchReach.TryGetValue(f.v, out float up) ? up : 0f);
                int aim = -1;
                float nearest = reach;
                bool ranged = Combat.Ranged(f.p);
                for (int i = 0; i < spots.Length; i++)
                {
                    float d = math.distance(f.at, spots[i]);
                    // From up on a wall or a tower a bow carries farther.
                    float high = ranged ? math.clamp((f.at.y - spots[i].y) * Combat.ReachPerBlockOfHeight, 0f, Combat.MostReachFromHeight) : 0f;
                    if (d - high > nearest || !Combat.Sees(ref world, f.at, spots[i])) continue;
                    nearest = d - high;
                    aim = i;
                }
                _aim.Add(aim);
                _better.Add(better);
            }
            // The siege engines shoot when loaded, and only with their crew standing at them.
            for (int i = 0; i < raiders.Length; i++) _engineHit.Add(0f);
            using (var eq = em.CreateEntityQuery(typeof(EngineCrew), typeof(MechanicalPart)))
            using (var engines = eq.ToEntityArray(Allocator.Temp))
                foreach (Entity engine in engines)
                {
                    MechanicalPart part = em.GetComponentData<MechanicalPart>(engine);
                    EngineCrew crew = em.GetComponentData<EngineCrew>(engine);
                    if (crew.Flying && now >= crew.LandsAt)
                    {
                        // The shot lands now, on whoever is there now: the stone on everyone on
                        // the mark, the bolt on the raider nearest where it was aimed.
                        bool stone = part.Kind == PartKind.Catapult;
                        float power = Combat.EngineAttack(part.Kind) * SiegeEngines.BaseReload(part.Kind) * (stone ? SiegeEngines.CatapultSpread : 1f);
                        int struckOne = -1;
                        float nearestOne = stone ? SiegeEngines.AimRadius : EngineCrew.BoltSplash;
                        for (int i = 0; i < spots.Length; i++)
                        {
                            float d = math.distance(spots[i], crew.ShotTo);
                            if (d > nearestOne) continue;
                            if (stone) _engineHit[i] += power;
                            else { nearestOne = d; struckOne = i; }
                        }
                        if (struckOne >= 0) _engineHit[struckOne] += power;
                        crew.Flying = false;
                        em.SetComponentData(engine, crew);
                    }
                    if (!SiegeEngines.Is(part.Kind) || now < crew.ReadyAt || !MechanicsSystem.IsBuilt(em, engine)) continue;
                    if (!SiegeEngines.Manned(em, part, crew, out Entity loader, out Entity shooter)) continue;
                    float3 muzzle = SiegeEngines.Muzzle(part);
                    bool shot = false;
                    float3 struck = muzzle;
                    if (part.Kind == PartKind.Catapult)
                    {
                        // The stone lands on the mark, over whatever stands between: everyone there is hit.
                        if (!crew.HasAim) continue;
                        float3 mark = VillagerBody.Centre(crew.Aim);
                        struck = mark;
                        for (int i = 0; i < spots.Length; i++)
                        {
                            if (math.distance(spots[i], mark) > SiegeEngines.AimRadius) continue;
                            shot = true;
                        }
                    }
                    else
                    {
                        // The bolt goes to the nearest raider in reach with a clear line.
                        int aim = -1;
                        float nearest = Combat.EngineReach(part.Kind) + SiegeEngines.AimBonus(em, shooter);
                        for (int i = 0; i < spots.Length; i++)
                        {
                            float d = math.distance(muzzle, spots[i]);
                            if (d > nearest || !Combat.Sees(ref world, muzzle - new float3(0f, 1.2f, 0f), spots[i])) continue;
                            nearest = d;
                            aim = i;
                        }
                        if (aim >= 0)
                        {
                            struck = spots[aim];
                            shot = true;
                        }
                    }
                    if (!shot) continue;
                    crew.ReadyAt = now + SiegeEngines.ReloadSeconds(em, part.Kind, loader);
                    crew.ShotAt = now; crew.ShotFrom = muzzle; crew.ShotTo = struck; crew.HasShot = true; crew.Flying = true;
                    crew.LandsAt = now + math.distance(muzzle, struck) / (part.Kind == PartKind.Catapult ? EngineCrew.StoneSpeed : EngineCrew.BoltSpeed);
                    em.SetComponentData(engine, crew);
                    int learned = SiegeEngines.Taught(em, part) ? 2 : 1;
                    SiegeEngines.Practise(em, shooter, learned);
                    if (loader != shooter) SiegeEngines.Practise(em, loader, learned);
                }
            spots.Dispose();

            for (int index = 0; index < raiders.Length; index++)
            {
                Entity e = raiders[index];
                Raider r = em.GetComponentData<Raider>(e);
                float3 before = r.Position;
                r.Moving = false;
                bool stunned = now < r.StunnedUntil;

                // The fight: the fighters aiming at it hit; it hits back the nearest one in melee reach.
                bool hurt = false, engaged = false;
                int facing = -1;
                float facingAt = Combat.MeleeReach;
                for (int fi = 0; fi < fighters.Count; fi++)
                {
                    var f = fighters[fi];
                    float d = math.distance(f.at, r.Position);
                    if (!Combat.Ranged(f.p) && d <= Combat.HoldReach) engaged = true; // held by the guard coming at it
                    if (_aim[fi] != index) continue;
                    r.Health -= Combat.Hit(Combat.Attack(f.p, _better[fi]) + VillagerTraits.OrcAttack(em.GetComponentData<Villager>(f.v)), Combat.RaiderDefense(r.Kind)) * dt;
                    r.StruckBy = f.v;
                    hurt = true;
                    if (d <= facingAt && em.Exists(f.v) && !em.HasComponent<KnockedOut>(f.v)) { facingAt = d; facing = fi; }
                }
                if (!stunned && facing >= 0)
                {
                    var f = fighters[facing];
                    FaceAndStrike(ref r, f.at, now);
                    engaged = true; // a fighter on it in melee: it stands and fights
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(f.v);
                    Villager fv = em.GetComponentData<Villager>(f.v);
                    n.Health -= Combat.WoundRate(Combat.RaiderAttack(r.Kind), Combat.Defense(f.p, f.gear) + VillagerTraits.DefenseBonus(fv), fv.Stats.MaxHealth) * dt;
                    if (n.Health <= 0.1f) { n.Health = 0.1f; em.SetComponentData(f.v, n); Defense.KnockDown(em, f.v, now); }
                    else em.SetComponentData(f.v, n);
                }
                // What the engines landed on it this moment.
                if (_engineHit[index] > 0f)
                {
                    r.Health -= Combat.Hit(_engineHit[index], Combat.RaiderDefense(r.Kind));
                    hurt = true;
                }
                // No fighter at hand: it hits whoever else stands within reach.
                if (!hurt && !stunned && r.State == RaiderState.Approach) HitBystander(ref r, dt, now);
                if (r.Health <= 0f)
                {
                    Defeated(e, r, now);
                    continue;
                }
                if (hurt && r.Kind != RaiderKind.Chief && r.Health < r.MaxHealth * 0.3f && r.State == RaiderState.Approach)
                {
                    r.State = RaiderState.Flee; // badly hurt: it runs
                    r.HasPath = false;
                }
                if (hurt && r.LootCount > 0 && r.Health < r.MaxHealth * 0.3f)
                {
                    // Too hurt to hold on to what it stole: it drops it and runs.
                    StockpileOps.Drop(em, r.Loot, r.LootCount, r.Feet);
                    r.LootCount = 0;
                }

                // Snares and traps: whoever steps in one is down for a while.
                if (hurt || engaged || stunned) r.CaptureSeconds = 0f;
                if (stunned) { em.SetComponentData(e, r); continue; }
                if (TrapAt(r.Feet))
                {
                    r.CaptureSeconds = 0f;
                    r.StunnedUntil = now + 10.0;
                    em.SetComponentData(e, r);
                    continue;
                }

                if (engaged) { em.SetComponentData(e, r); continue; } // held in the fight
                if (em.HasComponent<OrcPatrol>(e))
                    PatrolWalk(e, ref r, colony, dt, now, ref world);
                else if (em.HasComponent<AtCamp>(e))
                    CampWalk(e, ref r, colony, dt, now, ref world);
                else if ((r.State == RaiderState.Flee || ByTheCamp(r.Position)) && em.HasComponent<Warband>(e) && !em.HasComponent<OnJourney>(e) && GoHome(e, ref r, now))
                {
                    // On its way home (or in the camp now).
                }
                else if (r.Kind == RaiderKind.Chief && r.State == RaiderState.Approach && !em.HasComponent<OnJourney>(e))
                {
                    if (TakeBanner(e, ref r, colony, banner, hurt, dt, now, ref world)) return;
                }
                else if (!Hunt(e, ref r, dt, now, ref world, fighters))
                {
                    // An orc of a travelling group: back to the road, or at the enemy where they met
                    // (BASE-2); one running home with the band fights there too, cornered.
                    bool journey = em.HasComponent<OnJourney>(e);
                    if ((r.State == RaiderState.Approach || journey) && Travel.Steer(em, e, r.Position, out int3 goal)) GoTo(e, ref r, goal, dt, now, ref world);
                    else if (!journey) Walk(e, ref r, colony, banner, dt, now, ref world);
                }
                float distance = math.distance(before, r.Position);
                r.Moving = distance > 0.0001f;
                r.Stride += distance * 3.4f;
                if (r.Carrying != Entity.Null && em.Exists(r.Carrying))
                {
                    // The captive goes where the captor goes.
                    VillagerBody b = em.GetComponentData<VillagerBody>(r.Carrying);
                    b.Position = r.Position;
                    em.SetComponentData(r.Carrying, b);
                }
                if (r.State == RaiderState.Gone)
                {
                    if (r.LootCount > 0)
                        ColonyLog.Post(em, $"Um orc fugiu com {r.LootCount} {ItemCatalog.Name(r.Loot).ToLowerInvariant()}.", MessageKind.Danger);
                    if (r.Carrying != Entity.Null && em.Exists(r.Carrying)) TakenToTheCamp(r.Carrying, now);
                    em.DestroyEntity(e);
                    continue;
                }
                em.SetComponentData(e, r);
            }
        }

        bool TrapAt(int3 cell)
        {
            Entity part = MechanicsApi.PartAt(EntityManager, cell);
            return part != Entity.Null && EntityManager.HasComponent<MechanicalPart>(part) && EntityManager.GetComponentData<MechanicalPart>(part).Kind == PartKind.Trap;
        }

        readonly List<(Entity v, float3 at)> _standing = new List<(Entity, float3)>();
        readonly List<(Entity v, float3 at)> _fallen = new List<(Entity, float3)>();

        /// <summary>An orc with no fighter on it hits the nearest villager standing within reach.</summary>
        void HitBystander(ref Raider r, float dt, double now)
        {
            EntityManager em = EntityManager;
            Entity best = Entity.Null;
            float bestD = Combat.MeleeReach;
            foreach (var p in _standing)
            {
                float d = math.distance(p.at, r.Position);
                if (d <= bestD && em.Exists(p.v) && !em.HasComponent<KnockedOut>(p.v)) { bestD = d; best = p.v; }
            }
            if (best == Entity.Null) return;
            var civilian = em.GetComponentData<Villager>(best);
            if (!Professions.Fights(civilian.Profession))
            {
                if (Defense.FacesThreat(em, best))
                {
                    r.Health -= Combat.Hit(0.65f, Combat.RaiderDefense(r.Kind)) * dt;
                    r.StruckBy = best;
                }
                Defense.WarnVictim(em, best, r.Position, "um orc", now);
            }
            FaceAndStrike(ref r, em.GetComponentData<VillagerBody>(best).Position, now);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(best);
            n.Health -= Combat.WoundRate(Combat.RaiderAttack(r.Kind), 1f, em.GetComponentData<Villager>(best).Stats.MaxHealth) * dt * Defense.Exposure(em, best, now);
            if (n.Health <= 0.1f) { n.Health = 0.1f; em.SetComponentData(best, n); Defense.KnockDown(em, best, now); }
            else em.SetComponentData(best, n);
        }

        static void FaceAndStrike(ref Raider r, float3 target, double now)
        {
            float3 delta = target - r.Position;
            r.Heading = math.atan2(delta.x, delta.z);
            r.StrikeUntil = now + 0.35;
        }

        /// <summary>Is a fighter standing near this fallen villager?</summary>
        static bool Defended(float3 at, List<(Entity v, float3 at, Profession p, Equipment gear)> fighters)
        {
            foreach (var f in fighters) if (math.distance(f.at, at) <= Combat.DefendRadius) return true;
            return false;
        }

        /// <summary>
        /// The fallen: the captor goes for anyone lying wounded and carries them off; any other orc
        /// goes for someone lying near with no fighter by them, and kills them. True while busy with
        /// that this frame (walking there, or at it); false to get on with the stockpiles.
        /// </summary>
        bool Hunt(Entity e, ref Raider r, float dt, double now, ref VoxelReader world, List<(Entity v, float3 at, Profession p, Equipment gear)> fighters)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<RaiderStep> steps = em.GetBuffer<RaiderStep>(e);
            if (r.State != RaiderState.Approach || r.Carrying != Entity.Null || _fallen.Count == 0) return StopHunting(ref r, steps);
            bool captor = r.Kind == RaiderKind.Captor;
            Entity prey = Entity.Null;
            float3 preyAt = default;
            float bestD = captor ? 48f : Combat.PreyRadius;
            foreach (var f in _fallen)
            {
                if (!em.Exists(f.v) || !em.HasComponent<KnockedOut>(f.v)) continue;
                float d = math.distance(f.at, r.Position);
                if (d > bestD) continue;
                if (!captor && Defended(f.at, fighters)) continue;
                bestD = d;
                prey = f.v;
                preyAt = f.at;
            }
            if (prey == Entity.Null || (prey == r.Prey && !r.Hunting && now < r.PreyRetryAt)) return StopHunting(ref r, steps);

            if (math.distance(r.Position.xz, preyAt.xz) <= 1.6f && math.abs(r.Position.y - preyAt.y) <= 2.5f)
            {
                r.Prey = prey;
                if (captor)
                {
                    r.WorkTimer += dt;
                    if (r.WorkTimer >= Combat.PickUpSeconds) Capture(e, ref r, prey, steps);
                    return true;
                }
                KnockedOut down = em.GetComponentData<KnockedOut>(prey);
                down.Finishing += dt;
                if (down.Finishing < Combat.FinishSeconds)
                {
                    em.SetComponentData(prey, down);
                    return true;
                }
                StopHunting(ref r, steps);
                Defense.Die(em, prey, "morto(a) pelos orcs enquanto estava caído(a) sem ninguém para defender");
                return true;
            }
            if (!r.Hunting || prey != r.Prey || now >= r.RepathAt)
            {
                r.Prey = prey;
                r.RepathAt = now + 2.0;
                r.WorkTimer = 0f;
                int3 feet = (int3)math.floor(preyAt + new float3(0f, 0.01f, 0f));
                _goals.Clear();
                Nav.WorkSpots(ref world, feet, _goals);
                _goals.Add(feet);
                if (!FindPath(r.Feet, ref world, steps, ref r))
                {
                    StopHunting(ref r, steps);
                    r.Prey = prey;
                    r.PreyRetryAt = now + 6.0; // no way there now: the piles, and a look again later
                    return false;
                }
                r.Hunting = true;
            }
            Step(ref r, steps, dt);
            if (r.Next >= steps.Length) r.RepathAt = now + 1.0; // as near as it gets: look again soon
            return true;
        }

        bool StopHunting(ref Raider r, DynamicBuffer<RaiderStep> steps)
        {
            if (r.Hunting)
            {
                r.Hunting = false;
                r.HasPath = false;
                steps.Clear();
                r.Next = 0;
            }
            r.Prey = Entity.Null;
            return false;
        }

        /// <summary>The captor picks a fallen villager up and runs for the camp with them.</summary>
        void Capture(Entity e, ref Raider r, Entity prey, DynamicBuffer<RaiderStep> steps)
        {
            EntityManager em = EntityManager;
            StopHunting(ref r, steps);
            em.RemoveComponent<KnockedOut>(prey);
            em.AddComponentData(prey, new Captive { Carrier = e });
            em.SetComponentData(prey, new PathState());
            r.Carrying = prey;
            r.WorkTimer = 0f;
            r.State = RaiderState.Flee;
            r.HasPath = false;
            Lives.OnTaken(em, prey); // H3-4: friends feel it
            ColonyLog.Post(em, $"Um orc sequestrador está levando {em.GetComponentData<Villager>(prey).Name}! Derrubem-no antes que fuja.", MessageKind.Danger, r.Feet, prey);
        }

        /// <summary>The captor got away some other way than the road home: the captive is held in
        /// the camp's cage, to be ransomed or rescued in time.</summary>
        void TakenToTheCamp(Entity v, double now)
        {
            EntityManager em = EntityManager;
            em.SetComponentData(v, new Captive { AtCamp = true, KillAt = now + Combat.CaptiveDays * WorldTime.DayLength });
            if (OrcCamps.Has(em, out _, out OrcCamp camp) && camp.Built)
            {
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Position = VillagerBody.Centre(OrcCamps.CageCell(em));
                em.SetComponentData(v, b);
            }
            int hours = (int)math.round(Combat.CaptiveDays * 24f);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} foi levado(a) para o acampamento orc! Pague o resgate ({Combat.RansomCoins} moedas) ou mande os lutadores em até {hours} horas, ou os orcs o(a) matam.", MessageKind.Danger, null, v);
        }

        /// <summary>Captives at the camp: a warning when time is short, death when it runs out. One
        /// whose captor is gone some other way is at the camp too.</summary>
        void UpdateCaptives(double now)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(Captive));
            if (q.IsEmpty) return;
            using var held = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in held)
            {
                if (!em.Exists(v)) continue;
                Captive c = em.GetComponentData<Captive>(v);
                if (!c.AtCamp)
                {
                    if (c.Carrier != Entity.Null && em.Exists(c.Carrier)) continue;
                    TakenToTheCamp(v, now);
                    continue;
                }
                if (now >= c.KillAt)
                {
                    Defense.Die(em, v, "morto(a) pelos orcs no acampamento, sem resgate");
                    continue;
                }
                if (!c.Warned && c.KillAt - now < WorldTime.DayLength / 4.0)
                {
                    c.Warned = true;
                    em.SetComponentData(v, c);
                    ColonyLog.Post(em, $"Restam poucas horas para resgatar {em.GetComponentData<Villager>(v).Name} do acampamento orc.", MessageKind.Danger, null, v);
                }
            }
        }

        /// <summary>Brought down: what it took drops where it fell, a captive with it (still wounded);
        /// the chief leaves its banner as a trophy. The camp counts one less.</summary>
        void Defeated(Entity e, in Raider r, double now)
        {
            EntityManager em = EntityManager;
            int3 at = r.Feet;
            if (r.LootCount > 0) StockpileOps.Drop(em, r.Loot, r.LootCount, at);
            Deeds.Add(em, r.StruckBy, DeedKind.Beaten);
            if (r.Carrying != Entity.Null && em.Exists(r.Carrying))
            {
                Entity v = r.Carrying;
                em.RemoveComponent<Captive>(v);
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Position = VillagerBody.Centre(at);
                em.SetComponentData(v, b);
                Defense.KnockDown(em, v, now);
            }
            if (r.Kind == RaiderKind.Chief)
            {
                StockpileOps.Drop(em, Item.Trophy, 1, at);
                ColonyLog.Post(em, "O chefe orc foi derrotado, deixando o estandarte: um troféu para a vila!", MessageKind.Goal, at);
                TownStances.OnVictory(em);
            }
            else ColonyLog.Post(em, r.LootCount > 0 ? "Um orc foi morto e largou o que roubou." : "Um orc foi morto.", MessageKind.Danger, at);
            // The camp has one warrior less (the chief: a new one in some days), wherever it fell.
            OrcCamps.Fallen(em, r.Kind, now);
            em.DestroyEntity(e);
        }

        // Only a chief occupies the banner. A looter walking past it cannot end the game.
        bool TakeBanner(Entity e, ref Raider r, Entity colony, int3 banner, bool hurt, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            if (math.distance(r.Position, VillagerBody.Centre(banner)) > 1.5f)
            {
                r.CaptureSeconds = 0f;
                var steps = em.GetBuffer<RaiderStep>(e);
                if (r.HasGate && r.Next >= steps.Length)
                {
                    ForceGate(ref r, dt, now);
                    return false;
                }
                if (!r.HasPath || r.Next >= steps.Length || now >= r.RepathAt)
                {
                    _goals.Clear();
                    _goals.Add(banner);
                    r.RepathAt = now + 3.0;
                    r.HasGate = false;
                    if (!FindPath(r.Feet, ref world, steps, ref r) && !ToTheGate(ref world, steps, ref r)
                        && !BreakIn(ref r, banner, 3f, ref world) && !ComeCloser(ref r, banner, steps, ref world))
                    {
                        r.State = RaiderState.Flee;
                        r.HasPath = false;
                        return false;
                    }
                }
                Step(ref r, steps, dt);
                return false;
            }
            if (hurt) return false;
            if (r.CaptureSeconds == 0f)
                ColonyLog.Post(em, $"O chefe está tomando o estandarte! Interrompa a captura em {Combat.BannerHoldSeconds:0} segundos.", MessageKind.Danger, banner);
            r.CaptureSeconds += dt;
            if (r.CaptureSeconds < Combat.BannerHoldSeconds) return false;
            em.SetComponentData(e, r);
            em.AddComponentData(colony, new ColonyDefeat { At = now });
            ColonyClock clock = em.GetComponentData<ColonyClock>(colony);
            clock.TimeScale = 0f;
            em.SetComponentData(colony, clock);
            ColonyLog.Post(em, "O estandarte foi tomado pelos orcs. A vila caiu.", MessageKind.Danger, banner);
            return true;
        }

        void RoutePatrols()
        {
            int count = _patrolRoutes.Count;
            if (count == 1)
            {
                var route = _patrolRoutes[0];
                if (!EntityManager.HasComponent<OrcPatrol>(route.entity)) return;
                VoxelReader world = VoxelReader.Create(EntityManager);
                var steps = EntityManager.GetBuffer<RaiderStep>(route.entity);
                var raider = EntityManager.GetComponentData<Raider>(route.entity);
                _goals.Clear();
                _goals.Add(route.to);
                steps.Clear();
                raider.HasPath = FindPath(route.from, ref world, steps, ref raider);
                EntityManager.SetComponentData(route.entity, raider);
                return;
            }
            using var inputs = new NativeArray<NavBatchRequest>(count, Allocator.TempJob);
            using var destinations = new NativeArray<int3>(count, Allocator.TempJob);
            using var paths = new NativeArray<int3>(count * NavBatch.DefaultMaxPathLength, Allocator.TempJob);
            using var results = new NativeArray<NavBatchResult>(count, Allocator.TempJob);
            var requests = inputs;
            var goals = destinations;
            for (int i = 0; i < count; i++)
            {
                requests[i] = new NavBatchRequest { Start = _patrolRoutes[i].from, GoalOffset = i, GoalCount = 1 };
                goals[i] = _patrolRoutes[i].to;
            }
            var view = VoxelReader.Create(EntityManager).ForJobs(GetBufferLookup<VoxelCell>(true));
            NavBatch.Schedule(view, inputs, destinations, paths, results, dependency: Dependency).Complete();
            for (int i = 0; i < count; i++)
            {
                Entity e = _patrolRoutes[i].entity;
                if (!EntityManager.HasComponent<OrcPatrol>(e)) continue;
                var result = results[i];
                Raider r = EntityManager.GetComponentData<Raider>(e);
                var steps = EntityManager.GetBuffer<RaiderStep>(e);
                steps.Clear();
                for (int j = 0; j < result.PathLength; j++)
                    steps.Add(new RaiderStep { Cell = paths[result.PathOffset + j] });
                r.Next = 0;
                r.HasPath = result.Found != 0;
                EntityManager.SetComponentData(e, r);
            }
        }

        /// <summary>Patrols circle their camp and react if they spot a villager nearby.</summary>
        void PatrolWalk(Entity e, ref Raider r, Entity colony, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            OrcPatrol p = em.GetComponentData<OrcPatrol>(e);
            DynamicBuffer<RaiderStep> steps = em.GetBuffer<RaiderStep>(e);

            // Spot nearby villagers: provoke camp and chase.
            Entity seen = Entity.Null;
            float bestD = 14f;
            int3 seenCell = default;
            foreach (var s in _standing)
            {
                float d = math.distance(s.at, r.Position);
                if (d < bestD) { bestD = d; seen = s.v; seenCell = (int3)math.floor(s.at); }
            }
            if (seen != Entity.Null)
            {
                if (!p.Seeing)
                {
                    // A sighting (counted as it begins) makes the camp more alert.
                    p.Seeing = true;
                    em.SetComponentData(e, p);
                    if (OrcCamps.Has(em, out Entity home, out OrcCamp camp))
                    {
                        OrcCamps.AddAlert(ref camp, CampRules.AlertPerSighting);
                        em.SetComponentData(home, camp);
                    }
                }
                if (now >= r.RepathAt)
                {
                    r.RepathAt = now + 1.5;
                    _patrolRoutes.Add((e, r.Feet, seenCell));
                    return;
                }
                Step(ref r, steps, dt);
                return;
            }

            if (p.Seeing)
            {
                p.Seeing = false;
                em.SetComponentData(e, p);
            }
            // Otherwise roam around camp.Location.
            if (!r.HasPath || r.Next >= steps.Length)
            {
                if (now < r.RepathAt) return;
                r.RepathAt = now + 1.0;
                p.Angle += 0.9f;
                em.SetComponentData(e, p);
                int2 targetXZ = p.Home + (int2)math.round(new float2(math.cos(p.Angle), math.sin(p.Angle)) * 12f);
                if (Nav.TryStandNear(ref world, targetXZ, r.Feet.y, 10, out int3 goal))
                {
                    _patrolRoutes.Add((e, r.Feet, goal));
                    return;
                }
            }
            Step(ref r, steps, dt);
        }

        /// <summary>To the nearest pile with something in it; there, take what it can carry; then back
        /// home and away. With no way in: a climber puts up a ladder, a digger opens the wall,
        /// anyone else gives up and goes.</summary>
        void Walk(Entity e, ref Raider r, Entity colony, int3 banner, float dt, double now, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<RaiderStep> steps = em.GetBuffer<RaiderStep>(e);
            if (r.State == RaiderState.Approach && r.Next >= steps.Length && r.HasGate)
            {
                ForceGate(ref r, dt, now);
                return;
            }
            if (r.State == RaiderState.Approach) SmashNearby(ref r, now);
            if (r.State == RaiderState.Approach && r.Next >= steps.Length)
            {
                // Arrived (or no path yet): at a pile, steal; else plan the way to one.
                Entity pile = NearestPileWithItems(r.Position, out int3 pileCell);
                // Empty stockpiles do not make a raid vanish at the edge of the map.
                int3 destination = pile == Entity.Null ? banner : pileCell;
                if (math.distance(r.Position, VillagerBody.Centre(destination)) < 1.8f)
                {
                    if (pile == Entity.Null) { r.State = RaiderState.Flee; r.HasPath = false; }
                    else Steal(ref r, pile);
                }
                else if (now >= r.RepathAt)
                {
                    r.RepathAt = now + 4.0;
                    _goals.Clear();
                    Nav.WorkSpots(ref world, destination, _goals);
                    _goals.Add(destination);
                    if (!FindPath(r.Feet, ref world, steps, ref r) && !ToTheGate(ref world, steps, ref r)
                        && !BreakIn(ref r, destination, 4f, ref world) && !ComeCloser(ref r, destination, steps, ref world))
                    {
                        r.State = RaiderState.Flee;
                        r.HasPath = false;
                    }
                }
            }
            if (r.State == RaiderState.Flee && !r.HasPath)
            {
                _goals.Clear();
                _goals.Add(r.Home);
                if (!FindPath(r.Feet, ref world, steps, ref r) || r.Feet.Equals(r.Home)) { r.State = RaiderState.Gone; return; }
            }
            if (r.Next < steps.Length) Step(ref r, steps, dt);
            else if (r.State == RaiderState.Flee) r.State = RaiderState.Gone; // home: away into the wild
        }

        /// <summary>Walks to a cell (as near as it can get), planning again now and then; there, it stands.</summary>
        void GoTo(Entity e, ref Raider r, int3 goal, float dt, double now, ref VoxelReader world)
        {
            DynamicBuffer<RaiderStep> steps = EntityManager.GetBuffer<RaiderStep>(e);
            if (math.distance(r.Position.xz, VillagerBody.Centre(goal).xz) <= Combat.MeleeReach * 0.5f && math.abs(r.Position.y - goal.y) <= 2.5f) return;
            if (!r.HasPath || r.Next >= steps.Length || now >= r.RepathAt)
            {
                r.RepathAt = now + 1.5;
                _goals.Clear();
                Nav.WorkSpots(ref world, goal, _goals);
                _goals.Add(goal);
                if (!FindPath(r.Feet, ref world, steps, ref r)) { r.HasPath = false; return; }
            }
            Step(ref r, steps, dt);
        }

        static void Step(ref Raider r, DynamicBuffer<RaiderStep> steps, float dt)
        {
            float budget = Combat.RaiderSpeed * dt;
            while (budget > 0f && r.Next < steps.Length)
            {
                float3 target = VillagerBody.Centre(steps[r.Next].Cell);
                float3 d = target - r.Position;
                float dist = math.length(d);
                if (dist <= budget) { r.Position = target; budget -= dist; r.Next++; }
                else { r.Position += d / dist * budget; budget = 0f; }
                if (math.lengthsq(d.xz) > 1e-6f) r.Heading = math.atan2(d.x, d.z);
            }
        }

        /// <summary>No way in and no wall within arm's reach yet: it walks as near the target as it
        /// can get, along the line between them, and breaks in from there.</summary>
        bool ComeCloser(ref Raider r, int3 target, DynamicBuffer<RaiderStep> steps, ref VoxelReader world)
        {
            float2 back = math.normalizesafe((float2)(r.Feet.xz - target.xz));
            float far = math.distance((float2)r.Feet.xz, (float2)target.xz);
            for (int tries = 0, d = 3; tries < 8 && d < far - 2f; tries++, d += 3)
            {
                if (!Nav.TryStandNear(ref world, target.xz + (int2)math.round(back * d), target.y, 3, out int3 near)) continue;
                _goals.Clear();
                _goals.Add(near);
                if (FindPath(r.Feet, ref world, steps, ref r)) return true;
            }
            return false;
        }

        /// <summary>No way round: is there one through a door or gate? Then it walks up to the first
        /// one shut in its path and forces it (ForceGate).</summary>
        bool ToTheGate(ref VoxelReader world, DynamicBuffer<RaiderStep> steps, ref Raider r)
        {
            world.Barred = false;
            bool through = FindPath(r.Feet, ref world, steps, ref r);
            world.Barred = true;
            if (!through) return false;
            for (int i = 0; i < steps.Length; i++)
            {
                if (!world.IsBarrier(steps[i].Cell)) continue;
                r.Gate = steps[i].Cell;
                r.HasGate = true;
                r.ForceTimer = 0f;
                steps.ResizeUninitialized(i);
                return true;
            }
            // Nothing shut on the way after all (it was forced meanwhile): walk it.
            return true;
        }

        /// <summary>At a shut door or gate: seconds of work, then it is broken and stands open until
        /// a villager mends it.</summary>
        void ForceGate(ref Raider r, float dt, double now)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(MechanicsState));
            MechanicsState state = q.GetSingleton<MechanicsState>();
            if (!state.Barriers.Contains(r.Gate) || !state.Occupancy.TryGetValue(r.Gate, out Entity part) || !em.Exists(part))
            {
                r.HasGate = false; // another raider got through first
                r.RepathAt = now;
                return;
            }
            MechanicalPart gate = em.GetComponentData<MechanicalPart>(part);
            if (r.ForceTimer == 0f)
                ColonyLog.Attack(em, gate.Kind == PartKind.Gate ? "Os orcs estão arrombando o portão!" : "Os orcs estão arrombando uma porta!", r.Gate);
            FaceAndStrike(ref r, VillagerBody.Centre(r.Gate), now);
            r.ForceTimer += dt;
            if (r.ForceTimer < PartCatalog.ForceSeconds(gate.Kind, gate.OpeningStyle)) return;
            Wreckage.Break(em, part);
            Wreckage.SyncBarriers(em);
            r.HasGate = false;
            r.RepathAt = now;
        }

        /// <summary>Raiders wreck what they pass: a bed, a table, a chair within arm's reach.</summary>
        void SmashNearby(ref Raider r, double now)
        {
            if (now < r.SmashAt) return;
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(MechanicsState));
            if (q.IsEmpty) return;
            MechanicsState state = q.GetSingleton<MechanicsState>();
            int3 feet = r.Feet;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = 0; dy <= 1; dy++)
            {
                int3 cell = feet + new int3(dx, dy, dz);
                if (!state.Occupancy.TryGetValue(cell, out Entity part) || !em.Exists(part)) continue;
                PartKind kind = em.GetComponentData<MechanicalPart>(part).Kind;
                if (PartCatalog.Bars(kind) || !Wreckage.Break(em, part)) continue;
                r.SmashAt = now + 3.0;
                FaceAndStrike(ref r, VillagerBody.Centre(cell), now);
                if (!_toldOfWreckage)
                {
                    _toldOfWreckage = true;
                    ColonyLog.Post(em, "Os orcs estão quebrando o que encontram pela frente.", MessageKind.Danger, cell);
                }
                return;
            }
        }

        bool _toldOfWreckage;
        double _nextBarrierSync;

        bool FindPath(int3 from, ref VoxelReader world, DynamicBuffer<RaiderStep> steps, ref Raider r)
        {
            if (!Nav.FindPath(ref world, from, _goals, _path)) return false;
            steps.Clear();
            foreach (int3 c in _path) steps.Add(new RaiderStep { Cell = c });
            r.Next = 0;
            r.HasPath = true;
            return true;
        }

        Entity NearestPileWithItems(float3 at, out int3 cell)
        {
            EntityManager em = EntityManager;
            cell = default;
            Entity best = Entity.Null;
            float bestD = float.MaxValue;
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
            {
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(p);
                int full = -1;
                for (int i = 0; i < slots.Length && full < 0; i++) if (slots[i].Count > 0) full = i;
                if (full < 0) continue;
                Stockpile pile = em.GetComponentData<Stockpile>(p);
                int3 goal = pile.Container != Entity.Null ? pile.Min : pile.SlotCell(full);
                float d = math.distancesq(at, goal);
                if (d < bestD) { bestD = d; best = p; cell = goal; }
            }
            return best;
        }

        /// <summary>Take the fullest stack's worth it can carry (up to six) and turn for home.</summary>
        void Steal(ref Raider r, Entity pile)
        {
            EntityManager em = EntityManager;
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
            int best = -1;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Count > 0 && (best < 0 || ItemCatalog.Value(slots[i].Item) * slots[i].Count > ItemCatalog.Value(slots[best].Item) * slots[best].Count)) best = i;
            if (best >= 0)
            {
                Item item = slots[best].Item;
                int took = StockpileOps.Withdraw(slots, item, r.Kind == RaiderKind.Chief ? 10 : 6);
                r.Loot = item;
                r.LootCount = took; // the stock's total is recounted from the piles
            }
            r.State = RaiderState.Flee;
            r.HasPath = false;
        }

        /// <summary>No way to the pile: a climber sets a ladder against the wall in its way, a digger
        /// opens it (wood quickly, stone slowly). False when this raider cannot.</summary>
        bool BreakIn(ref Raider r, int3 target, float seconds, ref VoxelReader world)
        {
            EntityManager em = EntityManager;
            // The first built block between it and the target, at body height. With none, and the
            // target on its own level, whatever ground stands in the way: nothing seals a village in.
            float3 dir = math.normalizesafe((float3)(target - r.Feet) * new float3(1, 0, 1));
            int3 wall = default;
            bool found = false;
            for (int pass = 0; pass < 2 && !found; pass++)
            {
                if (pass == 1 && math.abs(target.y - r.Feet.y) > 2) break;
                for (int step = 1; step <= 6 && !found; step++)
                {
                    int3 c = (int3)math.floor(r.Position + dir * step);
                    for (int h = 0; h < CharacterScale.BodyCells; h++)
                    {
                        int3 v = new int3(c.x, r.Feet.y + h, c.z);
                        if (world.IsSolid(v) && (pass == 1 || !Exploration.IsNaturalGround(world.Block(v)))) { wall = v; found = true; break; }
                    }
                }
            }
            if (!found) return false;
            DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
            if (r.Kind == RaiderKind.Climber)
            {
                // A ladder up the wall's face, on its own side.
                int top = wall.y;
                while (top < wall.y + 8 && world.IsSolid(new int3(wall.x, top + 1, wall.z))) top++;
                int3 face = wall - (int3)math.round(dir);
                face.y = r.Feet.y;
                Entity colony = Colony.Ensure(em);
                if (!em.HasBuffer<RaidEdit>(colony))
                {
                    em.AddBuffer<RaidEdit>(colony);
                    edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
                }
                int rungs = 0;
                for (int y = face.y; y <= top + 1; y++)
                {
                    var v = new int3(face.x, y, face.z);
                    if (world.Block(v) != BlockIds.Air) continue;
                    edits.Add(new VoxelEditRequest { Voxel = v, Block = BlockIds.Ladder });
                    em.GetBuffer<RaidEdit>(colony).Add(new RaidEdit { Voxel = v });
                    rungs++;
                }
                if (rungs > 0) return true;
                // The ladder is up and there is still no way: it breaks through like the rest.
            }
            // Everyone breaks walls; the digger several times faster. Wood gives way long before stone.
            if (!_toldOfBreach)
            {
                _toldOfBreach = true;
                ColonyLog.Attack(em, "Os orcs estão derrubando a muralha!", wall);
            }
            r.WorkTimer += seconds; // time since the last try
            if (r.WorkTimer < Combat.DigSeconds(world.Block(wall)) * (r.Kind == RaiderKind.Digger ? 1f : Combat.UnskilledDigging)) return true;
            r.WorkTimer = 0f;
            // A doorway its whole body fits through.
            for (int h = 0; h < CharacterScale.BodyCells; h++)
            {
                var v = new int3(wall.x, r.Feet.y + h, wall.z);
                if (world.IsSolid(v)) edits.Add(new VoxelEditRequest { Voxel = v, Block = BlockIds.Air });
            }
            return true;
        }

        bool _toldOfBreach;

        /// <summary>When the raid is over, the raiders' ladders come down.</summary>
        void CleanUpRaidEdits(Entity colony)
        {
            EntityManager em = EntityManager;
            if (!em.HasBuffer<RaidEdit>(colony) || em.GetBuffer<RaidEdit>(colony).Length == 0) return;
            using NativeArray<RaidEdit> placed = em.GetBuffer<RaidEdit>(colony).ToNativeArray(Allocator.Temp);
            em.GetBuffer<RaidEdit>(colony).Clear();
            DynamicBuffer<VoxelEditRequest> edits = em.GetBuffer<VoxelEditRequest>(SystemAPI.GetSingletonEntity<VoxelWorldState>());
            VoxelReader world = VoxelReader.Create(em);
            foreach (RaidEdit e in placed)
                if (!world.IsLoaded(e.Voxel)) em.GetBuffer<RaidEdit>(colony).Add(e);
                else if (world.Block(e.Voxel) == BlockIds.Ladder) edits.Add(new VoxelEditRequest { Voxel = e.Voxel, Block = BlockIds.Air });
        }

        // ------------------------------------------------------------------ the knocked down

        void RecoverKnockedOut(double now)
        {
            EntityManager em = EntityManager;
            using var q = em.CreateEntityQuery(typeof(KnockedOut));
            if (q.IsEmpty) return;
            using var down = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in down)
            {
                if (!em.Exists(v)) continue;
                if (now >= em.GetComponentData<KnockedOut>(v).DiesAt)
                {
                    Defense.Die(em, v, "não resistiu aos ferimentos, sem tratamento");
                    continue;
                }
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Sleeping = true; // lying where they fell
                em.SetComponentData(v, b);
            }
        }
    }
}
