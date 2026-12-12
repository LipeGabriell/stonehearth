using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Main-thread reads of loaded voxels through the EntityManager, for tools and gameplay
    /// systems that touch a few hundred voxels per update (construction, machines). Not for jobs.
    /// Valid until the next structural change; create one per update.
    /// </summary>
    public struct VoxelReader
    {
        EntityManager _em;
        VoxelWorldConfig _config;
        NativeHashMap<int3, Entity> _loaded;
        BlobAssetReference<BlockDefinitionsBlob> _blocks;
        // Placed objects (machines, workshops, furniture): voxel to the part that reserves it.
        // Read only; a native map, so it can go into a job as [ReadOnly] with the rest of the walk.
        NativeHashMap<int3, Entity> _objects;
        NativeHashSet<int3> _passable;
        // Last subchunk read: most lookups of a tool or system stay in the same one. Only the
        // entity is cached: a buffer handle would be invalidated by any structural change.
        int3 _lastSub;
        Entity _lastEntity;
        DynamicBuffer<VoxelCell> _lastCells;
        int _lastOrderVersion;
        bool _hasLast;

        public VoxelWorldConfig Config => _config;
        /// <summary>The world has roads (see RoadIndex).</summary>
        public bool Roads;

        public static VoxelReader Create(EntityManager em)
        {
            using var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig));
            using var stateQuery = em.CreateEntityQuery(typeof(VoxelWorldState));
            using var registryQuery = em.CreateEntityQuery(typeof(BlockRegistry));
            using var objectsQuery = em.CreateEntityQuery(typeof(Mechanics.MechanicsState));
            return new VoxelReader
            {
                _em = em,
                _config = configQuery.GetSingleton<VoxelWorldConfig>(),
                _loaded = stateQuery.GetSingleton<VoxelWorldState>().LoadedSubchunks,
                _blocks = registryQuery.GetSingleton<BlockRegistry>().Value,
                _objects = objectsQuery.IsEmpty ? default : objectsQuery.GetSingleton<Mechanics.MechanicsState>().Occupancy,
                _passable = objectsQuery.IsEmpty ? default : objectsQuery.GetSingleton<Mechanics.MechanicsState>().Passable,
                Roads = RoadIndex.Has(em),
            };
        }

        /// <summary>Is this voxel reserved by a placed object (a machine, workshop or piece of furniture)?
        /// Objects are not blocks: they never make a voxel solid, but nobody walks through them.</summary>
        public bool HasObject(int3 voxel) => _objects.IsCreated && !_objects.IsEmpty && _objects.ContainsKey(voxel)
            && !(_passable.IsCreated && _passable.Contains(voxel)); // a door: held, but walked through

        bool Locate(int3 voxel, out Entity entity, out int index)
        {
            entity = Entity.Null;
            index = 0;
            if (!VoxelMath.IsVoxelInWorld(voxel, _config)) return false;
            int3 sub = VoxelMath.WorldToSubchunk(voxel, _config.SubchunkSize);
            if (!_loaded.TryGetValue(sub, out entity)) return false;
            index = VoxelMath.LocalIndex(voxel - sub * _config.SubchunkSize, _config.SubchunkSize);
            return true;
        }

        public bool IsLoaded(int3 voxel) => Locate(voxel, out _, out _);

        /// <summary>The block in a loaded voxel; Air if unloaded or outside the world.</summary>
        public ushort Block(int3 voxel)
        {
            if (!VoxelMath.IsVoxelInWorld(voxel, _config)) return BlockIds.Air;
            int3 sub = VoxelMath.WorldToSubchunk(voxel, _config.SubchunkSize);
            // The buffer handle stays valid until a structural change, which bumps EntityOrderVersion.
            int order = _em.EntityOrderVersion;
            if (!_hasLast || !sub.Equals(_lastSub) || order != _lastOrderVersion)
            {
                if (!_loaded.TryGetValue(sub, out Entity entity) || !_em.Exists(entity)) return BlockIds.Air;
                _lastEntity = entity;
                _lastCells = _em.GetBuffer<VoxelCell>(entity, true);
                _lastOrderVersion = order;
                _lastSub = sub;
                _hasLast = true;
            }
            return _lastCells[VoxelMath.LocalIndex(voxel - sub * _config.SubchunkSize, _config.SubchunkSize)].Block;
        }

        /// <summary>How much water stands in a loaded voxel (0 if none, unloaded or the subchunk has no water layer).</summary>
        public byte Water(int3 voxel)
        {
            if (!Locate(voxel, out Entity entity, out int index) || !_em.Exists(entity) || !_em.HasBuffer<WaterCell>(entity)) return 0;
            DynamicBuffer<WaterCell> water = _em.GetBuffer<WaterCell>(entity, true);
            return index < water.Length ? water[index].Amount : (byte)0;
        }

        public bool IsSolidBlock(ushort block)
        {
            ref BlockDefinitionsBlob blocks = ref _blocks.Value;
            return block < blocks.Blocks.Length && blocks.Blocks[block].IsSolid;
        }

        public bool IsSolid(int3 voxel) => IsSolidBlock(Block(voxel));

        /// <summary>Solid and able to hold a building up: anything solid except scaffolding.</summary>
        public bool IsStructural(int3 voxel)
        {
            ushort block = Block(voxel);
            return block != BlockIds.Scaffold && IsSolidBlock(block);
        }
    }
}
