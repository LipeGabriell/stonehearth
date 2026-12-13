using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// The wind made visible (Resources/Sky/WindStreak.shader): now and then a streak of little
    /// white squares runs with the wind round where the camera looks, wavering, sometimes turning a
    /// loop; more, faster and longer the harder it blows, turning as the wind turns. And every
    /// turning windmill lets go a trail of squares from each sail's tip, carried off downwind. Two
    /// meshes made once; each frame only a few numbers a streak and a windmill go to the shader.
    /// </summary>
    public class WindFx : MonoBehaviour
    {
        public Camera Camera;

        const int Streaks = 24, Segments = 34, Mills = 16, Tips = 4, Trail = 14;
        const float Spacing = 0.2f;

        Mesh _streakMesh, _millMesh;
        Material _streaks, _trails;
        readonly Vector4[] _a = new Vector4[Streaks], _b = new Vector4[Streaks], _c = new Vector4[Streaks];
        readonly float[] _next = new float[Streaks];
        readonly Vector4[] _ma = new Vector4[Mills], _mb = new Vector4[Mills], _mc = new Vector4[Mills];
        static readonly int StreakA = Shader.PropertyToID("_StreakA"), StreakB = Shader.PropertyToID("_StreakB"), StreakC = Shader.PropertyToID("_StreakC"),
            MillA = Shader.PropertyToID("_MillA"), MillB = Shader.PropertyToID("_MillB"), MillC = Shader.PropertyToID("_MillC"),
            NowId = Shader.PropertyToID("_Now"), WindId = Shader.PropertyToID("_Wind");
        Unity.Mathematics.Random _random = new Unity.Mathematics.Random(0x51D3u);

        /// <summary>Streaks running now, and one of them (tests).</summary>
        public static int Active;
        public static Vector4 First;

        struct MillNow { public Vector3 Hub, Up, Forward; public float Angle, Speed, Radius, Distance; }
        static readonly List<MillNow> s_mills = new List<MillNow>();

        /// <summary>A windmill drawn this frame (ObjectArtRenderSystem): where its hub is, how its sails
        /// stand (placed: the part's frame, the sails turning about its x), their angle and speed (rad/s).</summary>
        public static void Mill(Matrix4x4 placed, float tipRadius, float angle, float speed)
        {
            if (Mathf.Abs(speed) < 0.05f) return;
            Camera cam = Camera.main;
            Vector3 hub = placed.GetPosition();
            float distance = cam != null ? Vector3.Distance(cam.transform.position, hub) : 0f;
            if (distance > 120f) return;
            s_mills.Add(new MillNow
            {
                Hub = hub,
                Up = placed.MultiplyVector(Vector3.up).normalized,
                Forward = placed.MultiplyVector(Vector3.forward).normalized,
                Angle = angle, Speed = speed, Radius = tipRadius, Distance = distance,
            });
        }

        void Start()
        {
            Shader shader = Resources.Load<Shader>("Sky/WindStreak");
            if (shader == null) { enabled = false; return; }
            _streaks = new Material(shader) { name = "Wind streaks (runtime)", hideFlags = HideFlags.DontSave };
            _streaks.SetFloat("_Mode", 0f);
            _streaks.SetFloat("_Spacing", Spacing);
            _streaks.SetFloat("_Segments", Segments);
            _streaks.SetFloat("_Size", 0.19f);
            _streaks.SetColor("_Color", new Color(1f, 1f, 1f, 0.78f));
            _trails = new Material(shader) { name = "Windmill trails (runtime)", hideFlags = HideFlags.DontSave };
            _trails.SetFloat("_Mode", 1f);
            _trails.SetFloat("_TrailLength", Trail);
            _trails.SetFloat("_Size", 0.2f);
            _streakMesh = Boxes(Streaks, Segments, 1, "Wind streaks");
            _millMesh = Boxes(Mills, Trail, Tips, "Windmill trails");
            for (int i = 0; i < Streaks; i++) _next[i] = Time.time + _random.NextFloat(0f, 3f);
        }

        void OnDestroy()
        {
            if (_streakMesh != null) Destroy(_streakMesh);
            if (_millMesh != null) Destroy(_millMesh);
            if (_streaks != null) Destroy(_streaks);
            if (_trails != null) Destroy(_trails);
        }

        void LateUpdate()
        {
            if (_streaks == null || Camera == null || !GameSettings.WindStreaks) { s_mills.Clear(); return; }
            float now = Time.time;
            Vector3 focus = Camera.TryGetComponent(out CameraRig rig) ? rig.Focus : Camera.transform.position;
            Vector2 dir = Wind.Direction.sqrMagnitude > 1e-4f ? Wind.Direction.normalized : Vector2.right;
            float strength = Mathf.Clamp01(Wind.Strength / WindField.MaxStrength);
            var bounds = new Bounds(focus, new Vector3(160f, 120f, 160f));

            // Streaks: so many at a time for this wind (fewer on the low picture setting).
            int wanted = Mathf.RoundToInt(Mathf.Lerp(1f, 18f, strength * strength) * (GameSettings.Picture == GameSettings.Quality.Low ? 0.5f : 1f));
            if (GameBootstrap.Playing)
                for (int i = 0; i < Streaks; i++)
                {
                    bool done = now > _a[i].w + _c[i].w;
                    if (!done || now < _next[i]) continue;
                    if (i >= wanted) { _next[i] = now + 1f; _c[i].w = 0f; continue; }
                    Spawn(i, focus, dir, strength, now);
                }
            Active = 0;
            for (int i = 0; i < Streaks; i++) if (now >= _a[i].w && now <= _a[i].w + _c[i].w) { Active++; First = _a[i]; }
            _streaks.SetFloat(NowId, now);
            _streaks.SetVectorArray(StreakA, _a);
            _streaks.SetVectorArray(StreakB, _b);
            _streaks.SetVectorArray(StreakC, _c);
            Graphics.RenderMesh(new RenderParams(_streaks) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, _streakMesh, 0, Matrix4x4.identity);

            // Windmill trails, the nearest first.
            if (s_mills.Count > 0)
            {
                s_mills.Sort((x, y) => x.Distance.CompareTo(y.Distance));
                for (int m = 0; m < Mills; m++)
                {
                    if (m < s_mills.Count)
                    {
                        MillNow mill = s_mills[m];
                        _ma[m] = new Vector4(mill.Hub.x, mill.Hub.y, mill.Hub.z, mill.Angle);
                        _mb[m] = new Vector4(mill.Up.x, mill.Up.y, mill.Up.z, mill.Speed);
                        _mc[m] = new Vector4(mill.Forward.x, mill.Forward.y, mill.Forward.z, mill.Radius);
                    }
                    else
                    {
                        _ma[m] = Vector4.zero; _mb[m] = Vector4.zero; _mc[m] = Vector4.zero; // still: no trail
                    }
                }
                _trails.SetFloat(NowId, now);
                _trails.SetVector(WindId, new Vector4(dir.x, dir.y, 2.5f + 3f * strength, 0f));
                _trails.SetVectorArray(MillA, _ma);
                _trails.SetVectorArray(MillB, _mb);
                _trails.SetVectorArray(MillC, _mc);
                Graphics.RenderMesh(new RenderParams(_trails) { worldBounds = bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, _millMesh, 0, Matrix4x4.identity);
            }
            s_mills.Clear();
        }

        /// <summary>A new streak: upwind of a spot near where the camera looks, a few blocks over the
        /// ground there, running downwind; now and then with a loop.</summary>
        void Spawn(int i, Vector3 focus, Vector2 dir, float strength, float now)
        {
            float speed = 5f + 7f * strength;
            float length = 2.5f + 4f * strength + _random.NextFloat(0f, 1.5f);
            float life = _random.NextFloat(1.6f, 2.6f);
            float2 offset = _random.NextFloat2Direction() * _random.NextFloat(3f, 28f);
            Vector2 spot = new Vector2(focus.x + offset.x, focus.z + offset.y);
            offset *= 0.75f; // (most a little nearer the middle of the view)
            Vector2 start = spot - dir * (speed * life * 0.5f);
            float ground = focus.y;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world != null)
            {
                using var q = world.EntityManager.CreateEntityQuery(typeof(VoxelWorldConfig));
                if (!q.IsEmpty)
                {
                    TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(world.EntityManager);
                    ground = math.max(TerrainGenerator.SurfaceHeight((int)math.floor(start.x), (int)math.floor(start.y), ctx),
                                      TerrainGenerator.SurfaceHeight((int)math.floor(spot.x), (int)math.floor(spot.y), ctx)) + 1f;
                }
            }
            float height = ground + _random.NextFloat(1f, 4.5f);
            bool loop = _random.NextFloat() < 0.28f;
            _a[i] = new Vector4(start.x, height, start.y, now);
            _b[i] = new Vector4(dir.x, dir.y, speed, length);
            _c[i] = new Vector4(_random.NextFloat(2f, 6f), loop ? _random.NextFloat(0.55f, 0.9f) : 0f, _random.NextFloat(0f, 6.28f), life);
            _next[i] = now + life + _random.NextFloat(0.2f, 2.5f - 1.8f * strength);
        }

        /// <summary>count groups of per boxes each (a unit box: 8 corners, 12 triangles), each box
        /// with (group, index, sub) in its uv for the shader.</summary>
        static Mesh Boxes(int count, int per, int subs, string name)
        {
            int boxes = count * per * subs;
            var vertices = new Vector3[boxes * 8];
            var uvs = new Vector4[boxes * 8];
            var indices = new int[boxes * 36];
            int[] box =
            {
                0, 2, 1, 1, 2, 3,   4, 5, 6, 5, 7, 6,
                0, 1, 4, 1, 5, 4,   2, 6, 3, 3, 6, 7,
                0, 4, 2, 2, 4, 6,   1, 3, 5, 3, 7, 5,
            };
            int b = 0;
            for (int g = 0; g < count; g++)
            for (int s = 0; s < subs; s++)
            for (int i = 0; i < per; i++, b++)
            {
                for (int k = 0; k < 8; k++)
                {
                    vertices[b * 8 + k] = new Vector3((k & 1) != 0 ? 0.5f : -0.5f, (k & 2) != 0 ? 0.5f : -0.5f, (k & 4) != 0 ? 0.5f : -0.5f);
                    uvs[b * 8 + k] = new Vector4(g, i, s, 0f);
                }
                for (int t = 0; t < 36; t++) indices[b * 36 + t] = b * 8 + box[t];
            }
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(indices, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
