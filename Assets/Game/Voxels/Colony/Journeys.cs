using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A villager away on a journey beyond the edge of the map: not in the world, not eating
    /// or working, back at a set time.</summary>
    public struct Away : IComponentData
    {
        public double ReturnAt;
        /// <summary>The region out there they went to see.</summary>
        public int2 Region;
        /// <summary>Where they left from (and come back to).</summary>
        public int3 Gate;
        /// <summary>Gone to the orc camp to bring captives back (not exploring).</summary>
        public bool Rescue;
    }

    /// <summary>Regions the village has seen (from journeys): their ratings are known for good.</summary>
    [InternalBufferCapacity(0)]
    public struct KnownRegion : IBufferElementData
    {
        public int2 Region;
    }

    /// <summary>Journeys beyond the edge: a cartographer walks off and comes back two days later
    /// with what they found (ore, herbs, a sapling) and the region's rating known for good.</summary>
    public static class Journeys
    {
        public const float Days = 2f;

        public static bool Send(EntityManager em, Entity v, out string why)
        {
            why = null;
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.Profession != Profession.Cartographer) { why = "só um cartógrafo parte em expedição"; return false; }
            if (em.HasComponent<Away>(v)) { why = "já está fora"; return false; }
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            int3 at = em.GetComponentData<VillagerBody>(v).Feet;
            // The nearest region not known yet, a little way out from where they stand.
            int2 here = Regions.Of(at.xz);
            int2 target = here + new int2(2, 0);
            for (int ring = 2; ring <= 4; ring++)
            {
                bool found = false;
                for (int dz = -ring; dz <= ring && !found; dz++)
                for (int dx = -ring; dx <= ring && !found; dx++)
                {
                    if (math.max(math.abs(dx), math.abs(dz)) != ring) continue;
                    int2 r = here + new int2(dx, dz);
                    if (!Known(em, colony, r)) { target = r; found = true; }
                }
                if (found) break;
            }
            em.AddComponentData(v, new Away { ReturnAt = now + Days * WorldTime.DayLength, Region = target, Gate = at });
            em.SetComponentData(v, new PathState());
            ColonyLog.Post(em, $"{villager.Name} partiu numa expedição além da borda. Volta em uns {Days:0} dias.", MessageKind.Villager, at, v);
            return true;
        }

        public static bool Known(EntityManager em, Entity colony, int2 region)
        {
            if (!em.HasBuffer<KnownRegion>(colony)) return false;
            foreach (KnownRegion k in em.GetBuffer<KnownRegion>(colony)) if (k.Region.Equals(region)) return true;
            return false;
        }

        /// <summary>Back from the journey (at its set time): finds dropped where they stand, the region known.</summary>
        public static void Return(EntityManager em, Entity v, uint seed)
        {
            Away away = em.GetComponentData<Away>(v);
            em.RemoveComponent<Away>(v);
            Entity colony = Colony.Ensure(em);
            if (!em.HasBuffer<KnownRegion>(colony)) em.AddBuffer<KnownRegion>(colony);
            if (!Known(em, colony, away.Region)) em.GetBuffer<KnownRegion>(colony).Add(new KnownRegion { Region = away.Region });
            VillagerBody body = em.GetComponentData<VillagerBody>(v);
            body.Position = VillagerBody.Centre(away.Gate);
            em.SetComponentData(v, body);
            var random = Random.CreateFromIndex(seed);
            Item[] finds = { Item.IronOre, Item.CopperOre, Item.Herbs, Item.Sapling, Item.Mushroom, Item.SilverOre };
            Item a = finds[random.NextInt(finds.Length)], b = finds[random.NextInt(finds.Length)];
            int na = random.NextInt(2, 5), nb = random.NextInt(1, 4);
            StockpileOps.Drop(em, a, na, away.Gate);
            StockpileOps.Drop(em, b, nb, away.Gate);
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            needs.Food = math.max(needs.Food, 0.5f); // they ate on the road
            em.SetComponentData(v, needs);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} voltou da expedição com {na} {ItemCatalog.Name(a).ToLowerInvariant()} e {nb} {ItemCatalog.Name(b).ToLowerInvariant()}; a região ficou no mapa.",
                MessageKind.Villager, away.Gate, v);
        }
    }
}
