using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>The weather over the colony: dry spells and showers, in game time.</summary>
    public struct Weather : IComponentData
    {
        public bool Raining;
        /// <summary>World seconds (<see cref="WorldTime.Seconds"/>) when this spell ends.</summary>
        public double Until;
        public uint Seed;
    }

    /// <summary>
    /// Turns the weather over: dry for half a day to a day and a half, then a shower of one to four
    /// hours. Lives on the colony entity, beside its clock.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class WeatherSystem : SystemBase
    {
        const float Hour = WorldTime.DayLength / 24f;

        protected override void OnCreate() => RequireForUpdate<WorldTime>();

        protected override void OnUpdate()
        {
            Entity colony = SystemAPI.GetSingletonEntity<WorldTime>();
            double now = SystemAPI.GetSingleton<WorldTime>().Seconds;
            if (!EntityManager.HasComponent<Weather>(colony))
            {
                EntityManager.AddComponentData(colony, new Weather { Raining = false, Until = now + 10 * Hour, Seed = 0x9E3779B9u });
                return;
            }
            Weather w = EntityManager.GetComponentData<Weather>(colony);
            if (now < w.Until) return;
            var random = new Random(w.Seed == 0 ? 1u : w.Seed);
            w.Raining = !w.Raining;
            w.Until = now + (w.Raining ? random.NextFloat(1f, 4f) : random.NextFloat(12f, 36f)) * Hour;
            w.Seed = random.NextUInt();
            EntityManager.SetComponentData(colony, w);
        }

        /// <summary>Whether it is raining (false before the weather is set up).</summary>
        public static bool IsRaining(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Weather));
            return !q.IsEmpty && q.GetSingleton<Weather>().Raining;
        }

        /// <summary>Tests and captures: rain now, or stop, for a while.</summary>
        public static void Set(EntityManager em, bool raining, float hours)
        {
            using var q = em.CreateEntityQuery(typeof(WorldTime));
            Entity colony = q.GetSingletonEntity();
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            var w = em.HasComponent<Weather>(colony) ? em.GetComponentData<Weather>(colony) : new Weather { Seed = 7u };
            w.Raining = raining;
            w.Until = now + hours * Hour;
            if (em.HasComponent<Weather>(colony)) em.SetComponentData(colony, w);
            else em.AddComponentData(colony, w);
        }
    }
}
