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
            // The rivers' map, for dams (no map: a bare test world).
            bool hasMap = SystemAPI.TryGetSingleton(out WorldMapData mapData) & SystemAPI.TryGetSingleton(out BlockRegistry registry);
            TerrainContext ctx = hasMap ? TerrainContext.For(config.Seed, mapData.Map) : default;
            VoxelReader reader = hasMap ? VoxelReader.Blocks(em, config, world.LoadedSubchunks, registry.Value) : default;

            var roadEdits = em.HasBuffer<Hearth.Village.TradeRoadEdit>(stateEntity)
                ? em.GetBuffer<Hearth.Village.TradeRoadEdit>(stateEntity) : default;
            var travelEdits = em.HasBuffer<Hearth.Village.TravelRoadEdit>(stateEntity)
                ? em.GetBuffer<Hearth.Village.TravelRoadEdit>(stateEntity) : default;

            // No structural changes in this loop, so the request buffer stays valid.
            for (int i = 0; i < edits.Length; i++)
            {
                VoxelEditRequest edit = edits[i];
                if (!VoxelMath.IsVoxelInWorld(edit.Voxel, config))
                    continue;

                if (roadEdits.IsCreated) roadEdits.Add(new Hearth.Village.TradeRoadEdit { Cell = edit.Voxel });
                if (travelEdits.IsCreated) travelEdits.Add(new Hearth.Village.TravelRoadEdit { Cell = edit.Voxel });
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
                ushort was = cells[local].Block;
                if (was == edit.Block)
                    continue;
                cells[local] = new VoxelCell(edit.Block);
                if (Exploration.IsNaturalGround(was) != Exploration.IsNaturalGround(edit.Block))
                    MarkSkyChange(em, world.LoadedSubchunks, edit.Voxel, edit.Block, size);

                var version = em.GetComponentData<SubchunkVersion>(entity);
                version.EditVersion++;
                em.SetComponentData(entity, version);
                Hearth.Village.NavIslands.Touch(em, sub.xz);
                SubchunkDirty.MarkMesh(em, entity); // not when only data: the cells change, no mesh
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
                    if (hasMap) RiverDams.AfterEdit(ref reader, ctx, edit.Voxel, edit.Block, water.Springs, water.Active);
                }
            }

            edits.Clear();
        }

        /// <summary>
        /// Natural ground dug or laid at the top of its column moves where the sky reaches down
        /// (CaveLight): the cells between the old top and the new, and those within the light's
        /// reach of them sideways, are redrawn (a shaft breaking into a cave lights the cave below).
        /// </summary>
        static void MarkSkyChange(EntityManager em, in NativeHashMap<int3, Entity> loaded, int3 voxel, ushort block, int3 size)
        {
            // Is it the column's top? (Nothing natural above it, as far as is loaded.)
            int3 here = VoxelMath.WorldToSubchunk(voxel, size);
            int3 local = voxel - here * size;
            for (int sy = here.y; ; sy++)
            {
                if (!loaded.TryGetValue(new int3(here.x, sy, here.z), out Entity e)) break;
                DynamicBuffer<VoxelCell> cells = em.GetBuffer<VoxelCell>(e, true);
                for (int ly = sy == here.y ? local.y + 1 : 0; ly < size.y; ly++)
                    if (Exploration.IsNaturalGround(cells[VoxelMath.LocalIndex(new int3(local.x, ly, local.z), size)].Block)) return;
            }
            // Down to the next natural ground under it: the sky now reaches (or no longer does) that far.
            int low = voxel.y;
            for (int sy = here.y; low > voxel.y - 64; sy--)
            {
                if (!loaded.TryGetValue(new int3(here.x, sy, here.z), out Entity e)) break;
                DynamicBuffer<VoxelCell> cells = em.GetBuffer<VoxelCell>(e, true);
                int ly = sy == here.y ? local.y - 1 : size.y - 1;
                for (; ly >= 0; ly--)
                {
                    if (Exploration.IsNaturalGround(cells[VoxelMath.LocalIndex(new int3(local.x, ly, local.z), size)].Block)) break;
                    low = sy * size.y + ly;
                }
                if (ly >= 0) break;
            }
            // Ground right under it: only this cell changed, and its own subchunk is redrawn anyway.
            if (low == voxel.y) return;
            int3 min = VoxelMath.WorldToSubchunk(new int3(voxel.x - CaveLight.Reach, low, voxel.z - CaveLight.Reach), size);
            int3 max = VoxelMath.WorldToSubchunk(new int3(voxel.x + CaveLight.Reach, voxel.y, voxel.z + CaveLight.Reach), size);
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                var c = new int3(x, y, z);
                SubchunkDirty.MarkIfLoaded(em, loaded, c);
                SubchunkDirty.MarkWaterIfLoaded(em, loaded, c);
            }
        }

        static void DisplaceWater(EntityManager em, in NativeHashMap<int3, Entity> loaded, in VoxelWorldConfig config, int3 voxel)
        {
            if (!TryWater(em, loaded, config, voxel, out DynamicBuffer<WaterCell> here, out int index, out Entity entity) || here.Length == 0)
                return;
            int amount = here[index].Amount;
            if (amount == 0) return;
            here[index] = default;
            SubchunkDirty.MarkWaterMesh(em, entity);

            int3 up = voxel + new int3(0, 1, 0);
            if (!TryWater(em, loaded, config, up, out DynamicBuffer<WaterCell> above, out int upIndex, out Entity upEntity))
                return;
            if (above.Length == 0)
                above.Resize(config.SubchunkVolume, NativeArrayOptions.ClearMemory);
            above[upIndex] = new WaterCell { Amount = (byte)math.min(Water.Max, above[upIndex].Amount + amount) };
            SubchunkDirty.MarkWaterMesh(em, upEntity);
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
