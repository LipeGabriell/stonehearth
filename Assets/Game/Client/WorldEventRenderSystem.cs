using Hearth.Village;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-7, provisório até a arte própria (PENDENCIAS-TELA-E-ARTE): o dragão errante em cubos (o
    /// mesmo feitio do dragão do vulcão, em azul-cinza), visto em voo a até 400 blocos da câmera; a
    /// coluna de fumaça em cubinhos sobre a cratera nos sinais e na erupção; e cubinhos de cinza
    /// caindo perto da câmera sob a cinza. O céu (riscos, escurecer) é de outra frente.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class WorldEventRenderSystem : SystemBase
    {
        static readonly Color Scale = new Color(0.32f, 0.38f, 0.5f), ScaleDark = new Color(0.2f, 0.24f, 0.34f), Belly = new Color(0.66f, 0.68f, 0.72f), Wing = new Color(0.28f, 0.32f, 0.44f);
        static readonly Color AshGrey = new Color(0.55f, 0.53f, 0.5f);

        protected override void OnCreate() => RequireForUpdate<WorldTime>();

        protected override void OnUpdate()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            EntityManager em = EntityManager;
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            if (!em.HasComponent<WorldEventState>(colony)) return;
            WorldEventState s = em.GetComponentData<WorldEventState>(colony);
            float t = (float)SystemAPI.GetSingleton<WorldTime>().Seconds;
            Vector3 eye = cam.transform.position;
            if (s.Kind == WorldEventKind.WanderingDragon && s.Phase == WorldEventPhase.Event && em.HasComponent<WandererData>(colony))
            {
                WandererData d = em.GetComponentData<WandererData>(colony);
                if (d.Set && !d.Gone && Vector3.Distance(eye, d.Position) <= DragonRules.SeenFrom) Wanderer(d, t);
            }
            if (s.Kind == WorldEventKind.Eruption && (s.Phase == WorldEventPhase.Signs || s.Phase == WorldEventPhase.Event) && em.HasComponent<EruptionState>(colony))
            {
                using var q = em.CreateEntityQuery(typeof(WorldMapData));
                if (!q.IsEmpty)
                {
                    VolcanoSite site = q.GetSingleton<WorldMapData>().Map.Volcano;
                    // A coluna de fumaça escura, vista de longe.
                    if (site.Has)
                        for (int k = 0; k < 6; k++)
                            CubeFx.Smoke(new Vector3(site.Centre.x, site.PeakY + 4 + k * 10, site.Centre.y), t * 0.6f + k, 911 + k, 2.5f, 10);
                }
            }
            if (em.HasComponent<EruptionState>(colony))
            {
                EruptionState e = em.GetComponentData<EruptionState>(colony);
                if (t < e.AshUntil && math.distance(((float3)eye).xz, e.Volcano) <= WorldEventRules.AshRadius) Ash(eye, t);
            }
        }

        static void Box(Vector3 at, Quaternion turn, Vector3 size, Color color) => CubeFx.Add(Matrix4x4.TRS(at, turn, size), color, false);

        static void Wanderer(in WandererData d, float t)
        {
            Quaternion turn = Quaternion.Euler(0f, d.Heading * Mathf.Rad2Deg, 0f);
            Vector3 c = d.Position + new float3(0f, 2f, 0f);
            Vector3 f = turn * Vector3.forward, r = turn * Vector3.right;
            float flap = d.InAir ? Mathf.Sin(t * 3f) * 25f : 0f;
            Box(c, turn, new Vector3(3f, 2.2f, 7f), Scale);
            Box(c + Vector3.down * 0.9f, turn, new Vector3(2.4f, 0.6f, 6f), Belly);
            Box(c + f * 4.2f + Vector3.up * 1.2f, turn, new Vector3(1.4f, 1.4f, 2.6f), Scale);
            Box(c + f * 6f + Vector3.up * 1.8f, turn, new Vector3(1.8f, 1.4f, 2f), ScaleDark);
            for (int k = 1; k <= 4; k++) Box(c - f * (3.2f + k * 1.4f) + Vector3.down * (k * 0.2f), turn, new Vector3(1.4f - k * 0.25f, 1.2f - k * 0.2f, 1.6f), Scale);
            Box(c + r * 4f + Vector3.up * 1f, turn * Quaternion.Euler(0f, 0f, -flap), new Vector3(6f, 0.3f, 4f), Wing);
            Box(c - r * 4f + Vector3.up * 1f, turn * Quaternion.Euler(0f, 0f, flap), new Vector3(6f, 0.3f, 4f), Wing);
            if (d.Raiding) CubeFx.Fire(c + f * 7.5f + Vector3.down * 1.5f, 1.2f, t, 79, 18, 6);
        }

        /// <summary>Cubinhos de cinza caindo devagar em volta da câmera.</summary>
        static void Ash(Vector3 eye, float t)
        {
            for (int k = 0; k < 40; k++)
            {
                uint h = math.hash(new uint2((uint)k, 0xA5A5u));
                float x = (h & 0xFF) / 255f * 60f - 30f, z = ((h >> 8) & 0xFF) / 255f * 60f - 30f;
                float fall = (t * 0.8f + ((h >> 16) & 0xFF) / 255f * 30f) % 30f;
                CubeFx.Add(new Vector3(eye.x + x, eye.y + 10f - fall, eye.z + z), 0.12f, AshGrey, false);
            }
        }
    }
}
