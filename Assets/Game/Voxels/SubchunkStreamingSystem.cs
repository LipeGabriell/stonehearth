using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial class VoxelWorldSystemGroup : ComponentSystemGroup
    {
    }

    /// <summary>
    /// Loads and unloads subchunk entities on request. Loading creates the entity, generates its
    /// cells from the seed and re-applies stored edits; unloading destroys it (edits stay in the
    /// delta store). Owns <see cref="VoxelWorldState"/>.
    ///
    /// What gets loaded is decided elsewhere: later, by game activity (villagers, water, building),
    /// not by camera distance.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    public partial struct SubchunkStreamingSystem : ISystem
    {
        EntityArchetype _subchunkArchetype;
        BufferLookup<VoxelCell> _cells;
        BufferLookup<WaterCell> _water;
        Entity _stateEntity;
        VoxelWorldState _owned;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<VoxelWorldConfig>();
            state.RequireForUpdate<WorldMapData>();

            var em = state.EntityManager;
            _subchunkArchetype = em.CreateArchetype(
                ComponentType.ReadWrite<SubchunkCoord>(),
                ComponentType.ReadWrite<SubchunkVersion>(),
                ComponentType.ReadWrite<MeshDirty>(),
                ComponentType.ReadWrite<VoxelCell>(),
                ComponentType.ReadWrite<WaterCell>(),
                ComponentType.ReadWrite<WaterMeshDirty>(),
                ComponentType.ReadWrite<DataOnly>());
            _cells = state.GetBufferLookup<VoxelCell>();
            _water = state.GetBufferLookup<WaterCell>();

            _owned = new VoxelWorldState
            {
                LoadedSubchunks = new NativeHashMap<int3, Entity>(256, Allocator.Persistent),
                Deltas = new NativeHashMap<VoxelDeltaKey, ushort>(1024, Allocator.Persistent),
                DeltaIndex = new NativeParallelMultiHashMap<int3, int>(1024, Allocator.Persistent),
                Explored = new NativeParallelHashSet<int3>(1024, Allocator.Persistent),
                WaterKept = new NativeHashMap<VoxelDeltaKey, byte>(256, Allocator.Persistent),
                WaterKeptIndex = new NativeParallelMultiHashMap<int3, int>(256, Allocator.Persistent),
                WaterChanged = new NativeParallelHashSet<int3>(64, Allocator.Persistent),
                GroundChanged = new NativeParallelHashSet<int2>(256, Allocator.Persistent),
                PendingSprings = new NativeList<WaterSpring>(4, Allocator.Persistent),
            };

            _stateEntity = em.CreateEntity(
                ComponentType.ReadWrite<VoxelWorldState>(),
                ComponentType.ReadWrite<SubchunkLoadRequest>(),
                ComponentType.ReadWrite<SubchunkUnloadRequest>(),
                ComponentType.ReadWrite<VoxelEditRequest>(),
                ComponentType.ReadWrite<WaterEditRequest>());
            em.SetName(_stateEntity, "VoxelWorldState");
            em.SetComponentData(_stateEntity, _owned);
        }

        public void OnDestroy(ref SystemState state)
        {
            // _owned shares its containers with the singleton component, so this frees them
            // whether or not the entity still exists.
            if (_owned.LoadedSubchunks.IsCreated) _owned.LoadedSubchunks.Dispose();
            if (_owned.Deltas.IsCreated) _owned.Deltas.Dispose();
            if (_owned.DeltaIndex.IsCreated) _owned.DeltaIndex.Dispose();
            if (_owned.Explored.IsCreated) _owned.Explored.Dispose();
            if (_owned.WaterKept.IsCreated) _owned.WaterKept.Dispose();
            if (_owned.WaterKeptIndex.IsCreated) _owned.WaterKeptIndex.Dispose();
            if (_owned.WaterChanged.IsCreated) _owned.WaterChanged.Dispose();
            if (_owned.GroundChanged.IsCreated) _owned.GroundChanged.Dispose();
            if (_owned.PendingSprings.IsCreated) _owned.PendingSprings.Dispose();

            // The world map lives on the config entity; this system outlives every reader of it. As rotas em
            // segundo plano também o leem: TravelSystem e RaidSystem as esperam em OnStopRunning, que roda em
            // todos antes do primeiro OnDestroy (aqui dentro o Entities não deixa perguntar por outro sistema).
            using var maps = Lookup.Of<WorldMapData>(state.EntityManager);
            using var mapData = maps.ToComponentDataArray<WorldMapData>(Allocator.Temp);
            foreach (WorldMapData data in mapData)
                data.Map.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var em = state.EntityManager;
            var unloadBuffer = em.GetBuffer<SubchunkUnloadRequest>(_stateEntity);
            var loadBuffer = em.GetBuffer<SubchunkLoadRequest>(_stateEntity);
            if (unloadBuffer.Length == 0 && loadBuffer.Length == 0)
                return;

            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            var loaded = _owned.LoadedSubchunks;

            // Copy the requests out: the structural changes below invalidate the buffers.
            var unloads = new NativeArray<SubchunkUnloadRequest>(unloadBuffer.AsNativeArray(), Allocator.Temp);
            var loads = new NativeArray<SubchunkLoadRequest>(loadBuffer.AsNativeArray(), Allocator.Temp);
            unloadBuffer.Clear();
            loadBuffer.Clear();

            for (int i = 0; i < unloads.Length; i++)
            {
                int3 coord = unloads[i].Coord;
                if (!loaded.TryGetValue(coord, out Entity entity))
                    continue;
                // Its water, where it changed, is kept for when it loads again.
                if (_owned.WaterChanged.Remove(coord))
                    WaterKeep.Record(em, coord, entity, _owned, config, TerrainContext.For(config.Seed, SystemAPI.GetSingleton<WorldMapData>().Map));
                loaded.Remove(coord);
                _owned.GroundChanged.Add(coord.xz);
                em.DestroyEntity(entity);
                SubchunkDirty.MarkFaceNeighbours(em, loaded, coord);
                SubchunkDirty.MarkWaterFaceNeighbours(em, loaded, coord);
            }

            var newCoords = new NativeList<int3>(loads.Length, Allocator.Temp);
            for (int i = 0; i < loads.Length; i++)
            {
                int3 coord = loads[i].Coord;
                if (!VoxelMath.IsSubchunkInWorld(coord, config) || loaded.ContainsKey(coord) || newCoords.Contains(coord))
                    continue;
                newCoords.Add(coord);
            }
            if (newCoords.Length == 0)
                return;

            var entities = em.CreateEntity(_subchunkArchetype, newCoords.Length, Allocator.TempJob);
            var coords = new NativeArray<int3>(newCoords.AsArray(), Allocator.TempJob);
            int volume = config.SubchunkVolume;
            // Columns kept only for the simulation (far from the camera): their subchunks are born
            // without a mesh (no anchors at all, as in bare test worlds: every subchunk is drawn).
            bool hasDataOnly = SystemAPI.TryGetSingleton(out DataOnlyColumns dataOnly) && dataOnly.Columns.IsCreated;
            for (int i = 0; i < entities.Length; i++)
            {
                Entity entity = entities[i];
                em.SetComponentData(entity, new SubchunkCoord { Value = coords[i] });
                em.GetBuffer<VoxelCell>(entity).ResizeUninitialized(volume);
                loaded.Add(coords[i], entity);
                bool hidden = hasDataOnly && dataOnly.Columns.Contains(coords[i].xz);
                em.SetComponentEnabled<DataOnly>(entity, hidden);
                if (hidden)
                {
                    em.SetComponentEnabled<MeshDirty>(entity, false);
                    em.SetComponentEnabled<WaterMeshDirty>(entity, false);
                }
            }
            // Neighbours' border faces now depend on the new subchunks. New subchunks start with
            // MeshDirty enabled, as enableable components do (unless only data, above).
            for (int i = 0; i < coords.Length; i++)
            {
                SubchunkDirty.MarkFaceNeighbours(em, loaded, coords[i]);
                SubchunkDirty.MarkWaterFaceNeighbours(em, loaded, coords[i]);
            }

            // Feature sites for every cell these subchunks can touch, computed once for the batch.
            int2 minVoxel = new int2(int.MaxValue);
            int2 maxVoxel = new int2(int.MinValue);
            for (int i = 0; i < coords.Length; i++)
            {
                int2 origin = VoxelMath.SubchunkOrigin(coords[i], config.SubchunkSize).xz;
                minVoxel = math.min(minVoxel, origin);
                maxVoxel = math.max(maxVoxel, origin + config.SubchunkSize.xz - 1);
            }
            var map = SystemAPI.GetSingleton<WorldMapData>().Map;
            // (Wider than the subchunks: their trees ask about the ground round them and their neighbours.)
            TerrainContext ctx = TerrainContext.For(config.Seed, map).WithSites(minVoxel - Flora.LookAround, maxVoxel + Flora.LookAround, Allocator.TempJob, out JobHandle sites);

            TreeTable trees = TreeTable.For(coords, config.SubchunkSize, ctx, out JobHandle treesReady, sites);
            ColumnTable ground = ColumnTable.For(coords, config.SubchunkSize, ctx, out JobHandle groundReady, sites);

            _cells.Update(ref state);
            _water.Update(ref state);
            var job = new GenerateSubchunksJob
            {
                Entities = entities,
                Coords = coords,
                Cells = _cells,
                WaterCells = _water,
                Deltas = _owned.Deltas,
                DeltaIndex = _owned.DeltaIndex,
                WaterKept = _owned.WaterKept,
                WaterKeptIndex = _owned.WaterKeptIndex,
                Config = config,
                Context = ctx,
                Trees = trees,
                Ground = ground,
            };
            // Completed here for now: callers can read a subchunk right after the update that
            // loaded it. Spreading generation across frames is a later, measured change.
            state.Dependency = job.Schedule(entities.Length, 1, JobHandle.CombineDependencies(state.Dependency, treesReady, groundReady));
            state.Dependency.Complete();
            // Kept water is in them now: from here their water is the loaded one (recorded again
            // when they unload or the game is saved).
            for (int i = 0; i < coords.Length; i++)
            {
                _owned.GroundChanged.Add(coords[i].xz);
                if (WaterKeep.Forget(_owned, coords[i])) _owned.WaterChanged.Add(coords[i]);
            }

            trees.Dispose();
            ground.Dispose();
            ctx.Sites.Dispose();
            entities.Dispose();
            coords.Dispose();
        }
    }

    static class SubchunkDirty
    {
        /// <summary>Loaded only as data (far from the camera): its cells change, it gets no mesh.</summary>
        public static bool IsDataOnly(EntityManager em, Entity entity) =>
            em.HasComponent<DataOnly>(entity) && em.IsComponentEnabled<DataOnly>(entity);

        /// <summary>Ask for a subchunk's terrain mesh again, unless it is only data.</summary>
        public static void MarkMesh(EntityManager em, Entity entity)
        {
            if (em.HasComponent<MeshDirty>(entity) && !IsDataOnly(em, entity))
                em.SetComponentEnabled<MeshDirty>(entity, true);
        }

        /// <summary>Ask for a subchunk's water mesh again, unless it is only data.</summary>
        public static void MarkWaterMesh(EntityManager em, Entity entity)
        {
            if (em.HasComponent<WaterMeshDirty>(entity) && !IsDataOnly(em, entity))
                em.SetComponentEnabled<WaterMeshDirty>(entity, true);
        }

        public static void MarkWaterIfLoaded(EntityManager em, in NativeHashMap<int3, Entity> loaded, int3 coord)
        {
            if (loaded.TryGetValue(coord, out Entity entity))
                MarkWaterMesh(em, entity);
        }

        public static void MarkWaterFaceNeighbours(EntityManager em, in NativeHashMap<int3, Entity> loaded, int3 coord)
        {
            MarkWaterIfLoaded(em, loaded, coord + new int3(1, 0, 0));
            MarkWaterIfLoaded(em, loaded, coord + new int3(-1, 0, 0));
            MarkWaterIfLoaded(em, loaded, coord + new int3(0, 1, 0));
            MarkWaterIfLoaded(em, loaded, coord + new int3(0, -1, 0));
            MarkWaterIfLoaded(em, loaded, coord + new int3(0, 0, 1));
            MarkWaterIfLoaded(em, loaded, coord + new int3(0, 0, -1));
        }

        public static void MarkIfLoaded(EntityManager em, in NativeHashMap<int3, Entity> loaded, int3 coord)
        {
            if (loaded.TryGetValue(coord, out Entity entity))
                MarkMesh(em, entity);
        }

        public static void MarkFaceNeighbours(EntityManager em, in NativeHashMap<int3, Entity> loaded, int3 coord)
        {
            MarkIfLoaded(em, loaded, coord + new int3(1, 0, 0));
            MarkIfLoaded(em, loaded, coord + new int3(-1, 0, 0));
            MarkIfLoaded(em, loaded, coord + new int3(0, 1, 0));
            MarkIfLoaded(em, loaded, coord + new int3(0, -1, 0));
            MarkIfLoaded(em, loaded, coord + new int3(0, 0, 1));
            MarkIfLoaded(em, loaded, coord + new int3(0, 0, -1));
        }

        /// <summary>An edit on a subchunk's border changes which faces its neighbour shows.</summary>
        public static void MarkBorderNeighbours(EntityManager em, in NativeHashMap<int3, Entity> loaded, int3 coord, int3 local, int3 size)
        {
            if (local.x == 0) MarkIfLoaded(em, loaded, coord + new int3(-1, 0, 0));
            if (local.x == size.x - 1) MarkIfLoaded(em, loaded, coord + new int3(1, 0, 0));
            if (local.y == 0) MarkIfLoaded(em, loaded, coord + new int3(0, -1, 0));
            if (local.y == size.y - 1) MarkIfLoaded(em, loaded, coord + new int3(0, 1, 0));
            if (local.z == 0) MarkIfLoaded(em, loaded, coord + new int3(0, 0, -1));
            if (local.z == size.z - 1) MarkIfLoaded(em, loaded, coord + new int3(0, 0, 1));
        }
    }
}
