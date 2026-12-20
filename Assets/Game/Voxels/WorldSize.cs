using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>The three sizes a new world is made at, and the test size: any other width (as the
    /// tests' small worlds), made without a plan, by the generator as it was before plans.</summary>
    public enum WorldSize : byte { Small, Medium, Large, Test }

    /// <summary>World sizes (BASE-4): the land's width and how many neighbouring towns share it.</summary>
    public static class WorldSizes
    {
        /// <summary>The sizes a player can pick, smallest first.</summary>
        public static readonly WorldSize[] Playable = { WorldSize.Small, WorldSize.Medium, WorldSize.Large };

        public static int Columns(WorldSize size) => size switch
        {
            WorldSize.Small => 96,
            WorldSize.Large => 192,
            _ => 144,
        };

        /// <summary>The side of a world of this size, in blocks.</summary>
        public static int Side(WorldSize size) => Columns(size) * 16;

        /// <summary>The size a world was made at; Test for any width that is not one of the three.</summary>
        public static WorldSize Of(in VoxelWorldConfig config) =>
            OfColumns(math.max(config.WorldSizeInColumns.x, config.WorldSizeInColumns.y));

        public static WorldSize OfColumns(int columns) =>
            columns == Columns(WorldSize.Small) ? WorldSize.Small
            : columns == Columns(WorldSize.Medium) ? WorldSize.Medium
            : columns == Columns(WorldSize.Large) ? WorldSize.Large
            : WorldSize.Test;

        /// <summary>The size of a world this many blocks wide (one of the three only when square).</summary>
        public static WorldSize OfVoxels(int2 sizeInVoxels) =>
            sizeInVoxels.x != sizeInVoxels.y || sizeInVoxels.x % 16 != 0 ? WorldSize.Test : OfColumns(sizeInVoxels.x / 16);

        /// <summary>How big a world counts as for what scales with it (dens, neighbours): its own
        /// size, or for a test world the size its width stood for before the three sizes grew
        /// (24 columns small, 44 large, any other medium), so the tests keep their worlds.</summary>
        public static WorldSize Scale(in VoxelWorldConfig config)
        {
            WorldSize size = Of(config);
            if (size != WorldSize.Test) return size;
            int columns = math.max(config.WorldSizeInColumns.x, config.WorldSizeInColumns.y);
            return columns == LegacySmallColumns ? WorldSize.Small : columns == LegacyLargeColumns ? WorldSize.Large : WorldSize.Medium;
        }

        /// <summary>Widths of the small and large worlds before BASE-4 (test worlds still use them).</summary>
        public const int LegacySmallColumns = 24, LegacyLargeColumns = 44;

        /// <summary>Neighbouring towns in a world of this size (Test: as many as a medium world had).</summary>
        public static int Towns(WorldSize size) =>
            size == WorldSize.Test ? 2 : WorldPlanRules.NearTowns(size) + WorldPlanRules.FarTowns(size);

        /// <summary>Neighbouring towns of a world: the plan's for the three sizes; a test world
        /// keeps the count its width had before (1, 2 or 3).</summary>
        public static int Towns(in VoxelWorldConfig config)
        {
            if (Of(config) != WorldSize.Test) return Towns(Of(config));
            return Scale(config) switch { WorldSize.Small => 1, WorldSize.Large => 3, _ => 2 };
        }

        public static string Name(WorldSize size) => size switch
        {
            WorldSize.Small => "Pequeno",
            WorldSize.Large => "Grande",
            WorldSize.Test => "Teste",
            _ => "Médio",
        };

        public static string Description(WorldSize size)
        {
            string side = Thousands(Side(size));
            return $"{side} × {side} blocos, {Towns(size)} vilas vizinhas.";
        }

        /// <summary>A number with a space between thousands (1 536).</summary>
        public static string Thousands(int n) => n >= 1000 ? $"{n / 1000} {n % 1000:000}" : n.ToString();
    }
}
