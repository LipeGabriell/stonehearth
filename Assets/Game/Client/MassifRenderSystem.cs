using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// H4-3, provisório até a arte própria (PENDENCIAS-TELA-E-ARTE): o troll em blocos de pedra
    /// cinza (sentado, ou de pé quando avisa ou luta), o elemental de gelo em cubos azuis que
    /// flutuam e giram, e a respiração visível (cubinhos brancos) de quem está com frio. As
    /// criaturas só aparecem quando um aldeão está perto delas.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class MassifRenderSystem : SystemBase
    {
        EntityQuery _creatures, _cold;

        protected override void OnCreate()
        {
            _creatures = GetEntityQuery(ComponentType.ReadOnly<MassifCreature>());
            _cold = GetEntityQuery(ComponentType.ReadOnly<Warmth>(), ComponentType.ReadOnly<VillagerBody>(),
                ComponentType.Exclude<Travelling>(), ComponentType.Exclude<Away>(), ComponentType.Exclude<Captive>());
            RequireForUpdate<WorldTime>();
        }

        protected override void OnUpdate()
        {
            float time = (float)SystemAPI.GetSingleton<WorldTime>().Seconds;
            using var bodies = _cold.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            if (!_creatures.IsEmpty)
            {
                using var all = _creatures.ToComponentDataArray<MassifCreature>(Allocator.Temp);
                foreach (MassifCreature c in all)
                {
                    if (ViewSlice.HidesThingAt(c.Position.y) || !Seen(c.Position, bodies)) continue;
                    if (c.Kind == MassifCreatureKind.Troll) Troll(c, time);
                    else Elemental(c, time);
                }
            }
            // A respiração de quem está com frio: um cubinho branco que sai da cabeça e some.
            using var warmth = _cold.ToComponentDataArray<Warmth>(Allocator.Temp);
            for (int i = 0; i < warmth.Length; i++)
            {
                if (warmth[i].Value >= FrostRules.ChillyBelow || ViewSlice.HidesThingAt(bodies[i].Position.y)) continue;
                float phase = (time * 0.7f + i * 0.37f) % 1f;
                Vector3 head = (Vector3)bodies[i].Position + new Vector3(0.25f + phase * 0.3f, 2.5f + phase * 0.3f, 0.1f);
                CubeFx.Add(head, phase < 0.5f ? 0.09f : 0.06f, new Color(0.95f, 0.97f, 1f), false);
            }
        }

        static bool Seen(float3 at, NativeArray<VillagerBody> people)
        {
            foreach (VillagerBody b in people)
                if (math.distance(b.Position, at) <= MassifCreatureRules.SeenReach) return true;
            return false;
        }

        static void Troll(in MassifCreature c, float time)
        {
            var stone = new Color(0.52f, 0.54f, 0.58f);
            var dark = new Color(0.38f, 0.40f, 0.44f);
            Vector3 feet = c.Position;
            float tall = c.Standing ? 1f : 0.6f;
            float bob = c.Moving ? Mathf.Abs(Mathf.Sin(time * 5f)) * 0.1f : 0f;
            CubeFx.Add(feet + new Vector3(0f, 0.9f * tall + bob, 0f), 1.5f * tall, stone, false);
            CubeFx.Add(feet + new Vector3(0f, 2.0f * tall + bob, 0f), 0.9f, dark, false);
            CubeFx.Add(feet + new Vector3(0.95f, 1.1f * tall + bob, 0f), 0.6f, dark, false);
            CubeFx.Add(feet + new Vector3(-0.95f, 1.1f * tall + bob, 0f), 0.6f, dark, false);
        }

        static void Elemental(in MassifCreature c, float time)
        {
            Vector3 feet = c.Position;
            for (int k = 0; k < 5; k++)
            {
                float a = time * 1.3f + k * 1.2566f;
                float r = 0.45f + (k & 1) * 0.15f;
                Vector3 at = feet + new Vector3(Mathf.Cos(a) * r, 0.8f + k * 0.35f + Mathf.Sin(time * 2f + k) * 0.1f, Mathf.Sin(a) * r);
                CubeFx.Add(at, 0.32f - k * 0.03f, new Color(0.62f, 0.84f, 1f), true);
            }
        }
    }
}
