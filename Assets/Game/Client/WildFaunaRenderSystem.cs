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
        EntityQuery _animals, _carcasses;
        protected override void OnCreate()
        {
            _animals = GetEntityQuery(ComponentType.ReadOnly<WildAnimal>());
            _carcasses = GetEntityQuery(ComponentType.ReadOnly<Carcass>());
            RequireForUpdate(_animals);
        }

        /// <summary>Além daqui a cria e a inclinação no terreno não se notam.</summary>
        const float NearReach = 110f;

        protected override void OnUpdate()
        {
            if (!VoxArt.Ready) return;
            using var entities = _animals.ToEntityArray(Allocator.Temp);
            WorldTime world = SystemAPI.GetSingleton<WorldTime>();
            float time = (float)world.Seconds, rate = 1f;
            foreach (var clock in SystemAPI.Query<RefRO<Hearth.Voxels.Construction.ColonyClock>>()) rate = clock.ValueRO.EffectiveCalendarRate;
            double t = world.Seconds / rate;
            Season season = world.Season;
            Camera cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
            VoxelReader reader = VoxelReader.Create(EntityManager);
            foreach (Entity e in entities)
            {
                var a = EntityManager.GetComponentData<WildAnimal>(e);
                if (a.Health <= 0f || ViewSlice.HidesThingAt(a.Position.y) || Wildlife.Unseen(EntityManager, a)) continue;
                Highlight.Capturing = Wildlife.Hovered == e;
                if (Whole(a.Kind)) WildArt.Draw(e, a, season, t, ref reader, cam == null || (eye - (Vector3)a.Position).sqrMagnitude < NearReach * NearReach);
                else Draw(a, time);
                Highlight.Capturing = false;
            }
            WildArt.Forget(t);
            if (_carcasses.IsEmptyIgnoreFilter) return;
            using var fallen = _carcasses.ToEntityArray(Allocator.Temp);
            foreach (Entity e in fallen)
            {
                var c = EntityManager.GetComponentData<Carcass>(e);
                if (!ViewSlice.HidesThingAt(c.Position.y)) WildArt.DrawFallen(c, season, e.Index * 4 + 3);
            }
        }

        /// <summary>Os de corpo inteiro (lote G). O cervo-branco tem o modelo dele, e o javali-de-musgo segue provisório.</summary>
        static bool Whole(WildAnimalKind kind) => kind != WildAnimalKind.WhiteDeer && kind != WildAnimalKind.MossBoar;

        /// <summary>A presa caída (as provas e a bancada; no jogo, pelo sistema).</summary>
        public static void DrawFallen(in Carcass c) => WildArt.DrawFallen(c, Season.Summer, -1);

        /// <summary>
        /// Um bicho sem memória do quadro anterior, com o passo pelo Stride: os lutadores de ficha que usam o modelo
        /// (<paramref name="size"/> aumenta) e as provas.
        /// </summary>
        public static void Draw(in WildAnimal a, float time, float size = 1f)
        {
            float t = time + a.Stride;
            float step = a.Moving ? Mathf.Sin(a.Stride) : 0f;
            if (Whole(a.Kind))
            {
                WildArt.Look look = WildArt.Standing(a, Season.Summer);
                look.Scale *= size;
                var at = Matrix4x4.TRS(a.Position, Quaternion.Euler(0f, a.Heading * Mathf.Rad2Deg, 0f), Vector3.one);
                float move = a.Moving ? 1f : 0f, cycle = Mathf.Repeat(a.Stride / (2f * Mathf.PI), 1f);
                int who = -2 - (int)(Unity.Mathematics.math.hash(a.Position) & 0xFFFFF);
                if (look.Kind == WildArt.Rabbit) WildArt.Draw(look, new HopPose { Time = t, Move = move, Cycle = cycle }, at, who);
                else WildArt.Draw(look, new BeastPose { Time = t, Move = move, Cycle = cycle, Run = a.State is WildAnimalState.Hunt or WildAnimalState.Flee ? 1f : 0f, Feed = a.State == WildAnimalState.Eat && !a.Moving ? 1f : 0f }, at, who);
                return;
            }
            // H4-5 (provisório até a arte própria): o javali-de-musgo é o urso de antes, menor.
            float scale = a.Kind == WildAnimalKind.MossBoar ? 0.7f : 1f;
            var root = Matrix4x4.TRS(a.Position, Quaternion.Euler(0f, a.Heading * Mathf.Rad2Deg, 0f), Vector3.one * (scale * size));
            if (a.Kind == WildAnimalKind.WhiteDeer) Wildlife.DrawWhiteDeer(root, a.Moving, a.Stride); // H4-5: o cervo-branco C aprovado
            else
            {
                const float V = VoxMesher.VoxelSize;
                const float hip = 4f, front = 6f, neck = 7f;
                float lift = 6.5f + (a.Moving ? 0.42f * Mathf.Abs(step) : 0.12f * Mathf.Sin(t * 2f));
                var body = root * Matrix4x4.Translate(Vector3.up * (lift * V));
                VoxArt.Draw("animals/bear_body", body);
                for (int i = 0; i < 4; i++)
                {
                    float swing = (i == 0 || i == 3 ? step : -step) * 18f;
                    Vector3 joint = new Vector3(i % 2 == 0 ? hip : -hip, 6.5f, i < 2 ? front : -front);
                    VoxArt.Draw("animals/bear_leg",
                        root * Matrix4x4.TRS(joint * V, Quaternion.Euler(swing, 0, 0), Vector3.one));
                }
                // Comendo, a cabeça desce até o chão e puxa.
                float sniff = a.State == WildAnimalState.Eat && !a.Moving ? 30f + 7f * Mathf.Sin(t * 6f) : a.State == WildAnimalState.Hunt ? 9f : a.Moving ? 3f * step : 12f * (0.3f + 0.27f * Mathf.Sin(t * 1.4f));
                VoxArt.Draw("animals/bear_head", body * Matrix4x4.TRS(
                    new Vector3(0, neck, front + 2) * V, Quaternion.Euler(sniff, a.Moving ? 0 : 11f * Mathf.Sin(t), 0), Vector3.one));
                VoxArt.Draw("animals/bear_tail", body * Matrix4x4.TRS(
                    new Vector3(0, neck - 1, -front - 2) * V, Quaternion.Euler(0, 14f * Mathf.Sin(t * 2f), 0), Vector3.one));
            }
        }
    }
}
