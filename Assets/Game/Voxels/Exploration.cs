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
            // With the view cut, the caves get enough light to be seen inside.
            UnityEngine.Shader.SetGlobalFloat("_CaveLightFloor", level == Off ? 0f : 0.45f);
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
                SubchunkDirty.MarkMesh(em, pair.Value);
                SubchunkDirty.MarkWaterMesh(em, pair.Value);
            }
        }

        /// <summary>Back to the whole world (a new game, the menu).</summary>
        public static void Reset()
        {
            Level = Off;
            UnityEngine.Shader.SetGlobalFloat("_CaveLightFloor", 0f);
        }

        /// <summary>A floor of a house, in blocks: the cottage's wall height. Shift steps a floor.</summary>
        public const int FloorHeight = 6;

        /// <summary>
        /// The next cut from the current one (Off for none), the top voxel of the ground at the
        /// focus, a direction (+1 up, -1 down), whether to step a whole floor, and the top of the
        /// tallest finished building around. Going down from no cut lifts off the grass and topsoil;
        /// going up from no cut cuts just above the ground, so a ground floor shows without its roof.
        /// Up past the buildings, the cut goes away.
        /// </summary>
        public static int Step(int current, int surface, int direction, bool wholeFloor, int highestTop)
        {
            if (current == Off)
                return direction < 0 ? surface - 2 : surface + 1;
            int step = wholeFloor && current >= surface ? FloorHeight : 1;
            int next = current + direction * step;
            return next > math.max(highestTop, surface + 1) ? Off : next;
        }

        /// <summary>What the cut shows, for the layer label: the ground floor, an upper floor or
        /// how far under the ground.</summary>
        public static string Describe(int level, int surface)
        {
            if (level == Off) return "Superfície";
            if (level > surface)
            {
                int floor = (level - surface - 1) / FloorHeight;
                return floor == 0 ? "Térreo" : $"{floor}º andar";
            }
            int depth = surface - level;
            return depth == 0 ? "Nível do chão" : $"Subsolo {depth}";
        }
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
            (block >= BlockIds.Stone && block <= BlockIds.ColdGrass && block != BlockIds.Water) || block == BlockIds.Farmland
            || BlockIds.IsOre(block) || block == BlockIds.Clay || block == BlockIds.Dripstone || block == BlockIds.Crystal || block == BlockIds.GlacialCrystal || block == BlockIds.Ice
            || (block >= BlockIds.Basalt && block <= BlockIds.Sulfur && block != BlockIds.Crust) // H4-6: o vulcão
            || block == BlockIds.Moss // H4-5
            || (block >= BlockIds.Mud && block <= BlockIds.Peat) // H4-4: lama, lama corrompida, relva morta, turfa
            || block == BlockIds.SkyIron; // H4-7: o nódulo de ferro-do-céu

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
        /// <paramref name="sight"/> steps through open cells, plus the rock around them. New
        /// regions make the subchunks around them remesh. Returns how many regions were new.
        /// </summary>
        public static int Reveal(EntityManager em, ref VoxelReader reader, int3 from, int sight = SightSteps)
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
                if (steps >= sight) continue;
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
                    if (state.LoadedSubchunks.TryGetValue(new int3(x, y, z), out Entity sub))
                        SubchunkDirty.MarkMesh(em, sub);
            }
            seen.Dispose();
            queue.Dispose();
            regions.Dispose();
            return added;
        }

        /// <summary>How far into a cave mouth's tunnel it is seen from outside, in voxels.</summary>
        public const float MouthSeen = 7f;

        /// <summary>
        /// A new world: the mouths of its caves are seen from outside (their first stretch, as far
        /// as daylight reaches); everything further in stays unknown until someone goes there.
        /// Marked from the sites alone, so it needs nothing loaded.
        /// </summary>
        public static void SeeCaveMouths(EntityManager em)
        {
            using var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState));
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            if (stateQuery.IsEmpty || configQuery.IsEmpty) return;
            VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
            if (!state.Explored.IsCreated) return;
            VoxelWorldConfig config = configQuery.GetSingleton<VoxelWorldConfig>();
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 cells = (config.WorldSizeInColumns * config.SubchunkSize.xz + TerrainGenerator.FeatureCellSize - 1) / TerrainGenerator.FeatureCellSize;
            for (int cz = 0; cz < cells.y; cz++)
            for (int cx = 0; cx < cells.x; cx++)
            {
                if (!TerrainGenerator.TryGetFeatureSite(new int2(cx, cz), ctx, out FeatureSite site) || site.Kind != FeatureKind.CaveMouth) continue;
                for (float u = -1f; u <= MouthSeen; u += 1f)
                {
                    float2 axis = site.Anchor + site.Uphill * u + site.Across * site.TunnelOffset(math.max(u, 0f));
                    for (float v = -site.HalfWidth - 1f; v <= site.HalfWidth + 1f; v += 1f)
                    {
                        float2 p = axis + site.Across * v;
                        for (int y = site.LowerLevel; y <= site.LowerLevel + (int)site.TunnelHeight + 1; y++)
                            state.Explored.Add(RegionOf(new int3((int)math.floor(p.x), y, (int)math.floor(p.y))));
                    }
                }
            }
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
