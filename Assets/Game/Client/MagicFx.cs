using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PS = UnityEngine.ParticleSystem;

namespace Hearth.Client
{
    /// <summary>
    /// O material das magias (EXTRA-13, seção 6): nove sistemas de partículas em cubos, criados uma vez e
    /// reaproveitados por todas (os números do pacote de arte, `sistemas.json`), as formas acesas e de pedra
    /// desenhadas em lote, e as luzes. Nada é criado nem destruído a cada uso. As partículas andam no tempo do
    /// jogo: a pausa as para e a velocidade as acelera.
    /// </summary>
    public static class MagicFx
    {
        public const int Leaf = 0, Flame = 1, Ember = 2, Steam = 3, Magma = 4, Gold = 5, Blue = 6, Earth = 7, Smoke = 8, Kinds = 9;

        /// <summary>O teto de partículas de todas as magias juntas; cada sistema não passa de metade.</summary>
        public const int MostParticles = 4000;
        const int MostPerKind = 2000;

        /// <summary>Um voxel do estudo, em blocos.</summary>
        public const float V = 0.1f;

        static readonly string[][] Ramps =
        {
            new[] { "fff7ad", "c4fc63", "65ec99", "46ceae" },
            new[] { "fff6b2", "ffce43", "ff881c", "fa491a", "ad2820" },
            new[] { "fff6b2", "ffce43", "ff881c", "fa491a", "ad2820" },
            new[] { "ffedbb", "c6eef0", "99b7c4", "627589" },
            new[] { "fff9ce", "ffbb41", "ff6814", "c83016" },
            new[] { "fffdea", "fed777", "e6883a", "8f4531" },
            new[] { "ffffff", "9eebff", "7ba0ff", "504492" },
            new[] { "fff2a2", "e99b37", "8f6433", "4c331f" },
            new[] { "f6b565", "967169", "594856", "322736" },
        };

        /// <summary>O brilho de cada sistema, como na prévia (1,25; o vapor, 1,09).</summary>
        static readonly float[] Glows = { 1.25f, 1.25f, 1.25f, 1.09f, 1.25f, 1.25f, 1.25f, 1.25f, 1.1f };
        /// <summary>O pouco acima do branco que compensa o tom da noite sem virar a cor.</summary>
        const float Boost = 1.2f, Saturation = 1.1f;

        static readonly PS[] s_systems = new PS[Kinds];
        static readonly Material[] s_materials = new Material[Kinds];
        static GameObject s_root;
        static Material s_glow, s_stone;

        /// <summary>Medidas do último quadro: partículas vivas, cubos de forma e luzes acesas.</summary>
        public static int Particles, Cubes, Lights;

        public static Color Rgb(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        static Color Hex(string s) => Rgb(System.Convert.ToInt32(s, 16));

        static bool Ready()
        {
            if (s_root != null) return true;
            if (Hearth.Client.Cubes.Mesh == null) return false;
            var model = Resources.Load<Material>("Magias/MagicCube");
            if (model == null) return false;
            s_root = new GameObject("Magias") { hideFlags = HideFlags.DontSave };
            Object.DontDestroyOnLoad(s_root);
            s_glow = new Material(model) { name = "Magia, formas (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true };
            Material lit = Resources.Load<Material>("Fx/CubeLit");
            s_stone = lit != null ? new Material(lit) { name = "Magia, pedra (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true } : s_glow;
            for (int id = 0; id < Kinds; id++) s_systems[id] = Make(id, model);
            return true;
        }

        static PS Make(int id, Material model)
        {
            var go = new GameObject("Sistema " + id) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(s_root.transform, false);
            PS ps = go.AddComponent<PS>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = (uint)(718 + id);
            PS.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = MostPerKind;
            main.useUnscaledTime = false;
            main.startRotation3D = true;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            if (id == Magma) main.gravityModifier = 8.8f * V;
            PS.EmissionModule emission = ps.emission;
            emission.enabled = false;
            PS.ShapeModule shape = ps.shape;
            shape.enabled = false;
            PS.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.frequency = 0.091f / V;
            noise.strength = (id == Leaf ? 3.8f : 2.5f) * V;
            noise.scrollSpeed = 0.68f;
            noise.damping = false;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            PS.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new PS.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, id == Flame ? 0.85f : 0.18f), new Keyframe(0.16f, 1f),
                new Keyframe(0.68f, id == Flame ? 0.59f : 0.84f), new Keyframe(1f, 0f)));
            PS.ColorOverLifetimeModule colour = ps.colorOverLifetime;
            colour.enabled = true;
            string[] ramp = Ramps[id];
            var keys = new GradientColorKey[ramp.Length];
            for (int i = 0; i < ramp.Length; i++) keys[i] = new GradientColorKey(Hex(ramp[i]), (float)i / (ramp.Length - 1));
            var gradient = new Gradient();
            gradient.SetKeys(keys, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            colour.color = gradient;
            PS.RotationOverLifetimeModule turn = ps.rotationOverLifetime;
            turn.enabled = true;
            turn.separateAxes = true;
            turn.x = turn.y = new PS.MinMaxCurve(0f, 0f);
            turn.z = new PS.MinMaxCurve(-1.7f, 1.7f);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Hearth.Client.Cubes.Mesh;
            renderer.alignment = ParticleSystemRenderSpace.World;
            renderer.enableGPUInstancing = true;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            s_materials[id] = new Material(model) { name = "Magia " + id + " (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true };
            s_materials[id].SetFloat("_Glow", Glows[id]);
            s_materials[id].SetFloat("_Boost", Boost);
            renderer.sharedMaterial = s_materials[id];
            return ps;
        }

        // ------------------------------------------------------------------ emitir

        static int s_room;

        /// <summary>Uma partícula: no mundo, com a velocidade em blocos por segundo e o tamanho em blocos.</summary>
        public static void Emit(int kind, Vector3 at, Vector3 velocity, float life, float size, float turn)
        {
            if (s_room <= 0 || s_root == null) return;
            s_room--;
            var e = new PS.EmitParams
            {
                position = at, velocity = velocity, startLifetime = life, startSize = size, startColor = Color.white,
                rotation3D = new Vector3(0f, 0f, turn),
            };
            PS ps = s_systems[kind];
            if (!ps.isPlaying) ps.Play(false);
            ps.Emit(e, 1);
        }

        // ------------------------------------------------------------------ formas

        const int Chunk = 400;
        static readonly List<Matrix4x4> s_glowAt = new List<Matrix4x4>(1024);
        static readonly List<Vector4> s_glowTint = new List<Vector4>(1024);
        static readonly Dictionary<int, List<Matrix4x4>> s_stoneAt = new Dictionary<int, List<Matrix4x4>>();
        static readonly Matrix4x4[] s_matrices = new Matrix4x4[Chunk];
        static readonly Vector4[] s_tints = new Vector4[Chunk];
        static MaterialPropertyBlock s_props;
        static readonly int Tint = Shader.PropertyToID("_Tint"), BaseColor = Shader.PropertyToID("_BaseColor");

        /// <summary>Um cubo de forma. <paramref name="glow"/> é o brilho da prévia (0: pedra, recebe a luz).</summary>
        public static void Box(in Matrix4x4 at, int rgb, float glow)
        {
            if (Hearth.Voxels.ViewSlice.HidesThingAt(at.m13)) return;
            if (glow <= 0f)
            {
                if (!s_stoneAt.TryGetValue(rgb, out List<Matrix4x4> list)) s_stoneAt[rgb] = list = new List<Matrix4x4>(64);
                list.Add(at);
                return;
            }
            // Como na prévia: cor × brilho no espaço da tela, cortada no branco (o laranja forte vira amarelo, não limão).
            Color c = Rgb(rgb) * glow;
            c = new Color(Mathf.Min(1f, c.r), Mathf.Min(1f, c.g), Mathf.Min(1f, c.b), 1f).linear * Boost;
            float grey = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
            c = new Color(Mathf.Max(0f, Mathf.LerpUnclamped(grey, c.r, Saturation)), Mathf.Max(0f, Mathf.LerpUnclamped(grey, c.g, Saturation)), Mathf.Max(0f, Mathf.LerpUnclamped(grey, c.b, Saturation)));
            s_glowAt.Add(at);
            s_glowTint.Add(new Vector4(c.r, c.g, c.b, 1f));
        }

        // ------------------------------------------------------------------ luz

        /// <summary>No máximo tantas luzes de magia ao mesmo tempo (EXTRA-13, seção 6).</summary>
        public const int MostLights = 4;
        static readonly List<(Vector3 At, Color Colour, float Power, float Radius)> s_asked = new List<(Vector3, Color, float, float)>();

        /// <summary>As deste quadro e as do anterior: a mesma luz fica com o mesmo número, para não piscar.</summary>
        static List<(Vector3 At, int Id)> s_now = new List<(Vector3, int)>(), s_before = new List<(Vector3, int)>();
        static int s_lastId;
        /// <summary>De um quadro a outro, a mesma luz anda no máximo isto (blocos).</summary>
        const float SameLight = 2.5f;

        /// <summary>O ponto único por onde uma magia pede luz (força e raio em blocos, como na prévia). Quem acende é
        /// FireLights, o mesmo da fogueira e da lava.</summary>
        public static void Light(Vector3 at, int rgb, float power, float radius)
        {
            if (power > 0.05f) s_asked.Add((at, Rgb(rgb), power, radius));
        }

        static void SetLights()
        {
            s_asked.Sort((a, b) => (b.Power * b.Radius).CompareTo(a.Power * a.Radius));
            Lights = Mathf.Min(MostLights, s_asked.Count);
            s_now.Clear();
            for (int i = 0; i < Lights; i++)
            {
                var (at, colour, power, radius) = s_asked[i];
                int same = -1;
                float near = SameLight * SameLight;
                for (int k = 0; k < s_before.Count; k++)
                {
                    float far = (s_before[k].At - at).sqrMagnitude;
                    if (far < near) { near = far; same = k; }
                }
                int id = same < 0 ? 0x4D410000 + (++s_lastId & 0xFFFF) : s_before[same].Id;
                if (same >= 0) s_before.RemoveAt(same);
                s_now.Add((at, id));
                FireLights.Magic(id, at, colour, power, radius);
            }
            (s_now, s_before) = (s_before, s_now);
            s_asked.Clear();
        }

        // ------------------------------------------------------------------ o quadro

        /// <summary>Antes de desenhar as cenas: quanto cabe de partícula. False: ainda não dá para desenhar.</summary>
        public static bool Begin()
        {
            if (!Ready()) return false;
            Particles = 0;
            foreach (PS ps in s_systems)
            {
                int n = ps.particleCount;
                Particles += n;
                if (n == 0 && ps.isPlaying && ps.time > 2f) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            s_room = MostParticles - Particles;
            return true;
        }

        /// <summary>Cria tudo de uma vez, no começo da partida: a primeira magia não engasga.</summary>
        public static bool Warm() => Ready();

        /// <summary>Quanto do teto de partículas já está em uso (0 a 1).</summary>
        public static float Load => Particles / (float)MostParticles;

        /// <summary>Depois das cenas: as formas e as luzes.</summary>
        public static void End()
        {
            s_props ??= new MaterialPropertyBlock();
            Cubes = s_glowAt.Count;
            var glow = new RenderParams(s_glow) { matProps = s_props, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000f) };
            for (int start = 0; start < s_glowAt.Count; start += Chunk)
            {
                int n = Mathf.Min(Chunk, s_glowAt.Count - start);
                s_glowAt.CopyTo(start, s_matrices, 0, n);
                s_glowTint.CopyTo(start, s_tints, 0, n);
                s_props.Clear();
                s_props.SetVectorArray(Tint, s_tints);
                Graphics.RenderMeshInstanced(glow, Hearth.Client.Cubes.Mesh, 0, s_matrices, n);
            }
            s_glowAt.Clear();
            s_glowTint.Clear();
            foreach (KeyValuePair<int, List<Matrix4x4>> pair in s_stoneAt)
            {
                if (pair.Value.Count == 0) continue;
                Cubes += pair.Value.Count;
                s_props.Clear();
                s_props.SetColor(BaseColor, Rgb(pair.Key));
                var stone = new RenderParams(s_stone) { matProps = s_props, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true };
                for (int start = 0; start < pair.Value.Count; start += Chunk)
                {
                    int n = Mathf.Min(Chunk, pair.Value.Count - start);
                    pair.Value.CopyTo(start, s_matrices, 0, n);
                    Graphics.RenderMeshInstanced(stone, Hearth.Client.Cubes.Mesh, 0, s_matrices, n);
                }
                pair.Value.Clear();
            }
            SetLights();
        }
    }
}
