using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Rabbits and deer wandering around the view, for life in the landscape. Ambient only (no
    /// hunting or herding yet): they graze, hop or walk to a nearby spot on the same level, and keep
    /// their distance from villagers. They are not saved; new ones appear around the camera, as
    /// many as the region's fauna rating allows (none where it is 0), also while the player is
    /// still choosing where to plant the banner.
    /// </summary>
    public class Wildlife : MonoBehaviour
    {
        public Camera Camera;
        public int Count = 10;

        enum Kind { Rabbit, Deer }

        class Critter
        {
            public Kind Kind;
            public Vector3 Position;
            public Vector3 Target;
            public float Heading;
            public float Wait;
            public float Phase;
        }

        static Wildlife s_instance;
        Critter _hovered;

        void Awake() => s_instance = this;

        /// <summary>Outline the wild animal a ray passes close to before <paramref name="reach"/>;
        /// false for none.</summary>
        public static bool Hover(Ray ray, float reach, out bool deer)
        {
            deer = false;
            if (s_instance == null) return false;
            s_instance._hovered = null;
            float best = float.MaxValue;
            foreach (Critter c in s_instance._critters)
            {
                bool big = c.Kind == Kind.Deer;
                Vector3 p = c.Position + new Vector3(0f, big ? 1.1f : 0.3f, 0f) - ray.origin;
                float t = Vector3.Dot(p, ray.direction);
                if (t < 0f || t > reach + 1f) continue;
                float d = Vector3.Cross(ray.direction, p).magnitude;
                if (d > (big ? 0.95f : 0.55f) || d >= best) continue;
                best = d;
                s_instance._hovered = c;
                deer = big;
            }
            return s_instance._hovered != null;
        }

        public static void ClearHover()
        {
            if (s_instance != null) s_instance._hovered = null;
        }

        readonly List<Critter> _critters = new List<Critter>();
        Unity.Mathematics.Random _random = new Unity.Mathematics.Random(4242);
        readonly List<Vector3> _villagers = new List<Vector3>();

        static readonly Color RabbitFur = Cozy.Hex(0xC9B49A);
        static readonly Color RabbitBelly = Cozy.Hex(0xF2E8D8);
        static readonly Color DeerFur = Cozy.Hex(0xA8714A);
        static readonly Color DeerDark = Cozy.Hex(0x6E4A32);
        static readonly Color Nose = Cozy.Hex(0x4B3B2C);

        void LateUpdate()
        {
            if (!(GameBootstrap.Playing || GameBootstrap.Choosing) || !Cubes.Ready || Camera == null) return;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            EntityManager em = world.EntityManager;
            // Animals follow the game's speed (and stop when it is paused); before the village, the real one.
            float dt = !GameBootstrap.Playing ? Time.deltaTime
                : Time.deltaTime * em.GetComponentData<Hearth.Voxels.Construction.ColonyClock>(Hearth.Voxels.Construction.Colony.Ensure(em)).TimeScale;

            _villagers.Clear();
            using (var q = em.CreateEntityQuery(typeof(VillagerBody)))
            using (var bodies = q.ToComponentDataArray<VillagerBody>(Unity.Collections.Allocator.Temp))
                foreach (VillagerBody b in bodies) _villagers.Add(b.Position);

            VoxelReader reader = VoxelReader.Create(em);
            Vector3 focus = Camera.transform.position + Camera.transform.forward * 40f;
            // While playing, animals show only where a villager is looking (the notebook's rule),
            // as many as the region's own count; before the village, round the camera as before.
            Vector3 around = focus;
            int wanted = Count * FaunaAt(em, focus) / Regions.MaxRating;
            // While the spot is chosen no animal shows (the region card says how many there are):
            // where they are is found out by living there.
            if (GameBootstrap.Choosing) { wanted = 0; _critters.Clear(); }
            int rabbits = int.MaxValue, deer = int.MaxValue;
            if (GameBootstrap.Playing)
            {
                if (_villagers.Count == 0) wanted = 0;
                else
                {
                    around = _villagers[(int)(Time.frameCount / 120 % _villagers.Count)];
                    int2 region = Regions.Of(new int2((int)math.floor(around.x), (int)math.floor(around.z)));
                    FaunaPopulation p = Fauna.Get(em, Hearth.Voxels.Construction.Colony.Ensure(em), region);
                    rabbits = p.Rabbits;
                    deer = p.Deer;
                    wanted = math.min(Count, p.Rabbits + p.Deer);
                }
            }
            int haveRabbits = 0, haveDeer = 0;
            foreach (Critter c in _critters) { if (c.Kind == Kind.Rabbit) haveRabbits++; else haveDeer++; }
            TerrainContext habitat = default;
            bool haveHabitat = false;
            using (var cq = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData)))
                if (!cq.IsEmpty) { habitat = VoxelWorldBootstrap.TerrainContextOf(em); haveHabitat = true; }
            while (_critters.Count < wanted)
            {
                Kind kind = _random.NextFloat() < 0.65f ? Kind.Rabbit : Kind.Deer;
                if (kind == Kind.Rabbit && haveRabbits >= rabbits) kind = Kind.Deer;
                if (kind == Kind.Deer && haveDeer >= deer) kind = Kind.Rabbit;
                if (kind == Kind.Rabbit && haveRabbits >= rabbits) break;
                if (!TrySpot(ref reader, around, GameBootstrap.Playing ? 28f : 45f, kind, haveHabitat, habitat, out Vector3 spot)) break;
                if (kind == Kind.Rabbit) haveRabbits++; else haveDeer++;
                _critters.Add(new Critter
                {
                    Kind = kind,
                    Position = spot,
                    Target = spot,
                    Heading = _random.NextFloat(0f, 360f),
                    Wait = _random.NextFloat(0f, 4f),
                    Phase = _random.NextFloat(0f, 10f),
                });
            }

            for (int i = _critters.Count - 1; i >= 0; i--)
            {
                Critter c = _critters[i];
                if (Vector3.Distance(c.Position, focus) > 90f || (GameBootstrap.Playing && !NearAVillager(c.Position, 45f)))
                {
                    _critters.RemoveAt(i);
                    continue;
                }
                Step(ref reader, c, dt);
                Highlight.Capturing = c == _hovered;
                Draw(c);
                Highlight.Capturing = false;
            }
        }

        int2 _ratedRegion = new int2(int.MinValue);
        int _fauna;

        /// <summary>The fauna rating (0..5) of the region around a point.</summary>
        bool NearAVillager(Vector3 at, float reach)
        {
            foreach (Vector3 v in _villagers)
                if ((v - at).sqrMagnitude < reach * reach) return true;
            return false;
        }

        int FaunaAt(EntityManager em, Vector3 at)
        {
            int2 region = Regions.Of(new int2((int)math.floor(at.x), (int)math.floor(at.z)));
            if (region.Equals(_ratedRegion)) return _fauna;
            using var q = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (q.IsEmpty) return 0;
            _ratedRegion = region;
            _fauna = Regions.Rate(region, VoxelWorldBootstrap.TerrainContextOf(em), q.GetSingleton<VoxelWorldConfig>().Seed).Fauna;
            return _fauna;
        }

        /// <summary>
        /// Where an animal of a kind turns up: of a few grassy spots around, the one its habitat
        /// suits best. Rabbits keep to the open meadows by the woods (cover a hop away); deer to the
        /// woods' edge and the water's margin, where most wild things are found (the edge effect).
        /// </summary>
        bool TrySpot(ref VoxelReader reader, Vector3 around, float radius, Kind kind, bool haveHabitat, in TerrainContext ctx, out Vector3 spot)
        {
            spot = default;
            float best = -1f;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float2 offset = _random.NextFloat2Direction() * _random.NextFloat(8f, radius);
                var column = new int2((int)math.floor(around.x + offset.x), (int)math.floor(around.z + offset.y));
                if (!Hearth.Village.Nav.TryStandNear(ref reader, column, (int)around.y, 14, out int3 feet)
                    || reader.IsSolid(feet) || !(reader.Block(feet - new int3(0, 1, 0)) is BlockIds.Grass or BlockIds.GrassDark or BlockIds.ColdGrass))
                    continue;
                float fit = haveHabitat ? Habitat(kind, feet.xz, ctx) : 1f;
                fit += _random.NextFloat(0f, 0.25f); // not always the very best spot
                if (fit > best) { best = fit; spot = new Vector3(feet.x + 0.5f, feet.y, feet.z + 0.5f); }
            }
            return best >= 0.15f;
        }

        /// <summary>How well a place suits a kind, 0..1.</summary>
        static float Habitat(Kind kind, int2 at, in TerrainContext ctx)
        {
            float forest = Flora.ForestAt(at, ctx);
            float water = TerrainGenerator.Column(at.x, at.y, ctx).Riparian / 255f;
            if (kind == Kind.Rabbit)
                return math.saturate(1f - math.abs(forest + 0.15f) * 2.2f) * 0.85f + 0.15f * (1f - water); // the meadow by the woods
            float edge = math.saturate(1f - math.abs(forest - 0.15f) * 3f);                                 // the woods' edge
            return math.max(edge, water * 0.9f);                                                              // or the water's margin
        }

        void Step(ref VoxelReader reader, Critter c, float dt)
        {
            // Keep away from villagers.
            foreach (Vector3 v in _villagers)
            {
                Vector3 away = c.Position - v;
                away.y = 0f;
                if (away.sqrMagnitude < 25f && away.sqrMagnitude > 0.01f)
                {
                    Vector3 flee = c.Position + away.normalized * 6f;
                    var column = new int2((int)math.floor(flee.x), (int)math.floor(flee.z));
                    if (Hearth.Village.Nav.TryStandNear(ref reader, column, (int)c.Position.y, 1, out int3 feet))
                    {
                        c.Target = new Vector3(feet.x + 0.5f, feet.y, feet.z + 0.5f);
                        c.Wait = 0f;
                    }
                }
            }

            Vector3 to = c.Target - c.Position;
            to.y = 0f;
            if (to.magnitude < 0.1f)
            {
                c.Wait -= dt;
                if (c.Wait > 0f) return;
                c.Wait = _random.NextFloat(2f, 7f);
                float2 o = _random.NextFloat2Direction() * _random.NextFloat(2f, 6f);
                var column = new int2((int)math.floor(c.Position.x + o.x), (int)math.floor(c.Position.z + o.y));
                if (Hearth.Village.Nav.TryStandNear(ref reader, column, (int)c.Position.y, 1, out int3 feet))
                    c.Target = new Vector3(feet.x + 0.5f, feet.y, feet.z + 0.5f);
                return;
            }
            float speed = c.Kind == Kind.Rabbit ? 2.4f : 1.8f;
            Vector3 move = to.normalized * Mathf.Min(to.magnitude, speed * dt);
            c.Position += move;
            c.Position.y = Mathf.MoveTowards(c.Position.y, c.Target.y, dt * 3f);
            c.Heading = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            c.Phase += dt * (c.Kind == Kind.Rabbit ? 9f : 7f);
        }

        void Draw(Critter c)
        {
            bool moving = (c.Target - c.Position).sqrMagnitude > 0.01f;
            float hop = c.Kind == Kind.Rabbit && moving ? Mathf.Abs(Mathf.Sin(c.Phase)) * 0.35f : 0f;
            float graze = !moving ? Mathf.Max(0f, Mathf.Sin(Time.time * 0.8f + c.Phase)) : 0f;
            Matrix4x4 root = Matrix4x4.TRS(c.Position + new Vector3(0, hop, 0), Quaternion.Euler(0, c.Heading, 0), Vector3.one);
            if (VoxArt.Ready)
            {
                DrawArt(c, root, moving, graze);
                return;
            }
            if (c.Kind == Kind.Rabbit)
            {
                Cubes.Box(root, new Vector3(0, 0.22f, -0.05f), new Vector3(0.34f, 0.3f, 0.5f), RabbitFur);
                Cubes.Box(root, new Vector3(0, 0.18f, 0.02f), new Vector3(0.26f, 0.2f, 0.36f), RabbitBelly);
                Matrix4x4 head = root * Matrix4x4.TRS(new Vector3(0, 0.36f - graze * 0.15f, 0.24f), Quaternion.Euler(graze * 30f, 0, 0), Vector3.one);
                Cubes.Box(head, Vector3.zero, new Vector3(0.26f, 0.24f, 0.26f), RabbitFur);
                Cubes.Box(head, new Vector3(-0.07f, 0.22f, -0.04f), new Vector3(0.07f, 0.26f, 0.05f), RabbitFur);
                Cubes.Box(head, new Vector3(0.07f, 0.22f, -0.04f), new Vector3(0.07f, 0.26f, 0.05f), RabbitFur);
                Cubes.Box(head, new Vector3(0, -0.02f, 0.135f), new Vector3(0.06f, 0.05f, 0.02f), Nose, null, false);
                Cubes.Box(root, new Vector3(0, 0.26f, -0.32f), new Vector3(0.12f, 0.12f, 0.1f), RabbitBelly);
                return;
            }
            float step = moving ? Mathf.Sin(c.Phase) * 25f : 0f;
            Cubes.Box(root, new Vector3(0, 1.05f, 0), new Vector3(0.5f, 0.5f, 1.1f), DeerFur);
            for (int i = 0; i < 4; i++)
            {
                float side = (i & 1) == 0 ? -0.17f : 0.17f;
                float front = i < 2 ? 0.4f : -0.4f;
                Matrix4x4 hip = root * Matrix4x4.TRS(new Vector3(side, 0.85f, front), Quaternion.Euler((i == 0 || i == 3 ? step : -step), 0, 0), Vector3.one);
                Cubes.Box(hip, new Vector3(0, -0.42f, 0), new Vector3(0.12f, 0.85f, 0.12f), DeerDark);
            }
            Matrix4x4 neck = root * Matrix4x4.TRS(new Vector3(0, 1.25f, 0.5f), Quaternion.Euler(-35f + graze * 85f, 0, 0), Vector3.one);
            Cubes.Box(neck, new Vector3(0, 0.25f, 0), new Vector3(0.22f, 0.55f, 0.22f), DeerFur);
            Cubes.Box(neck, new Vector3(0, 0.58f, 0.12f), new Vector3(0.28f, 0.28f, 0.42f), DeerFur);
            Cubes.Box(neck, new Vector3(-0.1f, 0.78f, 0.02f), new Vector3(0.08f, 0.16f, 0.06f), DeerDark);
            Cubes.Box(neck, new Vector3(0.1f, 0.78f, 0.02f), new Vector3(0.08f, 0.16f, 0.06f), DeerDark);
            Cubes.Box(neck, new Vector3(0, 0.56f, 0.34f), new Vector3(0.1f, 0.08f, 0.04f), Nose, null, false);
            Cubes.Box(root, new Vector3(0, 1.2f, -0.58f), new Vector3(0.14f, 0.18f, 0.08f), RabbitBelly);
        }
    
        /// <summary>The voxel-art animals: a rabbit that hops, wiggles its ears and nibbles; a
        /// deer that walks on four swinging legs and lowers its head to graze.</summary>
        /// <summary>A rabbit (the wild ones and the pets): squashes as it lands, nibbles while it grazes.</summary>
        public static void DrawRabbit(Matrix4x4 root, bool moving, float phase, float graze)
        {
            const float V = VoxMesher.VoxelSize;
            float t = Time.time;
            float air = moving ? Mathf.Abs(Mathf.Sin(phase)) : 0f;
            Matrix4x4 body = root * Matrix4x4.Scale(new Vector3(1f, 0.9f + air * 0.2f, 1.05f - air * 0.1f));
            VoxArt.Draw("animals/rabbit_body", body * Matrix4x4.Translate(new Vector3(0, 0.05f, 0)));
            float nibble = graze > 0f ? Mathf.Sin(t * 14f) * 3f : 0f;
            float ears = Mathf.Sin(t * 2.3f + phase) * 8f + (moving ? -15f * air : 0f);
            Matrix4x4 head = body * Matrix4x4.TRS(new Vector3(0, 3.5f, 2f) * V, Quaternion.Euler(graze * 35f + nibble, Mathf.Sin(t * 0.9f + phase) * 10f, ears * 0.2f), Vector3.one);
            VoxArt.Draw("animals/rabbit_head", head);
        }

        void DrawArt(Critter c, Matrix4x4 root, bool moving, float graze)
        {
            const float V = VoxMesher.VoxelSize;
            float t = Time.time;
            if (c.Kind == Kind.Rabbit)
            {
                DrawRabbit(root, moving, c.Phase, graze);
                return;
            }
            float step = moving ? Mathf.Sin(c.Phase) * 28f : 0f;
            float bob = moving ? Mathf.Abs(Mathf.Sin(c.Phase)) * 0.04f : 0f;
            Matrix4x4 deer = root * Matrix4x4.Translate(new Vector3(0, 0.95f + bob, 0));
            VoxArt.Draw("animals/deer_body", deer);
            for (int i = 0; i < 4; i++)
            {
                float side = (i & 1) == 0 ? -2.5f : 1.5f;
                float front = i < 2 ? 4.5f : -5.5f;
                float swing = i == 0 || i == 3 ? step : -step;
                VoxArt.Draw("animals/deer_leg", deer * Matrix4x4.TRS(new Vector3(side, 0.5f, front) * V, Quaternion.Euler(swing, 0, 0), Vector3.one));
            }
            Matrix4x4 neck = deer * Matrix4x4.TRS(new Vector3(0, 4f, 5f) * V, Quaternion.Euler(-10f + graze * 95f, Mathf.Sin(t * 0.6f + c.Phase) * 12f * (1f - graze), 0), Vector3.one);
            VoxArt.Draw("animals/deer_neck", neck);
        }
    }
}
