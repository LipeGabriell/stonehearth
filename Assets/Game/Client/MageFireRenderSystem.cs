using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// O fogo que é de gente: o muro de chamas do Mago (sete blocos que ardem 30 s; provisório em cubinhos até
    /// a arte da EXTRA-13), com luz de magia, e a luz da vela que um aldeão leva na caverna.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class MageFireRenderSystem : SystemBase
    {
        const float DrawReach = 160f;
        EntityQuery _candles;

        protected override void OnCreate()
        {
            _candles = GetEntityQuery(ComponentType.ReadOnly<Candle>(), ComponentType.ReadOnly<VillagerBody>());
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            WorldTime clock = SystemAPI.GetSingleton<WorldTime>();
            float t = (float)clock.Seconds;
            Entity colony = Colony.Ensure(EntityManager);
            if (EntityManager.HasBuffer<FireWallCell>(colony))
            {
                DynamicBuffer<FireWallCell> wall = EntityManager.GetBuffer<FireWallCell>(colony, true);
                for (int i = 0; i < wall.Length; i++)
                {
                    FireWallCell c = wall[i];
                    var foot = new Vector3(c.Cell.x + 0.5f, c.Cell.y, c.Cell.z + 0.5f);
                    if (c.Until <= clock.Seconds || (foot - eye).sqrMagnitude > DrawReach * DrawReach || ViewSlice.HidesThingAt(c.Cell.y)) continue;
                    // No último segundo e meio ele baixa.
                    float left = Mathf.Clamp01((float)(c.Until - clock.Seconds) / 1.5f);
                    CubeFx.Fire(foot, 1.5f * Mathf.Max(0.3f, left), t, c.Cell.x * 31 + c.Cell.z * 7, 16, 5);
                    FireLights.Patch(5, foot + Vector3.up * 1.4f, FireLights.Blaze, 1.2f * left, 7f, magic: true);
                }
            }
            if (!_candles.IsEmpty)
            {
                using NativeArray<Candle> candles = _candles.ToComponentDataArray<Candle>(Allocator.Temp);
                using NativeArray<VillagerBody> bodies = _candles.ToComponentDataArray<VillagerBody>(Allocator.Temp);
                using NativeArray<Entity> who = _candles.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < candles.Length; i++)
                    if (candles[i].Lit)
                        FireLights.Add(who[i].Index * 31 + 11, (Vector3)bodies[i].Position + Vector3.up * 2.2f, FireLights.Phoenix,
                            0.9f * FireLights.Flicker(who[i].Index, t), CaveRules.CandleRadius + 0.5f, always: true);
            }
            CubeFx.Flush();
        }
    }
}
