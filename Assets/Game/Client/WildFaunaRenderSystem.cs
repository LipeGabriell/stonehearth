using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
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

        /// <summary>EXTRA-13: o lobo acalmado que vai ser domado espera sentado diante do Druida.</summary>
        internal static bool Sits(in WildAnimal a) => a.Kind == WildAnimalKind.Wolf && a.Taming && !a.Tamed && !a.Moving && a.CalmUntil > Now()
            && math.distancesq(a.Position.xz, a.CalmAt.xz) < 2.25f;

        /// <summary>Há quanto tempo o Druida acalmou o bicho que vai embora, em segundos na tela em 1x (−1: não está nisso).</summary>
        internal static float CalmedFor(in WildAnimal a)
        {
            const float Seen = 8f;
            if (a.CalmUntil <= 0 || a.Taming || a.Tamed) return -1f;
            double left = a.CalmUntil - Now();
            if (left <= 0) return -1f;
            float since = (float)(ForestRules.CalmSeconds - left) / Hearth.Fighting.CombatClock.Rate(World.DefaultGameObjectInjectionWorld.EntityManager);
            return since < Seen ? since : -1f;
        }

        static float Smooth(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        /// <summary>Quanto ele já deu da meia-volta (0 a 1), e quanto está encolhido: oito segundos depois, anda como sempre.</summary>
        internal static float Calming(float since, out float cower)
        {
            cower = Smooth(since, 0f, 0.47f) * (1f - Smooth(since, 6f, 8f));
            return Smooth(since, ForestRules.CalmTurnAt, ForestRules.CalmLeaveAt);
        }

        /// <summary>O javali-de-musgo acalmado (a pose aprovada, fera-recua): a cabeça baixa, o rabo entre as pernas, a
        /// meia-volta em passinhos e a saída devagar. Os outros fazem a mesma pose no corpo deles (WildArt).</summary>
        static void DrawCalmed(in WildAnimal a, Matrix4x4 root, float t, float since)
        {
            const float V = VoxMesher.VoxelSize, hip = 4f, front = 6f, neck = 7f;
            float turn = Calming(since, out float calm), going = a.Moving ? 1f : 0f, foot = turn * (1f - turn) * 4f;
            Matrix4x4 body = root * Matrix4x4.TRS(new Vector3(0f, 6.5f - 1.1f * calm * (1f - 0.5f * going) + 0.5f * Mathf.Abs(Mathf.Sin(a.Stride)) * going, 0f) * V, Quaternion.Euler(5f * calm, 0f, 0f), Vector3.one);
            const string kind = "animals/bear";
            VoxArt.Draw(kind + "_body", body);
            VoxArt.Draw(kind + "_head", body * Matrix4x4.TRS(new Vector3(0f, neck, front + 2f) * V, Quaternion.Euler(30f * calm - 8f * going * calm, 10f * Mathf.Sin(t * 5f) * calm * (1f - turn) * (1f - going), 0f), Vector3.one));
            VoxArt.Draw(kind + "_tail", body * Matrix4x4.TRS(new Vector3(0f, neck - 1f, -front - 2f) * V, Quaternion.Euler(-34f * calm, 0f, 0f), Vector3.one));
            for (int j = 0; j < 4; j++)
            {
                float f = a.Stride + (j == 1 || j == 2 ? Mathf.PI : 0f), g = t * 9f + (j == 1 || j == 2 ? Mathf.PI : 0f);
                float rise = Mathf.Max(0f, Mathf.Cos(f)) * 1.7f * going + Mathf.Max(0f, Mathf.Sin(g)) * 1.1f * foot * (1f - going);
                VoxArt.Draw(kind + "_leg", root * Matrix4x4.TRS(new Vector3(j % 2 == 1 ? hip : -hip, 6.5f + rise, (j >= 2 ? -front : front) + 2f * Mathf.Sin(f) * going) * V, Quaternion.Euler(-26f * Mathf.Cos(f) * going, 0f, 0f), Vector3.one));
            }
        }

        static double Now()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return 0;
            using var q = world.EntityManager.CreateEntityQuery(typeof(WorldTime));
            return q.IsEmpty ? 0 : q.GetSingleton<WorldTime>().Seconds;
        }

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
                float since = CalmedFor(a);
                if (since >= 0f) { DrawCalmed(a, root, t, since); return; }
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
