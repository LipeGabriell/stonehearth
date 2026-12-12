using Hearth.Voxels;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>What a beehive holds, waiting to be gathered (honey and wax, one of each a comb).</summary>
    public struct Hive : IComponentData
    {
        public float Stored;
    }

    /// <summary>Bees: a hive fills by the flowers around it, up to three combs, and stops there
    /// until someone gathers them.</summary>
    public static class Beekeeping
    {
        public const int Reach = 8;
        public const float MaxCombs = 3f;

        /// <summary>Flowers standing within reach of a spot (the ground cover's own).</summary>
        public static int FlowersAround(int3 at, in TerrainContext ctx, ref VoxelReader world)
        {
            int n = 0;
            for (int dz = -Reach; dz <= Reach; dz++)
            for (int dx = -Reach; dx <= Reach; dx++)
            {
                if (dx * dx + dz * dz > Reach * Reach) continue;
                if (GroundCover.TryPlant(at.xz + new int2(dx, dz), ctx, out GroundPlant plant) && plant.Kind == GroundCover.Flower
                    && (!world.IsLoaded(plant.Cell) || GroundCover.Standing(ref world, plant.Cell)))
                    n++;
            }
            return n;
        }

        /// <summary>Combs a day: a meadow (a dozen flowers or more) gives two, a few flowers less,
        /// desert and snow next to nothing.</summary>
        public static float CombsPerDay(int flowers) => math.min(2f, flowers / 6f);

        /// <summary>One day for every built hive.</summary>
        public static void Day(EntityManager em, float days = 1f)
        {
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            VoxelReader world = VoxelReader.Create(em);
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != PartKind.Beehive || !MechanicsSystem.IsBuilt(em, e)) continue;
                if (!em.HasComponent<Hive>(e)) em.AddComponentData(e, new Hive());
                Hive hive = em.GetComponentData<Hive>(e);
                hive.Stored = math.min(MaxCombs, hive.Stored + CombsPerDay(FlowersAround(p.Anchor, ctx, ref world)) * days);
                em.SetComponentData(e, hive);
            }
        }
    }

    /// <summary>Once a day, the hives fill.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class BeeSystem : SystemBase
    {
        int _lastDay = -1;

        protected override void OnCreate() => RequireForUpdate<WorldTime>();

        protected override void OnUpdate()
        {
            int day = SystemAPI.GetSingleton<WorldTime>().Day;
            if (_lastDay < 0) { _lastDay = day; return; }
            if (day == _lastDay) return;
            float days = day - _lastDay;
            _lastDay = day;
            Beekeeping.Day(EntityManager, days);
        }
    }
}
