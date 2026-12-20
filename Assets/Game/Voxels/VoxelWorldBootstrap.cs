using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>Creates the world config singleton and gives thin helpers to queue requests.</summary>
    public static class VoxelWorldBootstrap
    {
        /// <summary>Starting values for the foundation. Subchunk size and world width are prototype
        /// numbers to measure, not design decisions.</summary>
        /// <summary>A new world at one of the three sizes (the notebook: small, medium, large).</summary>
        public static VoxelWorldConfig ConfigFor(ulong seed, WorldSize size)
        {
            VoxelWorldConfig config = DefaultConfig(seed);
            config.WorldSizeInColumns = new int2(WorldSizes.Columns(size));
            config.TerrainStyle = TerrainStyles.Natural; // the game's relief (the owner's choice)
            return config;
        }

        /// <summary>A test world (BASE-4): this many columns a side, the game's relief, no plan
        /// (any width but the three sizes), so the generator works as it did before plans.</summary>
        public static VoxelWorldConfig ConfigForTest(ulong seed, int columns)
        {
            VoxelWorldConfig config = DefaultConfig(seed);
            config.WorldSizeInColumns = new int2(columns);
            config.TerrainStyle = TerrainStyles.Natural;
            return config;
        }

        /// <summary>O fundo do mundo (a rocha-mãe fica nele).</summary>
        public const int DefaultMinY = -256;

        public static VoxelWorldConfig DefaultConfig(ulong seed) => new VoxelWorldConfig
        {
            Seed = seed,
            GeneratorVersion = TerrainGenerator.CurrentVersion,
            SubchunkSize = new int3(16, 16, 16),
            WorldSizeInColumns = new int2(32, 32),
            MinY = DefaultMinY,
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
            if (!TerrainGenerator.Supports(config.GeneratorVersion))
                throw new ArgumentException($"Generator version {config.GeneratorVersion} is not available (current: {TerrainGenerator.CurrentVersion}).");
        }

        /// <summary>Create the config singleton and build the world map (sea, rivers, erosion)
        /// for the whole world. Throws if the world already has one.</summary>
        public static Entity CreateWorld(EntityManager em, VoxelWorldConfig config)
        {
            Validate(config);
            int2 worldSize = config.WorldSizeInColumns * config.SubchunkSize.xz;
            return CreateWorld(em, config, WorldMap.Create(config.Seed, worldSize, Allocator.Persistent, config.GeneratorVersion, config.TerrainStyle));
        }

        /// <summary>The world map of a config, a stage at a time (see WorldMap.CreateInSteps);
        /// hand it to CreateWorld(em, config, map) when done.</summary>
        public static System.Collections.Generic.IEnumerator<int> MakeMap(VoxelWorldConfig config, WorldMap[] into)
        {
            Validate(config);
            return WorldMap.CreateInSteps(config.Seed, config.WorldSizeInColumns * config.SubchunkSize.xz, Allocator.Persistent,
                config.GeneratorVersion, config.TerrainStyle, into);
        }

        /// <summary>Create the config singleton with a world map already made for it (persistent;
        /// the world owns it from here).</summary>
        public static Entity CreateWorld(EntityManager em, VoxelWorldConfig config, WorldMap map)
        {
            Validate(config);
            using (var query = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
            {
                if (!query.IsEmpty)
                    throw new InvalidOperationException("This ECS world already has a VoxelWorldConfig.");
            }

            Entity entity = em.CreateEntity(typeof(VoxelWorldConfig), typeof(WorldMapData));
            em.SetName(entity, "VoxelWorldConfig");
            em.SetComponentData(entity, config);
            em.SetComponentData(entity, new WorldMapData { Map = map });
            return entity;
        }

        /// <summary>The terrain context of a created world (seed and world map, no feature-site
        /// table): enough to query single columns from main-thread code.</summary>
        public static TerrainContext TerrainContextOf(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            var config = query.GetSingleton<VoxelWorldConfig>();
            var map = query.GetSingleton<WorldMapData>().Map;
            return TerrainContext.For(config.Seed, map);
        }

        static Entity StateEntity(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(VoxelWorldState));
            return query.GetSingletonEntity();
        }

        public static void RequestLoad(EntityManager em, int3 subchunk) =>
            em.GetBuffer<SubchunkLoadRequest>(StateEntity(em)).Add(new SubchunkLoadRequest { Coord = subchunk });

        /// <summary>
        /// Request every subchunk in a rectangle of columns that holds generated surface, plus
        /// <paramref name="layersBelow"/> extra layers underneath. Returns how many were requested.
        /// Uses the generator's heights, so it ignores edits: deep digging needs more layers later.
        /// </summary>
        public static int RequestLoadAroundSurface(EntityManager em, in VoxelWorldConfig config, int2 minColumn, int2 maxColumn, int layersBelow = 1)
        {
            minColumn = math.max(minColumn, int2.zero);
            maxColumn = math.min(maxColumn, config.WorldSizeInColumns - 1);
            if (math.any(maxColumn < minColumn))
                return 0;

            int3 size = config.SubchunkSize;
            int2 columns = maxColumn - minColumn + 1;
            // One extra voxel on every side: a cliff face in this column reaches down to the
            // height of the lower column next to it, so its bottom must be loaded too.
            int2 area = columns * size.xz + 2;
            int requested = 0;
            using var heights = new NativeArray<int>(area.x * area.y, Allocator.TempJob);
            using var topBlocks = new NativeArray<ushort>(area.x * area.y, Allocator.TempJob);
            using var lowestFloors = new NativeArray<int>(area.x * area.y, Allocator.TempJob);
            int2 origin = minColumn * size.xz - 1;
            TerrainContext ctx = TerrainContextOf(em).WithSites(origin, origin + area - 1, Allocator.TempJob);
            new TerrainColumnJob
            {
                Width = area.x,
                Origin = origin,
                Context = ctx,
                Heights = heights,
                TopBlocks = topBlocks,
                LowestFloors = lowestFloors,
            }.Schedule(heights.Length, 256).Complete();
            ctx.Sites.Dispose();

            for (int cz = 0; cz < columns.y; cz++)
            for (int cx = 0; cx < columns.x; cx++)
            {
                // Down to the lowest floor (cave and river floors included) of this column and its
                // border, up to the highest surface or water.
                int lo = int.MaxValue, hi = int.MinValue;
                for (int z = 0; z < size.z + 2; z++)
                for (int x = 0; x < size.x + 2; x++)
                {
                    int i = cx * size.x + x + (cz * size.z + z) * area.x;
                    lo = math.min(lo, lowestFloors[i]);
                    hi = math.max(hi, heights[i]);
                }
                int yFrom = VoxelMath.FloorDiv(new int3(lo - 1), size).y - layersBelow;
                int yTo = VoxelMath.FloorDiv(new int3(hi + Flora.MaxHeight), size).y; // room for trees
                for (int y = yFrom; y <= yTo; y++)
                {
                    var coord = new int3(minColumn.x + cx, y, minColumn.y + cz);
                    if (!VoxelMath.IsSubchunkInWorld(coord, config))
                        continue;
                    RequestLoad(em, coord);
                    requested++;
                }
            }
            return requested;
        }

        public static void RequestUnload(EntityManager em, int3 subchunk) =>
            em.GetBuffer<SubchunkUnloadRequest>(StateEntity(em)).Add(new SubchunkUnloadRequest { Coord = subchunk });

        /// <summary>Set the water in a voxel (0..Water.Max); the water simulation applies it on its next update.</summary>
        public static void RequestWater(EntityManager em, int3 voxel, byte amount) =>
            em.GetBuffer<WaterEditRequest>(StateEntity(em)).Add(new WaterEditRequest { Voxel = voxel, Amount = amount });

        /// <summary>Water units in a loaded voxel; false if not loaded or outside the world.</summary>
        public static bool TryGetWater(EntityManager em, int3 voxel, out byte amount)
        {
            amount = 0;
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            var config = configQuery.GetSingleton<VoxelWorldConfig>();
            if (!VoxelMath.IsVoxelInWorld(voxel, config))
                return false;
            var state = em.GetComponentData<VoxelWorldState>(StateEntity(em));
            int3 sub = VoxelMath.WorldToSubchunk(voxel, config.SubchunkSize);
            if (!state.LoadedSubchunks.TryGetValue(sub, out Entity entity))
                return false;
            var water = em.GetBuffer<WaterCell>(entity, true);
            int local = VoxelMath.LocalIndex(VoxelMath.WorldToLocal(voxel, config.SubchunkSize), config.SubchunkSize);
            amount = water.Length == 0 ? (byte)0 : water[local].Amount;
            return true;
        }

        /// <summary>Total water units in all loaded subchunks.</summary>
        public static long TotalWater(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(WaterCell));
            using var entities = query.ToEntityArray(Allocator.Temp);
            long total = 0;
            foreach (Entity entity in entities)
                foreach (WaterCell cell in em.GetBuffer<WaterCell>(entity, true))
                    total += cell.Amount;
            return total;
        }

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
