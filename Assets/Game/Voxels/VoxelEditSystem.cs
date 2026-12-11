using Unity.Burst;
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
            }

            edits.Clear();
        }
    }
}
