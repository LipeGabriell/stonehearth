using Hearth.Voxels.Mechanics;

namespace Hearth.Village
{
    /// <summary>Light at night: work away from any light goes slower, unless the worker carries a lantern.</summary>
    public static class Lighting
    {
        /// <summary>How far a lamp lights the work around it, in voxels.</summary>
        public const float Reach = 6f;
        /// <summary>Work speed in the dark.</summary>
        public const float DarkFactor = 0.6f;

        /// <summary>As peças que iluminam. A fogueira da vila é uma só, com o alcance do nível dela (FireRules).</summary>
        public static bool Gives(PartKind kind) =>
            kind == PartKind.Lamp || kind == PartKind.LampPost || kind == PartKind.CrystalLamp;
    }
}
