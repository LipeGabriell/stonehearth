using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// Lightning in a storm, for looks only (it hits nothing): now and then a bolt of square cubes
    /// zig-zags from the storm clouds down to the ground or the tallest thing there (a tree, a roof),
    /// flickering twice, with a branch or two; the whole world flashes white with it, brighter the
    /// nearer it is; a burst of sparks where it lands; and after a moment the thunder, later the
    /// further off. The thunder is made here from noise (a crack and a long rumble), no sound file.
    /// The strike is one mesh built when it falls and drawn in one go (Resources/Sky/Bolt.shader:
    /// the flicker and the sparks' flight are the shader's), so it costs nothing frame by frame.
    /// </summary>
    public class Lightning : MonoBehaviour
    {
        public Camera Camera;

        /// <summary>Seconds a strike lasts on screen (its two flickers and the fading flash).</summary>
        const float Length = 0.5f;
        const float Cube = 0.5f;
        Mesh _mesh;
        Material _material;
        MaterialPropertyBlock _props;
        static readonly int AgeId = Shader.PropertyToID("_Age"), ShownId = Shader.PropertyToID("_Shown");
        readonly List<Vector3> _centres = new List<Vector3>();
        readonly List<Vector4> _corners = new List<Vector4>();
        readonly List<Vector4> _throws = new List<Vector4>();
        readonly List<int> _indices = new List<int>();

        readonly List<Vector3> _bolt = new List<Vector3>();
        readonly List<Vector3> _branches = new List<Vector3>();
        Vector3 _ground;
        float _struck = -10f, _closeness, _next;
        static Lightning s_instance;

        struct Thunder { public float At, Volume; public bool Near; }
        readonly List<Thunder> _thunder = new List<Thunder>();
        AudioSource _audio;
        static AudioClip[] s_near, s_far;

        void Awake() => s_instance = this;

        void Start()
        {
            Shader shader = Resources.Load<Shader>("Sky/Bolt");
            if (shader != null) _material = new Material(shader) { name = "Lightning (runtime)", hideFlags = HideFlags.DontSave };
            _mesh = new Mesh { name = "Lightning", hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            _props = new MaterialPropertyBlock();
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }

        /// <summary>Captures: hold the strike at its first bright moment (a frame read later still shows it).</summary>
        public static bool Hold;

        /// <summary>Captures and tests: a strike now at this spot on the ground.</summary>
        public static void StrikeAt(Vector3 ground)
        {
            if (s_instance != null) s_instance.Strike(ground);
        }

        void Update()
        {
            if (Camera == null) return;
            float now = Time.time;
            if (DayNight.Storm > 0.6f && GameBootstrap.Playing && now >= _next)
            {
                _next = now + UnityEngine.Random.Range(3f, 12f);
                if (TryPickSpot(out Vector3 spot)) Strike(spot);
            }
            float t = now - _struck;
            if (Hold && t >= 0f) { t = 0.03f; _struck = now - t; }
            DayNight.Flash = t < Length ? Envelope(t) * _closeness : 0f;
            if (t < Length) Draw(t);
            for (int i = _thunder.Count - 1; i >= 0; i--)
            {
                if (now < _thunder[i].At) continue;
                PlayThunder(_thunder[i]);
                _thunder.RemoveAt(i);
            }
        }

        /// <summary>Two quick flickers, then a fading glow.</summary>
        static float Envelope(float t)
        {
            if (t < 0.07f) return 1f;
            if (t < 0.12f) return 0.2f;
            if (t < 0.22f) return 0.85f;
            return Mathf.Lerp(0.6f, 0f, (t - 0.22f) / (Length - 0.22f));
        }

        /// <summary>Somewhere in view, ahead of the camera: on the ground, or on what stands highest there.</summary>
        bool TryPickSpot(out Vector3 spot)
        {
            spot = default;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return false;
            EntityManager em = world.EntityManager;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                if (q.IsEmpty) return false;
            Transform eye = Camera.transform;
            Vector3 ahead = eye.forward;
            ahead.y = 0f;
            ahead = ahead.sqrMagnitude > 1e-4f ? ahead.normalized : Vector3.forward;
            Vector2 offset = UnityEngine.Random.insideUnitCircle * 90f;
            Vector3 at = eye.position + ahead * UnityEngine.Random.Range(40f, 140f) + new Vector3(offset.x, 0f, offset.y);
            var column = new int2((int)math.floor(at.x), (int)math.floor(at.z));
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int top = TerrainGenerator.SurfaceHeight(column.x, column.y, ctx);
            VoxelReader reader = VoxelReader.Create(em);
            for (int y = (int)(Clouds.Base - 20f); y > top; y--) // trees and roofs stand above the land
            {
                var cell = new int3(column.x, y, column.y);
                if (!reader.IsLoaded(cell)) break;
                if (reader.IsSolid(cell)) { top = y; break; }
            }
            spot = new Vector3(column.x + 0.5f, top + 1f, column.y + 0.5f);
            return true;
        }

        void Strike(Vector3 ground)
        {
            _ground = ground;
            _struck = Time.time;
            float distance = Camera != null ? Vector3.Distance(Camera.transform.position, ground) : 100f;
            _closeness = Mathf.Lerp(1f, 0.3f, Mathf.Clamp01(distance / 240f));
            BuildBolt(ground);
            // Sound travels slower than light: later and softer the further it fell.
            _thunder.Add(new Thunder
            {
                At = Time.time + 0.25f + distance / 90f,
                Volume = Mathf.Lerp(0.95f, 0.25f, Mathf.Clamp01(distance / 260f)),
                Near = distance < 90f,
            });
        }

        /// <summary>The bolt as a path of cube centres stepping down from the storm clouds, jogging
        /// sideways a cube or a few at a time (all square), plus a branch or two from its upper part.</summary>
        void BuildBolt(Vector3 ground)
        {
            _bolt.Clear();
            _branches.Clear();
            float top = Clouds.Base - 14f;
            var p = new Vector3(ground.x + UnityEngine.Random.Range(-6, 7) * Cube, top, ground.z + UnityEngine.Random.Range(-6, 7) * Cube);
            int steps = Mathf.Max(4, Mathf.RoundToInt((top - ground.y) / Cube));
            for (int s = 0; s < steps; s++)
            {
                _bolt.Add(p);
                p.y -= Cube;
                // Draw it back toward where it lands as it nears the ground.
                float left = steps - s;
                float pullX = (ground.x - p.x) / Mathf.Max(1f, left * Cube), pullZ = (ground.z - p.z) / Mathf.Max(1f, left * Cube);
                if (UnityEngine.Random.value < 0.35f + Mathf.Abs(pullX))
                {
                    int run = 1 + UnityEngine.Random.Range(0, 3);
                    float sign = UnityEngine.Random.value < 0.5f + pullX * 2f ? 1f : -1f;
                    for (int r = 0; r < run; r++) { p.x += sign * Cube; _bolt.Add(p); }
                }
                if (UnityEngine.Random.value < 0.35f + Mathf.Abs(pullZ))
                {
                    int run = 1 + UnityEngine.Random.Range(0, 3);
                    float sign = UnityEngine.Random.value < 0.5f + pullZ * 2f ? 1f : -1f;
                    for (int r = 0; r < run; r++) { p.z += sign * Cube; _bolt.Add(p); }
                }
            }
            _bolt.Add(new Vector3(ground.x, ground.y, ground.z));
            int branches = 1 + UnityEngine.Random.Range(0, 2);
            for (int b = 0; b < branches && _bolt.Count > 10; b++)
            {
                Vector3 q = _bolt[UnityEngine.Random.Range(_bolt.Count / 8, _bolt.Count * 3 / 5)];
                float sx = UnityEngine.Random.value < 0.5f ? 1f : -1f, sz = UnityEngine.Random.value < 0.5f ? 1f : -1f;
                int length = 10 + UnityEngine.Random.Range(0, 18);
                for (int s = 0; s < length; s++)
                {
                    q.y -= Cube;
                    if (UnityEngine.Random.value < 0.6f) q.x += sx * Cube;
                    if (UnityEngine.Random.value < 0.4f) q.z += sz * Cube;
                    _branches.Add(q);
                }
            }
            if (_mesh != null) BuildMesh();
        }

        void Draw(float t)
        {
            if (_material == null || _mesh == null || _mesh.vertexCount == 0) return;
            _props.SetFloat(AgeId, t);
            _props.SetFloat(ShownId, Envelope(t) >= 0.5f ? 1f : 0f);
            var rp = new RenderParams(_material)
            {
                matProps = _props,
                worldBounds = new Bounds(_ground + Vector3.up * 40f, new Vector3(60f, 120f, 60f)),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderMesh(rp, _mesh, 0, Matrix4x4.identity);
        }

        static readonly int[] BoxIndices =
        {
            0, 2, 1, 1, 2, 3,   4, 5, 6, 5, 7, 6,
            0, 1, 4, 1, 5, 4,   2, 6, 3, 3, 6, 7,
            0, 4, 2, 2, 4, 6,   1, 3, 5, 3, 7, 5,
        };

        void AddBox(Vector3 centre, float size, float kind, Vector3 thrown)
        {
            int first = _centres.Count;
            for (int k = 0; k < 8; k++)
            {
                _centres.Add(centre);
                _corners.Add(new Vector4(((k & 1) != 0 ? 0.5f : -0.5f) * size, ((k & 2) != 0 ? 0.5f : -0.5f) * size, ((k & 4) != 0 ? 0.5f : -0.5f) * size, kind));
                _throws.Add(thrown);
            }
            foreach (int i in BoxIndices) _indices.Add(first + i);
        }

        /// <summary>The strike's mesh: the bolt's boxes, its branches', and ten sparks at its foot.</summary>
        void BuildMesh()
        {
            _centres.Clear(); _corners.Clear(); _throws.Clear(); _indices.Clear();
            foreach (Vector3 c in _bolt) AddBox(c, Cube, 0f, Vector3.zero);
            foreach (Vector3 c in _branches) AddBox(c, Cube * 0.8f, 1f, Vector3.zero);
            for (int k = 0; k < 10; k++)
            {
                float a = k * 2.399f, speed = 3f + (k % 3) * 1.5f;
                AddBox(_ground, 0.22f, 2f, new Vector3(Mathf.Cos(a), 1.4f, Mathf.Sin(a)) * speed);
            }
            _mesh.Clear();
            _mesh.indexFormat = _centres.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _mesh.SetVertices(_centres);
            _mesh.SetUVs(0, _corners);
            _mesh.SetUVs(1, _throws);
            _mesh.SetTriangles(_indices, 0, false);
        }

        void PlayThunder(Thunder thunder)
        {
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0f;
                _audio.playOnAwake = false;
            }
            if (s_near == null)
            {
                s_near = new[] { MakeThunder(17, true), MakeThunder(41, true) };
                s_far = new[] { MakeThunder(23, false), MakeThunder(59, false) };
            }
            AudioClip[] set = thunder.Near ? s_near : s_far;
            _audio.PlayOneShot(set[UnityEngine.Random.Range(0, set.Length)], thunder.Volume * Sounds.Volume * GameSettings.AmbienceVolume);
        }

        /// <summary>
        /// A thunderclap from noise: deep brown noise rumbling over three or four seconds, swelling
        /// and falling back in rolls; a near one starts with a sharp crack.
        /// </summary>
        static AudioClip MakeThunder(int seed, bool near)
        {
            const int Rate = 22050;
            float seconds = near ? 3.6f : 4.4f;
            int n = (int)(Rate * seconds);
            var data = new float[n];
            var random = new System.Random(seed);
            float brown = 0f, low = 0f, lower = 0f, peak = 1e-4f;
            float f1 = 0.8f + (float)random.NextDouble() * 1.2f, f2 = 2f + (float)random.NextDouble() * 2f, f3 = 0.3f + (float)random.NextDouble() * 0.4f;
            float cut = near ? 0.09f : 0.045f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                brown = (brown + 0.02f * white) / 1.02f;
                low += (brown - low) * cut;
                lower += (low - lower) * cut;
                float rolls = 0.55f + 0.25f * Mathf.Sin(t * f1 * 6.283f) + 0.2f * Mathf.Sin(t * f2 * 6.283f + 1.3f) * Mathf.Sin(t * f3 * 6.283f);
                float body = (1f - Mathf.Exp(-t / (near ? 0.03f : 0.25f))) * Mathf.Exp(-t / (near ? 1.3f : 1.7f)) * rolls;
                float sample = lower * body * 18f;
                if (near) sample += white * Mathf.Exp(-t / 0.05f) * 0.35f + low * Mathf.Exp(-t / 0.25f) * 6f;
                data[i] = sample;
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }
            float gain = 0.9f / peak;
            for (int i = 0; i < n; i++) data[i] *= gain;
            // Fade the last bit so it never clicks off.
            int tail = Rate / 4;
            for (int i = 0; i < tail; i++) data[n - 1 - i] *= i / (float)tail;
            var clip = AudioClip.Create(near ? "Thunder (near)" : "Thunder (far)", n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
