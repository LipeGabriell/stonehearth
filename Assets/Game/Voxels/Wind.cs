using Hearth.Village;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// The wind of the world, for the game itself (windmills) and for the looks (the client's Wind
    /// reads it, so grass, trees and clouds go the way the windmills feel): a prevailing direction
    /// that turns slowly over the days, a strength with gusts, stronger in rain and storms and on
    /// windy days, near still in fog. It is worked out from the colony's clock, the world's seed and
    /// the weather (all saved), so it needs no saving of its own.
    /// </summary>
    public struct WindState : IComponentData
    {
        /// <summary>Which way it blows, radians in the x-z plane (0: toward +x).</summary>
        public float Angle;
        /// <summary>0 (still) to about 1.3 (a storm).</summary>
        public float Strength;

        public float2 Direction => new float2(math.cos(Angle), math.sin(Angle));
    }

    public static class WindField
    {
        /// <summary>Blocks upwind a windmill looks for what shelters it.</summary>
        public const int ShelterReach = 24;

        /// <summary>The hardest it blows: a storm's gust.</summary>
        public const float MaxStrength = 1.6f;

        /// <summary>The wind at a moment of the colony's clock.</summary>
        public static WindState At(double seconds, float2 seedOffset, Weather weather)
        {
            float days = (float)(seconds / WorldTime.DayLength);
            // The prevailing direction is the world's own, turning over days, wavering by the hour.
            float prevailing = (seedOffset.x * 0.37f + seedOffset.y * 0.11f) % (2f * math.PI);
            float angle = prevailing + 1.1f * noise.snoise(new float2(days * 0.35f, 3.7f)) + 0.25f * noise.snoise(new float2((float)(seconds / 300.0), 9.1f));
            float gusts = math.max(0f, noise.snoise(new float2((float)(seconds / 90.0), 11.3f)));
            float strength = 0.32f + 0.35f * gusts;
            switch (weather.Kind)
            {
                // A storm blows hard and in blows: gusts every few seconds on top of it.
                case WeatherKind.Storm: strength = math.max(1f, strength + 0.6f) + 0.45f * math.max(0f, noise.snoise(new float2((float)(seconds / 7.0), 21.7f))); break;
                case WeatherKind.Wind: strength += 0.5f; break;
                case WeatherKind.Fog: strength *= 0.35f; break;
            }
            if (weather.Raining && weather.Kind != WeatherKind.Storm) strength += 0.2f;
            return new WindState { Angle = angle, Strength = math.clamp(strength, 0f, MaxStrength) };
        }

        /// <summary>
        /// How exposed a place is to the wind, from the lie of the land: more above the land around
        /// (the world map's broad height: ridges and peaks), less down in valleys. About 1 on open
        /// level ground, up to 1.4 high up, down to 0.2 deep in a valley.
        /// </summary>
        public static float Exposure(int3 at, in TerrainContext ctx)
        {
            float around = ctx.Map.HeightAt(at.xz);
            return math.clamp(0.9f + (at.y - around) / 30f, 0.2f, 1.4f);
        }

        /// <summary>
        /// How much of the wind reaches a place past what stands upwind of it: lines of blocks looked
        /// along back into the wind, at its height and just above and below (span 1); for a wider
        /// span (a big windmill's sails) a three by three grid of lines across it, up, down and to
        /// either side. A wall, a house, a tree or a cliff close upwind takes most of it; the wind
        /// comes back over a distance behind. 1 open, toward 0 right behind something big.
        /// </summary>
        public static float Shelter(ref VoxelReader w, int3 at, float2 direction, int span = 1)
        {
            span = math.max(1, span);
            int sides = span > 1 ? 1 : 0;
            float2 across = new float2(-direction.y, direction.x);
            float sum = 0f;
            int lines = 0;
            for (int s = -sides; s <= sides; s++)
            for (int k = -1; k <= 1; k++)
            {
                float2 start = new float2(at.x + 0.5f, at.z + 0.5f) + across * (s * span);
                int y = at.y + k * span;
                float open = 1f;
                for (int d = 1; d <= ShelterReach; d++)
                {
                    int3 p = new int3((int)math.floor(start.x - direction.x * d), y, (int)math.floor(start.y - direction.y * d));
                    if (w.IsSolid(p)) { open = d / (float)ShelterReach; break; }
                }
                sum += open;
                lines++;
            }
            return sum / lines;
        }
    }

    /// <summary>Works the wind out each update (WindField.At) into the WindState singleton.</summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup), OrderFirst = true)]
    public partial class WindSimSystem : SystemBase
    {
        /// <summary>Tests and captures: hold the wind at this (null: the clock and weather decide).</summary>
        public static WindState? Forced;

        protected override void OnCreate() => RequireForUpdate<VoxelWorldConfig>();

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            double seconds = 0;
            Weather weather = default;
            using (var clock = em.CreateEntityQuery(typeof(WorldTime)))
                if (!clock.IsEmpty)
                {
                    Entity colony = clock.GetSingletonEntity();
                    seconds = em.GetComponentData<WorldTime>(colony).Seconds;
                    if (em.HasComponent<Weather>(colony)) weather = em.GetComponentData<Weather>(colony);
                }
            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            WindState wind = Forced ?? WindField.At(seconds, TerrainGenerator.SeedOffset(config.Seed), weather);
            if (!SystemAPI.TryGetSingletonEntity<WindState>(out Entity e))
            {
                e = em.CreateEntity(typeof(WindState));
                em.SetName(e, "Wind");
            }
            em.SetComponentData(e, wind);
        }
    }
}
