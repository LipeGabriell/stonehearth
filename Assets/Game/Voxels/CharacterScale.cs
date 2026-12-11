namespace Hearth.Voxels
{
    /// <summary>
    /// The game's unit of measure: everything is sized relative to a villager. Terrain, stairs,
    /// doors, furniture and navigation should read their numbers from here.
    /// </summary>
    public static class CharacterScale
    {
        /// <summary>A villager is 2.5 voxels tall.</summary>
        public const float Height = 2.5f;

        /// <summary>
        /// Highest rise a villager climbs on foot, without stairs. Anything taller needs stairs
        /// (or a ramp, ladder or scaffold). Decided as 2; 3 was considered and may be revisited.
        /// </summary>
        public const int MaxClimb = 2;
    }
}
