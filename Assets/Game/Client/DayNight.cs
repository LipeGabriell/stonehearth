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

        static readonly int WaterSky = Shader.PropertyToID("_WaterSky");
        static readonly int SkyTop = Shader.PropertyToID("_SkyTop"), SkyHorizon = Shader.PropertyToID("_SkyHorizon"),
            SkyGlow = Shader.PropertyToID("_SkyGlow"), SunDir = Shader.PropertyToID("_SunDir"), MoonDir = Shader.PropertyToID("_MoonDir"),
            SunTint = Shader.PropertyToID("_SunTint"), NightId = Shader.PropertyToID("_Night"),
            SkyRing = Shader.PropertyToID("_SkyRing"), SkyMilky = Shader.PropertyToID("_SkyMilky");
        static readonly Color NightRing = Cozy.Hex(0x6A4FA8), Milky = Cozy.Hex(0x8C86D9);
        static readonly Color NightCloudLit = Cozy.Hex(0x8C82D8), NightCloudShade = Cozy.Hex(0x3B3478);
        static readonly Color DayZenith = Cozy.Hex(0x4A86D8), NightZenith = Cozy.Hex(0x121A52);
        static readonly Color DawnGlow = Cozy.Hex(0xFFB06A), DuskGlow = Cozy.Hex(0xFF7E6B);
        /// <summary>The sky: a skybox drawn in squares (Resources/Sky), the sun and moon crossing it.</summary>
        Material _sky;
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

        void Start()
        {
            if (Sun != null)
            {
                _clouds = CloudCookie((int)CloudSize, 7);
                Sun.cookie = _clouds;
                _sunData = Sun.GetUniversalAdditionalLightData();
                if (_sunData != null) _sunData.lightCookieSize = new Vector2(CloudSize, CloudSize);
            }
            Material sky = Resources.Load<Material>("Sky/Sky");
            if (sky != null)
            {
                _sky = new Material(sky) { name = "Sky (runtime)", hideFlags = HideFlags.DontSave };
                RenderSettings.skybox = _sky;
                if (Camera != null) Camera.clearFlags = CameraClearFlags.Skybox;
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
            Storm = Mathf.MoveTowards(Storm, stormy ? 1f : 0f, Time.deltaTime * 0.15f);
            Apply(Hour);
            if (_sunData != null) _sunData.lightCookieOffset = Clouds.Drift; // the shadows go with the clouds, with the wind
            if (Rain > 0.01f) DrawRain();
            if (Snow > 0.01f) DrawSnow();
            CubeFx.Flush();
        }

        /// <summary>
        /// The sky's colours and where the sun and moon stand: the sun rises in the east around
        /// five, crosses as the light does and sets around nine at night; the moon follows half a
        /// day behind. The horizon is the fog's colour (the land fades into it), the top deeper; at
        /// dawn and dusk a warm glow on the sun's side; stars come out at night. Clouds take the
        /// sky's tint.
        /// </summary>
        void ApplySky(float hour, Color sky, Color light)
        {
            float night = hour >= 19f ? Mathf.Clamp01((hour - 19.5f) / 2f) : hour < 5f ? 1f : hour < 7f ? 1f - (hour - 5f) / 2f : 0f;
            Vector3 sun = SkyDirection(hour), moon = SkyDirection(hour + 12f >= 24f ? hour - 12f : hour + 12f);
            Color top = Color.Lerp(sky, Color.Lerp(DayZenith, NightZenith, night), 0.78f);
            float low = Mathf.Clamp01(1f - Mathf.Abs(sun.y) * 3.5f) * (sun.y > -0.3f ? 1f : 0f);
            Color glow = hour < 12f ? DawnGlow : DuskGlow;
            glow.a = low * (1f - 0.7f * Rain);
            Color tint = Color.Lerp(new Color(1f, 0.93f, 0.68f), light, 0.35f);
            Shader.SetGlobalColor(SkyTop, top);
            Shader.SetGlobalColor(SkyHorizon, sky);
            Shader.SetGlobalColor(SkyGlow, glow);
            Shader.SetGlobalVector(SunDir, new Vector4(sun.x, sun.y, sun.z, sun.y > -0.1f && Rain < 0.8f ? 1f : 0f));
            Shader.SetGlobalVector(MoonDir, new Vector4(moon.x, moon.y, moon.z, moon.y > -0.1f ? Mathf.Clamp01(0.35f + night) * (1f - 0.6f * Rain) : 0f));
            Shader.SetGlobalColor(SunTint, tint);
            Shader.SetGlobalFloat(NightId, night * (1f - Rain));
            // At night a violet glow all round the horizon and the Milky Way overhead.
            Color ring = NightRing;
            ring.a = night * 0.75f * (1f - 0.7f * Rain);
            Shader.SetGlobalColor(SkyRing, ring);
            Color milky = Milky;
            milky.a = 0.55f;
            Shader.SetGlobalColor(SkyMilky, milky);
            // The clouds: lit tops in the light's colour, shaded sides toward the sky's.
            // By day white and pale blue; at night lilac tops over deep violet-blue, as moonlit
            // clouds are drawn.
            Color dayLit = Color.Lerp(Color.white, light, 0.35f);
            Color dayShade = Color.Lerp(Color.Lerp(new Color(0.88f, 0.91f, 0.97f), sky, 0.3f), RainSky, Rain * 0.5f);
            Clouds.Lit = Color.Lerp(dayLit, NightCloudLit, night);
            Clouds.Shaded = Color.Lerp(dayShade, NightCloudShade, night);
            // Rain greys them; a storm's are dark slate, lit from inside by the lightning.
            float grey = Mathf.Clamp01(Rain * 0.35f + Storm * 0.75f);
            Color stormLit = Color.Lerp(StormCloudLit, StormCloudLit * 0.45f, night), stormShade = Color.Lerp(StormCloudShade, StormCloudShade * 0.5f, night);
            Clouds.Lit = Color.Lerp(Color.Lerp(Clouds.Lit, stormLit, grey), FlashLight, Flash * 0.7f);
            Clouds.Shaded = Color.Lerp(Color.Lerp(Clouds.Shaded, stormShade, grey), FlashLight * 0.8f, Flash * 0.5f);
        }

        /// <summary>Toward the sun at an hour (the moon: the hour half a day on): it climbs from the
        /// eastern horizon as the light turns, the same arc the sunlight comes from by day.</summary>
        static Vector3 SkyDirection(float hour)
        {
            float t = (hour - 6f) / 14f;
            float elevation = Mathf.LerpUnclamped(12f, 168f, t);
            float yaw = -35f + Mathf.Clamp01(t) * 70f;
            return -(Quaternion.Euler(elevation, yaw, 0f) * Vector3.forward);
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
                CubeFx.Add(p, 0.12f, Flake, false);
            }
        }

        /// <summary>How much it is raining, 0..1 (eased).</summary>
        public static float Rain;
        static readonly Color RainSky = new Color(0.55f, 0.6f, 0.66f);
        /// <summary>0..1: how far a storm has come in (dark heavy clouds, lightning).</summary>
        public static float Storm;
        /// <summary>A lightning flash now (Lightning sets it, fading in a moment): lights the world white.</summary>
        public static float Flash;
        static readonly Color StormCloudLit = new Color(0.46f, 0.48f, 0.54f), StormCloudShade = new Color(0.2f, 0.21f, 0.26f);
        static readonly Color FlashLight = new Color(0.86f, 0.9f, 1f);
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
                CubeFx.Add(Matrix4x4.TRS(p, Quaternion.identity, new Vector3(0.05f, 0.4f, 0.05f)), Drop, false);
            }
        }

        /// <summary>A tiling texture of cloud shadows made of squares: one texel a block, each cloud a
        /// few overlapping rectangles, hard-edged in two steps (light under a cloud drops to about
        /// 85% at its edge and 70% in its heart). Nothing round, as everything in the world.</summary>
        public static Texture2D CloudCookie(int size, int seed)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point, name = "Cloud shadows", hideFlags = HideFlags.DontSave };
            var shade = new int[size * size];
            var random = new System.Random(seed);
            for (int c = 0; c < 8; c++)
            {
                int cx = random.Next(size), cy = random.Next(size);
                int pieces = 2 + random.Next(3);
                for (int k = 0; k < pieces; k++)
                {
                    int w = 6 + random.Next(12), h = 4 + random.Next(8);
                    int x0 = cx + random.Next(-8, 9) - w / 2, y0 = cy + random.Next(-5, 6) - h / 2;
                    for (int y = y0 - 1; y <= y0 + h; y++)
                    for (int x = x0 - 1; x <= x0 + w; x++)
                    {
                        int i = ((y % size + size) % size) * size + (x % size + size) % size;
                        bool rim = y == y0 - 1 || y == y0 + h || x == x0 - 1 || x == x0 + w;
                        shade[i] = System.Math.Max(shade[i], rim ? 1 : 2);
                    }
                }
            }
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte v = shade[i] switch { 2 => 179, 1 => 217, _ => 255 };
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
            float brightness = GameSettings.Brightness; // the player's setting
            // A storm darkens the day further; a lightning flash lights everything white for a moment.
            intensity *= 1f - 0.25f * Storm;
            light = Color.Lerp(light, FlashLight, Flash);
            intensity += Flash * 1.6f;
            sky = Color.Lerp(sky, sky * 0.72f, Storm);

            if (Sun != null)
            {
                // The sun crosses the sky from 6:00 to 20:00; at night the moon lights from above.
                float dayT = Mathf.InverseLerp(6f, 20f, hour);
                float elevation = hour >= 6f && hour <= 20f ? Mathf.Lerp(12f, 168f, dayT) : 60f;
                Sun.transform.rotation = Quaternion.Euler(elevation > 90f ? 180f - elevation : elevation, -35f + dayT * 70f + (elevation > 90f ? 180f : 0f), 0f);
                Sun.color = light;
                Sun.intensity = intensity * brightness;
                Sun.shadowStrength = Mathf.Lerp(0.75f, 0.35f, Rain);
            }
            // A high ambient, as a diorama has: the side in shade stays at about half the light.
            RenderSettings.ambientLight = (Color.Lerp(sky, Color.white, 0.4f) * Mathf.Lerp(0.6f, 0.95f, Mathf.InverseLerp(0.35f, 1.1f, intensity))
                + FlashLight * (Flash * 0.5f)) * brightness;
            RenderSettings.fogColor = sky;
            if (Camera != null) Camera.backgroundColor = sky;
            ApplySky(hour, sky, light);
            Shader.SetGlobalVector(WaterSky, new Vector4(sky.r, sky.g, sky.b, 1f)); // the water reflects it
        }
    }
}
