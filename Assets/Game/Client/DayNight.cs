using Hearth.Village;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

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

        /// <summary>Cloud shadows: a soft cookie on the sun, drifting with the wind.</summary>
        Texture2D _clouds;
        UniversalAdditionalLightData _sunData;
        public const float CloudSize = 110f;
        static readonly Vector2 CloudDrift = new Vector2(0.9f, 0.35f);

        void Start()
        {
            if (Sun != null)
            {
                _clouds = CloudCookie(128, 7);
                Sun.cookie = _clouds;
                _sunData = Sun.GetUniversalAdditionalLightData();
                if (_sunData != null) _sunData.lightCookieSize = new Vector2(CloudSize, CloudSize);
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 140f;
            RenderSettings.fogEndDistance = 420f;
        }

        void LateUpdate()
        {
            bool raining = false, stormy = false, snowing = false, foggy = false;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world != null)
            {
                using var query = world.EntityManager.CreateEntityQuery(typeof(WorldTime));
                if (!query.IsEmpty)
                {
                    Hour = query.GetSingleton<WorldTime>().Hour;
                    Hearth.Voxels.SubchunkRenderSystem.SeasonTint = (int)query.GetSingleton<WorldTime>().Season;
                }
                raining = WeatherSystem.IsRaining(world.EntityManager);
                stormy = raining && WeatherSystem.IsHeavy(world.EntityManager);
                WeatherKind kind = WeatherSystem.KindNow(world.EntityManager);
                snowing = kind == WeatherKind.Snow;
                foggy = kind == WeatherKind.Fog;
            }
            Snow = Mathf.MoveTowards(Snow, snowing ? 1f : 0f, Time.deltaTime * 0.2f);
            Fog = Mathf.MoveTowards(Fog, foggy ? 1f : 0f, Time.deltaTime * 0.15f);
            // Fog closes the view in; the clear day's haze stays far off.
            RenderSettings.fogStartDistance = Mathf.Lerp(140f, 25f, Fog);
            RenderSettings.fogEndDistance = Mathf.Lerp(420f, 130f, Fog);
            // Rain eases in and out over a few seconds: greyer sky, softer light, drops falling.
            // A storm pours harder than a shower.
            Rain = Mathf.MoveTowards(Rain, raining ? (stormy ? 1.6f : 1f) : 0f, Time.deltaTime * 0.25f);
            Apply(Hour);
            if (_sunData != null) _sunData.lightCookieOffset = CloudDrift * Time.time;
            if (Rain > 0.01f) DrawRain();
            if (Snow > 0.01f) DrawSnow();
        }

        /// <summary>How much it is snowing and how foggy it is, 0..1 (eased).</summary>
        public static float Snow, Fog;
        static readonly Color Flake = new Color(0.96f, 0.97f, 1f);

        /// <summary>Flakes drifting down slowly, swaying, round where the camera looks.</summary>
        void DrawSnow()
        {
            Vector3 focus = Camera != null && Camera.TryGetComponent(out CameraRig rig) ? rig.Focus : Vector3.zero;
            int flakes = Mathf.RoundToInt(260 * Snow);
            float t = Time.time;
            for (int i = 0; i < flakes; i++)
            {
                float hx = Mathf.Repeat(i * 0.6180339f, 1f), hz = Mathf.Repeat(i * 0.7548776f, 1f), h0 = Mathf.Repeat(i * 0.5698403f, 1f);
                float fall = Mathf.Repeat(h0 + t * 0.12f, 1f);
                float sway = Mathf.Sin(t * 1.3f + i) * 0.6f;
                var p = new Vector3(focus.x + (hx - 0.5f) * 30f + sway, focus.y + 14f - fall * 18f, focus.z + (hz - 0.5f) * 30f);
                Cubes.Draw(Matrix4x4.TRS(p, Quaternion.identity, Vector3.one * 0.12f), Flake, false);
            }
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

        /// <summary>A tiling texture of soft cloud shadows: white sky with a few round grey blobs
        /// (the light under a cloud drops to about 70%).</summary>
        public static Texture2D CloudCookie(int size, int seed)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Cloud shadows", hideFlags = HideFlags.DontSave };
            var shade = new float[size * size];
            var random = new System.Random(seed);
            for (int c = 0; c < 9; c++)
            {
                float cx = (float)random.NextDouble() * size, cy = (float)random.NextDouble() * size;
                float r = size * (0.08f + 0.1f * (float)random.NextDouble());
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // Distance on the torus, so the texture tiles.
                    float dx = Mathf.Abs(x - cx); dx = Mathf.Min(dx, size - dx);
                    float dy = Mathf.Abs(y - cy); dy = Mathf.Min(dy, size - dy);
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                    shade[y * size + x] = Mathf.Max(shade[y * size + x], Mathf.SmoothStep(1f, 0f, Mathf.Clamp01((d - 0.6f) / 0.4f)));
                }
            }
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte v = (byte)Mathf.RoundToInt(255f * (1f - 0.3f * shade[i]));
                pixels[i] = new Color32(v, v, v, v);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        public void Apply(float hour)
        {
            // Key colours through the day.
            Color sky, light;
            float intensity;
            if (hour < 5f) { sky = NightSky; light = NightLight; intensity = 0.35f; }
            else if (hour < 7.5f) { float t = (hour - 5f) / 2.5f; sky = Color.Lerp(NightSky, DawnSky, t); light = Color.Lerp(NightLight, DawnLight, t); intensity = Mathf.Lerp(0.35f, 0.9f, t); }
            else if (hour < 10f) { float t = (hour - 7.5f) / 2.5f; sky = Color.Lerp(DawnSky, DaySky, t); light = Color.Lerp(DawnLight, DayLight, t); intensity = Mathf.Lerp(0.9f, 1.1f, t); }
            else if (hour < 17f) { sky = DaySky; light = DayLight; intensity = 1.1f; }
            else if (hour < 19.5f) { float t = (hour - 17f) / 2.5f; sky = Color.Lerp(DaySky, DuskSky, t); light = Color.Lerp(DayLight, DuskLight, t); intensity = Mathf.Lerp(1.1f, 0.85f, t); }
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
            // A high ambient, as a diorama has: the side in shade stays at about half the light.
            RenderSettings.ambientLight = Color.Lerp(sky, Color.white, 0.4f) * Mathf.Lerp(0.6f, 0.95f, Mathf.InverseLerp(0.35f, 1.1f, intensity));
            RenderSettings.fogColor = sky;
            if (Camera != null) Camera.backgroundColor = sky;
        }
    }
}
