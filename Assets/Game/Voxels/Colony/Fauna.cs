using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>The wild animals of one region, as numbers (the notebook: wild fauna by habitat,
    /// a population capped per region). They take a body only near villagers.</summary>
    [InternalBufferCapacity(0)]
    public struct FaunaPopulation : IBufferElementData
    {
        public int2 Region;
        public byte Rabbits, Deer;
    }

    public static class Fauna
    {
        /// <summary>The most a region holds, from its fauna rating (0..5): grassland with cover holds most.</summary>
        public static int2 Cap(int rating) => new int2(rating * 3, rating);

        /// <summary>A region's animals, counted the first time anyone asks (at most of its cap).</summary>
        public static FaunaPopulation Get(EntityManager em, Entity colony, int2 region)
        {
            if (!em.HasBuffer<FaunaPopulation>(colony)) em.AddBuffer<FaunaPopulation>(colony);
            DynamicBuffer<FaunaPopulation> all = em.GetBuffer<FaunaPopulation>(colony);
            for (int i = 0; i < all.Length; i++)
                if (all[i].Region.Equals(region)) return all[i];
            int2 cap = Cap(RatingOf(em, region));
            var p = new FaunaPopulation { Region = region, Rabbits = (byte)cap.x, Deer = (byte)cap.y };
            em.GetBuffer<FaunaPopulation>(colony).Add(p);
            return p;
        }

        public static void Set(EntityManager em, Entity colony, FaunaPopulation p)
        {
            if (!em.HasBuffer<FaunaPopulation>(colony)) em.AddBuffer<FaunaPopulation>(colony);
            DynamicBuffer<FaunaPopulation> all = em.GetBuffer<FaunaPopulation>(colony);
            for (int i = 0; i < all.Length; i++)
                if (all[i].Region.Equals(p.Region)) { all[i] = p; return; }
            all.Add(p);
        }

        public static int RatingOf(EntityManager em, int2 region)
        {
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (q.IsEmpty) return 0;
            return Regions.Rate(region, VoxelWorldBootstrap.TerrainContextOf(em), q.GetSingleton<VoxelWorldConfig>().Seed).Fauna;
        }

        /// <summary>A day: each known region grows back a little toward its cap (one of each kind
        /// every other day; deer only where two or more are left; none at all in a drought); and
        /// every third day deer move from fuller regions to emptier neighbours.</summary>
        public static void Day(EntityManager em, Entity colony, int day)
        {
            if (!em.HasBuffer<FaunaPopulation>(colony)) return;
            if (day % 2 == 0 && !WeatherRules.InDrought(em))
            {
                DynamicBuffer<FaunaPopulation> all = em.GetBuffer<FaunaPopulation>(colony);
                for (int i = 0; i < all.Length; i++)
                {
                    FaunaPopulation p = all[i];
                    int2 cap = Cap(RatingOf(em, p.Region));
                    all = em.GetBuffer<FaunaPopulation>(colony);
                    if (p.Rabbits < cap.x) p.Rabbits++;
                    if (p.Deer < cap.y && p.Deer >= FaunaRules.DeerToBreed) p.Deer++;
                    all[i] = p;
                }
            }
            if (day % FaunaRules.MigrationDays == 0) Migrate(em, colony, day);
        }

        static readonly int2[] s_sides = { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };

        /// <summary>Each region over half full of deer sends one or two to the neighbour with the
        /// fewest, if it has fewer and room. A region nobody has counted yet is full.</summary>
        public static void Migrate(EntityManager em, Entity colony, int day)
        {
            int2 regions = new int2(int.MaxValue);
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                if (!q.IsEmpty)
                {
                    VoxelWorldConfig c = q.GetSingleton<VoxelWorldConfig>();
                    regions = (c.WorldSizeInColumns * c.SubchunkSize.xz + Regions.Size - 1) / Regions.Size;
                }
            var known = new System.Collections.Generic.Dictionary<int2, int>();
            var order = new System.Collections.Generic.List<int2>();
            foreach (FaunaPopulation p in em.GetBuffer<FaunaPopulation>(colony)) { known[p.Region] = p.Deer; order.Add(p.Region); }
            // Uncounted neighbours of counted regions can send deer too.
            int counted = order.Count;
            for (int i = 0; i < counted; i++)
                foreach (int2 side in s_sides)
                {
                    int2 n = order[i] + side;
                    if (math.any(n < 0) || math.any(n >= regions) || known.ContainsKey(n) || order.Contains(n)) continue;
                    order.Add(n);
                }
            var caps = new System.Collections.Generic.Dictionary<int2, int>();
            int CapOf(int2 r)
            {
                if (!caps.TryGetValue(r, out int cap)) caps[r] = cap = Cap(RatingOf(em, r)).y;
                return cap;
            }
            int DeerOf(int2 r) => known.TryGetValue(r, out int deer) ? deer : CapOf(r);

            foreach (int2 from in order)
            {
                int have = DeerOf(from);
                if (have * 2 <= CapOf(from)) continue;
                int2 to = default;
                int fewest = int.MaxValue;
                foreach (int2 side in s_sides)
                {
                    int2 n = from + side;
                    if (!known.ContainsKey(n)) continue; // uncounted: full
                    int deer = known[n];
                    if (deer < have && deer < CapOf(n) && deer < fewest) { fewest = deer; to = n; }
                }
                if (fewest == int.MaxValue) continue;
                var random = Random.CreateFromIndex((uint)(day * 7919 + from.x * 131 + from.y * 31 + 17));
                int moving = math.min(random.NextInt(FaunaRules.MigrantsFewest, FaunaRules.MigrantsMost + 1),
                    math.min(have, CapOf(to) - fewest));
                if (moving <= 0) continue;
                known[from] = have - moving;
                known[to] = fewest + moving;
                FaunaPopulation source = Get(em, colony, from), target = Get(em, colony, to);
                source.Deer = (byte)(have - moving);
                target.Deer = (byte)(fewest + moving);
                Set(em, colony, source);
                Set(em, colony, target);
            }
        }

        /// <summary>One animal of a kind leaves a region's count (caught, or moved to a pasture).</summary>
        public static bool Take(EntityManager em, Entity colony, int2 region, bool deer)
        {
            FaunaPopulation p = Get(em, colony, region);
            if (deer ? p.Deer == 0 : p.Rabbits == 0) return false;
            if (deer) p.Deer--; else p.Rabbits--;
            Set(em, colony, p);
            return true;
        }
    }

    /// <summary>Once a day the wild animals grow back.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class FaunaSystem : SystemBase
    {
        int _lastDay = -1;

        protected override void OnCreate() => RequireForUpdate<WorldTime>();

        protected override void OnUpdate()
        {
            int day = SystemAPI.GetSingleton<WorldTime>().Day;
            if (_lastDay < 0) { _lastDay = day; return; }
            if (day == _lastDay) return;
            _lastDay = day;
            Entity colony = SystemAPI.GetSingletonEntity<WorldTime>();
            // The packs eat first, then the regions grow back.
            Lairs.Day(EntityManager, colony, SystemAPI.GetSingleton<WorldTime>().Seconds);
            Fauna.Day(EntityManager, colony, day);
        }
    }
}
