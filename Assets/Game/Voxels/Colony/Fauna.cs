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
        /// every other day).</summary>
        public static void Day(EntityManager em, Entity colony, int day)
        {
            if (!em.HasBuffer<FaunaPopulation>(colony) || day % 2 != 0) return;
            DynamicBuffer<FaunaPopulation> all = em.GetBuffer<FaunaPopulation>(colony);
            for (int i = 0; i < all.Length; i++)
            {
                FaunaPopulation p = all[i];
                int2 cap = Cap(RatingOf(em, p.Region));
                all = em.GetBuffer<FaunaPopulation>(colony);
                if (p.Rabbits < cap.x) p.Rabbits++;
                if (p.Deer < cap.y) p.Deer++;
                all[i] = p;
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
            Fauna.Day(EntityManager, SystemAPI.GetSingletonEntity<WorldTime>(), day);
        }
    }
}
