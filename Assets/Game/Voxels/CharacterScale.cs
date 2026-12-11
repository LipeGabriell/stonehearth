namespace Hearth.Voxels
{
    /// <summary>
    /// The game's unit of measure, after the hearth-style games: a terrain block (voxel) is one
    /// unit; characters and objects are modelled at a tenth of a block per model voxel; a
    /// villager is 3 blocks tall and about 1.3 wide (the big head is 13 model voxels across).
    /// Terrain, stairs, doors, furniture and navigation read their numbers from here.
    /// </summary>
    public static class CharacterScale
    {
        /// <summary>A villager is 3 blocks tall (hair included).</summary>
        public const float Height = 3f;

        /// <summary>A villager is about 1.3 blocks wide at the head, a little more than one block.</summary>
        public const float Width = 1.3f;

        /// <summary>Size of one model voxel (characters, furniture, items) in blocks.</summary>
        public const float ModelVoxel = 0.1f;

        /// <summary>
        /// Highest rise a villager climbs on foot, without stairs. Anything taller needs stairs
        /// (or a ramp, ladder or scaffold). Decided as 2; 3 was considered and may be revisited.
        /// </summary>
        public const int MaxClimb = 2;

        /// <summary>Voxels a standing villager occupies: 3. Doors and headroom use it.</summary>
        public const int BodyCells = 3;

        /// <summary>Highest voxel a villager can work on, above the voxel its feet are in
        /// (head at 3, arms up). Higher work needs scaffolding.</summary>
        public const int Reach = 3;

        /// <summary>How far sideways (in columns, diagonals included) a villager can work from where it stands.</summary>
        public const int ReachRadius = 2;
    }
}
