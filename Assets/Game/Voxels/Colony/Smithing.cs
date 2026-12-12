using System.Collections.Generic;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>
    /// The smithy, as it is done for real: ore and coal become bars in the smelter (the furnace);
    /// tools, weapons and armour are forged, that is the metal is heated in the forge, shaped on
    /// the anvil and quenched in the forge's water. So a forged recipe is made at an anvil with a
    /// forge near it, the smith going from one to the other.
    /// </summary>
    public static class Smithing
    {
        /// <summary>How near a forge has to be to an anvil (blocks between their anchors, across).</summary>
        public const float ForgeReach = 6f;

        /// <summary>Shares of a forged recipe's time: heating in the forge, shaping on the anvil,
        /// quenching in the forge's water.</summary>
        public const float HeatShare = 0.3f, ShapeShare = 0.55f, QuenchShare = 0.15f;

        /// <summary>The nearest built forge within reach of an anvil (Null: none).</summary>
        public static Entity ForgeNear(EntityManager em, Entity anvil)
        {
            if (anvil == Entity.Null || !em.Exists(anvil) || !em.HasComponent<MechanicalPart>(anvil)) return Entity.Null;
            int3 at = em.GetComponentData<MechanicalPart>(anvil).Anchor;
            using var q = em.CreateEntityQuery(typeof(MechanicalPart));
            using var parts = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestD = ForgeReach * ForgeReach + 0.01f;
            foreach (Entity e in parts)
            {
                MechanicalPart p = em.GetComponentData<MechanicalPart>(e);
                if (p.Kind != PartKind.Forge || !MechanicsSystem.IsBuilt(em, e)) continue;
                if (math.abs(p.Anchor.y - at.y) > 2) continue; // on the same floor
                float d = math.distancesq(p.Anchor.xz, at.xz);
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        /// <summary>Forges a smith is heating or quenching metal in (until when, in real seconds: it
        /// only decides whether the fire is drawn).</summary>
        static readonly Dictionary<Entity, double> s_lit = new Dictionary<Entity, double>();

        /// <summary>A smith works the metal in this forge: its fire burns a moment longer.</summary>
        public static void Light(Entity forge) => s_lit[forge] = UnityEngine.Time.realtimeSinceStartupAsDouble + 0.5;

        /// <summary>Is someone heating or quenching metal in this forge now (for its fire)?</summary>
        public static bool IsLit(Entity forge) =>
            s_lit.TryGetValue(forge, out double until) && until > UnityEngine.Time.realtimeSinceStartupAsDouble;
    }
}
