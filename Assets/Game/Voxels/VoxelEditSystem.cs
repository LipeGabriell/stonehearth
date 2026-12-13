using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Applies <see cref="VoxelEditRequest"/>s. Every edit goes to the delta store, so it survives
    /// unloading and is what a save writes; if the subchunk is loaded its cells change too, its
    /// version goes up, and it (plus any neighbour sharing the edited border) is marked MeshDirty.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(SubchunkStreamingSystem))]
    public partial struct VoxelEditSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<VoxelWorldConfig>();
            state.RequireForUpdate<VoxelWorldState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var em = state.EntityManager;
            Entity stateEntity = SystemAPI.GetSingletonEntity<VoxelWorldState>();
            var edits = em.GetBuffer<VoxelEditRequest>(stateEntity);
            if (edits.Length == 0)
                return;

            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            var world = em.GetComponentData<VoxelWorldState>(stateEntity);
            int3 size = config.SubchunkSize;
            bool hasWater = SystemAPI.TryGetSingleton(out WaterState water);

            // No structural changes in this loop, so the request buffer stays valid.
            for (int i = 0; i < edits.Length; i++)
            {
                VoxelEditRequest edit = edits[i];
                if (!VoxelMath.IsVoxelInWorld(edit.Voxel, config))
                    continue;

                int3 sub = VoxelMath.WorldToSubchunk(edit.Voxel, size);
                int3 local3 = edit.Voxel - sub * size;
                int local = VoxelMath.LocalIndex(local3, size);

                var key = new VoxelDeltaKey(sub, local);
                if (world.Deltas.TryAdd(key, edit.Block))
                    world.DeltaIndex.Add(sub, local);
                else
                    world.Deltas[key] = edit.Block;

                if (!world.LoadedSubchunks.TryGetValue(sub, out Entity entity))
                    continue;

                var cells = em.GetBuffer<VoxelCell>(entity);
                if (cells[local].Block == edit.Block)
                    continue;
                cells[local] = new VoxelCell(edit.Block);

                var version = em.GetComponentData<SubchunkVersion>(entity);
                version.EditVersion++;
                em.SetComponentData(entity, version);
                em.SetComponentEnabled<MeshDirty>(entity, true);
                SubchunkDirty.MarkBorderNeighbours(em, world.LoadedSubchunks, sub, local3, size);

                // Water: building into it pushes it up one voxel (what does not fit is lost), and
                // any change wakes the water around, so digging next to a river lets it flow.
                if (edit.Block != BlockIds.Air)
                {
                    DisplaceWater(em, world.LoadedSubchunks, config, edit.Voxel);
                    world.WaterChanged.Add(sub); // the water pushed up (and the edit's own) is the loaded one now
                    world.WaterChanged.Add(VoxelMath.WorldToSubchunk(edit.Voxel + new int3(0, 1, 0), size));
                }
                if (hasWater)
                {
                    WaterAccess.Wake(water.Active, edit.Voxel);
                    // A river closed across (or opened again): its dam's spring upstream.
                    RiverDams.AfterEdit(em, edit.Voxel, edit.Block, water.Springs, water.Active);
                }
            }

            edits.Clear();
        }

        static void DisplaceWater(EntityManager em, in NativeHashMap<int3, Entity> loaded, in VoxelWorldConfig config, int3 voxel)
        {
            if (!TryWater(em, loaded, config, voxel, out DynamicBuffer<WaterCell> here, out int index, out Entity entity) || here.Length == 0)
                return;
            int amount = here[index].Amount;
            if (amount == 0) return;
            here[index] = default;
            em.SetComponentEnabled<WaterMeshDirty>(entity, true);

            int3 up = voxel + new int3(0, 1, 0);
            if (!TryWater(em, loaded, config, up, out DynamicBuffer<WaterCell> above, out int upIndex, out Entity upEntity))
                return;
            if (above.Length == 0)
                above.Resize(config.SubchunkVolume, NativeArrayOptions.ClearMemory);
            above[upIndex] = new WaterCell { Amount = (byte)math.min(Water.Max, above[upIndex].Amount + amount) };
            em.SetComponentEnabled<WaterMeshDirty>(upEntity, true);
        }

        static bool TryWater(EntityManager em, in NativeHashMap<int3, Entity> loaded, in VoxelWorldConfig config, int3 voxel,
            out DynamicBuffer<WaterCell> water, out int index, out Entity entity)
        {
            water = default;
            index = 0;
            entity = Entity.Null;
            if (!VoxelMath.IsVoxelInWorld(voxel, config)) return false;
            int3 sub = VoxelMath.WorldToSubchunk(voxel, config.SubchunkSize);
            if (!loaded.TryGetValue(sub, out entity)) return false;
            index = VoxelMath.LocalIndex(voxel - sub * config.SubchunkSize, config.SubchunkSize);
            water = em.GetBuffer<WaterCell>(entity);
            return true;
        }
    }
}
