using System.Collections.Generic;
using Unity.Entities;

namespace Hearth.Village
{
    /// <summary>
    /// Chests, crates, the strongbox and market stalls someone is putting things into or taking
    /// them out of, for a moment: touched on every deposit and withdrawal (a hauler storing or
    /// fetching, a traveller buying), so their lids open while they are used. Real time: it only
    /// decides how they are drawn.
    /// </summary>
    public static class ContainerUse
    {
        /// <summary>Seconds a lid stays open after each use.</summary>
        public const double OpenSeconds = 1.5;

        static readonly Dictionary<Entity, double> s_until = new Dictionary<Entity, double>();

        public static void Touch(Entity container)
        {
            if (container != Entity.Null) s_until[container] = UnityEngine.Time.realtimeSinceStartupAsDouble + OpenSeconds;
        }

        /// <summary>Is someone using this container now (put something in or took something out just now)?</summary>
        public static bool InUse(Entity container) =>
            s_until.TryGetValue(container, out double until) && until > UnityEngine.Time.realtimeSinceStartupAsDouble;
    }
}
