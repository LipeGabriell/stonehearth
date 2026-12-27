using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-6, com a arte aprovada do adendo H4 (Tools/voxart/h4.py, specs/ARTE-controle.md): o dragão
    /// Rubro (o corpo, as asas V4 e as animações em DragonArt); visto em voo de qualquer lugar a até 400 blocos
    /// da câmera (a exceção à regra de vista), no chão só com um aldeão perto. A salamandra (A, B ou C),
    /// o escaravelho C, o elemental B3 (o fogo dele em partículas) e o abutre B circulando sobre a
    /// encosta; o jato da fumarola (e o aviso um instante antes); o tesouro no ninho.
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
                double now = SystemAPI.GetSingleton<WorldTime>().Seconds;
                float rate = Rate(colony);
                bool seen = d.Alive && (d.InAir ? (cam == null || Vector3.Distance(eye, DragonArt.Seen(d, now, rate)) <= DragonRules.SeenFrom) : Near(d.Position, bodies, 40f));
                if (seen) DragonArt.Draw(d, EntityManager.HasComponent<DragonFuryState>(colony) ? EntityManager.GetComponentData<DragonFuryState>(colony) : default, now, rate);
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

        /// <summary>Quantos segundos do relógio passam num segundo de tela em 1×.</summary>
        float Rate(Entity colony) => EntityManager.HasComponent<ColonyClock>(colony) ? EntityManager.GetComponentData<ColonyClock>(colony).EffectiveCalendarRate : 1f;

        static bool Near(float3 at, NativeArray<VillagerBody> people, float reach)
        {
            foreach (VillagerBody b in people) if (math.distance(b.Position, at) <= reach) return true;
            return false;
        }

        const float V = VoxMesher.VoxelSize;
        static void Box(Vector3 at, Quaternion turn, Vector3 size, Color color, bool glow = false) =>
            CubeFx.Add(Matrix4x4.TRS(at, turn, size), color, glow);

        static void Treasure(int3 nest, float t)
        {
            var gold = new Color(1.9f, 1.4f, 0.4f);
            Vector3 c = new Vector3(nest.x + 0.5f, nest.y + 0.4f, nest.z + 0.5f);
            for (int k = 0; k < 9; k++)
                Box(c + new Vector3((k % 3 - 1) * 0.8f, (k / 3) * 0.3f, (k / 3 - 1) * 0.6f), Quaternion.identity, Vector3.one * (0.7f - k * 0.04f), gold, true);
            CubeFx.Aura(c, t, nest.x + nest.z, 8);
        }

        /// <summary>As partes do elemental B3 e onde cada uma se prende (o pivô, em voxels do modelo).</summary>
        static readonly (string Path, Vector3 At)[] ElementalParts =
        {
            ("fauna/elemental", Vector3.zero), ("fauna/elemental_head", new Vector3(0f, 29f, 2f)),
            ("fauna/elemental_shoulder_r", new Vector3(8f, 22f, 2f)), ("fauna/elemental_shoulder_l", new Vector3(-8f, 22f, 2f)),
            ("fauna/elemental_fist_r", new Vector3(20f, 14f, 5f)), ("fauna/elemental_fist_l", new Vector3(-20f, 14f, 5f)),
        };

        /// <summary>Quanto o punho do elemental avança no golpe (voxels do modelo).</summary>
        public const float ElementalPunch = 6f;

        /// <summary>Onde o fogo do elemental sai (voxels do modelo): a base, os ombros e a cabeça.</summary>
        static readonly Vector3[] ElementalFlames = { new Vector3(0f, 1f, 1f), new Vector3(14f, 33f, 0f), new Vector3(-14f, 33f, 0f), new Vector3(0f, 38f, 2f) };

        public static void Creature(in VolcanoCreature c, float t)
        {
            Quaternion turn = Quaternion.Euler(0f, c.Heading * Mathf.Rad2Deg, 0f);
            Vector3 feet = c.Position;
            switch (c.Kind)
            {
                case VolcanoCreatureKind.Salamander:
                {
                    // A, B ou C, a mesma para cada salamandra (pela casa dela).
                    uint h = math.hash(math.asuint(c.Home));
                    VoxArt.Draw("fauna/salamander_" + (char)('a' + (int)(h % 3u)), Matrix4x4.TRS(feet, turn, Vector3.one));
                    break;
                }
                case VolcanoCreatureKind.Beetle:
                {
                    // Enrolado: menor, como antes.
                    bool curled = c.CurledUntil > t;
                    VoxArt.Draw("fauna/beetle", Matrix4x4.TRS(feet, turn, Vector3.one * (curled ? 0.8f : 1f)));
                    break;
                }
                default:
                {
                    Matrix4x4 root = Matrix4x4.TRS(feet, turn, Vector3.one);
                    // O golpe: no meio segundo depois de cada pancada (a cada 1,5 s, VolcanoLife) o punho
                    // direito vai à frente e volta.
                    float since = (float)(t - (c.NextBlow - 1.5));
                    float punch = since >= 0f && since < 0.5f ? Mathf.Sin(since / 0.5f * Mathf.PI) * ElementalPunch : 0f;
                    foreach (var (path, at) in ElementalParts)
                        VoxArt.Draw(path, root * Matrix4x4.Translate((path == "fauna/elemental_fist_r" ? at + Vector3.forward * punch : at) * V));
                    // O fogo dele: as chamas de antes subindo em volta do corpo, e as labaredas da base, dos ombros e da cabeça.
                    for (int k = 0; k < 6; k++)
                    {
                        float a = t * 1.6f + k * 1.0472f;
                        Vector3 at = feet + new Vector3(Mathf.Cos(a) * 1.6f, 0.6f + k * 0.6f, Mathf.Sin(a) * 1.6f);
                        CubeFx.Add(at, 0.42f - k * 0.04f, CubeFx.FlameSteps[Mathf.Min(4, k)], true);
                    }
                    for (int k = 0; k < ElementalFlames.Length; k++)
                        CubeFx.Fire(root.MultiplyPoint3x4(ElementalFlames[k] * V), k == 0 ? 0.9f : 0.6f, t, 31 + k * 17, 12, 4);
                    int id = (int)math.hash(math.asuint(c.Home));
                    FireLights.Add(id, feet + Vector3.up * 4.4f, FireLights.Blaze, 1.4f * FireLights.Flicker(id, t), 7f);
                    break;
                }
            }
        }

        /// <summary>O abutre B, as asas abertas em `flap` graus (presas no ombro).</summary>
        public static void DrawVulture(Matrix4x4 root, float flap)
        {
            VoxArt.Draw("fauna/vulture", root);
            VoxArt.Draw("fauna/vulture_wing_r", root * Matrix4x4.TRS(new Vector3(5f, 15f, -3f) * V, Quaternion.Euler(0f, 0f, -flap), Vector3.one));
            VoxArt.Draw("fauna/vulture_wing_l", root * Matrix4x4.TRS(new Vector3(-5f, 15f, -3f) * V, Quaternion.Euler(0f, 0f, flap), Vector3.one));
        }

        /// <summary>O abutre-de-cinza: figurante, circula sobre a encosta.</summary>
        static void Vultures(in VolcanoSite site, float t)
        {
            for (int k = 0; k < 3; k++)
            {
                float a = t * 0.08f + k * 2.1f;
                float r = site.BaseRadius * (0.45f + 0.12f * k);
                var at = new Vector3(site.Centre.x + Mathf.Cos(a) * r, site.PeakY + 12f + k * 3f, site.Centre.y + Mathf.Sin(a) * r);
                Quaternion turn = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                DrawVulture(Matrix4x4.TRS(at, turn, Vector3.one), Mathf.Sin(t * 2f + k) * 15f);
            }
        }
    }
}
