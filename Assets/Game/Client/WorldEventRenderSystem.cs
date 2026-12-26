using Hearth.Village;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-7: o dragão errante (o modelo aprovado do Rubro em azul-cinza, arte H4), visto em voo a até 400 blocos da câmera; a
    /// coluna de fumaça em cubinhos sobre a cratera nos sinais e na erupção; e cubinhos de cinza
    /// caindo perto da câmera sob a cinza. O céu (riscos, escurecer) é de outra frente.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class WorldEventRenderSystem : SystemBase
    {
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


        /// <summary>O dragão errante: o mesmo modelo do Rubro (as duas poses, a mesma escala), em azul-cinza.</summary>
        static void Wanderer(in WandererData d, float t) =>
            VolcanoRenderSystem.DrawDragon("fauna/wanderer_", d.Position, d.Heading, d.InAir, d.Raiding, t, 79);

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
