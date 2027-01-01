using Hearth.Village;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// The wind, for looks only (the world's blocks never move): a direction drifting slowly round,
    /// a breeze with gusts that come and go, stronger in the rain, and the gusts travelling over the
    /// land as waves along the wind. Tree crowns slide a little with it, whole (their blocks stay
    /// square), tufts, flowers and the fields' crops lean, bushes a little. Updated once a frame by
    /// WindSystem.
    /// </summary>
    public static class Wind
    {
        /// <summary>Which way it blows (x, z), unit length.</summary>
        public static Vector2 Direction = new Vector2(1f, 0f);
        /// <summary>How hard, 0 (still) to about 1 (a gusty rain).</summary>
        public static float Strength = 0.4f;
        public static float Time;
        /// <summary>Plants sway (the player's setting: off, everything green stands still).</summary>
        public static bool Sway = true;

        /// <summary>The most a tuft, flower or crop leans (degrees), in the strongest gust.</summary>
        public const float MaxLean = 28f;

        /// <summary>The wind of this moment, for a job to take along.</summary>
        public static Breeze Now => new Breeze { Direction = Direction, Strength = Strength, Time = Time, Sways = Sway ? 1 : 0 };

        /// <summary>The gust at a place now: 0..about 1.2, waves running along the wind.</summary>
        public static float Gust(Vector3 at) => Now.Gust(at);

        /// <summary>How far a tree crown at this place slides (blocks, world space).</summary>
        public static Vector3 CrownOffset(Vector3 at, float reach) => Now.CrownOffset(at, reach);

        /// <summary>How a tuft or flower leans: a turn about the axis across the wind.</summary>
        public static Quaternion Lean(Vector3 at)
        {
            Breeze now = Now;
            return Quaternion.AngleAxis(-now.LeanDegrees(at), now.Across);
        }
    }

    /// <summary>The wind at one moment: how what grows moves with it. Plain numbers, so Burst jobs can use it.</summary>
    public struct Breeze
    {
        public float2 Direction;
        public float Strength, Time;
        /// <summary>1: plants sway (the player's setting); 0: they stand still.</summary>
        public int Sways;

        /// <summary>Across the wind: turning about it, tops go downwind.</summary>
        public float3 Across => math.normalizesafe(new float3(-Direction.y, 0f, Direction.x), new float3(0f, 0f, 1f));

        public float Gust(float3 at)
        {
            float along = at.x * Direction.x + at.z * Direction.y;
            float wave = 0.6f + 0.4f * math.sin(along * 0.18f - Time * 1.7f);
            return Strength * wave;
        }

        /// <summary>A crown goes with the wind, plus a slight sway across it. reach: the crown's size
        /// (bigger crowns move more).</summary>
        public float3 CrownOffset(float3 at, float reach)
        {
            if (Sways == 0) return 0f;
            float g = Gust(at);
            float phase = at.x * 0.37f + at.z * 0.53f;
            float sway = math.sin(Time * 1.3f + phase) * 0.35f + math.sin(Time * 2.9f + phase * 1.7f) * 0.15f;
            float amount = math.lerp(0.04f, 0.14f, math.saturate(reach / 10f));
            var across = new float2(-Direction.y, Direction.x);
            float2 d = Direction * (g * amount) + across * (sway * amount * 0.4f) + Direction * (sway * g * amount * 0.5f);
            return new float3(d.x, 0f, d.y);
        }

        /// <summary>How far a tuft bows (degrees), with the gusts and trembling all the while.</summary>
        public float LeanDegrees(float3 at)
        {
            if (Sways == 0) return 0f;
            float g = Gust(at);
            float flutter = math.sin(Time * 5.1f + at.x * 1.3f + at.z * 0.9f) * 4f;
            return math.min(g * 24f + flutter * (0.6f + g), Wind.MaxLean);
        }
    }

    /// <summary>Moves the wind on: its direction drifts, gusts swell and fade, rain makes it blow.</summary>
    [UpdateInGroup(typeof(PresentationSystemGroup), OrderFirst = true)]
    public partial class WindSystem : SystemBase
    {
        float _strength = 0.4f;

        /// <summary>The developer controls and tests: take the wind's strength at once, next update.</summary>
        public static bool Snap;

        /// <summary>Captures and tests: hold the wind this strong (null: the weather decides).</summary>
        public static float? Forced;

        protected override void OnUpdate()
        {
            float t = UnityEngine.Time.time;
            Wind.Sway = GameSettings.PlantSway;
            // The wind's own clock: everything sways faster as it blows harder (a storm shakes),
            // and running it on (not scaling the time) keeps the swaying smooth as it changes.
            Wind.Time += UnityEngine.Time.deltaTime * (1f + 0.9f * Mathf.Max(0f, Wind.Strength - 0.6f));
            float target;
            if (SystemAPI.TryGetSingleton(out Hearth.Voxels.WindState state))
            {
                // The game's own wind (what the windmills feel): everything that moves goes with it.
                Wind.Direction = new Vector2(state.Direction.x, state.Direction.y);
                target = state.Strength;
            }
            else
            {
                float angle = 0.6f + 0.9f * noise.snoise(new float2(t * 0.004f, 3.7f));
                Wind.Direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                bool rain = WeatherSystem.IsRaining(EntityManager);
                float gusts = math.max(0f, noise.snoise(new float2(t * 0.09f, 11.3f)));
                target = (rain ? 0.65f : 0.3f) + gusts * (rain ? 0.45f : 0.35f);
            }
            _strength = Snap ? target : Mathf.MoveTowards(_strength, target, UnityEngine.Time.deltaTime * 0.6f); // the storm's blows come through
            Snap = false;
            Wind.Strength = Forced ?? _strength;
        }
    }
}
