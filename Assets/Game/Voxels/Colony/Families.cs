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

    /// <summary>Families: happy single friends pair up (H3-4); a couple happy for three days running
    /// gets a child (who arrives already a child: no babies, no carers), with looks mixed from
    /// both, and a tradition, personality and stats from them. Both traits stay as children grow up.</summary>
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
                    Lives.OnGrownUp(em, v);
                    Militia.OnGrownUp(em, v); // H2-6
                }
                else em.SetComponentData(v, c);
            }
            PairUp(em, all);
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

        /// <summary>
        /// Once a day (H3-4): among the happy single adults, the two friends with the strongest tie
        /// pair up, if the tie is 60 or more and both live in the same settlement. Kin up to cousins
        /// never pair; the widowed and those in mourning wait their days. No such two, nobody pairs.
        /// </summary>
        static void PairUp(EntityManager em, NativeArray<Entity> all)
        {
            var byId = Lives.ById(em);
            int today = em.HasComponent<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em))
                ? em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(em)).Day : 1;
            Entity bestA = Entity.Null, bestB = Entity.Null;
            int best = -1;
            double oldest = double.MaxValue;
            foreach (Entity v in all)
            {
                if (!Single(em, v, today)) continue;
                int me = em.GetComponentData<Villager>(v).Id;
                Entity home = Lives.HomeEntity(em, v);
                foreach (int id in Bonds.Friends(em, v, byId))
                {
                    if (id < me || !byId.TryGetValue(id, out Entity o) || !Single(em, o, today) || Lives.HomeEntity(em, o) != home) continue;
                    int tie = Bonds.Of(em, v, id);
                    double since = Since(em, v, id);
                    if (tie < FamilyRules.PairBondAt || tie < best || (tie == best && since >= oldest)) continue;
                    if (Lives.Kin(em, me, id, byId)) continue;
                    best = tie; oldest = since; bestA = v; bestB = o;
                }
            }
            if (bestA == Entity.Null) return;
            int a = em.GetComponentData<Villager>(bestA).Id, b = em.GetComponentData<Villager>(bestB).Id;
            em.AddComponentData(bestA, new Family { PartnerId = b });
            em.AddComponentData(bestB, new Family { PartnerId = a });
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(bestA).Name} e {em.GetComponentData<Villager>(bestB).Name} agora são uma família.", MessageKind.Villager, null, bestB);
        }

        static double Since(EntityManager em, Entity v, int id)
        {
            foreach (Bond b in em.GetBuffer<Bond>(v)) if (b.Id == id) return b.Since;
            return double.MaxValue;
        }

        static bool Single(EntityManager em, Entity v, int today) =>
            Adult(em, v) && Lives.IsResident(em, v) && !em.HasComponent<Family>(v)
            && em.GetComponentData<VillagerNeeds>(v).Mood >= HappyMood && Lives.Life(em, v).NoPairUntilDay <= today
            && em.HasBuffer<Bond>(v);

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
            Inherit(ref c, pa, pb, ref random, out bool fromFirst);
            c.CanHaul = false;
            c.CanBuild = false;
            em.SetComponentData(child, c);
            em.AddComponentData(child, new Child());
            // The surname of the parent the tradition came from; both parents in the record.
            VillagerLife la = Lives.Life(em, a), lb = Lives.Life(em, b);
            Lives.SetLife(em, child, new VillagerLife { ParentA = pa.Id, ParentB = pb.Id, Surname = fromFirst ? la.Surname : lb.Surname });
            Settlements.SetHome(em, child, Lives.HomeEntity(em, a));
            ColonyLog.Post(em, $"{pa.Name} e {pb.Name} receberam uma criança: {name}!", MessageKind.Villager, null, child);
            return child;
        }

        /// <summary>
        /// What a child takes from the parents (H3-4): the tradition (strong when both had the same
        /// one), the personality of one or the other a quarter of the time each (else drawn), and
        /// each main stat the parents' average give or take one, never more than one from it.
        /// Bonuses stay drawn; marks, titles and merits never pass.
        /// </summary>
        public static void Inherit(ref Villager child, in Villager pa, in Villager pb, ref Random random, out bool fromFirst)
        {
            child.Lineage = VillagerTraits.Inherit(pa, pb, random.NextBool(), out fromFirst);
            child.StrongLineage = pa.Lineage != FamilyTrait.None && pa.Lineage == pb.Lineage;
            float t = random.NextFloat();
            child.Trait = t < FamilyRules.ParentTraitChance ? pa.Trait
                : t < 2f * FamilyRules.ParentTraitChance ? pb.Trait
                : (Trait)random.NextInt(1, Traits.Count);
            for (int i = 0; i < VillagerStats.Count; i++)
            {
                float mean = (pa.Stats[i] + pb.Stats[i]) * 0.5f;
                int value = (int)math.floor(mean + 0.5f) + random.NextInt(-FamilyRules.StatSpread, FamilyRules.StatSpread + 1);
                value = math.clamp(value, (int)math.ceil(mean - FamilyRules.StatSpread), (int)math.floor(mean + FamilyRules.StatSpread));
                child.Stats.SetMain(i, value);
            }
            child.Merit = VillagerMerit.None;
            child.Titles = 0;
            child.Marks = VillagerMark.None;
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
