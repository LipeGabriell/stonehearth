namespace Hearth.Voxels
{
    /// <summary>How many draws each kind of thing asked for this frame (the benchmark reads and
    /// clears them): terrain and water pieces, single voxel-art parts, single cubes, instanced batches.</summary>
    public static class DrawCounts
    {
        public static int Terrain, Water, Parts, Cubes, Batches;
        public static void Clear() { Terrain = Water = Parts = Cubes = Batches = 0; }
    }
}
