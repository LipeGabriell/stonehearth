using System;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>Creates the world config singleton and gives thin helpers to queue requests.</summary>
    public static class VoxelWorldBootstrap
    {
        /// <summary>Starting values for the foundation. Subchunk size and world width are prototype
        /// numbers to measure, not design decisions.</summary>
        public static VoxelWorldConfig DefaultConfig(ulong seed) => new VoxelWorldConfig
        {
            Seed = seed,
            GeneratorVersion = TerrainGenerator.CurrentVersion,
            SubchunkSize = new int3(16, 16, 16),
            WorldSizeInColumns = new int2(32, 32),
            MinY = -256,
            MaxY = 256,
        };

        public static void Validate(in VoxelWorldConfig config)
        {
            if (math.any(config.SubchunkSize <= 0))
                throw new ArgumentException("SubchunkSize must be positive on every axis.");
            if (math.any(config.WorldSizeInColumns <= 0))
                throw new ArgumentException("WorldSizeInColumns must be positive.");
            if (config.MaxY <= config.MinY)
                throw new ArgumentException("MaxY must be greater than MinY.");
            if (config.MinY % config.SubchunkSize.y != 0 || config.MaxY % config.SubchunkSize.y != 0)
                throw new ArgumentException("MinY and MaxY must be multiples of SubchunkSize.y so subchunks align with the world's vertical limits.");
            if (config.GeneratorVersion != TerrainGenerator.CurrentVersion)
                throw new ArgumentException($"Generator version {config.GeneratorVersion} is not available (current: {TerrainGenerator.CurrentVersion}).");
        }

        /// <summary>Create the config singleton. Throws if the world already has one.</summary>
        public static Entity CreateWorld(EntityManager em, VoxelWorldConfig config)
        {
            Validate(config);
            using (var query = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
            {
                if (!query.IsEmpty)
                    throw new InvalidOperationException("This ECS world already has a VoxelWorldConfig.");
            }

            Entity entity = em.CreateEntity(typeof(VoxelWorldConfig));
            em.SetName(entity, "VoxelWorldConfig");
            em.SetComponentData(entity, config);
            return entity;
        }

        static Entity StateEntity(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(VoxelWorldState));
            return query.GetSingletonEntity();
        }

        public static void RequestLoad(EntityManager em, int3 subchunk) =>
            em.GetBuffer<SubchunkLoadRequest>(StateEntity(em)).Add(new SubchunkLoadRequest { Coord = subchunk });

        public static void RequestUnload(EntityManager em, int3 subchunk) =>
            em.GetBuffer<SubchunkUnloadRequest>(StateEntity(em)).Add(new SubchunkUnloadRequest { Coord = subchunk });

        public static void RequestEdit(EntityManager em, int3 voxel, ushort block) =>
            em.GetBuffer<VoxelEditRequest>(StateEntity(em)).Add(new VoxelEditRequest { Voxel = voxel, Block = block });

        /// <summary>Read a voxel from a loaded subchunk. Returns false if it is not loaded or outside the world.</summary>
        public static bool TryGetBlock(EntityManager em, int3 voxel, out ushort block)
        {
            block = BlockIds.Air;
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            var config = configQuery.GetSingleton<VoxelWorldConfig>();
            if (!VoxelMath.IsVoxelInWorld(voxel, config))
                return false;

            var state = em.GetComponentData<VoxelWorldState>(StateEntity(em));
            int3 sub = VoxelMath.WorldToSubchunk(voxel, config.SubchunkSize);
            if (!state.LoadedSubchunks.TryGetValue(sub, out Entity entity))
                return false;

            int local = VoxelMath.LocalIndex(VoxelMath.WorldToLocal(voxel, config.SubchunkSize), config.SubchunkSize);
            block = em.GetBuffer<VoxelCell>(entity, true)[local].Block;
            return true;
        }
    }
}
