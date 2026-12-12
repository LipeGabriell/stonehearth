using Unity.Mathematics;

namespace Hearth.Voxels
{
    public enum WorldSize : byte { Small, Medium, Large }

    /// <summary>World sizes: the land's width and how many neighbouring towns share it (small: one,
    /// medium: two, large: three).</summary>
    public static class WorldSizes
    {
        public static int Columns(WorldSize size) => size switch
        {
            WorldSize.Small => 24,
            WorldSize.Large => 44,
            _ => 32,
        };

        /// <summary>The size a world was made at (any other width, as in old saves and tests, counts as medium).</summary>
        public static WorldSize Of(in VoxelWorldConfig config)
        {
            int columns = math.max(config.WorldSizeInColumns.x, config.WorldSizeInColumns.y);
            return columns == Columns(WorldSize.Small) ? WorldSize.Small : columns == Columns(WorldSize.Large) ? WorldSize.Large : WorldSize.Medium;
        }

        public static int Towns(WorldSize size) => size switch
        {
            WorldSize.Small => 1,
            WorldSize.Large => 3,
            _ => 2,
        };

        public static string Name(WorldSize size) => size switch
        {
            WorldSize.Small => "Pequeno",
            WorldSize.Large => "Grande",
            _ => "Médio",
        };

        public static string Description(WorldSize size)
        {
            int side = Columns(size) * 16;
            int towns = Towns(size);
            return $"{side}×{side} blocos, {towns} {(towns == 1 ? "cidade vizinha" : "cidades vizinhas")}.";
        }
    }
}
