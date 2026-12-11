using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// The level the view is cut at, to look into the ground: every block above it is left out
    /// of the meshes (so the cut shows as the top of the rock below) and things standing above it
    /// are not drawn. Off (int.MaxValue) shows the whole world. Main thread only.
    /// </summary>
    public static class ViewSlice
    {
        public const int Off = int.MaxValue;

        /// <summary>Highest voxel y still drawn.</summary>
        public static int Level { get; private set; } = Off;

        public static bool Active => Level != Off;

        /// <summary>Things (villagers, objects) whose centre is this high are hidden: a villager
        /// standing on the cut level stays visible, one a few voxels above it does not.</summary>
        public static bool HidesThingAt(float y) => Active && y > Level + 3.5f;

        /// <summary>Cut the view at a new level (or Off), remeshing the subchunks that change.</summary>
        public static void Set(EntityManager em, int level)
        {
            if (level == Level) return;
            int old = Level;
            Level = level;
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            using var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState));
            if (configQuery.IsEmpty || stateQuery.IsEmpty) return;
            VoxelWorldConfig config = configQuery.GetSingleton<VoxelWorldConfig>();
            VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
            // Subchunks holding any row between the two levels (and the row above, whose
            // faces look down onto the cut) are built differently now.
            long lo = math.min((long)old, level);
            long hi = math.max((long)old, level) + 1;
            foreach (var pair in state.LoadedSubchunks)
            {
                long minY = (long)pair.Key.y * config.SubchunkSize.y;
                long maxY = minY + config.SubchunkSize.y - 1;
                if (maxY < lo || minY > hi + 1) continue;
                if (em.HasComponent<MeshDirty>(pair.Value)) em.SetComponentEnabled<MeshDirty>(pair.Value, true);
                if (em.HasComponent<WaterMeshDirty>(pair.Value)) em.SetComponentEnabled<WaterMeshDirty>(pair.Value, true);
            }
        }

        /// <summary>Back to the whole world (a new game, the menu).</summary>
        public static void Reset() => Level = Off;
    }

    /// <summary>
    /// What the villagers have seen underground. Space is split into regions of 4x4x4 voxels;
    /// a region is explored once a villager has been near it. Air under natural ground (a cave, a
    /// tunnel) that nobody has explored is drawn as plain dark rock, so caves stay a mystery
    /// until someone goes in.
    /// </summary>
    public static class Exploration
    {
        public const int Region = 4;
        /// <summary>How far (in steps through open cells) a villager underground sees.</summary>
        public const int SightSteps = 7;

        public static int3 RegionOf(int3 voxel) => VoxelMath.FloorDiv(voxel, new int3(Region));

        /// <summary>Ground made by the world (not built): what makes a space "underground".</summary>
        public static bool IsNaturalGround(ushort block) =>
            (block >= BlockIds.Stone && block <= BlockIds.ColdGrass && block != BlockIds.Water) || block == BlockIds.Farmland;

        /// <summary>Is there natural ground somewhere above this voxel (loaded data only)?</summary>
        public static bool IsUnderground(ref VoxelReader reader, int3 voxel, int maxUp = 96)
        {
            for (int dy = 1; dy <= maxUp; dy++)
            {
                int3 p = voxel + new int3(0, dy, 0);
                if (!reader.IsLoaded(p)) return false;
                if (IsNaturalGround(reader.Block(p))) return true;
            }
            return false;
        }

        /// <summary>
        /// Mark what can be seen from a voxel: the regions of every open cell within
        /// <see cref="SightSteps"/> steps through open cells, plus the rock around them. New
        /// regions make the subchunks around them remesh. Returns how many regions were new.
        /// </summary>
        public static int Reveal(EntityManager em, ref VoxelReader reader, int3 from)
        {
            using var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState));
            if (stateQuery.IsEmpty) return 0;
            VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
            if (!state.Explored.IsCreated) return 0;

            var seen = new NativeHashMap<int3, int>(256, Allocator.Temp);
            var queue = new NativeQueue<int3>(Allocator.Temp);
            var regions = new NativeHashSet<int3>(32, Allocator.Temp);
            seen.Add(from, 0);
            queue.Enqueue(from);
            while (queue.TryDequeue(out int3 cell))
            {
                regions.Add(RegionOf(cell));
                int steps = seen[cell];
                if (steps >= SightSteps) continue;
                for (int k = 0; k < 6; k++)
                {
                    int3 n = cell + Neighbour(k);
                    if (seen.ContainsKey(n)) continue;
                    seen.Add(n, steps + 1);
                    if (!reader.IsLoaded(n)) continue;
                    ushort block = reader.Block(n);
                    if (reader.IsSolidBlock(block))
                    {
                        regions.Add(RegionOf(n)); // the wall itself is seen
                        continue;
                    }
                    queue.Enqueue(n);
                }
            }

            int added = 0;
            int3 size = reader.Config.SubchunkSize;
            foreach (int3 region in regions)
            {
                if (!state.Explored.Add(region)) continue;
                added++;
                // Faces next to the region may sit in the neighbouring subchunks.
                int3 min = region * Region - 1;
                int3 max = region * Region + Region;
                int3 a = VoxelMath.FloorDiv(min, size), b = VoxelMath.FloorDiv(max, size);
                for (int y = a.y; y <= b.y; y++)
                for (int z = a.z; z <= b.z; z++)
                for (int x = a.x; x <= b.x; x++)
                    if (state.LoadedSubchunks.TryGetValue(new int3(x, y, z), out Entity sub) && em.HasComponent<MeshDirty>(sub))
                        em.SetComponentEnabled<MeshDirty>(sub, true);
            }
            seen.Dispose();
            queue.Dispose();
            regions.Dispose();
            return added;
        }

        static int3 Neighbour(int k) => k switch
        {
            0 => new int3(1, 0, 0),
            1 => new int3(-1, 0, 0),
            2 => new int3(0, 1, 0),
            3 => new int3(0, -1, 0),
            4 => new int3(0, 0, 1),
            _ => new int3(0, 0, -1),
        };
    }
}
