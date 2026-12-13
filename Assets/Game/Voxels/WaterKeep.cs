using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>One voxel's water as it was left (saves).</summary>
    public struct WaterEdit
    {
        public int3 Voxel;
        public byte Amount;
    }

    /// <summary>
    /// Keeping water that moved. Generation makes a subchunk's water from the seed (and its block
    /// edits); what the simulation changed since (a dam's reservoir, a drained pool, a river run
    /// into a pit) is the difference from that, recorded voxel by voxel: when a subchunk whose
    /// water changed unloads, when the game is saved (for the loaded ones), and put back when it
    /// loads. A save also keeps the dams' springs.
    /// </summary>
    public static class WaterKeep
    {
        /// <summary>Record a loaded subchunk's water where it differs from what generating it makes.</summary>
        public static void Record(EntityManager em, int3 coord, Entity entity, VoxelWorldState state, in VoxelWorldConfig config, in TerrainContext baseCtx)
        {
            int3 size = config.SubchunkSize;
            int volume = size.x * size.y * size.z;
            var cells = new NativeArray<VoxelCell>(volume, Allocator.Temp);
            var water = new NativeArray<WaterCell>(volume, Allocator.Temp);
            int2 origin = VoxelMath.SubchunkOrigin(coord, size).xz;
            TerrainContext ctx = baseCtx.WithSites(origin - Flora.LookAround, origin + size.xz - 1 + Flora.LookAround, Allocator.TempJob);
            TerrainGenerator.Fill(cells, water, coord, config, ctx);
            ctx.Sites.Dispose();
            // Where something was built, generation leaves no water (as when the subchunk loads).
            if (state.DeltaIndex.TryGetFirstValue(coord, out int local, out var it))
            {
                do
                {
                    if (state.Deltas[new VoxelDeltaKey(coord, local)] != BlockIds.Air) water[local] = default;
                } while (state.DeltaIndex.TryGetNextValue(out local, ref it));
            }
            Forget(state, coord);
            DynamicBuffer<WaterCell> live = em.GetBuffer<WaterCell>(entity, true);
            for (int i = 0; i < volume; i++)
            {
                byte now = live.Length == volume ? live[i].Amount : (byte)0;
                if (now == water[i].Amount) continue;
                state.WaterKept[new VoxelDeltaKey(coord, i)] = now;
                state.WaterKeptIndex.Add(coord, i);
            }
            cells.Dispose();
            water.Dispose();
        }

        /// <summary>Drop what is kept for a subchunk. Returns whether there was any.</summary>
        public static bool Forget(VoxelWorldState state, int3 coord)
        {
            if (!state.WaterKeptIndex.TryGetFirstValue(coord, out int local, out var it)) return false;
            do state.WaterKept.Remove(new VoxelDeltaKey(coord, local));
            while (state.WaterKeptIndex.TryGetNextValue(out local, ref it));
            state.WaterKeptIndex.Remove(coord);
            return true;
        }

        /// <summary>For a save: the water of every subchunk whose water changed (loaded ones recorded
        /// now), as voxels, in a stable order; and the dams' springs.</summary>
        public static void Capture(EntityManager em, List<WaterEdit> water, List<WaterSpring> springs)
        {
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            using var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState));
            if (configQuery.IsEmpty || stateQuery.IsEmpty) return;
            VoxelWorldConfig config = configQuery.GetSingleton<VoxelWorldConfig>();
            VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            using (NativeArray<int3> changed = state.WaterChanged.ToNativeArray(Allocator.Temp))
                foreach (int3 coord in changed)
                    if (state.LoadedSubchunks.TryGetValue(coord, out Entity entity)) Record(em, coord, entity, state, config, ctx);
            foreach (KVPair<VoxelDeltaKey, byte> pair in state.WaterKept)
            {
                VoxelDeltaKey key = pair.Key;
                water.Add(new WaterEdit
                {
                    Voxel = VoxelMath.SubchunkOrigin(key.Subchunk, config.SubchunkSize) + VoxelMath.LocalFromIndex(key.LocalIndex, config.SubchunkSize),
                    Amount = pair.Value,
                });
            }
            water.Sort((a, b) =>
            {
                int c = a.Voxel.y.CompareTo(b.Voxel.y);
                if (c != 0) return c;
                c = a.Voxel.z.CompareTo(b.Voxel.z);
                return c != 0 ? c : a.Voxel.x.CompareTo(b.Voxel.x);
            });
            using var waterQuery = em.CreateEntityQuery(typeof(WaterState));
            if (waterQuery.IsEmpty) return;
            WaterState sim = waterQuery.GetSingleton<WaterState>();
            for (int i = sim.HeadSprings; i < sim.Springs.Length; i++) springs.Add(sim.Springs[i]);
        }

        /// <summary>From a save: the water is kept for its subchunks (put back as they load), the
        /// springs wait for the water simulation.</summary>
        public static void Restore(EntityManager em, List<WaterEdit> water, List<WaterSpring> springs)
        {
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            using var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState));
            if (configQuery.IsEmpty || stateQuery.IsEmpty) return;
            VoxelWorldConfig config = configQuery.GetSingleton<VoxelWorldConfig>();
            VoxelWorldState state = stateQuery.GetSingleton<VoxelWorldState>();
            int3 size = config.SubchunkSize;
            foreach (WaterEdit w in water)
            {
                int3 coord = VoxelMath.WorldToSubchunk(w.Voxel, size);
                int local = VoxelMath.LocalIndex(w.Voxel - coord * size, size);
                var key = new VoxelDeltaKey(coord, local);
                if (!state.WaterKept.ContainsKey(key)) state.WaterKeptIndex.Add(coord, local);
                state.WaterKept[key] = w.Amount;
            }
            foreach (WaterSpring s in springs) state.PendingSprings.Add(s);
        }
    }
}
