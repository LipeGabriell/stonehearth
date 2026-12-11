using Hearth.Village;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// Light and sky follow the colony's clock: warm mornings, soft golden afternoons, pink
    /// dusks and calm blue nights that stay readable.
    /// </summary>
    public class DayNight : MonoBehaviour
    {
        public Light Sun;
        public Camera Camera;

        static readonly Color NightSky = Cozy.Hex(0x2E3B5C);
        static readonly Color DawnSky = Cozy.Hex(0xF2C29A);
        static readonly Color DaySky = Cozy.Hex(0xA9CFE3);
        static readonly Color DuskSky = Cozy.Hex(0xE7A69A);
        static readonly Color NightLight = Cozy.Hex(0x8EA6D6);
        static readonly Color DawnLight = Cozy.Hex(0xFFC98E);
        static readonly Color DayLight = Cozy.Hex(0xFFF1D8);
        static readonly Color DuskLight = Cozy.Hex(0xFFB38A);

        public float Hour { get; private set; } = 10f;

        void Start()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 140f;
            RenderSettings.fogEndDistance = 420f;
        }

        void LateUpdate()
        {
            bool raining = false;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world != null)
            {
                using var query = world.EntityManager.CreateEntityQuery(typeof(WorldTime));
                if (!query.IsEmpty) Hour = query.GetSingleton<WorldTime>().Hour;
                raining = WeatherSystem.IsRaining(world.EntityManager);
            }
            // Rain eases in and out over a few seconds: greyer sky, softer light, drops falling.
            Rain = Mathf.MoveTowards(Rain, raining ? 1f : 0f, Time.deltaTime * 0.25f);
            Apply(Hour);
            if (Rain > 0.01f) DrawRain();
        }

        /// <summary>How much it is raining, 0..1 (eased).</summary>
        public static float Rain;
        static readonly Color RainSky = new Color(0.55f, 0.6f, 0.66f);
        static readonly Color Drop = new Color(0.72f, 0.82f, 0.92f);

        /// <summary>Drops falling in a box around where the camera looks.</summary>
        void DrawRain()
        {
            Vector3 focus = Camera != null && Camera.TryGetComponent(out CameraRig rig) ? rig.Focus : Vector3.zero;
            int drops = Mathf.RoundToInt(220 * Rain);
            float t = Time.time;
            for (int i = 0; i < drops; i++)
            {
                float hx = Mathf.Repeat(i * 0.6180339f, 1f), hz = Mathf.Repeat(i * 0.7548776f, 1f), h0 = Mathf.Repeat(i * 0.5698403f, 1f);
                float fall = Mathf.Repeat(h0 + t * 0.9f, 1f);
                var p = new Vector3(focus.x + (hx - 0.5f) * 28f, focus.y + 14f - fall * 18f, focus.z + (hz - 0.5f) * 28f);
                Cubes.Draw(Matrix4x4.TRS(p, Quaternion.identity, new Vector3(0.04f, 0.45f, 0.04f)), Drop, false);
            }
        }

        public void Apply(float hour)
        {
            // Key colours through the day.
            Color sky, light;
            float intensity;
            if (hour < 5f) { sky = NightSky; light = NightLight; intensity = 0.35f; }
            else if (hour < 7.5f) { float t = (hour - 5f) / 2.5f; sky = Color.Lerp(NightSky, DawnSky, t); light = Color.Lerp(NightLight, DawnLight, t); intensity = Mathf.Lerp(0.35f, 0.9f, t); }
            else if (hour < 10f) { float t = (hour - 7.5f) / 2.5f; sky = Color.Lerp(DawnSky, DaySky, t); light = Color.Lerp(DawnLight, DayLight, t); intensity = Mathf.Lerp(0.9f, 1.2f, t); }
            else if (hour < 17f) { sky = DaySky; light = DayLight; intensity = 1.2f; }
            else if (hour < 19.5f) { float t = (hour - 17f) / 2.5f; sky = Color.Lerp(DaySky, DuskSky, t); light = Color.Lerp(DayLight, DuskLight, t); intensity = Mathf.Lerp(1.2f, 0.85f, t); }
            else if (hour < 21.5f) { float t = (hour - 19.5f) / 2f; sky = Color.Lerp(DuskSky, NightSky, t); light = Color.Lerp(DuskLight, NightLight, t); intensity = Mathf.Lerp(0.85f, 0.35f, t); }
            else { sky = NightSky; light = NightLight; intensity = 0.35f; }

            sky = Color.Lerp(sky, RainSky * Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(0.35f, 1.2f, intensity)), Rain * 0.6f);
            intensity *= 1f - 0.4f * Rain;

            if (Sun != null)
            {
                // The sun crosses the sky from 6:00 to 20:00; at night the moon lights from above.
                float dayT = Mathf.InverseLerp(6f, 20f, hour);
                float elevation = hour >= 6f && hour <= 20f ? Mathf.Lerp(12f, 168f, dayT) : 60f;
                Sun.transform.rotation = Quaternion.Euler(elevation > 90f ? 180f - elevation : elevation, -35f + dayT * 70f + (elevation > 90f ? 180f : 0f), 0f);
                Sun.color = light;
                Sun.intensity = intensity;
                Sun.shadowStrength = Mathf.Lerp(0.75f, 0.35f, Rain);
            }
            RenderSettings.ambientLight = Color.Lerp(sky, Color.white, 0.35f) * Mathf.Lerp(0.55f, 0.75f, Mathf.InverseLerp(0.35f, 1.2f, intensity));
            RenderSettings.fogColor = sky;
            if (Camera != null) Camera.backgroundColor = sky;
        }
    }
}
