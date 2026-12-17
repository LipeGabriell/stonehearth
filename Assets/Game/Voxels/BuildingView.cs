using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>How finished buildings are shown (the Stonehearth's V key).</summary>
    public enum BuildingViewMode : byte
    {
        /// <summary>Whole, roof and all.</summary>
        Whole = 0,
        /// <summary>Without their roofs, to see inside.</summary>
        NoRoof = 1,
        /// <summary>Without roofs and with every wall cut down to its first row, to furnish.</summary>
        LowWalls = 2,
    }

    /// <summary>
    /// Takes the roofs (and, one step further, the walls above the first row) off finished
    /// buildings without cutting the terrain, so a house can be furnished from above. The voxels
    /// stay in the world; only the meshes, the clicks and the doors and windows leave them out.
    /// Main thread only.
    /// </summary>
    public static class BuildingView
    {
        public static BuildingViewMode Mode { get; private set; } = BuildingViewMode.Whole;

        static NativeParallelHashSet<int3> s_hidden;

        /// <summary>The voxels left out now (empty when Whole), for the mesh jobs.</summary>
        public static NativeParallelHashSet<int3> Hidden
        {
            get
            {
                if (!s_hidden.IsCreated) s_hidden = new NativeParallelHashSet<int3>(256, Allocator.Persistent);
                return s_hidden;
            }
        }

        public static bool Active => Mode != BuildingViewMode.Whole && s_hidden.IsCreated && s_hidden.Count() > 0;

        public static bool Hides(int3 voxel) => Active && s_hidden.Contains(voxel);

        public static string Name(BuildingViewMode mode) => mode switch
        {
            BuildingViewMode.NoRoof => "Casas sem telhado",
            BuildingViewMode.LowWalls => "Paredes baixas",
            _ => "Casas inteiras",
        };

        /// <summary>The next mode, as V steps them: whole, no roof, low walls, whole again.</summary>
        public static BuildingViewMode Next(BuildingViewMode mode) => (BuildingViewMode)(((int)mode + 1) % 3);

        /// <summary>Which voxels of a finished building a mode leaves out: the roof; and, for low
        /// walls, the walls above their first row too.</summary>
        public static bool Leaves(BuildingViewMode mode, in BuildTask task, int firstWallRow)
        {
            if (mode == BuildingViewMode.Whole || task.Block == BlockIds.Air) return false;
            if (task.Stage == BuildStage.Roof) return true;
            return mode == BuildingViewMode.LowWalls && task.Stage == BuildStage.Walls && task.Voxel.y > firstWallRow;
        }

        // The edit already dirties the affected chunks. No full remesh of other houses.
        public static void Placed(in BuildTask task, DynamicBuffer<BuildTask> tasks)
        {
            if (Mode == BuildingViewMode.Whole || task.Block == BlockIds.Air) return;
            int first = int.MaxValue;
            if (Mode == BuildingViewMode.LowWalls && task.Stage == BuildStage.Walls)
                foreach (var t in tasks)
                    if (t.Stage == BuildStage.Walls && t.Block != BlockIds.Air) first = math.min(first, t.Voxel.y);
            if (Leaves(Mode, task, first)) Hidden.Add(task.Voxel);
        }

        /// <summary>Switch to a mode, remeshing the subchunks that change.</summary>
        public static void Set(EntityManager em, BuildingViewMode mode)
        {
            NativeParallelHashSet<int3> hidden = Hidden;
            var before = new NativeList<int3>(hidden.Count(), Allocator.Temp);
            foreach (int3 v in hidden) before.Add(v);
            hidden.Clear();
            Mode = mode;
            if (mode != BuildingViewMode.Whole)
            {
                using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
                using var sites = q.ToEntityArray(Allocator.Temp);
                foreach (Entity site in sites)
                {
                    ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                    if (s.Mining || s.Refund || s.Draft) continue;
                    DynamicBuffer<BuildTask> tasks = em.GetBuffer<BuildTask>(site, true);
                    int firstWallRow = int.MaxValue;
                    foreach (BuildTask t in tasks)
                        if (t.Stage == BuildStage.Walls && t.Block != BlockIds.Air) firstWallRow = math.min(firstWallRow, t.Voxel.y);
                    foreach (BuildTask t in tasks)
                        if (t.Done && Leaves(mode, t, firstWallRow)) hidden.Add(t.Voxel);
                }
            }
            foreach (int3 v in hidden) before.Add(v);
            MarkDirty(em, before);
            before.Dispose();
        }

        /// <summary>Refresh after a building is finished or changed, keeping the mode.</summary>
        public static void Refresh(EntityManager em)
        {
            if (Mode != BuildingViewMode.Whole) Set(em, Mode);
        }

        /// <summary>Back to whole buildings (a new game, the menu).</summary>
        public static void Reset()
        {
            Mode = BuildingViewMode.Whole;
            if (s_hidden.IsCreated) s_hidden.Clear();
        }

        static void MarkDirty(EntityManager em, NativeList<int3> voxels)
        {
            if (voxels.Length == 0) return;
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            using var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState));
            if (configQuery.IsEmpty || stateQuery.IsEmpty) return;
            VoxelWorldConfig config = configQuery.GetSingleton<VoxelWorldConfig>();
            VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
            var done = new NativeHashSet<int3>(16, Allocator.Temp);
            foreach (int3 v in voxels)
            {
                // The subchunk holding the voxel and the neighbours whose faces look into it.
                for (int d = 0; d < 7; d++)
                {
                    int3 n = v + (d == 0 ? int3.zero : d == 1 ? new int3(1, 0, 0) : d == 2 ? new int3(-1, 0, 0)
                        : d == 3 ? new int3(0, 1, 0) : d == 4 ? new int3(0, -1, 0) : d == 5 ? new int3(0, 0, 1) : new int3(0, 0, -1));
                    int3 coord = VoxelMath.FloorDiv(n, config.SubchunkSize);
                    if (!done.Add(coord)) continue;
                    if (!state.LoadedSubchunks.TryGetValue(coord, out Entity e)) continue;
                    if (em.HasComponent<MeshDirty>(e)) em.SetComponentEnabled<MeshDirty>(e, true);
                }
            }
            done.Dispose();
        }

        /// <summary>Free the set when the world goes away.</summary>
        public static void Dispose()
        {
            if (s_hidden.IsCreated) s_hidden.Dispose();
            Mode = BuildingViewMode.Whole;
        }
    }
}
