using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-7: o dragão errante (o corpo e as asas do Rubro em azul-cinza, DragonArt), visto em voo a até 400 blocos da câmera; a
    /// coluna de fumaça sobre a cratera nos sinais e na erupção (cubos grandes, vista de longe), e na
    /// erupção o jato da cratera e as bocas abertas nas encostas, cada uma com o jato, as brasas em volta e
    /// a fumaça dela; e cubinhos de cinza caindo perto da câmera sob a cinza. O céu (riscos, escurecer) é
    /// de outra frente.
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
                if (d.Set && !d.Gone && Vector3.Distance(eye, d.Position) <= DragonRules.SeenFrom)
                {
                    double now = SystemAPI.GetSingleton<WorldTime>().Seconds;
                    float rate = em.GetComponentData<ColonyClock>(colony).EffectiveCalendarRate;
                    DragonArt.Draw(d, now, rate);
                    if (d.Grounded) { DragonFuryRenderSystem.Crash(d.Position, DragonArt.Thud(DragonArt.Wanderer, now, rate)); CubeFx.Flush(); }
                }
            }
            if (s.Kind == WorldEventKind.Eruption && (s.Phase == WorldEventPhase.Signs || s.Phase == WorldEventPhase.Event) && em.HasComponent<EruptionState>(colony))
            {
                using var q = em.CreateEntityQuery(typeof(WorldMapData));
                if (!q.IsEmpty)
                {
                    VolcanoSite site = q.GetSingleton<WorldMapData>().Map.Volcano;
                    if (site.Has) Erupt(em, colony, site, s.Phase == WorldEventPhase.Event, cam, t);
                }
            }
            if (em.HasComponent<EruptionState>(colony))
            {
                EruptionState e = em.GetComponentData<EruptionState>(colony);
                if (t < e.AshUntil && math.distance(((float3)eye).xz, e.Volcano) <= WorldEventRules.AshRadius) Ash(eye, t);
            }
        }


        /// <summary>
        /// Os sinais (só fumaça) e a erupção. Longe, o que fica além da borda desenhada é trazido para antes
        /// dela na mesma linha de visão e no tamanho que teria lá: a coluna se vê da vila, no rumo certo.
        /// </summary>
        void Erupt(EntityManager em, Entity colony, in VolcanoSite site, bool open, Camera cam, float t)
        {
            Vector3 eye = cam.transform.position;
            var crater = new Vector3(site.Centre.x, site.CraterFloor + 3f, site.Centre.y);
            // A névoa da borda conta do ponto que a câmera olha, no plano: o último ponto da linha de visão ainda limpo.
            float reach = FogRules.DrawnRadius(GameSettings.ViewRadius) * FogRules.ClearShare * 0.92f;
            Vector3 focus = cam.TryGetComponent(out CameraRig rig) ? rig.Focus : eye;
            float k = 1f;
            float Off(float along) => Vector2.Distance(Vector2.Lerp(new Vector2(eye.x, eye.z), new Vector2(crater.x, crater.z), along), new Vector2(focus.x, focus.z));
            while (k > 0.06f && Off(k) > reach) k -= 0.02f;
            System.Func<Vector3, float, (Vector3, float)> place = null;
            if (k < 1f) place = (p, size) => (eye + (p - eye) * k, size * k);
            if (open)
            {
                CubeFx.Plume(crater, t, 911, site.CraterRadius * 1.3f, 150f, 130, 11f, place);
                CubeFx.Fountain(crater, t, 921, 46f, 20f, 90, 2.4f, place);
                if (k >= 1f) FireLights.Add(921, crater + Vector3.up * 5f, FireLights.Seal, 2.4f * FireLights.Flicker(921, t), site.CraterRadius + 14f);
            }
            else CubeFx.Plume(crater, t, 911, site.CraterRadius * 0.8f, 95f, 60, 7f, place);
            if (!open || k < 0.5f || !em.HasBuffer<EruptionVent>(colony)) return;
            DynamicBuffer<EruptionVent> vents = em.GetBuffer<EruptionVent>(colony, true);
            for (int i = 0; i < vents.Length; i++)
            {
                int3 c = vents[i].Cell;
                var mouth = new Vector3(c.x + 0.5f, c.y + 0.2f, c.z + 0.5f);
                int seed = 940 + i * 31;
                CubeFx.Fountain(mouth, t, seed, 17f, 7f, 46, 1.1f, place);
                if (k >= 1f) FireLights.Add(seed, mouth + Vector3.up * 2.5f, FireLights.Seal, 2.2f * FireLights.Flicker(seed, t), 13f);
                CubeFx.Plume(mouth + Vector3.up * 3f, t, seed + 5, 4f, 42f, 26, 3.6f, place);
                // As brasas em volta da boca, num quadrado de blocos.
                for (int e = 0; e < 24; e++)
                {
                    uint h = math.hash(new int2(i * 97 + e, 0x7E47));
                    int2 at = new int2((int)(h % 9u) - 4, (int)((h >> 8) % 9u) - 4);
                    if (math.cmax(math.abs(at)) < 2) continue;
                    int step = ((int)(t * 2f) + (int)(h >> 16)) & 3;
                    Vector3 p = mouth + new Vector3(at.x, -0.1f, at.y);
                    float size = 0.9f - 0.12f * step;
                    if (place != null) (p, size) = place(p, size);
                    CubeFx.Add(p, size, CubeFx.EmberSteps[step], true);
                }
            }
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
