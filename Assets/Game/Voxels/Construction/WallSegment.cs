using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Construction
{
    /// <summary>A wall drawn as a line (A to B, Height tall from A's level), kept on its site so it
    /// can be taken down again.</summary>
    public struct WallSegment : IComponentData
    {
        public int3 A, B;
        public int Height;
        public ushort Block;
    }
}
