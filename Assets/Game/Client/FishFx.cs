using System.Collections.Generic;
using Hearth.Voxels;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Fish in the rivers near the view (generator 17 worlds): a few to each stretch of river, more
    /// in bigger rivers, swimming back and forth along the current just under the surface, turning
    /// to face where they go; now and then one leaps out in an arc and drops back with a splash.
    /// Where they are is looked up once a second from the world map (the rivers' segments) and the
    /// ground (water there, no rock); how they move comes from the time and a hash, as all the cube
    /// effects. Drawn with the fish models (fauna/fish_*) when they are in, cubes until then.
    /// </summary>
    public class FishFx : MonoBehaviour
    {
        public Camera Camera;

        const float Reach = 48f;
        const int MostFish = 60;
        /// <summary>At the villagers' scale: a lambari is 0.8 of a block long, a pirarucu 2.1.</summary>
        const float Scale = 1f;

        struct Fish
        {
            public Vector3 Home;
            public Vector2 Along;
            public float Phase;
            public int Kind;
        }

        /// <summary>A stretch of river near the view, for what drifts on it: from A to B on the
        /// water's surface (up to its drop, if it has one).</summary>
        struct Stretch
        {
            public Vector3 A, B;
            public float Phase;
        }

        readonly List<Fish> _fish = new List<Fish>();
        readonly List<Stretch> _stretches = new List<Stretch>();
        static readonly Color[] Leaves = { new Color(0.42f, 0.62f, 0.3f), new Color(0.62f, 0.7f, 0.32f), new Color(0.85f, 0.62f, 0.25f) };
        static readonly Color Twig = new Color(0.45f, 0.32f, 0.2f), Bubble = new Color(0.9f, 0.95f, 1f);
        float _nextLook;
        static readonly Color[] Bodies = { new Color(0.78f, 0.82f, 0.86f), new Color(0.48f, 0.56f, 0.5f), new Color(0.95f, 0.66f, 0.25f) };
        static readonly Color Splash = new Color(0.94f, 0.97f, 1f);
        readonly Dictionary<string, List<Matrix4x4>> _batches = new Dictionary<string, List<Matrix4x4>>();

        /// <summary>As nove espécies aprovadas, das pequenas às grandes: lambari, acará e peixe-dourado em qualquer água;
        /// truta, carpa e tucunaré onde há mais água; bagre, dourado e pirarucu só nos rios e lagos grandes.</summary>
        static int Species(uint h, float room) => (int)((h >> 24) % (room >= 2f ? 9u : room >= 1f ? 6u : 3u));

        void LateUpdate()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || Camera == null) return;
            Vector3 focus = Camera.TryGetComponent(out CameraRig rig) ? rig.Focus : Camera.transform.position + Camera.transform.forward * 30f;
            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + 1f;
                Look(world.EntityManager, focus);
            }
            float t = Time.time;
            foreach (List<Matrix4x4> list in _batches.Values) list.Clear();
            bool cubes = false;
            for (int i = 0; i < _fish.Count; i++)
            {
                Fish f = _fish[i];
                if ((f.Home - focus).sqrMagnitude > Reach * Reach) continue;
                // Back and forth along the current, weaving a little; facing the way it swims.
                float s = t * 0.5f + f.Phase;
                float swim = Mathf.Sin(s) * 1.6f;
                float facing = Mathf.Cos(s) >= 0f ? 1f : -1f;
                var side = new Vector2(-f.Along.y, f.Along.x);
                float weave = Mathf.Sin(t * 1.7f + f.Phase * 3f) * 0.25f;
                Vector3 at = f.Home + new Vector3(f.Along.x * swim + side.x * weave, 0f, f.Along.y * swim + side.y * weave);
                // A leap now and then: an arc out of the water, splashes where it leaves and lands.
                float cycle = Mathf.Repeat(t / (9f + f.Phase % 5f) + f.Phase * 0.17f, 1f);
                float leap = cycle < 0.08f ? cycle / 0.08f : -1f;
                float pitch = 0f;
                if (leap >= 0f)
                {
                    at.y += 1.3f * 4f * leap * (1f - leap);
                    pitch = Mathf.Lerp(-40f, 40f, leap);
                    if (leap < 0.15f || leap > 0.85f)
                        for (int k = 0; k < 4; k++)
                        {
                            float a = k * Mathf.PI * 0.5f + f.Phase;
                            CubeFx.Add(new Vector3(at.x + Mathf.Cos(a) * 0.3f, f.Home.y + 0.55f, at.z + Mathf.Sin(a) * 0.3f), 0.1f, Splash, false);
                        }
                }
                if (ViewSlice.HidesThingAt(at.y)) continue;
                float yaw = Mathf.Atan2(f.Along.x * facing, f.Along.y * facing) * Mathf.Rad2Deg - 90f;
                Quaternion turn = Quaternion.Euler(0f, yaw, pitch);
                string model = "fauna/fish_" + f.Kind;
                if (VoxArt.Ready && VoxArt.Has(model))
                {
                    if (!_batches.TryGetValue(model, out List<Matrix4x4> list)) _batches[model] = list = new List<Matrix4x4>();
                    list.Add(Matrix4x4.TRS(at, turn, Vector3.one * Scale));
                }
                else
                {
                    // Cubes until the model is in: a body and a tail.
                    Vector3 forward = turn * Vector3.right;
                    CubeFx.Add(Matrix4x4.TRS(at, turn, new Vector3(0.34f, 0.16f, 0.12f)), Bodies[f.Kind % 3], false);
                    CubeFx.Add(Matrix4x4.TRS(at - forward * 0.22f, turn, new Vector3(0.1f, 0.14f, 0.05f)), Bodies[f.Kind % 3] * 0.85f, false);
                    cubes = true;
                }
            }
            Drift(t, focus);
            foreach (var pair in _batches)
                if (pair.Value.Count > 0) VoxArt.DrawInstanced(VoxArt.Mesh(pair.Key), pair.Value);
            if (cubes || _fish.Count > 0 || _stretches.Count > 0) CubeFx.Flush();
        }

        /// <summary>
        /// What the current carries: leaves (three greens and an autumn one) and now and then a
        /// twig, flat on the surface, drifting down each stretch a little faster in bigger rivers;
        /// and bubbles rising to the surface here and there, a square of white that comes and goes.
        /// </summary>
        void Drift(float t, Vector3 focus)
        {
            for (int i = 0; i < _stretches.Count; i++)
            {
                Stretch r = _stretches[i];
                if (((r.A + r.B) * 0.5f - focus).sqrMagnitude > Reach * Reach) continue;
                Vector3 along = r.B - r.A;
                float length = along.magnitude;
                if (length < 0.5f) continue;
                Quaternion lie = Quaternion.LookRotation(new Vector3(along.x, 0f, along.z));
                // Leaves, twigs and bubbles are particles (the player's setting): fewer, or none.
                int bits = GameSettings.Particles == 0 ? 0 : GameSettings.Particles == 1 ? 1 : 2;
                for (int k = 0; k < bits; k++)
                {
                    float u = Mathf.Repeat(t * 1.1f / length + r.Phase + k * 0.5f, 1f);
                    Vector3 side = Vector3.Cross(Vector3.up, along / length) * (Mathf.Sin(t * 0.7f + r.Phase * 9f + k) * 0.35f);
                    Vector3 p = Vector3.Lerp(r.A, r.B, u) + side;
                    bool twig = Mathf.Repeat(r.Phase * 7.3f + k * 0.41f, 1f) < 0.2f;
                    if (twig) CubeFx.Add(Matrix4x4.TRS(p, lie * Quaternion.Euler(0f, 30f, 0f), new Vector3(0.05f, 0.04f, 0.34f)), Twig, false);
                    else CubeFx.Add(Matrix4x4.TRS(p, lie * Quaternion.Euler(0f, 45f * k, 0f), new Vector3(0.16f, 0.03f, 0.16f)), Leaves[(int)(r.Phase * 10f + k) % Leaves.Length], false);
                }
                // Bubbles: a short while each, at a place along the stretch that changes each time.
                for (int k = 0; k < bits; k++)
                {
                    float cycle = t * 0.6f + r.Phase * 3f + k * 0.5f;
                    if (Mathf.Repeat(cycle, 1f) > 0.35f) continue;
                    float n = Mathf.Floor(cycle);
                    float u = Mathf.Repeat(Mathf.Sin(n * 12.9898f + r.Phase * 78.233f) * 43758.5453f, 1f);
                    float w = Mathf.Repeat(Mathf.Sin(n * 4.1414f + r.Phase * 9.17f) * 1531.37f, 1f) - 0.5f;
                    Vector3 p = Vector3.Lerp(r.A, r.B, u) + Vector3.Cross(Vector3.up, along / length) * w * 0.8f;
                    CubeFx.Add(p + Vector3.up * 0.01f, 0.09f, Bubble, false);
                }
            }
        }

        /// <summary>The fish of the rivers and lakes around a place: along each river segment near
        /// it, one to three (more in bigger rivers) where the ground holds water and no rock; in a
        /// lake a few in its deeper water.</summary>
        int2 _lookedFrom = new int2(int.MinValue);
        (ulong, byte, int2) _lookedOf; // semente, relevo e tamanho: o mundo

        void Look(Unity.Entities.EntityManager em, Vector3 focus)
        {
            // O rio é sempre o mesmo: só se olha de novo quando a câmera anda.
            var here = (int2)math.floor(new float2(focus.x, focus.z) / 8f);
            using (var config = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData)))
            {
                if (!config.IsEmpty)
                {
                    VoxelWorldConfig c = config.GetSingleton<VoxelWorldConfig>();
                    var of = (c.Seed, c.TerrainStyle, c.WorldSizeInColumns);
                    if (here.Equals(_lookedFrom) && of.Equals(_lookedOf)) return;
                    (_lookedFrom, _lookedOf) = (here, of);
                }
                else _lookedFrom = new int2(int.MinValue);
            }
            _fish.Clear();
            _stretches.Clear();
            using var query = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (query.IsEmpty) return;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            WorldMap map = ctx.Map;
            int2 home = WorldMap.CellOf(new float2(focus.x, focus.z));
            int cells = (int)(Reach / WorldMap.CellSize) + 1;
            for (int dz = -cells; dz <= cells && _fish.Count < MostFish; dz++)
            for (int dx = -cells; dx <= cells && _fish.Count < MostFish; dx++)
            {
                int2 c = home + new int2(dx, dz);
                if (!map.InBounds(c)) continue;
                int i = map.Index(c);
                if (!map.IsRiver(i)) continue;
                TerrainGenerator.RiverSegment(map, i, ctx.SeedOffset, out float2 a, out float2 b);
                Vector2 along = ((Vector2)(Unity.Mathematics.float2)(b - a)).normalized;
                // The surface along the stretch, as far as its drop.
                float end = map.RiverDrop[i] <= 1f ? math.max(0f, map.RiverDrop[i] - 0.15f) : 1f;
                float2 a2 = math.lerp(a, b, 0.05f), b2 = math.lerp(a, b, end);
                TerrainColumn head = TerrainGenerator.Column((int)math.floor(a2.x), (int)math.floor(a2.y), ctx);
                if (head.HasWater && head.WaterTop > WorldMap.SeaWaterTop && end > 0.2f)
                {
                    float y = head.WaterTop + 1.02f;
                    _stretches.Add(new Stretch
                    {
                        A = new Vector3(a2.x, y, a2.y),
                        B = new Vector3(b2.x, y, b2.y),
                        Phase = (math.hash(c) & 0xFFFF) / 65536f,
                    });
                }
                int count = math.min(3, 1 + (int)(map.Flow[i] / 400f));
                for (int k = 0; k < count; k++)
                {
                    uint h = math.hash(new int3(c, k * 7 + 3));
                    float t = (h & 0xFFFF) / 65536f;
                    float2 p = math.lerp(a, b, t);
                    TerrainColumn column = TerrainGenerator.Column((int)math.floor(p.x), (int)math.floor(p.y), ctx);
                    if (!column.HasWater || column.Boulder || column.WaterTop <= WorldMap.SeaWaterTop) continue;
                    _fish.Add(new Fish
                    {
                        Home = new Vector3(p.x, column.WaterTop + 0.45f, p.y),
                        Along = along,
                        Phase = ((h >> 16) & 0xFF) / 255f * 20f,
                        Kind = Species(h, map.Flow[i] / 400f),
                    });
                }
            }
            // The lakes near: a few fish each, more in the bigger ones, wandering to and fro.
            for (int l = 0; l < map.Lakes.Length && _fish.Count < MostFish; l++)
            {
                Lake lake = map.Lakes[l];
                if (math.distance(lake.Centre, new float2(focus.x, focus.z)) > Reach + lake.Radius) continue;
                int count = 2 + (int)(lake.Radius / 5f);
                for (int k = 0; k < count && _fish.Count < MostFish; k++)
                {
                    uint h = math.hash(new int3((int)lake.Centre.x, (int)lake.Centre.y, k * 7 + 5));
                    float angle = (h & 0xFFFF) / 65536f * 2f * math.PI, far = ((h >> 16) & 0xFF) / 255f * 0.7f;
                    float2 p = lake.Centre + new float2(math.cos(angle), math.sin(angle)) * lake.Radius * far;
                    TerrainColumn column = TerrainGenerator.Column((int)math.floor(p.x), (int)math.floor(p.y), ctx);
                    if (!column.HasWater || column.WaterTop - column.Surface < 2) continue; // in the deeper water
                    float turn = angle + 1.3f;
                    _fish.Add(new Fish
                    {
                        Home = new Vector3(p.x, column.WaterTop + 0.45f, p.y),
                        Along = new Vector2(math.cos(turn), math.sin(turn)),
                        Phase = ((h >> 8) & 0xFF) / 255f * 20f,
                        Kind = Species(h, lake.Radius / 12f),
                    });
                }
            }
        }
    }
}
