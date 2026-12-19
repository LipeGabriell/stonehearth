using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A villager away on a journey beyond the edge of the map: not in the world, not eating
    /// or working, back at a set time. (A trip with a place to go to is a journey on the road,
    /// <see cref="TravelGroup"/>.)</summary>
    public struct Away : IComponentData
    {
        public double ReturnAt;
        /// <summary>The region out there they went to see.</summary>
        public int2 Region;
        /// <summary>Where they left from (and come back to).</summary>
        public int3 Gate;
        /// <summary>The way they set off (one of the eight directions), zero for the nearest unseen
        /// region: coming back, the regions that way are known, three deep and three wide.</summary>
        public int2 Toward;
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

        public static bool Send(EntityManager em, Entity v, out string why) => Send(em, v, int2.zero, out why);

        /// <summary>A cartographer sets off the given way (an 8-way step, as (1, -1)), or, with zero,
        /// to the nearest region not seen yet.</summary>
        public static bool Send(EntityManager em, Entity v, int2 toward, out string why)
        {
            why = null;
            Villager villager = em.GetComponentData<Villager>(v);
            if (villager.Profession != Profession.Cartographer) { why = "só um cartógrafo parte em expedição"; return false; }
            if (em.HasComponent<Away>(v) || em.HasComponent<OnJourney>(v)) { why = "já está fora"; return false; }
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
            if (!toward.Equals(int2.zero))
            {
                // The first region not seen yet that way: the edge of what the village knows there.
                toward = math.clamp(toward, -1, 1);
                target = here + toward;
                for (int k = 1; k <= 32; k++)
                {
                    target = here + toward * k;
                    if (!Known(em, colony, target)) break;
                }
            }
            em.AddComponentData(v, new Away { ReturnAt = now + Days * WorldTime.DayLength, Region = target, Gate = at, Toward = toward });
            em.SetComponentData(v, new PathState());
            ColonyLog.Post(em, $"{villager.Name} partiu numa expedição além da borda. Volta em uns {Days:0} dias.", MessageKind.Villager, at, v);
            return true;
        }

        /// <summary>Any town not met yet whose region is next to one the village knows is met now:
        /// its first trader is on the way, and the diary says so.</summary>
        public static int Meet(EntityManager em, Entity colony)
        {
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            int met = 0;
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (t.Known) continue;
                int2 r = Regions.Of(t.Location);
                bool near = false;
                for (int dz = -1; dz <= 1 && !near; dz++)
                for (int dx = -1; dx <= 1 && !near; dx++)
                    near = Known(em, colony, r + new int2(dx, dz));
                if (!near) continue;
                t.Known = true;
                t.NextTrader = now + WorldTime.DayLength * 0.5;
                t.NextDay = now + WorldTime.DayLength;
                em.SetComponentData(e, t);
                met++;
                ColonyLog.Post(em, $"Primeiro contato: {t.Name}, {t.Description}. Um mercador deles deve chegar logo.", MessageKind.Trade);
            }
            return met;
        }

        /// <summary>Tests and old habits: every town met at once.</summary>
        public static void MeetAll(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                t.Known = true;
                em.SetComponentData(e, t);
            }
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
            // Seen: the region they went to and, on a set way, the next two beyond it, each with its
            // neighbours either side (a strip three wide pushed out that way).
            int deep = away.Toward.Equals(int2.zero) ? 1 : 3;
            int2 across = new int2(-away.Toward.y, away.Toward.x);
            for (int d = 0; d < deep; d++)
            for (int w = -1; w <= 1; w++)
            {
                if (deep == 1 && w != 0) continue;
                int2 r = away.Region + away.Toward * d + across * w;
                if (!Known(em, colony, r)) em.GetBuffer<KnownRegion>(colony).Add(new KnownRegion { Region = r });
            }
            Meet(em, colony);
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
            Deeds.Add(em, v, DeedKind.Explored);
            Marks.OnExpeditionReturned(em, v); // H3-4: three make them Travelled
            Thoughts.Add(em, v, ThoughtKind.ReturnedFromJourney, em.GetComponentData<WorldTime>(colony).Seconds);
            ColonyLog.Post(em, $"{em.GetComponentData<Villager>(v).Name} voltou da expedição com {na} {ItemCatalog.Name(a).ToLowerInvariant()} e {nb} {ItemCatalog.Name(b).ToLowerInvariant()}; a região ficou no mapa.",
                MessageKind.Villager, away.Gate, v);
        }
    }
}
