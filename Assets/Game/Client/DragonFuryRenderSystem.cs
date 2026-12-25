using Hearth.Village;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-6, Fúria Vulcânica, PROVISÓRIO (PENDENCIAS-TELA-E-ARTE): tudo em cubinhos, lendo o estado
    /// do jogo, sem mexer no modelo do dragão. Fogo saindo pelas frestas das escamas enquanto a fase
    /// dura; a preparação de cada especial marcada no chão e no corpo (o rugido: fumaça na boca e o
    /// alcance em cubos; o mergulho: a linha em brasa; o magma: as áreas que piscam mais rápido
    /// quanto mais perto de cair; o sopro: a faixa ou o cone e as faíscas na boca, "inspirando"; as
    /// asas: a poeira em volta); o rastro de fogo do mergulho aceso.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class DragonFuryRenderSystem : SystemBase
    {
        /// <summary>A marcação só é desenhada a até tanto da câmera.</summary>
        const float DrawReach = 220f;
        /// <summary>No máximo tantas células de rastro com chama (as outras ficam só em brasa).</summary>
        const int TrailFlames = 48;

        static readonly Color Warn = new Color(2.4f, 0.55f, 0.12f), WarnDim = new Color(1.3f, 0.25f, 0.08f);
        static readonly Color Dust = new Color(0.62f, 0.55f, 0.47f);

        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            Draw();
            CubeFx.Flush();
        }

        void Draw()
        {
            EntityManager em = EntityManager;
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            if (!em.HasComponent<DragonData>(colony) || !em.HasComponent<WorldTime>(colony)) return;
            Camera cam = Camera.main;
            float3 eye = cam != null ? (float3)cam.transform.position : float3.zero;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            float t = (float)now;
            DragonData d = em.GetComponentData<DragonData>(colony);

            if (em.HasBuffer<DragonFireTrail>(colony))
            {
                DynamicBuffer<DragonFireTrail> trail = em.GetBuffer<DragonFireTrail>(colony);
                int flames = 0;
                for (int i = 0; i < trail.Length; i++)
                {
                    int3 c = trail[i].Cell;
                    if (math.distance((float3)c, eye) > DrawReach) continue;
                    var foot = new Vector3(c.x + 0.5f, c.y, c.z + 0.5f);
                    if (flames < TrailFlames && (c.x + c.z) % 2 == 0) { CubeFx.Fire(foot, 0.6f, t, c.x * 31 + c.z * 7, 10, 4); flames++; }
                    else CubeFx.Add(foot + Vector3.up * 0.06f, 0.5f, CubeFx.EmberSteps[(c.x + c.z) & 3], true);
                }
            }
            if (!d.Alive) return;
            bool near = math.distance(d.Position, eye) <= DrawReach || cam == null;
            if (d.Fury && near) ScaleFire(d, t);

            DragonFuryState f = em.HasComponent<DragonFuryState>(colony) ? em.GetComponentData<DragonFuryState>(colony) : default;
            if (f.Special == DragonSpecial.None || math.distance(f.At, eye) > DrawReach) return;
            float p = f.Progress(now);
            // Pisca mais rápido perto do fim do aviso (quadrado: liga e desliga, sem esmaecer).
            bool on = Mathf.FloorToInt(t * (2f + 8f * p)) % 2 == 0;
            Color mark = on ? Warn : WarnDim;
            Vector3 head = Head(d);
            switch (f.Special)
            {
                case DragonSpecial.Roar:
                    Ring(f.At, f.Radius, mark, 40, Ground(f.At, d));
                    CubeFx.Smoke(head, t * 2f, 91, 1f, 10);
                    break;
                case DragonSpecial.Dive:
                    Strip(f.At, f.Dir, f.Length, f.Radius * 2f, mark);
                    break;
                case DragonSpecial.Magma:
                    if (em.HasBuffer<DragonMagmaMark>(colony))
                        foreach (DragonMagmaMark m in em.GetBuffer<DragonMagmaMark>(colony))
                        {
                            Ring(m.Centre, m.Radius, mark, 16, m.Centre.y);
                            CubeFx.Add((Vector3)(m.Centre + new float3(0f, 0.08f, 0f)), 0.5f + 0.6f * p, mark, true);
                        }
                    CubeFx.Sparks(head, t, 57, 10);
                    break;
                case DragonSpecial.Breath:
                    if (f.Air) Strip(f.At, f.Dir, f.Length, f.Radius * 2f, mark);
                    else Cone(f.At, f.Dir, f.Length, mark);
                    CubeFx.Sparks(head, t, 23, 12); // "inspirando"
                    break;
                case DragonSpecial.WingBeat:
                    for (int k = 0; k < 6; k++)
                    {
                        float a = k * 1.047f + t;
                        Vector3 at = (Vector3)f.At + new Vector3(Mathf.Cos(a) * f.Radius * p, 0.2f, Mathf.Sin(a) * f.Radius * p);
                        CubeFx.Smoke(at, t * 3f, 300 + k, 0.8f, 4);
                    }
                    Ring(f.At, f.Radius, mark, 32, Ground(f.At, d));
                    break;
            }
        }

        /// <summary>O chão sob o dragão (no ar, 8 abaixo dele).</summary>
        static float Ground(float3 at, in DragonData d) => d.InAir ? d.Target.y : at.y;

        static Vector3 Head(in DragonData d)
        {
            Quaternion turn = Quaternion.Euler(0f, d.Heading * Mathf.Rad2Deg, 0f);
            return (Vector3)d.Position + Vector3.up * 3.5f + turn * Vector3.forward * 6.5f;
        }

        /// <summary>O fogo pelas frestas: brasas no dorso e nos flancos, ao longo do corpo.</summary>
        static void ScaleFire(in DragonData d, float t)
        {
            Quaternion turn = Quaternion.Euler(0f, d.Heading * Mathf.Rad2Deg, 0f);
            Vector3 c = (Vector3)d.Position + Vector3.up * 2.4f;
            Vector3 f = turn * Vector3.forward, r = turn * Vector3.right;
            for (int k = 0; k < 7; k++)
            {
                float u = -4f + k * 1.4f;
                Vector3 back = c + f * u + Vector3.up * 1.1f;
                CubeFx.Fire(back, 0.35f, t, 700 + k, 6, 3);
                Vector3 side = c + f * u + r * ((k & 1) == 0 ? 1.6f : -1.6f);
                CubeFx.Add(side, 0.22f, CubeFx.FlameSteps[(k + Mathf.FloorToInt(t * 6f)) % 5], true);
            }
        }

        static void Ring(float3 centre, float radius, Color color, int cubes, float y)
        {
            for (int k = 0; k < cubes; k++)
            {
                float a = k * (2f * Mathf.PI / cubes);
                CubeFx.Add(new Vector3(centre.x + Mathf.Cos(a) * radius, y + 0.08f, centre.z + Mathf.Sin(a) * radius), 0.3f, color, true);
            }
        }

        static void Strip(float3 centre, float2 along, float length, float width, Color color)
        {
            float2 side = new float2(-along.y, along.x);
            for (float u = -length / 2f; u <= length / 2f; u += 1f)
            for (int s = -1; s <= 1; s += 2)
            {
                float2 p = centre.xz + along * u + side * (s * width / 2f);
                CubeFx.Add(new Vector3(p.x, centre.y + 0.08f, p.y), 0.3f, color, true);
            }
        }

        static void Cone(float3 from, float2 facing, float length, Color color)
        {
            for (float u = 1f; u <= length; u += 1f)
            for (int s = -1; s <= 1; s += 2)
            {
                // A borda do cone do sopro no chão (cos 0,7: uns 45° para cada lado).
                float2 dir = new float2(facing.x * 0.7f - facing.y * 0.714f * s, facing.y * 0.7f + facing.x * 0.714f * s);
                float2 p = from.xz + dir * u;
                CubeFx.Add(new Vector3(p.x, from.y + 0.08f, p.y), 0.3f, color, true);
            }
        }
    }
}
