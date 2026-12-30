using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Who works a siege engine and what it is set to. A ballista takes one villager, who
    /// loads and shoots at the nearest raider in sight. A catapult takes two, a loader and a
    /// shooter, and drops its stone on the patch of ground the player marked. Nothing shoots
    /// without its crew standing at it. Values are saved.</summary>
    public struct EngineCrew : IComponentData
    {
        /// <summary>Villager ids; 0 for nobody. The loader is the catapult's second hand.</summary>
        public int Shooter, Loader;
        public int3 Aim;
        public bool HasAim;
        /// <summary>When the next shot is loaded.</summary>
        public double ReadyAt;
        /// <summary>The last shot: when it left and from where, where it is going and when it
        /// lands. It strikes whoever is there when it lands (Flying until then), so a raider that
        /// has moved off is missed. Not saved: a shot in the air is lost with the game.</summary>
        public double ShotAt, LandsAt;
        public float3 ShotFrom, ShotTo;
        public bool HasShot, Flying;

        /// <summary>Blocks a second the bolt and the stone fly at.</summary>
        public const float BoltSpeed = 30f, StoneSpeed = 13f;
        /// <summary>How near where it was aimed a raider must still be for the bolt to strike.</summary>
        public const float BoltSplash = 1.2f;
    }

    public static class SiegeEngines
    {
        /// <summary>How far round the mark a catapult's stone hurts.</summary>
        public const float AimRadius = 2.5f;
        /// <summary>A crew member this close to the engine is at their post.</summary>
        public const float CrewReach = 3.5f;
        /// <summary>An engineer this close teaches the crew: they learn twice as fast.</summary>
        public const float TeacherReach = 8f;
        /// <summary>A catapult's stone is spread over a patch: less to each than a ballista's bolt.</summary>
        public const float CatapultSpread = 0.5f;

        public static bool Is(PartKind kind) => kind == PartKind.Ballista || kind == PartKind.Catapult;
        public static int CrewSize(PartKind kind) => kind == PartKind.Catapult ? 2 : 1;
        public static float BaseReload(PartKind kind) => kind == PartKind.Catapult ? 9f : 4f;
        public static float3 Muzzle(in MechanicalPart part) => (float3)part.Anchor + new float3(1f, 1f, 1f);

        public static EngineCrew CrewOf(EntityManager em, Entity part) =>
            em.HasComponent<EngineCrew>(part) ? em.GetComponentData<EngineCrew>(part) : default;

        public static void SetCrew(EntityManager em, Entity part, EngineCrew crew)
        {
            if (em.HasComponent<EngineCrew>(part)) em.SetComponentData(part, crew);
            else em.AddComponentData(part, crew);
        }

        /// <summary>Put a villager on an engine, or take them off it (the same call again). One engine
        /// each; a full crew gives up its longest-standing hand.</summary>
        public static void Toggle(EntityManager em, Entity part, int villagerId)
        {
            PartKind kind = em.GetComponentData<MechanicalPart>(part).Kind;
            EngineCrew crew = CrewOf(em, part);
            if (crew.Shooter == villagerId) { crew.Shooter = crew.Loader; crew.Loader = 0; SetCrew(em, part, crew); return; }
            if (crew.Loader == villagerId) { crew.Loader = 0; SetCrew(em, part, crew); return; }
            Entity hand = ColonyLog.Find(em, villagerId);
            if (hand != Entity.Null && DirectOrders.Refusal(em, hand, em.GetComponentData<MechanicalPart>(part).Anchor) != null) return; // M-007
            using (var q = em.CreateEntityQuery(typeof(EngineCrew)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity other in all)
                {
                    EngineCrew theirs = em.GetComponentData<EngineCrew>(other);
                    if (theirs.Shooter == villagerId) { theirs.Shooter = theirs.Loader; theirs.Loader = 0; }
                    else if (theirs.Loader == villagerId) theirs.Loader = 0;
                    else continue;
                    em.SetComponentData(other, theirs);
                }
            crew = CrewOf(em, part);
            if (crew.Shooter == 0) crew.Shooter = villagerId;
            else if (CrewSize(kind) == 2 && crew.Loader == 0) crew.Loader = villagerId;
            else if (CrewSize(kind) == 2) { crew.Shooter = crew.Loader; crew.Loader = villagerId; }
            else crew.Shooter = villagerId;
            SetCrew(em, part, crew);
        }

        /// <summary>The engine a villager is on the crew of, and which hand they are (0 shooter, 1 loader).</summary>
        public static Entity EngineOf(EntityManager em, int villagerId, out int seat)
        {
            seat = 0;
            if (villagerId == 0) return Entity.Null;
            using var q = em.CreateEntityQuery(typeof(EngineCrew), typeof(MechanicalPart));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity part in all)
            {
                EngineCrew crew = em.GetComponentData<EngineCrew>(part);
                if (crew.Shooter == villagerId) return part;
                if (crew.Loader == villagerId) { seat = 1; return part; }
            }
            return Entity.Null;
        }

        /// <summary>Can the catapult reach this patch of ground?</summary>
        public static bool InRange(in MechanicalPart part, int3 cell) => InRange(part, cell, Combat.EngineReach(part.Kind));

        /// <summary>H2-6: com o alcance desta máquina (mão do mestre, lente: Engineers.Reach).</summary>
        public static bool InRange(in MechanicalPart part, int3 cell, float reach)
        {
            float d = math.distance(Muzzle(part), VillagerBody.Centre(cell));
            return d <= reach && d >= Combat.EngineMinReach(part.Kind);
        }

        /// <summary>What a villager has learned of working engines: kept like a trade's experience,
        /// whatever their trade (an engineer's own experience when that is their trade).</summary>
        public static int Handling(EntityManager em, Entity v)
        {
            Villager who = em.GetComponentData<Villager>(v);
            if (who.Profession == Profession.Engineer) return who.Experience;
            return em.HasComponent<TradeExperience>(v) ? em.GetComponentData<TradeExperience>(v).Get(Profession.Engineer) : 0;
        }

        public static void Practise(EntityManager em, Entity v, int points)
        {
            Villager who = em.GetComponentData<Villager>(v);
            if (who.Profession == Profession.Engineer)
            {
                who.Experience += points;
                em.SetComponentData(v, who);
                return;
            }
            if (!em.HasComponent<TradeExperience>(v)) return;
            TradeExperience kept = em.GetComponentData<TradeExperience>(v);
            kept.Set(Profession.Engineer, kept.Get(Profession.Engineer) + points);
            em.SetComponentData(v, kept);
        }

        /// <summary>Seconds to load a shot: a stronger and more practised hand is quicker.</summary>
        public static float ReloadSeconds(EntityManager em, PartKind kind, Entity loader)
        {
            Villager who = em.GetComponentData<Villager>(loader);
            float muscle = math.clamp(1f + (who.Stats.Muscle - 35) / 100f, 0.75f, 1.35f);
            float practice = 1f + 0.15f * TradeLevels.Handling(Handling(em, loader));
            return BaseReload(kind) / (muscle * practice);
        }

        /// <summary>How much farther a ballista reaches in the hands of someone who has been an archer.</summary>
        public static float AimBonus(EntityManager em, Entity shooter)
        {
            Villager who = em.GetComponentData<Villager>(shooter);
            int archery = who.Profession == Profession.Archer ? who.Experience
                : em.HasComponent<TradeExperience>(shooter) ? em.GetComponentData<TradeExperience>(shooter).Get(Profession.Archer) : 0;
            return TradeLevels.Archery(archery) + 0.5f * TradeLevels.Handling(Handling(em, shooter));
        }

        /// <summary>Is this crew member on their feet at the engine?</summary>
        public static bool AtPost(EntityManager em, in MechanicalPart part, int villagerId, out Entity v)
        {
            v = villagerId == 0 ? Entity.Null : ColonyLog.Find(em, villagerId);
            if (v == Entity.Null || !em.Exists(v) || !em.HasComponent<VillagerBody>(v)) return false;
            if (em.HasComponent<KnockedOut>(v) || em.HasComponent<Captive>(v) || em.HasComponent<OnJourney>(v)) return false;
            return math.distance(em.GetComponentData<VillagerBody>(v).Position, Muzzle(part)) <= CrewReach;
        }

        /// <summary>The whole crew at their posts: the one who loads (the catapult's second hand,
        /// the ballista's only one) and the one who shoots.</summary>
        public static bool Manned(EntityManager em, in MechanicalPart part, in EngineCrew crew, out Entity loader, out Entity shooter)
        {
            loader = Entity.Null;
            if (!AtPost(em, part, crew.Shooter, out shooter)) return false;
            if (CrewSize(part.Kind) == 1) { loader = shooter; return true; }
            return AtPost(em, part, crew.Loader, out loader);
        }

        /// <summary>Is an engineer near enough to teach this engine's crew?</summary>
        public static bool Taught(EntityManager em, in MechanicalPart part)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody));
            using var all = q.ToEntityArray(Allocator.Temp);
            float3 at = Muzzle(part);
            foreach (Entity v in all)
            {
                Villager who = em.GetComponentData<Villager>(v);
                if (who.Profession != Profession.Engineer || who.IsTrader || em.HasComponent<KnockedOut>(v)) continue;
                if (math.distance(em.GetComponentData<VillagerBody>(v).Position, at) <= TeacherReach) return true;
            }
            return false;
        }
    }
}
