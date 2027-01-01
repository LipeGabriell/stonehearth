using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Hearth.Client
{
    /// <summary>
    /// The player's settings, kept on this computer (PlayerPrefs) and applied at start and when
    /// changed. A picture quality (low, medium, high) sets every detail at once; each can then be
    /// changed on its own (the quality reads "custom"), so a slow computer can turn off what is only
    /// decoration: plants swaying, the visible wind, particles, clouds and their shadows, shadows,
    /// the soft edges, the image's sharpness, and cap the frame rate. Plus the volume and brightness.
    /// The values are read once and kept here: the renderers ask every frame.
    /// </summary>
    public static class GameSettings
    {
        public enum Quality { Low, Medium, High, Custom }

        /// <summary>Valores editados na tela de configurações e gravados só quando o jogador aplica.</summary>
        public struct Draft
        {
            public Quality Picture;
            public float RenderScale, Brightness, Volume, Music, Ambience, Effects, Interface;
            public int Shadows, Antialias, Particles, FrameCap, ViewDistance;
            public bool PlantSway, WindStreaks, Clouds, CloudShadows, VSync, ShowFps, FightCalls, Bench;
        }

        const string Prefix = "aconchego.";
        static bool s_loaded;

        static Quality s_picture;
        static float s_volume, s_brightness, s_renderScale, s_music = 1f, s_ambience = 1f, s_effects = 1f, s_interface = 1f;
        static int s_shadows, s_antialias, s_particles, s_frameCap, s_viewDistance;
        static bool s_plantSway, s_windStreaks, s_clouds, s_cloudShadows, s_vsync, s_showFps, s_fightCalls = true, s_miniOpen, s_miniFar;
        static Hearth.Village.MapLayers s_mapLayers;

        static void Load()
        {
            if (s_loaded) return;
            s_loaded = true;
            s_picture = (Quality)PlayerPrefs.GetInt(Prefix + "quality", (int)Quality.High);
            s_volume = PlayerPrefs.GetFloat(Prefix + "volume", 0.6f);
            s_music = PlayerPrefs.GetFloat(Prefix + "music", 1f);
            s_ambience = PlayerPrefs.GetFloat(Prefix + "ambience", 1f);
            s_effects = PlayerPrefs.GetFloat(Prefix + "effects", 1f);
            s_interface = PlayerPrefs.GetFloat(Prefix + "interface", 1f);
            s_brightness = PlayerPrefs.GetFloat(Prefix + "brightness", 1f);
            Preset(s_picture == Quality.Custom ? Quality.High : s_picture, out s_renderScale, out s_shadows, out s_antialias, out s_particles,
                out s_plantSway, out s_windStreaks, out s_clouds, out s_cloudShadows);
            s_renderScale = PlayerPrefs.GetFloat(Prefix + "renderScale", s_renderScale);
            s_shadows = PlayerPrefs.GetInt(Prefix + "shadows", s_shadows);
            s_antialias = PlayerPrefs.GetInt(Prefix + "antialias", s_antialias);
            s_particles = PlayerPrefs.GetInt(Prefix + "particles", s_particles);
            s_plantSway = PlayerPrefs.GetInt(Prefix + "plantSway", s_plantSway ? 1 : 0) != 0;
            s_windStreaks = PlayerPrefs.GetInt(Prefix + "windStreaks", s_windStreaks ? 1 : 0) != 0;
            s_clouds = PlayerPrefs.GetInt(Prefix + "clouds", s_clouds ? 1 : 0) != 0;
            s_cloudShadows = PlayerPrefs.GetInt(Prefix + "cloudShadows", s_cloudShadows ? 1 : 0) != 0;
            s_vsync = PlayerPrefs.GetInt(Prefix + "vsync", 1) != 0;
            s_frameCap = PlayerPrefs.GetInt(Prefix + "frameCap", 0);
            s_showFps = PlayerPrefs.GetInt(Prefix + "showFps", 1) != 0;
            s_fightCalls = PlayerPrefs.GetInt(Prefix + "fightCalls", 1) != 0;
            s_viewDistance = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "viewDistance", 1), 0, 3);
            s_miniOpen = PlayerPrefs.GetInt(Prefix + "miniOpen", 1) != 0;
            s_miniFar = PlayerPrefs.GetInt(Prefix + "miniFar", 0) != 0;
            s_mapLayers = (Hearth.Village.MapLayers)PlayerPrefs.GetInt(Prefix + "mapLayers", (int)Hearth.Village.MapLayers.All) & Hearth.Village.MapLayers.All;
        }

        /// <summary>What a quality sets: sharpness, shadows (0 off .. 3 far), soft edges (1, 2, 4),
        /// particles (0 none, 1 few, 2 all), and the decorations on or off.</summary>
        static void Preset(Quality q, out float renderScale, out int shadows, out int antialias, out int particles,
            out bool sway, out bool streaks, out bool clouds, out bool cloudShadows)
        {
            switch (q)
            {
                case Quality.Low:
                    renderScale = 0.75f; shadows = 1; antialias = 1; particles = 1;
                    sway = false; streaks = false; clouds = true; cloudShadows = false;
                    break;
                case Quality.Medium:
                    renderScale = 1f; shadows = 2; antialias = 2; particles = 2;
                    sway = true; streaks = true; clouds = true; cloudShadows = true;
                    break;
                default:
                    renderScale = 1f; shadows = 3; antialias = 4; particles = 2;
                    sway = true; streaks = true; clouds = true; cloudShadows = true;
                    break;
            }
        }

        static void SaveInt(string key, int value) { PlayerPrefs.SetInt(Prefix + key, value); }
        static void SaveAll()
        {
            SaveInt("quality", (int)s_picture);
            PlayerPrefs.SetFloat(Prefix + "volume", s_volume);
            PlayerPrefs.SetFloat(Prefix + "music", s_music);
            PlayerPrefs.SetFloat(Prefix + "ambience", s_ambience);
            PlayerPrefs.SetFloat(Prefix + "effects", s_effects);
            PlayerPrefs.SetFloat(Prefix + "interface", s_interface);
            PlayerPrefs.SetFloat(Prefix + "brightness", s_brightness);
            PlayerPrefs.SetFloat(Prefix + "renderScale", s_renderScale);
            SaveInt("shadows", s_shadows);
            SaveInt("antialias", s_antialias);
            SaveInt("particles", s_particles);
            SaveInt("plantSway", s_plantSway ? 1 : 0);
            SaveInt("windStreaks", s_windStreaks ? 1 : 0);
            SaveInt("clouds", s_clouds ? 1 : 0);
            SaveInt("cloudShadows", s_cloudShadows ? 1 : 0);
            SaveInt("vsync", s_vsync ? 1 : 0);
            SaveInt("frameCap", s_frameCap);
            SaveInt("showFps", s_showFps ? 1 : 0);
            SaveInt("fightCalls", s_fightCalls ? 1 : 0);
            SaveInt("viewDistance", s_viewDistance);
            SaveInt("miniOpen", s_miniOpen ? 1 : 0);
            SaveInt("miniFar", s_miniFar ? 1 : 0);
            SaveInt("mapLayers", (int)s_mapLayers);
            PlayerPrefs.Save();
        }

        /// <summary>A detail changed by hand: the quality is now the player's own.</summary>
        static void Changed()
        {
            s_picture = Quality.Custom;
            SaveAll();
            Apply();
        }

        /// <summary>Low, medium or high: every detail as that quality has it.</summary>
        public static Quality Picture
        {
            get { Load(); return s_picture; }
            set
            {
                Load();
                s_picture = value;
                if (value != Quality.Custom)
                    Preset(value, out s_renderScale, out s_shadows, out s_antialias, out s_particles,
                        out s_plantSway, out s_windStreaks, out s_clouds, out s_cloudShadows);
                SaveAll();
                Apply();
            }
        }

        /// <summary>0.5..1: the share of the screen's pixels the picture is drawn at.</summary>
        public static float RenderScale { get { Load(); return s_renderScale; } set { Load(); s_renderScale = Mathf.Clamp(value, 0.5f, 1f); Changed(); } }
        /// <summary>0 off, 1 near, 2 middling, 3 far.</summary>
        public static int Shadows { get { Load(); return s_shadows; } set { Load(); s_shadows = Mathf.Clamp(value, 0, 3); Changed(); } }
        /// <summary>As camadas da sombra do sol, de dia.</summary>
        public static int ShadowCascades => Shadows >= 2 ? 4 : 2;
        /// <summary>Soft edges: 1 (off), 2 or 4 samples.</summary>
        public static int Antialias { get { Load(); return s_antialias; } set { Load(); s_antialias = value >= 4 ? 4 : value >= 2 ? 2 : 1; Changed(); } }
        /// <summary>0 none, 1 few, 2 all: rain and snow, spray and mist, sparks, bubbles, fireflies.</summary>
        public static int Particles { get { Load(); return s_particles; } set { Load(); s_particles = Mathf.Clamp(value, 0, 2); Changed(); } }
        /// <summary>How many particles of the full count are drawn (0, 0.35 or 1).</summary>
        public static float ParticleShare => Particles == 0 ? 0f : Particles == 1 ? 0.35f : 1f;
        /// <summary>Grass, flowers, crops, bushes and trees swaying in the wind.</summary>
        public static bool PlantSway { get { Load(); return s_plantSway; } set { Load(); s_plantSway = value; Changed(); } }
        /// <summary>The wind's streaks and the windmills' trails.</summary>
        public static bool WindStreaks { get { Load(); return s_windStreaks; } set { Load(); s_windStreaks = value; Changed(); } }
        public static bool Clouds { get { Load(); return s_clouds; } set { Load(); s_clouds = value; Changed(); } }
        public static bool CloudShadows { get { Load(); return s_cloudShadows; } set { Load(); s_cloudShadows = value; Changed(); } }
        public static bool VSync { get { Load(); return s_vsync; } set { Load(); s_vsync = value; SaveAll(); Apply(); } }
        /// <summary>How far the world is loaded and drawn around the camera: 0 near .. 3 very far.</summary>
        public static int ViewDistance { get { Load(); return s_viewDistance; } set { Load(); s_viewDistance = Mathf.Clamp(value, 0, 3); SaveAll(); } }
        /// <summary>The view distance in columns of chunks (16 blocks) around the camera.</summary>
        public static int ViewRadius => ViewDistance switch { 0 => 4, 1 => 6, 2 => 9, _ => 12 };
        /// <summary>A bancada de depuração (F10, Tools/cenas/LEIA-ME.md): desligada por padrão.</summary>
        public static bool Bench { get => PlayerPrefs.GetInt(Prefix + "bancada", 0) != 0; set { PlayerPrefs.SetInt(Prefix + "bancada", value ? 1 : 0); PlayerPrefs.Save(); Hearth.Village.DebugBench.Enabled = value || Hearth.Village.DebugBench.ReadCommandLine(); } }
        /// <summary>EXTRA-4: o minimapa aberto (senão, só o cabeçalho), a escala dele e as camadas do mapa (as mesmas
        /// no mapa grande).</summary>
        public static bool MiniOpen { get { Load(); return s_miniOpen; } set { Load(); s_miniOpen = value; SaveAll(); } }
        public static bool MiniFar { get { Load(); return s_miniFar; } set { Load(); s_miniFar = value; SaveAll(); } }
        public static Hearth.Village.MapLayers MapLayers { get { Load(); return s_mapLayers; } set { Load(); s_mapLayers = value; SaveAll(); } }
        /// <summary>Testes: como ao abrir o jogo de novo, tudo é lido outra vez das preferências.</summary>
        public static void Reload() => s_loaded = false;
        /// <summary>The frames a second and the slowest frame, in a corner (F3).</summary>
        public static bool ShowFps { get { Load(); return s_showFps; } set { Load(); s_showFps = value; SaveAll(); } }
        /// <summary>Os balões dos chamados na luta ("Troca!", "Cuidado!"). Desligados, os chamados valem do mesmo jeito.</summary>
        public static bool FightCalls { get { Load(); return s_fightCalls; } set { Load(); s_fightCalls = value; SaveAll(); } }
        /// <summary>Frames a second at most (0: no cap).</summary>
        public static int FrameCap { get { Load(); return s_frameCap; } set { Load(); s_frameCap = value; SaveAll(); Apply(); } }

        /// <summary>0..1, every sound of the game.</summary>
        public static float Volume
        {
            get { Load(); return s_volume; }
            set { Load(); s_volume = Mathf.Clamp01(value); SaveAll(); Apply(); }
        }

        public static float MusicVolume { get { Load(); return s_music; } }
        public static float AmbienceVolume { get { Load(); return s_ambience; } }
        public static float EffectsVolume { get { Load(); return s_effects; } }
        public static float InterfaceVolume { get { Load(); return s_interface; } }

        public static Draft CurrentDraft
        {
            get
            {
                Load();
                return new Draft { Picture = s_picture, RenderScale = s_renderScale, Brightness = s_brightness,
                    Volume = s_volume, Music = s_music, Ambience = s_ambience, Effects = s_effects, Interface = s_interface,
                    Shadows = s_shadows, Antialias = s_antialias, Particles = s_particles, FrameCap = s_frameCap,
                    ViewDistance = s_viewDistance, PlantSway = s_plantSway, WindStreaks = s_windStreaks,
                    Clouds = s_clouds, CloudShadows = s_cloudShadows, VSync = s_vsync, ShowFps = s_showFps, FightCalls = s_fightCalls, Bench = Bench };
            }
        }

        public static Draft DefaultDraft
        {
            get
            {
                Preset(Quality.High, out float scale, out int shadows, out int aa, out int particles,
                    out bool sway, out bool streaks, out bool clouds, out bool cloudShadows);
                return new Draft { Picture = Quality.High, RenderScale = scale, Brightness = 1f,
                    Volume = .6f, Music = 1f, Ambience = 1f, Effects = 1f, Interface = 1f,
                    Shadows = shadows, Antialias = aa, Particles = particles, FrameCap = 0, ViewDistance = 1,
                    PlantSway = sway, WindStreaks = streaks, Clouds = clouds, CloudShadows = cloudShadows,
                    VSync = true, ShowFps = true, FightCalls = true, Bench = false };
            }
        }

        public static void SetPreset(ref Draft draft, Quality quality)
        {
            draft.Picture = quality;
            Preset(quality, out draft.RenderScale, out draft.Shadows, out draft.Antialias, out draft.Particles,
                out draft.PlantSway, out draft.WindStreaks, out draft.Clouds, out draft.CloudShadows);
        }

        public static void Commit(Draft d)
        {
            Load();
            s_picture = d.Picture; s_renderScale = Mathf.Clamp(d.RenderScale, .5f, 1f);
            s_brightness = Mathf.Clamp(d.Brightness, .7f, 1.3f);
            s_music = Mathf.Clamp01(d.Music); s_ambience = Mathf.Clamp01(d.Ambience);
            s_effects = Mathf.Clamp01(d.Effects); s_interface = Mathf.Clamp01(d.Interface);
            s_volume = Mathf.Clamp01(d.Volume);
            s_shadows = Mathf.Clamp(d.Shadows, 0, 3); s_antialias = d.Antialias >= 4 ? 4 : d.Antialias >= 2 ? 2 : 1;
            s_particles = Mathf.Clamp(d.Particles, 0, 2); s_frameCap = d.FrameCap;
            s_viewDistance = Mathf.Clamp(d.ViewDistance, 0, 3); s_plantSway = d.PlantSway; s_windStreaks = d.WindStreaks;
            s_clouds = d.Clouds; s_cloudShadows = d.CloudShadows; s_vsync = d.VSync; s_showFps = d.ShowFps; s_fightCalls = d.FightCalls;
            if (Bench != d.Bench) Bench = d.Bench;
            SaveAll(); Apply();
        }

        /// <summary>0.7..1.3, the light of the whole picture (DayNight scales the sun and the ambient by it).</summary>
        public static float Brightness
        {
            get { Load(); return s_brightness; }
            set { Load(); s_brightness = Mathf.Clamp(value, 0.7f, 1.3f); SaveAll(); Apply(); }
        }

        public static string Name(Quality q) => q switch
        {
            Quality.Low => "Baixa", Quality.Medium => "Média", Quality.High => "Alta", _ => "Personalizada",
        };

        public static string Describe(Quality q) => q switch
        {
            Quality.Low => "Para computadores mais simples. A imagem perde um pouco de nitidez, as sombras só aparecem de perto e o vento deixa de mover as plantas.",
            Quality.Medium => "As sombras vão até meia distância, as bordas ficam um pouco suavizadas e todos os detalhes aparecem.",
            Quality.High => "A imagem fica nítida, com sombras até longe e todos os detalhes.",
            _ => "Usa as opções que você escolheu abaixo.",
        };

        /// <summary>Put the settings into effect (what the renderers read each frame they read here).</summary>
        public static void Apply()
        {
            Load();
            Sounds.Volume = s_volume;
            Sounds.EffectsVolume = s_effects;
            Sounds.InterfaceVolume = s_interface;
            AudioListener.volume = Mathf.Clamp01(s_volume / 0.6f);
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = s_renderScale;
                // Sharper shadows: a shorter reach (the camera looks down on the village), a bigger
                // map on the higher settings, the near layers kept tight round the camera, and a
                // lighter normal bias so thin things (the trees' leaves, branches) keep their shape.
                urp.shadowDistance = s_shadows switch { 0 => 0f, 1 => 60f, 2 => 90f, _ => 130f };
                if (s_shadows > 0) urp.shadowCascadeCount = ShadowCascades; // à noite, uma só (DayNight)
                urp.cascade4Split = new Vector3(0.08f, 0.2f, 0.45f);
                urp.cascade2Split = 0.3f;
                urp.mainLightShadowmapResolution = s_shadows >= 3 ? 4096 : 2048;
                urp.shadowDepthBias = 0.5f;
                urp.shadowNormalBias = 0.25f;
                urp.msaaSampleCount = s_antialias;
            }
            QualitySettings.vSyncCount = s_vsync ? 1 : 0;
            Application.targetFrameRate = s_frameCap > 0 ? s_frameCap : -1;
        }
    }
}
