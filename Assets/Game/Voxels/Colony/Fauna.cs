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
        /// <summary>EXTRA-1 E: how many of them are females (half to begin with).</summary>
        public byte RabbitFemales, DeerFemales;
        /// <summary>Births on their way (a fraction of a young carried to the next day).</summary>
        public float RabbitBirths, DeerBirths;

        public int Females(bool deer) => math.min((int)(deer ? DeerFemales : RabbitFemales), (int)(deer ? Deer : Rabbits));
        public int Total(bool deer) => deer ? Deer : Rabbits;
        /// <summary>The share of females of a kind (half where none is counted).</summary>
        public float FemaleShare(bool deer) => Total(deer) == 0 ? 0.5f : Females(deer) / (float)Total(deer);
        /// <summary>Few males: under one for every eight females.</summary>
        public bool FewMales(bool deer) => (Total(deer) - Females(deer)) * FaunaRules.FemalesPerWildMale < Females(deer);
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
            var p = new FaunaPopulation { Region = region, Rabbits = (byte)cap.x, Deer = (byte)cap.y,
                RabbitFemales = (byte)((cap.x + 1) / 2), DeerFemales = (byte)((cap.y + 1) / 2) };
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
            // A nota só depende do mundo (semente, gerador, relevo, tamanho), nunca muda nele e custa caro
            // (uma amostra do terreno da região inteira): a virada do dia a pede para toda região conhecida.
            VoxelWorldConfig config = q.GetSingleton<VoxelWorldConfig>();
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var world = (config.Seed, config.GeneratorVersion, config.TerrainStyle, config.WorldSizeInColumns, ctx.Map.Height.IsCreated);
            if (!world.Equals(s_ratedWorld)) { s_ratings.Clear(); s_ratedWorld = world; }
            if (!s_ratings.TryGetValue(region, out int rating)) s_ratings[region] = rating = Regions.Rate(region, ctx, config.Seed).Fauna;
            return rating;
        }

        static readonly System.Collections.Generic.Dictionary<int2, int> s_ratings = new System.Collections.Generic.Dictionary<int2, int>();
        static (ulong seed, int version, byte style, int2 size, bool map) s_ratedWorld;

        /// <summary>A day: each known region grows back toward its cap, by births in proportion to
        /// its females while there is a male for every eight of them (fewer males, fewer births;
        /// deer only where two or more are left; none at all in a drought); and every third day deer
        /// move from fuller regions to emptier neighbours.</summary>
        public static void Day(EntityManager em, Entity colony, int day)
        {
            if (!em.HasBuffer<FaunaPopulation>(colony)) return;
            if (!WeatherRules.InDrought(em))
            {
                DynamicBuffer<FaunaPopulation> all = em.GetBuffer<FaunaPopulation>(colony);
                for (int i = 0; i < all.Length; i++)
                {
                    FaunaPopulation p = all[i];
                    int2 cap = Cap(RatingOf(em, p.Region));
                    all = em.GetBuffer<FaunaPopulation>(colony);
                    Breed(ref p, false, cap.x, day);
                    if (p.Deer >= FaunaRules.DeerToBreed) Breed(ref p, true, cap.y, day);
                    all[i] = p;
                }
            }
            if (day % FaunaRules.MigrationDays == 0) Migrate(em, colony, day);
        }

        /// <summary>The births of a day for one kind of a region (EXTRA-1 E).</summary>
        public static void Breed(ref FaunaPopulation p, bool deer, int cap, int day)
        {
            int total = p.Total(deer), females = p.Females(deer), males = total - females;
            // A male covers eight females; fewer males, births fall in the same proportion.
            int mothers = math.min(females, males * FaunaRules.FemalesPerWildMale);
            float births = (deer ? p.DeerBirths : p.RabbitBirths) + mothers * (deer ? FaunaRules.DeerBirthsPerFemale : FaunaRules.RabbitBirthsPerFemale);
            var random = Random.CreateFromIndex((uint)(day * 7919 + p.Region.x * 131 + p.Region.y * 31 + (deer ? 7 : 3)));
            while (births >= 1f && total < cap)
            {
                births -= 1f;
                total++;
                if (random.NextBool()) females++;
            }
            if (total >= cap) births = 0f;
            if (deer) { p.Deer = (byte)total; p.DeerFemales = (byte)females; p.DeerBirths = births; }
            else { p.Rabbits = (byte)total; p.RabbitFemales = (byte)females; p.RabbitBirths = births; }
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
                // The share of females moves with them.
                int does = math.min(source.Females(true), (int)math.round(moving * source.FemaleShare(true)));
                source.DeerFemales = (byte)(source.Females(true) - does);
                target.DeerFemales = (byte)(target.Females(true) + does);
                source.Deer = (byte)(have - moving);
                target.Deer = (byte)(fewest + moving);
                Set(em, colony, source);
                Set(em, colony, target);
            }
        }

        /// <summary>One animal of a kind leaves a region's count (caught, or moved to a pasture):
        /// male or female by the region's share, as predators take them.</summary>
        public static bool Take(EntityManager em, Entity colony, int2 region, bool deer)
        {
            FaunaPopulation p = Get(em, colony, region);
            if (p.Total(deer) == 0) return false;
            var random = Random.CreateFromIndex((uint)(p.Total(deer) * 977 + p.Females(deer) * 131 + region.x * 31 + region.y * 7 + (deer ? 5 : 1)));
            return Take(em, colony, region, deer, random.NextFloat() < p.FemaleShare(deer));
        }

        /// <summary>One animal of a kind and sex leaves a region's count (a male where no female is
        /// left, and the other way round).</summary>
        public static bool Take(EntityManager em, Entity colony, int2 region, bool deer, bool female)
        {
            FaunaPopulation p = Get(em, colony, region);
            int total = p.Total(deer), females = p.Females(deer);
            if (total == 0) return false;
            if (female ? females > 0 : total - females == 0) females--;
            total--;
            if (deer) { p.Deer = (byte)total; p.DeerFemales = (byte)females; }
            else { p.Rabbits = (byte)total; p.RabbitFemales = (byte)females; }
            Set(em, colony, p);
            return true;
        }

        /// <summary>A male of a kind leaves the count, if the region has one (the hunter who spares the females).</summary>
        public static bool TakeMale(EntityManager em, Entity colony, int2 region, bool deer)
        {
            FaunaPopulation p = Get(em, colony, region);
            if (p.Total(deer) - p.Females(deer) <= 0) return false;
            return Take(em, colony, region, deer, female: false);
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
            GuardWolves.Day(EntityManager, day);
            Pets.Day(EntityManager, day); // EXTRA-3
        }
    }
}
