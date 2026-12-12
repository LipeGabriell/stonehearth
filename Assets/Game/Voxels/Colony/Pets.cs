using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A pet: a wild rabbit a villager took in. It follows its owner at a little distance,
    /// waits by the bed at night, and lifts its owner's mood when they rest together.</summary>
    public struct Pet : IComponentData
    {
        public FixedString32Bytes Name;
        /// <summary>Villager.Id of its owner (0: it stays by the banner).</summary>
        public int OwnerId;
        public float3 Position;
        public float Heading;
        public float Phase;
        public bool Moving;
    }

    /// <summary>What the trapper does with a catch: let it go (the default), bring it home as a
    /// pet for someone who has none, or (only if the player says so) meat.</summary>
    public enum CatchPolicy : byte { Release, Pet, Meat }

    public struct TrapperRules : IComponentData
    {
        public CatchPolicy Policy;

        public static CatchPolicy Of(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(TrapperRules));
            return q.IsEmpty ? CatchPolicy.Release : q.GetSingleton<TrapperRules>().Policy;
        }

        public static void Set(EntityManager em, CatchPolicy policy)
        {
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<TrapperRules>(colony)) em.SetComponentData(colony, new TrapperRules { Policy = policy });
            else em.AddComponentData(colony, new TrapperRules { Policy = policy });
        }
    }

    public static class Pets
    {
        public const float Speed = 2.6f;
        /// <summary>How close it keeps to its owner (never inside them).</summary>
        public const float Keep = 1.4f;

        static readonly string[] Names = { "Pipoca", "Algodão", "Biscoito", "Bolota", "Pingo", "Farofa", "Nuvem", "Paçoca", "Tico", "Mel" };

        public static Entity PetOf(EntityManager em, int ownerId)
        {
            using var q = em.CreateEntityQuery(typeof(Pet));
            using var pets = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in pets) if (em.GetComponentData<Pet>(p).OwnerId == ownerId) return p;
            return Entity.Null;
        }

        /// <summary>Take in a rabbit from the region the villager is in (one pet each; the region's
        /// wild count goes down by one). Null when there is none to take in.</summary>
        public static Entity Adopt(EntityManager em, Entity villager, out string why)
        {
            why = null;
            Villager v = em.GetComponentData<Villager>(villager);
            if (PetOf(em, v.Id) != Entity.Null) { why = "já tem um mascote"; return Entity.Null; }
            float3 at = em.GetComponentData<VillagerBody>(villager).Position;
            int2 region = Regions.Of((int2)math.floor(at.xz));
            if (!Fauna.Take(em, Colony.Ensure(em), region, deer: false)) { why = "não há coelhos por perto"; return Entity.Null; }
            Entity e = em.CreateEntity(typeof(Pet));
            em.SetName(e, "Pet");
            var pet = new Pet { OwnerId = v.Id, Position = at + new float3(Keep, 0, 0), Phase = v.Id };
            pet.Name.CopyFromTruncated(Names[(int)((uint)v.Id * 2654435761u % (uint)Names.Length)]);
            em.SetComponentData(e, pet);
            ColonyLog.Post(em, $"{v.Name} adotou um coelhinho: {pet.Name}.", MessageKind.Villager, null, villager);
            return e;
        }

        /// <summary>Each pet trots to a spot a little behind its owner (by the bed when they sleep),
        /// only onto cells a body could stand in, and never closer than <see cref="Keep"/>.</summary>
        public static void Follow(EntityManager em, float dt, ref VoxelReader world)
        {
            using var q = em.CreateEntityQuery(typeof(Pet));
            using var pets = q.ToEntityArray(Allocator.Temp);
            if (pets.Length == 0) return;
            foreach (Entity e in pets)
            {
                Pet p = em.GetComponentData<Pet>(e);
                Entity owner = ColonyLog.Find(em, p.OwnerId);
                float3 goal;
                float3 ownerAt = default;
                bool hasOwner = owner != Entity.Null && em.Exists(owner);
                if (hasOwner)
                {
                    VillagerBody b = em.GetComponentData<VillagerBody>(owner);
                    ownerAt = b.Position;
                    float3 behind = new float3(-math.sin(b.Heading), 0, -math.cos(b.Heading)) * (Keep + 0.3f);
                    goal = b.Position + behind;
                }
                else
                {
                    using var bq = em.CreateEntityQuery(typeof(ColonyBanner));
                    if (bq.IsEmpty) continue;
                    goal = (float3)bq.GetSingleton<ColonyBanner>().Cell + new float3(1.5f, 0, 1.5f);
                }
                float3 d = goal - p.Position;
                float dist = math.length(d.xz);
                p.Moving = dist > 0.3f;
                if (dist > 0.3f)
                {
                    float3 next = p.Position + new float3(d.x, 0, d.z) / dist * math.min(dist, Speed * dt);
                    // Only where a body could stand (not into walls or furniture); else wait there.
                    var cell = (int3)math.floor(next);
                    if (world.IsLoaded(cell) && !world.IsSolid(cell) && !world.HasObject(cell) && world.IsSolid(cell - new int3(0, 1, 0)))
                        p.Position = new float3(next.x, cell.y, next.z);
                    else if (dist > 12f)
                        p.Position = goal; // far behind or stuck: it hops over to its owner
                    p.Heading = math.atan2(d.x, d.z);
                    p.Phase += dt * 9f;
                }
                if (dist > 40f) p.Position = goal;
                // Never inside its owner: if they come too close, it hops aside.
                if (hasOwner)
                {
                    float2 away = p.Position.xz - ownerAt.xz;
                    float gap = math.length(away);
                    if (gap < 0.9f)
                    {
                        float2 dir = gap > 1e-3f ? away / gap : new float2(1, 0);
                        p.Position.xz = ownerAt.xz + dir * 0.9f;
                    }
                }
                em.SetComponentData(e, p);
            }
        }

        /// <summary>A pet brought home by the trapper: for the first villager without one.</summary>
        public static Entity GiveCaught(EntityManager em, float3 at)
        {
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Villager villager = em.GetComponentData<Villager>(v);
                if (villager.IsTrader || PetOf(em, villager.Id) != Entity.Null) continue;
                Entity e = em.CreateEntity(typeof(Pet));
                em.SetName(e, "Pet");
                var pet = new Pet { OwnerId = villager.Id, Position = at, Phase = villager.Id };
                pet.Name.CopyFromTruncated(Names[(int)((uint)villager.Id * 2654435761u % (uint)Names.Length)]);
                em.SetComponentData(e, pet);
                ColonyLog.Post(em, $"O caçador trouxe um coelhinho para {villager.Name}: {pet.Name}.", MessageKind.Villager, null, v);
                return e;
            }
            return Entity.Null;
        }

        /// <summary>Is the owner resting near their pet (for the thought)?</summary>
        public static bool Near(EntityManager em, int ownerId, float3 at, float reach = 3f)
        {
            Entity pet = PetOf(em, ownerId);
            return pet != Entity.Null && math.distancesq(em.GetComponentData<Pet>(pet).Position, at) <= reach * reach;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class PetSystem : SystemBase
    {
        EntityQuery _pets;

        protected override void OnCreate()
        {
            _pets = GetEntityQuery(typeof(Pet));
            RequireForUpdate(_pets);
            RequireForUpdate<VoxelWorldState>();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            if (dt <= 0f) return;
            VoxelReader world = VoxelReader.Create(em);
            Pets.Follow(em, dt, ref world);
        }
    }
}
