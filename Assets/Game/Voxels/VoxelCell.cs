using Unity.Entities;

namespace Hearth.Voxels
{
    /// <summary>
    /// One voxel of a subchunk. Stored in a DynamicBuffer on the subchunk entity, in the order
    /// given by <see cref="VoxelMath.LocalIndex"/>. Placed objects (furniture, machines, doors)
    /// and their orientation live elsewhere: most voxels never need those fields.
    /// </summary>
    // Capacity 0: a subchunk holds thousands of cells, so the payload always lives outside the
    // ECS archetype chunk instead of wasting inline space there.
    [InternalBufferCapacity(0)]
    public struct VoxelCell : IBufferElementData
    {
        public ushort Block;

        public VoxelCell(ushort block) => Block = block;
    }

    /// <summary>
    /// Compact block ids. Placeholder set for the foundation; a Blob Asset of block definitions
    /// (solid, opaque, colour, material) replaces this when meshing and building need it.
    /// </summary>
    public static class BlockIds
    {
        public const ushort Air = 0;
        public const ushort Stone = 1;
        public const ushort Dirt = 2;
        public const ushort Grass = 3;
        public const ushort Bedrock = 4;
        public const ushort StoneDark = 5;
        public const ushort Sand = 6;
        public const ushort Sandstone = 7;
        public const ushort SandstoneDark = 8;
        public const ushort GrassDark = 9;
        public const ushort SandDark = 10;
        public const ushort Snow = 11;
        public const ushort ColdGrass = 12;
        /// <summary>Static water for rivers and the sea, until the water simulation takes over.
        /// Drawn as an opaque block for now; not solid for walking.</summary>
        public const ushort Water = 13;

        public const int Count = 14;
    }
}
