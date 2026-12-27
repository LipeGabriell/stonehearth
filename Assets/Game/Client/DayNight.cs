using Hearth.Village;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Hearth.Client
{
    /// <summary>
    /// Light and sky follow the colony's clock: warm mornings, soft golden afternoons, pink
    /// dusks and calm blue nights that stay readable. The night is the approved preview's
    /// (specs/ILUMINACAO.md): a cold ambient, stronger from above, a faint blue moon with shadows, a
    /// dark sky with a violet rim; HearthNight.hlsl does the sum, this hands it the numbers.
    /// </summary>
    public class DayNight : MonoBehaviour
    {
        public Light Sun;
        public Camera Camera;

        static readonly int WaterSky = Shader.PropertyToID("_WaterSky");
        static readonly int SkyTop = Shader.PropertyToID("_SkyTop"), SkyHorizon = Shader.PropertyToID("_SkyHorizon"),
            SkyGlow = Shader.PropertyToID("_SkyGlow"), SunDir = Shader.PropertyToID("_SunDir"), MoonDir = Shader.PropertyToID("_MoonDir"),
            SunTint = Shader.PropertyToID("_SunTint"), NightId = Shader.PropertyToID("_Night"),
            SkyRing = Shader.PropertyToID("_SkyRing");
        // O céu da receita: (12,15,34) no alto, um violeta escuro na beira do horizonte, (23,27,44) na névoa e na
        // serra da frente, que são a mesma cor: a terra longe some nela.
        static readonly Color NightRing = Cozy.Hex(0x30233C), NightZenith = Cozy.Hex(0x0C0F22), NightFog = Cozy.Hex(0x171B2C);
        /// <summary>O nevoeiro e a chuva da noite: mais claros que o céu limpo, para a vila se ler por dentro deles.</summary>
        static readonly Color NightHaze = Cozy.Hex(0x343A52);
        static readonly Color NightCloudLit = Cozy.Hex(0x3E3A5C), NightCloudShade = Cozy.Hex(0x232338);
        static readonly Color DayZenith = Cozy.Hex(0x3063C6);

        // A luz da receita, em sRGB somado (a conta da prévia; HearthNight.hlsl). Ambiente (0,46 0,50 0,66), 1,15
        // dele numa face para cima e 0,55 numa para baixo; lua (0,42 0,48 0,66) vinda de (-0,55 0,75 -0,42).
        static readonly Vector3 AmbientHigh = new Vector3(0.529f, 0.575f, 0.759f), AmbientLow = new Vector3(0.253f, 0.275f, 0.396f);
        static readonly Vector3 Moonlight = new Vector3(0.42f, 0.48f, 0.66f), MoonFrom = new Vector3(-0.55f, 0.75f, -0.42f);
        static readonly int AmbHigh = Shader.PropertyToID("_HearthAmbHigh"), AmbLow = Shader.PropertyToID("_HearthAmbLow"), MoonId = Shader.PropertyToID("_HearthMoon");
        /// <summary>A luz direcional passa do sol à lua nesta hora, e da lua ao sol nesta: apagada nos dois lados da troca.</summary>
        const float MoonRises = 20.4f, MoonSets = 5.7f;

        /// <summary>O brilho da noite (Bloom): pesa quanto é noite; de dia vale o da cena.</summary>
        Volume _nightImage;
        VolumeProfile _nightProfile;
        Bloom _nightBloom;

        /// <summary>Quanto é noite: 0 até 19:30, 1 das 21:30 às 5, 0 de novo às 7, sem quina.</summary>
        public static float NightAt(float hour)
        {
            float n = hour >= 19f ? (hour - 19.5f) / 2f : hour < 5f ? 1f : hour < 7f ? 1f - (hour - 5f) / 2f : 0f;
            return Mathf.SmoothStep(0f, 1f, n);
        }
        static readonly Color DawnGlow = Cozy.Hex(0xFFB06A), DuskGlow = Cozy.Hex(0xFF7E6B);
        /// <summary>The sky: a skybox drawn in squares (Resources/Sky), the sun and moon crossing it.</summary>
        Material _sky;
        static readonly Color NightSky = Cozy.Hex(0x2E3B5C);
        static readonly Color DawnSky = Cozy.Hex(0xF2C29A);
        static readonly Color DaySky = Cozy.Hex(0x95D6F2);
        static readonly Color DuskSky = Cozy.Hex(0xF18C79);
        static readonly Color NightLight = Cozy.Hex(0x8EA6D6);
        static readonly Color DawnLight = Cozy.Hex(0xFFC98E);
        static readonly Color DayLight = Cozy.Hex(0xFFF1D8);
        static readonly Color DuskLight = Cozy.Hex(0xFFB38A);

        public float Hour { get; private set; } = 10f;

        /// <summary>Sun positions an hour (its direction changes in these steps).</summary>
        const float SunSteps = 30f;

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
            _nightProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _nightProfile.hideFlags = HideFlags.DontSave;
            _nightBloom = _nightProfile.Add<Bloom>();
            // Só o que passa de 150/255, em volta larga: os três raios da prévia.
            _nightBloom.threshold.Override(0.59f);
            _nightBloom.intensity.Override(NightBloom);
            _nightBloom.scatter.Override(0.62f);
            _nightImage = gameObject.AddComponent<Volume>();
            _nightImage.isGlobal = true;
            _nightImage.priority = 10f;
            _nightImage.weight = 0f;
            _nightImage.sharedProfile = _nightProfile;
            // Unity's fog is the weather's only (fog days); the edge of what is drawn has its own (EdgeFog).
            RenderSettings.fog = false;
            RenderSettings.fogMode = FogMode.Linear;
        }

        static void Cascades(int count)
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp && urp.shadowCascadeCount != count) urp.shadowCascadeCount = count;
        }

        const float NightBloom = 0.32f;

        void OnDisable()
        {
            // Nada da noite fica nos shaders para a cena seguinte (ou para uma captura com luz própria).
            Shader.SetGlobalVector(AmbHigh, Vector4.zero);
            FireLights.Night = 0f;
            if (GameSettings.Shadows > 0) Cascades(GameSettings.ShadowCascades);
        }

        void OnDestroy()
        {
            if (_nightProfile != null) Destroy(_nightProfile);
        }

        void LateUpdate()
        {
            bool raining = false, stormy = false, snowing = false, foggy = false, blizzard = false;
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
                Dry(world.EntityManager);
                stormy = raining && WeatherSystem.IsHeavy(world.EntityManager);
                WeatherKind kind = WeatherSystem.KindNow(world.EntityManager);
                snowing = kind == WeatherKind.Snow || kind == WeatherKind.Blizzard;
                // A nevasca é do frio de base (FrostRules): fora dele, a mesma frente é neve comum.
                blizzard = kind == WeatherKind.Blizzard && ColdAhead(world.EntityManager);
                foggy = kind == WeatherKind.Fog;
            }
            // (Snap: the developer controls and tests change the weather at once, no easing in.)
            // Tempo de jogo: na pausa o céu também para.
            float step = s_snap ? 1e6f : Time.deltaTime;
            s_snap = false;
            Snow = Mathf.MoveTowards(Snow, snowing ? 1f : 0f, step * 0.2f);
            Blizzard = Mathf.MoveTowards(Blizzard, blizzard ? 1f : 0f, step * 0.2f);
            Fog = Mathf.MoveTowards(Fog, foggy ? 1f : 0f, step * 0.15f);
            // A fog day closes the view in, by distance from the eye; a clear day has none of it
            // (the edge of what is drawn fades on its own: EdgeFog). The shaders take the thicker.
            RenderSettings.fog = Fog > 0f || Blizzard > 0f;
            float clear = Camera != null ? Camera.farClipPlane : FogRules.WeatherClearReach;
            RenderSettings.fogStartDistance = Mathf.Min(Mathf.Lerp(clear, FogRules.WeatherStart, Fog), Mathf.Lerp(clear, FogRules.BlizzardStart, Blizzard));
            RenderSettings.fogEndDistance = Mathf.Min(Mathf.Lerp(clear, FogRules.WeatherEnd, Fog), Mathf.Lerp(clear, FogRules.BlizzardEnd, Blizzard));
            // Rain eases in and out over a few seconds: greyer sky, softer light, drops falling.
            // A storm pours harder than a shower.
            Rain = Mathf.MoveTowards(Rain, raining ? (stormy ? 1.6f : 1f) : 0f, step * 0.25f);
            Storm = Mathf.MoveTowards(Storm, stormy ? 1f : 0f, step * 0.15f);
            Apply(Hour);
            if (_sunData != null) _sunData.lightCookieOffset = Clouds.Drift; // the shadows go with the clouds, with the wind
            if (Sun != null)
            {
                // The player's settings: shadows off, cloud shadows off.
                LightShadows shadows = GameSettings.Shadows == 0 ? LightShadows.None : LightShadows.Soft;
                if (Sun.shadows != shadows) Sun.shadows = shadows;
                Texture cookie = GameSettings.CloudShadows ? _clouds : null;
                if (Sun.cookie != cookie) Sun.cookie = cookie;
            }
            // The drops and flakes themselves: Precipitation, on the GPU.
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
            float night = NightAt(hour);
            Vector3 sun = SkyDirection(hour), moon = SkyDirection(hour + 12f >= 24f ? hour - 12f : hour + 12f);
            Color top = Color.Lerp(sky, Color.Lerp(DayZenith, NightZenith, night), Mathf.Lerp(0.78f, 1f - 0.4f * Rain, night));
            float low = Mathf.Clamp01(1f - Mathf.Abs(sun.y) * 1.65f) * (sun.y > -0.3f ? 1f : 0f);
            Color glow = hour < 12f ? DawnGlow : DuskGlow;
            glow.a = low * (1f - 0.7f * Rain) * Mathf.Lerp(1f, 0.12f, night); // o clarão do sol espera a noite sair
            Color tint = Color.Lerp(new Color(1f, 0.93f, 0.68f), light, 0.35f);
            Shader.SetGlobalVector(SkyTop, top.linear);
            Shader.SetGlobalVector(SkyHorizon, sky.linear);
            Shader.SetGlobalVector(SkyGlow, glow.linear);
            Shader.SetGlobalVector(SunDir, new Vector4(sun.x, sun.y, sun.z, sun.y > -0.1f && Rain < 0.8f && Blizzard < 0.5f ? 1f : 0f));
            Shader.SetGlobalVector(MoonDir, new Vector4(moon.x, moon.y, moon.z, moon.y > -0.1f ? Mathf.Clamp01(0.35f + night) * (1f - 0.6f * Rain) : 0f));
            Shader.SetGlobalVector(SunTint, tint.linear);
            Shader.SetGlobalFloat(NightId, night * (1f - Rain) * (1f - Blizzard));
            // At night a dim violet rim all round the horizon, behind the far ridges (Sky.shader).
            Color ring = NightRing;
            ring.a = night * 0.8f * (1f - 0.7f * Rain) * (1f - Blizzard);
            Shader.SetGlobalVector(SkyRing, ring.linear);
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
            // Na nevasca, a cor do céu fechado: a camada baixa cobre tudo (Clouds).
            Clouds.Lit = Color.Lerp(Clouds.Lit, sky * 1.04f, Blizzard * 0.8f);
            Clouds.Shaded = Color.Lerp(Clouds.Shaded, sky * 0.9f, Blizzard * 0.8f);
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
        /// <summary>A nevasca sobre o frio de base, 0..1: neve grossa de lado, céu fechado, vista curta.</summary>
        public static float Blizzard;
        static readonly Color BlizzardSky = new Color(0.70f, 0.74f, 0.80f);

        /// <summary>Quanto a vegetação está seca agora (0 a 1), e o relógio da última conta.</summary>
        float _dry = -1f;
        double _drySeconds;

        /// <summary>Do verde à palha, pela secura: começa em 40 e é inteira em 95. A chuva de hoje já conta (a
        /// secura só desce na virada do dia), e a mudança toda leva um quarto de dia do jogo.</summary>
        public static float DrynessLook(in Weather w)
        {
            float dryness = w.Dryness;
            if (w.WetToday == WeatherRules.Stormy || w.Kind == WeatherKind.Storm) dryness -= WeatherRules.StormDay;
            else if (w.WetToday == WeatherRules.Rainy || w.Raining) dryness -= WeatherRules.RainDay;
            return Mathf.InverseLerp(WeatherRules.DroughtUntil, 95f, dryness);
        }

        void Dry(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Weather), typeof(WorldTime));
            if (q.IsEmpty) return;
            double now = q.GetSingleton<WorldTime>().Seconds;
            float target = DrynessLook(q.GetSingleton<Weather>());
            float step = (float)((now - _drySeconds) / (WorldTime.DayLength * 0.25));
            _drySeconds = now;
            // Mundo novo, relógio que voltou, salto de tempo ou de clima: já na cor certa.
            _dry = _dry < 0f || step < 0f || step > 0.2f || s_snap ? target : Mathf.MoveTowards(_dry, target, step);
            Hearth.Voxels.SubchunkRenderSystem.DroughtTint = _dry;
            VoxArt.SetDryness(_dry);
        }

        /// <summary>Onde a câmera olha é frio de base (o bioma frio, ou acima da linha da neve)?</summary>
        bool ColdAhead(EntityManager em)
        {
            Vector3 at = Camera == null ? Vector3.zero : Camera.TryGetComponent(out CameraRig rig) ? rig.Focus : Camera.transform.position;
            if (at.y >= FrostRules.SnowLine) return true;
            using var q = em.CreateEntityQuery(typeof(Hearth.Voxels.VoxelWorldConfig), typeof(Hearth.Voxels.WorldMapData));
            if (q.IsEmpty) return true;
            var ctx = Hearth.Voxels.VoxelWorldBootstrap.TerrainContextOf(em);
            return Hearth.Voxels.TerrainGenerator.Column(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z), ctx).Biome == Hearth.Voxels.Biome.Cold;
        }

        static bool s_snap;

        /// <summary>Take the weather as it is now at once (rain, storm, snow, fog), not easing into it.</summary>
        public static void Snap()
        {
            s_snap = true; // the next update jumps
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

        /// <summary>A noite da receita para os shaders do mundo, com o clima, a magia e o brilho do jogador.</summary>
        void Night(float night, float moon, float brightness)
        {
            FireLights.Night = night;
            if (_nightImage != null)
            {
                _nightImage.weight = night;
                // No preset Baixo a noite não tem brilho (o passe dele nem roda).
                _nightBloom.intensity.value = GameSettings.Picture == GameSettings.Quality.Low ? 0f : NightBloom;
            }
            float dim = FireLights.Dimmed * brightness;
            // A chuva e a tempestade tiram a lua antes do ambiente: a vila ainda se lê.
            float ambient = dim * (1f - 0.05f * Mathf.Clamp01(Rain)) * (1f - 0.05f * Storm);
            Vector3 flash = new Vector3(FlashLight.r, FlashLight.g, FlashLight.b) * (Flash * 0.8f * brightness);
            Shader.SetGlobalVector(AmbHigh, AmbientHigh * ambient + flash);
            Shader.SetGlobalVector(AmbLow, AmbientLow * ambient + flash * 0.5f);
            Shader.SetGlobalVector(MoonId, Moonlight * (dim * moon * (1f - 0.55f * Mathf.Clamp01(Rain)) * (1f - 0.6f * Blizzard)));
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
            sky = Color.Lerp(sky, BlizzardSky * Mathf.Lerp(0.4f, 1f, Mathf.InverseLerp(0.35f, 1.1f, intensity)), Blizzard * 0.9f);
            intensity *= 1f - 0.35f * Blizzard;
            float brightness = GameSettings.Brightness; // the player's setting
            // A storm darkens the day further; a lightning flash lights everything white for a moment.
            intensity *= 1f - 0.25f * Storm;
            light = Color.Lerp(light, FlashLight, Flash);
            intensity += Flash * 1.6f;
            sky = Color.Lerp(sky, sky * 0.72f, Storm);

            float night = NightAt(hour);
            bool moon = hour >= MoonRises || hour < MoonSets;
            // Na troca do sol pela lua (e de volta) a luz direcional está apagada: a sombra não pula de lado.
            float share = hour >= 12f
                ? moon ? Mathf.SmoothStep(0f, 1f, (hour - MoonRises) / 0.9f) : Mathf.SmoothStep(0f, 1f, (MoonRises - hour) / 0.9f)
                : moon ? Mathf.SmoothStep(0f, 1f, (MoonSets - hour) / 0.7f) : Mathf.SmoothStep(0f, 1f, (hour - MoonSets) / 1.1f);
            Night(night, moon ? share : 0f, brightness);

            if (Sun != null)
            {
                // The sun crosses the sky from 6:00 to 20:00; at night the moon lights from above.
                // It moves in steps of two game minutes (about 0.4 degrees): turned a little every
                // frame, the shadow map's texels shift each frame and every shadow edge shimmers;
                // held between steps, the shadows stand still and move by a hair now and then.
                float sunHour = Mathf.Floor(hour * SunSteps) / SunSteps;
                float dayT = Mathf.InverseLerp(6f, 20f, sunHour);
                float elevation = Mathf.Lerp(12f, 168f, dayT);
                Sun.transform.rotation = moon ? Quaternion.LookRotation(-MoonFrom)
                    : Quaternion.Euler(elevation > 90f ? 180f - elevation : elevation, -35f + dayT * 70f + (elevation > 90f ? 180f : 0f), 0f);
                Sun.color = light;
                // Apagada de todo, o URP deixa de tratá-la como a principal: fica um fio.
                Sun.intensity = Mathf.Max(0.001f, intensity * brightness * share);
                Sun.shadowStrength = Mathf.Lerp(moon ? 0.95f : 0.75f, 0.35f, Rain);
            }
            // A sombra da lua numa cascata só (trocada com a luz apagada): com quatro, copas e barrancos altos
            // saíam nas cascatas de perto com pedaços a mais e a menos, em faixas cortadas em arco.
            if (GameSettings.Shadows > 0) Cascades(moon ? 1 : GameSettings.ShadowCascades);
            // A high ambient, as a diorama has: the side in shade stays at about half the light.
            // Na troca do sol pela lua o ambiente segura um pouco a claridade.
            float dusk = 1f + 0.45f * (1f - share);
            RenderSettings.ambientLight = (Color.Lerp(sky, Color.white, 0.4f) * Mathf.Lerp(0.6f, 0.95f, Mathf.InverseLerp(0.35f, 1.1f, intensity))
                + FlashLight * (Flash * 0.5f)) * (brightness * dusk);
            // De noite a terra longe some na cor da serra da frente; com chuva, neve ou nevoeiro, numa mais clara.
            Color nightSky = Color.Lerp(NightFog, NightHaze, Mathf.Max(Fog, Mathf.Clamp01(Rain) * 0.6f));
            nightSky = Color.Lerp(nightSky, BlizzardSky * 0.45f, Blizzard * 0.9f);
            nightSky = Color.Lerp(nightSky, FlashLight * 0.6f, Flash * 0.5f);
            sky = Color.Lerp(sky, nightSky, night);
            RenderSettings.fogColor = sky;
            if (Camera != null) Camera.backgroundColor = sky;
            ApplySky(hour, sky, light);
            Shader.SetGlobalVector(WaterSky, sky.linear); // the water reflects it
        }
    }
}
