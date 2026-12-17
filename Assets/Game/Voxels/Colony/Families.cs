using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Who a villager shares a home with (Villager.Id of the partner).</summary>
    public struct Family : IComponentData
    {
        public int PartnerId;
        /// <summary>Days in a row both have been happy (mood 0.75 or more): three bring a child.</summary>
        public int HappyDays;
        public int Children;
    }

    /// <summary>A child: eats, sleeps and plays (never works); grows up in about ten days.</summary>
    public struct Child : IComponentData
    {
        public float AgeDays;
    }

    /// <summary>Families: happy adults pair up; a couple happy for three days running gets a child
    /// (who arrives already a child: no babies, no carers), with looks mixed from both,
    /// a personality of their own and a family tradition. Both traits stay as children grow up.</summary>
    public static class Families
    {
        public const float HappyMood = 0.75f;
        public const int HappyDaysForAChild = 3;
        public const float GrowUpDays = 10f;
        public const int MostChildren = 2;
        /// <summary>Drawn at this size.</summary>
        public const float ChildScale = 0.7f;

        public static bool IsChild(EntityManager em, Entity v) => em.HasComponent<Child>(v);

        /// <summary>One day: children age (and grow up), happy single adults pair up, happy couples
        /// count their days and may welcome a child. Returns the child born, if any.</summary>
        public static Entity Day(EntityManager em, uint seed)
        {
            using var q = em.CreateEntityQuery(typeof(Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            Entity born = Entity.Null;
            // Children grow.
            foreach (Entity v in all)
            {
                if (!em.HasComponent<Child>(v)) continue;
                Child c = em.GetComponentData<Child>(v);
                c.AgeDays += 1f;
                if (c.AgeDays >= GrowUpDays)
                {
                    em.RemoveComponent<Child>(v);
                    Villager grown = em.GetComponentData<Villager>(v);
                    grown.CanHaul = true;
                    grown.CanBuild = true;
                    em.SetComponentData(v, grown);
                    ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} cresceu e já pode trabalhar.", MessageKind.Villager, null, v);
                }
                else em.SetComponentData(v, c);
            }
            // Happy single adults pair up, two at a time, in id order.
            Entity waiting = Entity.Null;
            foreach (Entity v in all)
            {
                if (!Adult(em, v) || em.HasComponent<Family>(v) || em.GetComponentData<VillagerNeeds>(v).Mood < HappyMood) continue;
                if (waiting == Entity.Null) { waiting = v; continue; }
                int a = em.GetComponentData<Villager>(waiting).Id, b = em.GetComponentData<Villager>(v).Id;
                em.AddComponentData(waiting, new Family { PartnerId = b });
                em.AddComponentData(v, new Family { PartnerId = a });
                ColonyLog.Post(em, $"{em.GetComponentData<Villager>(waiting).Name} e {em.GetComponentData<Villager>(v).Name} agora são uma família.", MessageKind.Villager, null, v);
                waiting = Entity.Null;
            }
            // Couples: three happy days in a row bring a child (each couple counted once, by its lower id).
            foreach (Entity v in all)
            {
                if (!em.HasComponent<Family>(v) || em.HasComponent<Child>(v)) continue;
                Family f = em.GetComponentData<Family>(v);
                Villager me = em.GetComponentData<Villager>(v);
                if (me.Id > f.PartnerId) continue;
                Entity partner = ColonyLog.Find(em, f.PartnerId);
                if (partner == Entity.Null || !em.Exists(partner)) continue;
                bool happy = em.GetComponentData<VillagerNeeds>(v).Mood >= HappyMood && em.GetComponentData<VillagerNeeds>(partner).Mood >= HappyMood;
                f.HappyDays = happy ? f.HappyDays + 1 : 0;
                if (f.HappyDays >= HappyDaysForAChild && f.Children < MostChildren && born == Entity.Null)
                {
                    born = BeBorn(em, v, partner, seed);
                    f.HappyDays = 0;
                    f.Children++;
                    Family pf = em.GetComponentData<Family>(partner);
                    pf.Children = f.Children;
                    em.SetComponentData(partner, pf);
                }
                em.SetComponentData(v, f);
            }
            return born;
        }

        static bool Adult(EntityManager em, Entity v)
        {
            Villager villager = em.GetComponentData<Villager>(v);
            return !villager.IsTrader && !em.HasComponent<Child>(v);
        }

        static Entity BeBorn(EntityManager em, Entity a, Entity b, uint seed)
        {
            Villager pa = em.GetComponentData<Villager>(a), pb = em.GetComponentData<Villager>(b);
            var random = Random.CreateFromIndex(seed ^ (uint)(pa.Id * 7919 + pb.Id));
            // Looks: a mix of the parents' (hashed together), so they resemble them without copying.
            uint look = math.hash(new uint3(pa.Look, pb.Look, random.NextUInt()));
            int3 feet = em.GetComponentData<VillagerBody>(a).Feet;
            string name = ColonySetup.RandomName(ref random);
            Entity child = ColonySetup.SpawnVillager(em, name, feet, Profession.Worker, look);
            Villager c = em.GetComponentData<Villager>(child);
            c.Trait = (Trait)random.NextInt(1, Traits.Count);
            c.Lineage = VillagerTraits.Inherit(pa, pb, random.NextBool());
            c.CanHaul = false;
            c.CanBuild = false;
            em.SetComponentData(child, c);
            em.AddComponentData(child, new Child());
            ColonyLog.Post(em, $"{pa.Name} e {pb.Name} receberam uma criança: {name}!", MessageKind.Villager, null, child);
            return child;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class FamilySystem : SystemBase
    {
        int _lastDay = -1;

        protected override void OnCreate() => RequireForUpdate<WorldTime>();

        protected override void OnUpdate()
        {
            int day = SystemAPI.GetSingleton<WorldTime>().Day;
            if (_lastDay < 0) { _lastDay = day; return; }
            if (day == _lastDay) return;
            _lastDay = day;
            Families.Day(EntityManager, (uint)day * 2654435761u);
        }
    }
}
