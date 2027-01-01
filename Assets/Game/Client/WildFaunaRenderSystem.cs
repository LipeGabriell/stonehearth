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
            if (_carcasses.IsEmptyIgnoreFilter) return;
            using var fallen = _carcasses.ToComponentDataArray<Carcass>(Allocator.Temp);
            foreach (Carcass c in fallen) if (!ViewSlice.HidesThingAt(c.Position.y)) DrawFallen(c);
        }

        /// <summary>A presa caída, deitada de lado, sem sangue: a mesma do bicho em pé, tombada sobre o chão. O cervo vai um
        /// pouco para trás, para o pescoço esticado não passar do lugar em que os lobos comem.</summary>
        public static void DrawFallen(in Carcass c)
        {
            bool rabbit = c.Kind == WildAnimalKind.Rabbit;
            Matrix4x4 root = Matrix4x4.TRS(c.Position, Quaternion.Euler(0f, c.Heading * Mathf.Rad2Deg, 0f), Vector3.one)
                * Matrix4x4.TRS(rabbit ? new Vector3(0.3f, 0.36f, 0f) : new Vector3(0.95f, 0.4f, -0.3f), Quaternion.Euler(0f, 0f, 90f), Vector3.one);
            if (rabbit) Wildlife.DrawRabbit(root, false, 0f, 0f);
            else Wildlife.DrawDeer(root, false, 0f, 0f);
        }

        /// <summary>EXTRA-13: o lobo do Chamado da alcateia, com a corrida da prévia.</summary>
        public static void DrawSpirit(in SpiritWolf w, float grow, Texture2D palette, MagicRun run)
        {
            const float V = 0.1f;
            float t = UnityEngine.Time.time, f = w.Stride, go = w.Moving ? 1f : 0f;
            Matrix4x4 root = Matrix4x4.TRS(w.Position, Quaternion.Euler(0f, w.Heading * Mathf.Rad2Deg, 0f), Vector3.one * 1.12f * grow);
            Matrix4x4 body = root * Matrix4x4.TRS(new Vector3(0f, 6.5f + go * 0.65f * Mathf.Abs(Mathf.Sin(f)), 0f) * V, Quaternion.identity, Vector3.one);
            VoxArt.Draw("animals/wolf_body", body, palette);
            VoxArt.Draw("animals/wolf_head", body * Matrix4x4.TRS(new Vector3(0f, 5f, 7f) * V, Quaternion.Euler(6f + (w.Prey != Entity.Null && !w.Moving ? 11f * Mathf.Sin(t * 9f) : 4f * go * Mathf.Sin(f * 2f)), 4f * Mathf.Sin(t * 4f), 0f), Vector3.one), palette);
            VoxArt.Draw("animals/wolf_tail", body * Matrix4x4.TRS(new Vector3(0f, 4f, -7f) * V, Quaternion.Euler(0f, 22f * Mathf.Sin(8f * t), 0f), Vector3.one), palette);
            for (int j = 0; j < 4; j++)
            {
                float a = f + (j is 1 or 2 ? Mathf.PI : 0f);
                VoxArt.Draw("animals/wolf_leg", root * Matrix4x4.TRS(new Vector3(j % 2 == 1 ? 2f : -2f, 6.5f + Mathf.Max(0f, Mathf.Sin(a)) * 1.7f * go, (j >= 2 ? -5f : 5f) + 2f * Mathf.Sin(a) * go) * V, Quaternion.Euler(go * 28f * Mathf.Cos(a), 0f, 0f), Vector3.one), palette);
            }
            if (grow > 0.54f) run.Eyes(run.ToLocal(body.MultiplyPoint3x4(new Vector3(-3f, 8f, 14f) * V)), run.ToLocal(body.MultiplyPoint3x4(new Vector3(3f, 8f, 14f) * V)));
        }

        /// <summary>EXTRA-13: o lobo acalmado que vai ser domado espera sentado diante do Druida.</summary>
        static bool Sits(in WildAnimal a) => a.Kind == WildAnimalKind.Wolf && a.Taming && !a.Tamed && !a.Moving && a.CalmUntil > Now()
            && math.distancesq(a.Position.xz, a.CalmAt.xz) < 2.25f;

        /// <summary>Há quanto tempo o Druida acalmou o bicho que vai embora, em segundos na tela em 1x (−1: não está nisso).</summary>
        static float CalmedFor(in WildAnimal a)
        {
            const float Seen = 8f;
            if (a.CalmUntil <= 0 || a.Taming || a.Tamed) return -1f;
            double left = a.CalmUntil - Now();
            if (left <= 0) return -1f;
            float since = (float)(ForestRules.CalmSeconds - left) / Hearth.Fighting.CombatClock.Rate(World.DefaultGameObjectInjectionWorld.EntityManager);
            return since < Seen ? since : -1f;
        }

        static float Smooth(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        /// <summary>O bicho acalmado (a pose aprovada, fera-recua): a cabeça baixa, o rabo entre as pernas, a
        /// meia-volta em passinhos e a saída devagar; oito segundos depois, anda como sempre.</summary>
        static void DrawCalmed(in WildAnimal a, Matrix4x4 root, float t, float since, bool bear)
        {
            const float V = VoxMesher.VoxelSize;
            float calm = Smooth(since, 0f, 0.47f) * (1f - Smooth(since, 6f, 8f)), turn = Smooth(since, ForestRules.CalmTurnAt, ForestRules.CalmLeaveAt);
            float going = a.Moving ? 1f : 0f, foot = turn * (1f - turn) * 4f;
            float hip = bear ? 4f : 2f, front = bear ? 6f : 5f, neck = bear ? 7f : 5f;
            Matrix4x4 body = root * Matrix4x4.TRS(new Vector3(0f, 6.5f - 1.1f * calm * (1f - 0.5f * going) + 0.5f * Mathf.Abs(Mathf.Sin(a.Stride)) * going, 0f) * V, Quaternion.Euler(5f * calm, 0f, 0f), Vector3.one);
            string kind = bear ? "animals/bear" : "animals/wolf";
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

        /// <summary>Sentado (a pose aprovada): o corpo desce e inclina, as patas de trás dobram, a cabeça ergue e o rabo abana.</summary>
        static void DrawSitting(Matrix4x4 root, float t)
        {
            const float V = VoxMesher.VoxelSize;
            Matrix4x4 body = root * Matrix4x4.TRS(new Vector3(0f, 6.5f - 2.65f, 0f) * V, Quaternion.Euler(-24f, 0f, 0f), Vector3.one);
            VoxArt.Draw("animals/wolf_body", body);
            VoxArt.Draw("animals/wolf_head", body * Matrix4x4.TRS(new Vector3(0f, 5f, 7f) * V, Quaternion.Euler(26f, 4f * Mathf.Sin(t * 4f), 0f), Vector3.one));
            VoxArt.Draw("animals/wolf_tail", body * Matrix4x4.TRS(new Vector3(0f, 4f, -7f) * V, Quaternion.Euler(-32f, 22f * Mathf.Sin(8f * t), 0f), Vector3.one));
            for (int j = 0; j < 4; j++)
            {
                bool back = j >= 2;
                VoxArt.Draw("animals/wolf_leg", root * Matrix4x4.TRS(new Vector3(j % 2 == 1 ? 2f : -2f, back ? 1.8f : 6.5f, back ? -5f : 5f) * V, Quaternion.Euler(back ? -65f : 0f, 0f, 0f), Vector3.one));
            }
        }

        /// <summary>Um bicho com o corpo dele; <paramref name="size"/> aumenta (os lutadores de ficha que usam o modelo).</summary>
        public static void Draw(in WildAnimal a, float time, float size = 1f)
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
                if (Sits(a)) { DrawSitting(root, t); return; }
                float since = CalmedFor(a);
                if (since >= 0f) { DrawCalmed(a, root, t, since, bear); return; }
                var body = root * Matrix4x4.Translate(Vector3.up * (lift * V));
                VoxArt.Draw(bear ? "animals/bear_body" : "animals/wolf_body", body);
                for (int i = 0; i < 4; i++)
                {
                    float swing = (i == 0 || i == 3 ? step : -step) * (bear ? 18f : 30f);
                    Vector3 joint = new Vector3(i % 2 == 0 ? hip : -hip, 6.5f, i < 2 ? front : -front);
                    VoxArt.Draw(bear ? "animals/bear_leg" : "animals/wolf_leg",
                        root * Matrix4x4.TRS(joint * V, Quaternion.Euler(swing, 0, 0), Vector3.one));
                }
                // Comendo, a cabeça desce até o chão e puxa.
                float sniff = a.State == WildAnimalState.Eat && !a.Moving ? 30f + 7f * Mathf.Sin(t * 6f) : a.State == WildAnimalState.Hunt ? 9f : a.Moving ? 3f * step : 12f * graze;
                VoxArt.Draw(bear ? "animals/bear_head" : "animals/wolf_head", body * Matrix4x4.TRS(
                    new Vector3(0, neck, front + 2) * V, Quaternion.Euler(sniff, a.Moving ? 0 : 11f * Mathf.Sin(t), 0), Vector3.one));
                VoxArt.Draw(bear ? "animals/bear_tail" : "animals/wolf_tail", body * Matrix4x4.TRS(
                    new Vector3(0, neck - 1, -front - 2) * V, Quaternion.Euler(0, 14f * Mathf.Sin(t * 2f), 0), Vector3.one));
            }
        }
    }
}
