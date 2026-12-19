using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-2, provisório até a arte própria (PENDENCIAS-TELA-E-ARTE): a marca discreta de quem está
    /// sob o efeito de uma poção, em cubinhos da cor dela que sobem devagar (regra das partículas
    /// quadradas).
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class AlchemyRenderSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<WorldTime>();
            RequireForUpdate<PotionEffect>();
        }

        protected override void OnUpdate()
        {
            float time = (float)SystemAPI.GetSingleton<WorldTime>().Seconds;
            using var q = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<PotionEffect>(), ComponentType.ReadOnly<VillagerBody>(),
                ComponentType.Exclude<Travelling>(), ComponentType.Exclude<Away>(), ComponentType.Exclude<Captive>());
            using var effects = q.ToComponentDataArray<PotionEffect>(Allocator.Temp);
            using var bodies = q.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            using var who = q.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < effects.Length; i++)
            {
                Vector3 feet = bodies[i].Position;
                if (ViewSlice.HidesThingAt(feet.y)) continue;
                Color32 c = Hearth.Voxels.Construction.ItemCatalog.Color(Alchemy.ItemOf(effects[i].Kind));
                Color glow = new Color(c.r / 255f * 1.6f, c.g / 255f * 1.6f, c.b / 255f * 1.6f);
                for (int k = 0; k < 2; k++)
                {
                    uint h = (uint)(who[i].Index * 2654435761u + (uint)k * 40503u);
                    float phase = (time * 0.4f + (h & 1023) / 1023f) % 1f;
                    float size = phase < 0.6f ? 0.08f : 0.05f;
                    Vector3 rise = new Vector3(((h >> 10) & 7) / 10f - 0.35f, 0.6f + phase * 2.2f, ((h >> 13) & 7) / 10f - 0.35f);
                    CubeFx.Add(feet + rise, size, glow, true);
                }
            }
        }
    }
}
