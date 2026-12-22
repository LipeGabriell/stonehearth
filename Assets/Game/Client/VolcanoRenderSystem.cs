using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-6, provisório até a arte própria (PENDENCIAS-TELA-E-ARTE): o dragão em cubos (corpo, pescoço,
    /// cabeça, asas que batem, cauda), visto em voo de qualquer lugar a até 400 blocos da câmera (a
    /// exceção à regra de vista); no chão, só com um aldeão perto. A salamandra, o escaravelho e o
    /// elemental de fogo em cubos; o abutre-de-cinza circulando sobre a encosta; o jato da fumarola
    /// (e o aviso um instante antes); o tesouro no ninho.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class VolcanoRenderSystem : SystemBase
    {
        EntityQuery _creatures, _people;

        protected override void OnCreate()
        {
            _creatures = GetEntityQuery(ComponentType.ReadOnly<VolcanoCreature>());
            _people = GetEntityQuery(ComponentType.ReadOnly<VillagerBody>(), ComponentType.Exclude<Travelling>(), ComponentType.Exclude<Away>());
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            float t = (float)SystemAPI.GetSingleton<WorldTime>().Seconds;
            Camera cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
            using var bodies = _people.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(EntityManager);
            if (EntityManager.HasComponent<DragonData>(colony))
            {
                DragonData d = EntityManager.GetComponentData<DragonData>(colony);
                bool seen = d.Alive && (d.InAir ? (cam == null || Vector3.Distance(eye, d.Position) <= DragonRules.SeenFrom) : Near(d.Position, bodies, 40f));
                if (seen) Dragon(d, t);
                if (d.Set && Near(VillagerBody.Centre(d.Nest), bodies, 40f)) Treasure(d.Nest, t);
            }
            if (!_creatures.IsEmpty)
            {
                using var all = _creatures.ToComponentDataArray<VolcanoCreature>(Allocator.Temp);
                foreach (VolcanoCreature c in all)
                {
                    if (ViewSlice.HidesThingAt(c.Position.y) || !Near(c.Position, bodies, VolcanoCreatureRules.SeenReach)) continue;
                    Creature(c, t);
                }
            }
            using (var q = EntityManager.CreateEntityQuery(typeof(WorldMapData)))
            {
                if (q.IsEmpty) return;
                VolcanoSite site = q.GetSingleton<WorldMapData>().Map.Volcano;
                if (!site.Has || cam == null || math.distance(((float3)eye).xz, site.Centre) > site.BaseRadius + 200f) return;
                Vultures(site, t);
                for (int i = 0; i < site.Fumaroles.Length; i++)
                {
                    int3 f = site.Fumaroles[i];
                    if (math.distance((float3)f, (float3)eye) > 160f) continue;
                    bool jet = VolcanoLife.Jet(f, t, out bool warning);
                    Vector3 top = new Vector3(f.x + 0.5f, f.y + 1f, f.z + 0.5f);
                    if (warning) CubeFx.Sparks(top, t, f.x * 7 + f.z, 5);
                    if (jet) CubeFx.Smoke(top, t * 3f, f.x * 13 + f.z, 1f, 12);
                }
            }
        }

        static bool Near(float3 at, NativeArray<VillagerBody> people, float reach)
        {
            foreach (VillagerBody b in people) if (math.distance(b.Position, at) <= reach) return true;
            return false;
        }

        static readonly Color Scale = new Color(0.55f, 0.16f, 0.13f), ScaleDark = new Color(0.36f, 0.1f, 0.09f), Belly = new Color(0.8f, 0.55f, 0.3f), Wing = new Color(0.45f, 0.13f, 0.12f);

        static void Box(Vector3 at, Quaternion turn, Vector3 size, Color color, bool glow = false) =>
            CubeFx.Add(Matrix4x4.TRS(at, turn, size), color, glow);

        static void Dragon(in DragonData d, float t)
        {
            Quaternion turn = Quaternion.Euler(0f, d.Heading * Mathf.Rad2Deg, 0f);
            Vector3 c = d.Position + new float3(0f, 2f, 0f);
            Vector3 f = turn * Vector3.forward, r = turn * Vector3.right;
            bool sleeping = d.State == DragonState.Sleeping;
            float flap = d.InAir ? Mathf.Sin(t * 3f) * 25f : 0f;
            Box(c, turn, new Vector3(3f, 2.2f, 7f), Scale);
            Box(c + Vector3.down * 0.9f, turn, new Vector3(2.4f, 0.6f, 6f), Belly);
            Box(c + f * 4.2f + Vector3.up * (sleeping ? -0.5f : 1.2f), turn, new Vector3(1.4f, 1.4f, 2.6f), Scale);
            Box(c + f * 6f + Vector3.up * (sleeping ? -0.8f : 1.8f), turn, new Vector3(1.8f, 1.4f, 2f), ScaleDark);
            for (int k = 1; k <= 4; k++) Box(c - f * (3.2f + k * 1.4f) + Vector3.down * (k * 0.2f), turn, new Vector3(1.4f - k * 0.25f, 1.2f - k * 0.2f, 1.6f), Scale);
            if (!sleeping)
            {
                Box(c + r * 4f + Vector3.up * 1f, turn * Quaternion.Euler(0f, 0f, -flap), new Vector3(6f, 0.3f, 4f), Wing);
                Box(c - r * 4f + Vector3.up * 1f, turn * Quaternion.Euler(0f, 0f, flap), new Vector3(6f, 0.3f, 4f), Wing);
            }
            if (d.State == DragonState.Raiding || d.State == DragonState.Grounded || d.State == DragonState.Awake)
                CubeFx.Fire(c + f * 7.5f + Vector3.down * 1.5f, 1.2f, t, 77, 18, 6);
        }

        static void Treasure(int3 nest, float t)
        {
            var gold = new Color(1.9f, 1.4f, 0.4f);
            Vector3 c = new Vector3(nest.x + 0.5f, nest.y + 0.4f, nest.z + 0.5f);
            for (int k = 0; k < 9; k++)
                Box(c + new Vector3((k % 3 - 1) * 0.8f, (k / 3) * 0.3f, (k / 3 - 1) * 0.6f), Quaternion.identity, Vector3.one * (0.7f - k * 0.04f), gold, true);
            CubeFx.Aura(c, t, nest.x + nest.z, 8);
        }

        static void Creature(in VolcanoCreature c, float t)
        {
            Quaternion turn = Quaternion.Euler(0f, c.Heading * Mathf.Rad2Deg, 0f);
            Vector3 feet = c.Position;
            Vector3 f = turn * Vector3.forward;
            switch (c.Kind)
            {
                case VolcanoCreatureKind.Salamander:
                {
                    var red = new Color(1.6f, 0.45f, 0.15f);
                    Box(feet + Vector3.up * 0.25f, turn, new Vector3(0.5f, 0.35f, 1.3f), red, true);
                    Box(feet + Vector3.up * 0.3f + f * 0.8f, turn, new Vector3(0.4f, 0.3f, 0.45f), new Color(1.2f, 0.3f, 0.1f), true);
                    Box(feet + Vector3.up * 0.2f - f * 0.9f, turn, new Vector3(0.2f, 0.18f, 0.7f), red, true);
                    break;
                }
                case VolcanoCreatureKind.Beetle:
                {
                    var shell = new Color(0.18f, 0.14f, 0.24f);
                    bool curled = c.CurledUntil > t;
                    Box(feet + Vector3.up * (curled ? 0.35f : 0.45f), turn, curled ? new Vector3(0.9f, 0.7f, 0.9f) : new Vector3(1f, 0.6f, 1.4f), shell);
                    if (!curled) Box(feet + Vector3.up * 0.35f + f * 0.8f, turn, new Vector3(0.5f, 0.35f, 0.35f), new Color(0.3f, 0.25f, 0.35f));
                    break;
                }
                default:
                    for (int k = 0; k < 6; k++)
                    {
                        float a = t * 1.6f + k * 1.0472f;
                        Vector3 at = feet + new Vector3(Mathf.Cos(a) * 0.4f, 0.6f + k * 0.35f, Mathf.Sin(a) * 0.4f);
                        CubeFx.Add(at, 0.42f - k * 0.04f, CubeFx.FlameSteps[Mathf.Min(4, k)], true);
                    }
                    break;
            }
        }

        /// <summary>O abutre-de-cinza: figurante, circula sobre a encosta.</summary>
        static void Vultures(in VolcanoSite site, float t)
        {
            var grey = new Color(0.3f, 0.29f, 0.3f);
            for (int k = 0; k < 3; k++)
            {
                float a = t * 0.08f + k * 2.1f;
                float r = site.BaseRadius * (0.45f + 0.12f * k);
                var at = new Vector3(site.Centre.x + Mathf.Cos(a) * r, site.PeakY + 12f + k * 3f, site.Centre.y + Mathf.Sin(a) * r);
                Quaternion turn = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                Box(at, turn, new Vector3(0.6f, 0.4f, 1f), grey);
                float flap = Mathf.Sin(t * 2f + k) * 15f;
                Box(at + turn * Vector3.right * 1f, turn * Quaternion.Euler(0f, 0f, -flap), new Vector3(1.6f, 0.1f, 0.7f), grey);
                Box(at - turn * Vector3.right * 1f, turn * Quaternion.Euler(0f, 0f, flap), new Vector3(1.6f, 0.1f, 0.7f), grey);
            }
        }
    }
}
