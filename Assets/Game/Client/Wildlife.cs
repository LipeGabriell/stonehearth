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
                    WildAnimalKind.Rabbit => new Vector3(1f, 1.9f, 1.5f),
                    WildAnimalKind.Deer => new Vector3(1.3f, 3f, 3.6f),
                    WildAnimalKind.WhiteDeer => new Vector3(1f, 2.4f, 1.9f),
                    WildAnimalKind.Wolf => new Vector3(1.4f, 2.4f, 4.4f),
                    WildAnimalKind.Bear => new Vector3(2.4f, 3f, 5f) * (a.Variant == FaunaVariant.Giant || !a.Female ? WildArt.BoarBear : 1f),
                    _ => new Vector3(1.5f, 2.3f, 3.2f),
                };
                var inv = Quaternion.Euler(0f, -a.Heading * Mathf.Rad2Deg, 0f);
                var local = new Ray(inv * (ray.origin - (Vector3)a.Position), inv * ray.direction);
                // O corpo de lobo e de urso fica atrás do ponto deles, o do cervo à frente (WildArt.Look.Back).
                float ahead = a.Kind == WildAnimalKind.Wolf ? -0.75f : a.Kind == WildAnimalKind.Bear ? -0.75f * size.x + 0.4f : a.Kind == WildAnimalKind.Deer ? 0.8f : 0.15f;
                var box = new Bounds(new Vector3(0, size.y * 0.5f, ahead), size);
                if (!box.IntersectRay(local, out float hit) || hit > best) continue;
                best = hit;
                Hovered = e;
            }
            animal = Hovered;
            return animal != Entity.Null;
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
