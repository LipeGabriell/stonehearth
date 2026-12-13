using Hearth.Voxels;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Water pouring over a ledge, near the view: a sheet of pale blue cubes falling (now and then a
    /// white one), and white foam where it lands, flat squares on the water and splashes jumping out.
    /// The falls are looked for twice a second (WaterFalls, in Burst); every frame a Burst job lays
    /// out the cubes, which keep no state: each one's place comes from the time and a hash, as all the
    /// cube effects. They are drawn straight from the job's lists, one draw a colour.
    /// </summary>
    public class WaterFx : MonoBehaviour
    {
        public Camera Camera;

        /// <summary>Most falls drawn at once, nearest the view first.</summary>
        public const int MostFalls = 40;
        const float ScanEvery = 0.5f;

        NativeList<WaterFalls.Fall> _falls;
        NativeList<Matrix4x4> _blue, _light, _white, _mist;
        float _nextScan;
        static readonly Color Stream = new Color(0.52f, 0.72f, 0.93f), StreamLight = new Color(0.68f, 0.84f, 0.97f), Foam = new Color(0.94f, 0.97f, 1f),
            MistColour = new Color(0.86f, 0.92f, 0.98f);

        /// <summary>For tests: the falls drawn last frame, the cubes, and what laying them out cost (ms).</summary>
        public int FallsDrawn { get; private set; }
        public int CubesDrawn { get; private set; }
        public double LastDrawMs { get; private set; }
        readonly System.Diagnostics.Stopwatch _clock = new System.Diagnostics.Stopwatch();

        /// <summary>Look for the falls again on the next frame (the view jumped).</summary>
        public void ScanNow() => _nextScan = 0f;

        void OnEnable()
        {
            _falls = new NativeList<WaterFalls.Fall>(MostFalls, Allocator.Persistent);
            _blue = new NativeList<Matrix4x4>(1024, Allocator.Persistent);
            _light = new NativeList<Matrix4x4>(1024, Allocator.Persistent);
            _white = new NativeList<Matrix4x4>(512, Allocator.Persistent);
            _mist = new NativeList<Matrix4x4>(128, Allocator.Persistent);
        }

        void OnDisable()
        {
            if (_falls.IsCreated) _falls.Dispose();
            if (_blue.IsCreated) _blue.Dispose();
            if (_light.IsCreated) _light.Dispose();
            if (_white.IsCreated) _white.Dispose();
            if (_mist.IsCreated) _mist.Dispose();
        }

        void LateUpdate()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || Camera == null) return;
            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + ScanEvery;
                Vector3 focus = Camera.TryGetComponent(out CameraRig rig) ? rig.Focus : Camera.transform.position + Camera.transform.forward * 30f;
                WaterFalls.Find(world.EntityManager, (int3)math.floor((float3)focus), 3, MostFalls, _falls);
            }
            FallsDrawn = _falls.Length;
            CubesDrawn = 0;
            if (_falls.Length == 0) return;

            _clock.Restart();
            new LayOutJob
            {
                Falls = _falls.AsArray(),
                Time = Time.time,
                Eye = Camera.transform.position,
                Cut = ViewSlice.Active ? ViewSlice.Level + 3.5f : float.MaxValue,
                Blue = _blue,
                Light = _light,
                White = _white,
                Mist = _mist,
            }.Run();
            LastDrawMs = _clock.Elapsed.TotalMilliseconds;

            CubeFx.DrawNow(_blue.AsArray(), _blue.Length, Stream);
            CubeFx.DrawNow(_light.AsArray(), _light.Length, StreamLight);
            // Foam and mist are particles (the player's setting); the falling water itself always shows.
            float share = GameSettings.ParticleShare;
            CubeFx.DrawNow(_white.AsArray(), (int)(_white.Length * share), Foam);
            CubeFx.DrawNow(_mist.AsArray(), (int)(_mist.Length * share), MistColour);
            CubesDrawn = _blue.Length + _light.Length + _white.Length + _mist.Length;
        }

        [BurstCompile]
        struct LayOutJob : IJob
        {
            [ReadOnly] public NativeArray<WaterFalls.Fall> Falls;
            public float Time;
            public float3 Eye;
            /// <summary>Cubes higher than this are left out (the view is cut).</summary>
            public float Cut;
            public NativeList<Matrix4x4> Blue, Light, White, Mist;

            public void Execute()
            {
                Blue.Clear();
                Light.Clear();
                White.Clear();
                Mist.Clear();
                for (int f = 0; f < Falls.Length; f++)
                    LayOut(Falls[f]);
            }

            void Cube(NativeList<Matrix4x4> into, float3 centre, float3 size)
            {
                if (centre.y > Cut) return;
                var m = new Matrix4x4();
                m.m00 = size.x; m.m11 = size.y; m.m22 = size.z; m.m33 = 1f;
                m.m03 = centre.x; m.m13 = centre.y; m.m23 = centre.z;
                into.Add(m);
            }

            void LayOut(WaterFalls.Fall fall)
            {
                var top = new float3(fall.Top.x + 0.5f, fall.Top.y + 0.4f, fall.Top.z + 0.5f);
                float height = top.y - fall.Landing;
                int seed = fall.Top.x * 31 + fall.Top.z * 17 + fall.Top.y * 7;

                // The stream: strands of cubes across the voxel, close one under the other and
                // overlapping, so the columns join into a sheet; falling at about six blocks a second,
                // each cube keeping its shade (two blues, now and then white) and wobbling a little.
                // Far from the eye, fewer strands.
                const float Spacing = 0.26f, Speed = 6.5f;
                float far = math.distance(Eye, top);
                int strands = far < 45f ? 4 : far < 90f ? 2 : 1;
                int count = (int)math.ceil(height / Spacing);
                // Over a ledge the strands line up along it and leave from its edge, curving out as
                // they fall; water already falling spreads its strands across the voxel.
                bool ledge = fall.Lip.x != 0 || fall.Lip.y != 0;
                float2 lip = fall.Lip;
                float2 along = ledge ? new float2(-lip.y, lip.x) : new float2(1f, 1f) * 0.7071f;
                for (int s = 0; s < strands; s++)
                {
                    float across = strands == 1 ? 0f : (s - (strands - 1) * 0.5f) * ((ledge ? 0.7f : 0.6f) / (strands - 1));
                    float2 at = along * across * (ledge ? 1f : 1.4142f) + (ledge ? lip * 0.42f : float2.zero);
                    float jx = at.x + (Hash(seed, s) - 0.5f) * 0.12f, jz = at.y + (Hash(seed + 7, s) - 0.5f) * 0.12f;
                    float phase = Time * Speed / Spacing + Hash(seed, s + 20) * 3f;
                    float offset = phase - math.floor(phase);
                    int first = (int)math.floor(phase);
                    for (int k = 0; k < count; k++)
                    {
                        float y = top.y - (offset + k) * Spacing;
                        if (y < fall.Landing) break;
                        float shade = Hash(seed + s * 13, k - first);
                        float wobble = (Hash(seed + s * 5, k - first + 99) - 0.5f) * 0.14f;
                        float2 outward = ledge ? -lip * math.min((top.y - y) / 1.5f, 1f) * 0.45f : float2.zero;
                        var p = new float3(top.x + jx + wobble + outward.x, y, top.z + jz - wobble + outward.y);
                        if (shade < 0.16f) Cube(White, p, 0.24f);
                        else Cube(shade < 0.58f ? Blue : Light, p, 0.33f);
                    }
                }

                // Where it lands, more the taller the fall: rings of foam opening out on the water,
                // spray flying off in arcs, and mist rising in pale blocks that grow and thin.
                var bottom = new float3(top.x - (ledge ? lip.x * 0.2f : 0f), fall.Landing + 0.04f, top.z - (ledge ? lip.y * 0.2f : 0f));
                float power = math.saturate(height / 8f);
                for (int i = 0; i < 3; i++)
                {
                    float life = Time * 0.9f + i / 3f + Hash(seed, i + 70) * 0.2f;
                    life -= math.floor(life);
                    float r = 0.2f + life * (0.9f + power * 0.8f);
                    for (int k = 0; k < 4; k++)
                    {
                        float a = k * math.PI * 0.5f + Hash(seed, i * 4 + k) * 0.6f;
                        var p = bottom + new float3(math.cos(a) * r, 0f, math.sin(a) * r);
                        float w = life < 0.6f ? 0.3f : 0.18f; // thinning as the ring opens
                        Cube(White, p, new float3(w, 0.05f, w));
                    }
                }
                int drops = 8 + (int)(power * 10f);
                for (int i = 0; i < drops; i++)
                {
                    float life = Time * 1.8f + i / (float)drops + Hash(seed, i + 50) * 0.3f;
                    life -= math.floor(life);
                    float a = (i + Hash(seed, i + 90)) * 2.39996f; // spread round evenly
                    float reach = (0.6f + Hash(seed, i + 110) * 0.8f) * (0.7f + power);
                    float lift = (0.7f + Hash(seed, i + 130) * 0.8f) * (0.6f + power);
                    var p = bottom + new float3(math.cos(a) * life * reach, 4f * lift * life * (1f - life), math.sin(a) * life * reach);
                    Cube(White, p, life < 0.4f ? 0.15f : life < 0.75f ? 0.11f : 0.07f);
                }
                int puffs = 2 + (int)(power * 4f);
                for (int i = 0; i < puffs; i++)
                {
                    float life = Time * 0.45f + i / (float)puffs + Hash(seed, i + 150) * 0.3f;
                    life -= math.floor(life);
                    float a = Hash(seed, i + 170) * math.PI * 2f;
                    var p = bottom + new float3(math.cos(a) * (0.4f + life * 0.9f), 0.2f + life * (1.2f + power), math.sin(a) * (0.4f + life * 0.9f));
                    float size = life < 0.3f ? 0.45f : life < 0.65f ? 0.62f : 0.4f; // in steps: grows, then thins away
                    Cube(Mist, p, size);
                }
            }
        }

        static float Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u + 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216f;
            }
        }
    }
}
