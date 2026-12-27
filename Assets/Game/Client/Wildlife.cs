using Hearth.Village;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Client
{
    public static class Wildlife
    {
        public static Entity Hovered { get; private set; }
        public static void ClearHover() => Hovered = Entity.Null;

        /// <summary>A wild wolf or bear nobody in the village has in sight. Tamed wolves and prey always show.</summary>
        public static bool Unseen(EntityManager em, in WildAnimal a) => a.Aboard || // EXTRA-3: o mascote na estrada com o dono
            // A matilha que caça uma presa à vista também se vê: quem percebeu a presa percebe a perseguição.
            (a.Kind == WildAnimalKind.Wolf || a.Kind == WildAnimalKind.Bear) && !a.Tamed && !a.Running && a.State != WildAnimalState.Eat && !Sight.Sees(em, a.Position);

        public static bool Hover(Ray ray, float reach, out Entity animal)
        {
            ClearHover();
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<WildAnimal>());
            using var entities = q.ToEntityArray(Allocator.Temp);
            float best = reach;
            foreach (Entity e in entities)
            {
                WildAnimal a = em.GetComponentData<WildAnimal>(e);
                if (a.Health <= 0 || ViewSlice.HidesThingAt(a.Position.y) || Unseen(em, a)) continue;
                Vector3 size = a.Kind switch
                {
                    WildAnimalKind.Rabbit => new Vector3(0.85f, 1f, 1f),
                    WildAnimalKind.Deer or WildAnimalKind.WhiteDeer => new Vector3(1f, 2.4f, 1.9f),
                    WildAnimalKind.Wolf => new Vector3(1f, 2f, 2.8f),
                    _ => new Vector3(1.5f, 2.3f, 3.2f),
                };
                var inv = Quaternion.Euler(0f, -a.Heading * Mathf.Rad2Deg, 0f);
                var local = new Ray(inv * (ray.origin - (Vector3)a.Position), inv * ray.direction);
                var box = new Bounds(new Vector3(0, size.y * 0.5f, 0.15f), size);
                if (!box.IntersectRay(local, out float hit) || hit > best) continue;
                best = hit;
                Hovered = e;
            }
            animal = Hovered;
            return animal != Entity.Null;
        }

        public static void DrawRabbit(Matrix4x4 root, bool moving, float phase, float graze)
        {
            const float V = VoxMesher.VoxelSize;
            float t = Time.time;
            float air = moving ? Mathf.Abs(Mathf.Sin(phase)) : 0f;
            Matrix4x4 body = root * Matrix4x4.Scale(new Vector3(1f, 0.9f + air * 0.2f, 1.05f - air * 0.1f));
            VoxArt.Draw("animals/rabbit_body", body * Matrix4x4.Translate(new Vector3(0, 0.05f, 0)));
            float nibble = graze > 0f ? Mathf.Sin(t * 14f) * 3f : 0f;
            float ears = Mathf.Sin(t * 2.3f + phase) * 8f + (moving ? -15f * air : 0f);
            Matrix4x4 head = body * Matrix4x4.TRS(new Vector3(0, 3.5f, 2f) * V, Quaternion.Euler(graze * 35f + nibble, Mathf.Sin(t * 0.9f + phase) * 10f, ears * 0.2f), Vector3.one);
            VoxArt.Draw("animals/rabbit_head", head);
        }

        public static void DrawDeer(Matrix4x4 root, bool moving, float phase, float graze)
        {
            const float V = VoxMesher.VoxelSize;
            float t = Time.time;
            float step = moving ? Mathf.Sin(phase) * 28f : 0f;
            float bob = moving ? Mathf.Abs(Mathf.Sin(phase)) * 0.04f : 0f;
            Matrix4x4 deer = root * Matrix4x4.Translate(new Vector3(0, 0.95f + bob, 0));
            VoxArt.Draw("animals/deer_body", deer);
            for (int i = 0; i < 4; i++)
            {
                float side = (i & 1) == 0 ? -2.5f : 1.5f;
                float front = i < 2 ? 4.5f : -5.5f;
                float swing = i == 0 || i == 3 ? step : -step;
                VoxArt.Draw("animals/deer_leg", deer * Matrix4x4.TRS(new Vector3(side, 0.5f, front) * V, Quaternion.Euler(swing, 0, 0), Vector3.one));
            }
            Matrix4x4 neck = deer * Matrix4x4.TRS(new Vector3(0, 4f, 5f) * V, Quaternion.Euler(-10f + graze * 95f, Mathf.Sin(t * 0.6f + phase) * 12f * (1f - graze), 0), Vector3.one);
            VoxArt.Draw("animals/deer_neck", neck);
        }

        /// <summary>As canelas do cervo-branco (arte H4 aprovada) e onde cada uma se prende (voxels do modelo).</summary>
        static readonly (string Path, Vector3 At)[] WhiteDeerLegs =
        {
            ("fauna/whitedeer_leg_fl", new Vector3(-3f, 7f, 9f)), ("fauna/whitedeer_leg_fr", new Vector3(4f, 7f, 9f)),
            ("fauna/whitedeer_leg_bl", new Vector3(-3f, 7f, -8f)), ("fauna/whitedeer_leg_br", new Vector3(4f, 7f, -8f)),
        };

        /// <summary>O cervo-branco C: o passo do cervo (as canelas em diagonal, o corpo subindo um
        /// pouco). O pescoço fica parado: a cabeça grande, com a galhada, entraria no chão ao pastar.</summary>
        public static void DrawWhiteDeer(Matrix4x4 root, bool moving, float phase)
        {
            const float V = VoxMesher.VoxelSize;
            float step = moving ? Mathf.Sin(phase) * 28f : 0f;
            float bob = moving ? Mathf.Abs(Mathf.Sin(phase)) * 0.05f : 0f; // o casco girado não entra no chão
            Matrix4x4 deer = root * Matrix4x4.Translate(new Vector3(0, bob, 0));
            VoxArt.Draw("fauna/whitedeer", deer);
            for (int i = 0; i < 4; i++)
            {
                float swing = i == 0 || i == 3 ? step : -step;
                VoxArt.Draw(WhiteDeerLegs[i].Path, deer * Matrix4x4.TRS(WhiteDeerLegs[i].At * V, Quaternion.Euler(swing, 0, 0), Vector3.one));
            }
        }

    }
}
