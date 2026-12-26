using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Client
{
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class WildFaunaRenderSystem : SystemBase
    {
        EntityQuery _animals;
        protected override void OnCreate()
        {
            _animals = GetEntityQuery(ComponentType.ReadOnly<WildAnimal>());
            RequireForUpdate(_animals);
        }

        protected override void OnUpdate()
        {
            if (!VoxArt.Ready) return;
            using var entities = _animals.ToEntityArray(Allocator.Temp);
            float time = (float)SystemAPI.GetSingleton<WorldTime>().Seconds;
            foreach (Entity e in entities)
            {
                var a = EntityManager.GetComponentData<WildAnimal>(e);
                if (a.Health <= 0f || ViewSlice.HidesThingAt(a.Position.y) || Wildlife.Unseen(EntityManager, a)) continue;
                Highlight.Capturing = Wildlife.Hovered == e;
                Draw(a, time);
                Highlight.Capturing = false;
            }
        }

        /// <summary>Um bicho com o corpo dele; <paramref name="size"/> aumenta (os lutadores de ficha que usam o modelo).</summary>
        internal static void Draw(in WildAnimal a, float time, float size = 1f)
        {
            float t = time + a.Stride;
            float step = a.Moving ? Mathf.Sin(a.Stride) : 0f;
            bool rabbit = a.Kind == WildAnimalKind.Rabbit;
            Vector3 pos = a.Position;
            if (rabbit) pos.y += 0.24f * Mathf.Abs(step);
            // H4-3, provisório até a arte própria: o urso-gigante é o urso maior (sem o pelo claro ainda);
            // a lebre, a cabra e o lobo-das-neves usam os modelos de coelho, cervo e lobo.
            // H4-5 (provisório até a arte própria): o javali-de-musgo é o urso menor.
            float scale = a.Variant == FaunaVariant.Giant ? 1.6f : a.Kind == WildAnimalKind.MossBoar ? 0.7f : 1f;
            var root = Matrix4x4.TRS(pos, Quaternion.Euler(0f, a.Heading * Mathf.Rad2Deg, 0f), Vector3.one * (scale * size));
            float graze = a.Moving ? 0f : 0.3f + 0.27f * Mathf.Sin(t * 1.4f);
            if (rabbit) Wildlife.DrawRabbit(root, a.Moving, a.Stride, graze);
            else if (a.Kind == WildAnimalKind.WhiteDeer) Wildlife.DrawWhiteDeer(root, a.Moving, a.Stride); // H4-5: o cervo-branco C aprovado
            else if (a.Kind == WildAnimalKind.Deer) Wildlife.DrawDeer(root, a.Moving, a.Stride, graze);
            else
            {
                const float V = VoxMesher.VoxelSize;
                bool bear = a.Kind == WildAnimalKind.Bear || a.Kind == WildAnimalKind.MossBoar;
                float hip = bear ? 4 : 2;
                float front = bear ? 6 : 5;
                float neck = bear ? 7 : 5;
                float lift = 6.5f + (a.Moving ? 0.42f * Mathf.Abs(step) : 0.12f * Mathf.Sin(t * 2f));
                var body = root * Matrix4x4.Translate(Vector3.up * (lift * V));
                VoxArt.Draw(bear ? "animals/bear_body" : "animals/wolf_body", body);
                for (int i = 0; i < 4; i++)
                {
                    float swing = (i == 0 || i == 3 ? step : -step) * (bear ? 18f : 30f);
                    Vector3 joint = new Vector3(i % 2 == 0 ? hip : -hip, 6.5f, i < 2 ? front : -front);
                    VoxArt.Draw(bear ? "animals/bear_leg" : "animals/wolf_leg",
                        root * Matrix4x4.TRS(joint * V, Quaternion.Euler(swing, 0, 0), Vector3.one));
                }
                float sniff = a.State == WildAnimalState.Hunt ? 9f : a.Moving ? 3f * step : 12f * graze;
                VoxArt.Draw(bear ? "animals/bear_head" : "animals/wolf_head", body * Matrix4x4.TRS(
                    new Vector3(0, neck, front + 2) * V, Quaternion.Euler(sniff, a.Moving ? 0 : 11f * Mathf.Sin(t), 0), Vector3.one));
                VoxArt.Draw(bear ? "animals/bear_tail" : "animals/wolf_tail", body * Matrix4x4.TRS(
                    new Vector3(0, neck - 1, -front - 2) * V, Quaternion.Euler(0, 14f * Mathf.Sin(t * 2f), 0), Vector3.one));
            }
        }
    }
}
