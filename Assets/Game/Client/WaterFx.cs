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
    /// One continuous sheet per fall with descending streaks and a splash at the foot.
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
        static readonly Color Stream = new Color(0.42f, 0.67f, 0.74f), StreamLight = new Color(0.58f, 0.81f, 0.84f), Foam = new Color(0.94f, 0.97f, 1f),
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
            WaterFlowMap.Ensure(world.EntityManager); // the current, for the water's look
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
                    LayOut(Falls[f], f);
            }

            void Cube(NativeList<Matrix4x4> into, float3 centre, float3 size)
            {
                if (centre.y > Cut) return;
                var m = new Matrix4x4();
                m.m00 = size.x; m.m11 = size.y; m.m22 = size.z; m.m33 = 1f;
                m.m03 = centre.x; m.m13 = centre.y; m.m23 = centre.z;
                into.Add(m);
            }

            /// <summary>Is there a fall over the same edge (same lip) at this top?</summary>
            bool SameEdge(int3 top, int2 lip)
            {
                for (int f = 0; f < Falls.Length; f++)
                    if (Falls[f].Top.Equals(top) && Falls[f].Lip.Equals(lip)) return true;
                return false;
            }

            void LayOut(WaterFalls.Fall fall, int index)
            {
                var top = new float3(fall.Top.x + 0.5f, fall.Top.y + 0.4f, fall.Top.z + 0.5f);
                int seed = fall.Top.x * 31 + fall.Top.z * 17 + fall.Top.y * 7;

                // The falling water is one solid body, from the cube of water it pours from down to
                // where it lands: under a ledge's cube a block as wide as the cube and nearly as deep,
                // standing against the cliff (no gap behind it, nothing open from the side, and the
                // falls side by side touch, one curtain); water already falling, a thick column.
                // Vertical highlights run down the continuous sheet, with small streaks of foam.
                bool ledge = fall.Lip.x != 0 || fall.Lip.y != 0;
                float2 lip = fall.Lip;
                const float Flow = 5.5f;
                float wide = ledge ? 1f : 0.6f, thick = ledge ? 0.9f : 0.6f;
                bool alongX = ledge ? lip.x == 0 : true; // the body runs along the ledge
                // Against the cliff: its back on the face the water pours over.
                float2 at = ledge ? lip * (0.5f - thick * 0.5f) : float2.zero;
                // Where the edge ends (no fall over the same edge beside it) the body reaches half a
                // voxel on, so at a corner, where water pours over two faces, the two cross and close
                // the corner instead of leaving the diagonal empty.
                if (ledge)
                {
                    var along2 = new int2(-fall.Lip.y, fall.Lip.x);
                    bool plus = SameEdge(fall.Top + new int3(along2.x, 0, along2.y), fall.Lip);
                    bool minus = SameEdge(fall.Top - new int3(along2.x, 0, along2.y), fall.Lip);
                    float reachPlus = plus ? 0f : 0.46f, reachMinus = minus ? 0f : 0.46f;
                    wide += reachPlus + reachMinus;
                    at += (float2)along2 * ((reachPlus - reachMinus) * 0.5f);
                }
                // Level with the water it pours from, so the river runs on into it without a seam.
                float start = fall.Surface > fall.Landing ? fall.Surface : fall.Top.y + 0.4f;
                float height = start - fall.Landing;
                if (height <= 0) return;
                // One unbroken curtain. Highlights move down the face at a fixed world speed.
                float3 body = alongX ? new float3(wide,height,thick) : new float3(thick,height,wide);
                Cube(Blue,new float3(top.x+at.x,start-height*0.5f,top.z+at.y),body);
                if (fall.Run > 0)
                {
                    // Fill only the shelf between the front face and the next curtain.
                    float span = fall.Run - thick;
                    float2 mid = at-lip*(fall.Run*0.5f);
                    Cube(Blue,new float3(top.x+mid.x,fall.Landing+.175f,top.z+mid.y),
                        alongX ? new float3(1,.35f,span) : new float3(span,.35f,1));
                }
                if (ledge)
                {
                    float2 crest = at-lip*(thick*.5f-.07f);
                    Cube(Light,new float3(top.x+crest.x,start-.036f,top.z+crest.y),
                        alongX ? new float3(wide,.1f,.18f) : new float3(.18f,.1f,wide));
                }
                float2 front = ledge ? at-lip*(thick*0.5f+0.012f) : new float2(0,-thick*0.5f-0.012f);
                for (int lane=0;lane<3;lane++)
                {
                    float shift = (lane-1)*wide*0.29f;
                    float2 offset = front + (alongX ? new float2(shift,0) : new float2(0,shift));
                    float cycle = Time*Flow + Hash(seed,lane+82)*4f;
                    for (float y=start+1.5f-cycle%4f;y>fall.Landing;y-=4f)
                    {
                        float hi=math.min(y,start), lo=math.max(y-1.5f,fall.Landing);
                        if (hi<=lo) continue;
                        Cube(Light,new float3(top.x+offset.x,(lo+hi)*0.5f,top.z+offset.y),
                            alongX ? new float3(.16f,hi-lo,.035f) : new float3(.035f,hi-lo,.16f));
                    }
                }
                for (int s = 0; s < 3; s++)
                {
                    float life = Time * Flow / height + Hash(seed, s + 300);
                    life -= math.floor(life);
                    float y = start - life * height;
                    if (y < fall.Landing + 0.25f || y > start-0.25f) continue;
                    float2 face = ledge ? at - lip * (thick * 0.5f + 0.02f) : float2.zero;
                    float side = (Hash(seed, s + 320) - 0.5f) * (wide - 0.2f);
                    float2 across = alongX ? new float2(side, 0f) : new float2(0f, side);
                    Cube(White, new float3(top.x + face.x + across.x, y, top.z + face.y + across.y), alongX ? new float3(0.12f, 0.5f, 0.06f) : new float3(0.06f, 0.5f, 0.12f));
                }

                // Where it lands, more the taller the fall: foam churning on the water, a crown of
                // drops leaping a little out and back (higher and more of them from a tall fall),
                // and from a tall one, mist rising in pale blocks.
                var bottom = new float3(top.x - (ledge ? lip.x * 0.08f : 0f), fall.Landing + 0.04f, top.z - (ledge ? lip.y * 0.08f : 0f));
                float power = math.saturate(height / 10f);
                int foam = 6 + (int)(power * 8f);
                for (int i = 0; i < foam; i++)
                {
                    float life = Time * 1.3f + i / (float)foam + Hash(seed, i + 70) * 0.4f;
                    life -= math.floor(life);
                    float a = Hash(seed, i + 80) * math.PI * 2f;
                    float r = (0.25f + life * (0.6f + power * 0.9f)) * (0.6f + Hash(seed, i + 85) * 0.6f);
                    float w = life < 0.5f ? 0.3f : life < 0.8f ? 0.22f : 0.14f;
                    Cube(White, bottom + new float3(math.cos(a) * r, 0f, math.sin(a) * r), new float3(w, 0.05f, w));
                }
                int drops = 10 + (int)(power * 18f);
                for (int i = 0; i < drops; i++)
                {
                    float life = Time * 1.9f + i / (float)drops + Hash(seed, i + 50) * 0.3f;
                    life -= math.floor(life);
                    float a = (i + Hash(seed, i + 90)) * 2.39996f; // spread round evenly
                    float reach = (0.35f + Hash(seed, i + 110) * 0.5f) * (0.6f + power);
                    float lift = (0.35f + Hash(seed, i + 130) * 0.5f) * (0.4f + power * 1.4f);
                    var p = bottom + new float3(math.cos(a) * (0.3f + life * reach), 4f * lift * life * (1f - life), math.sin(a) * (0.3f + life * reach));
                    Cube(White, p, life < 0.4f ? 0.14f : life < 0.75f ? 0.1f : 0.07f);
                }
                int puffs = power < 0.4f ? 0 : 2 + (int)(power * 4f);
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
