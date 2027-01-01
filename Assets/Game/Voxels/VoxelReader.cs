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
        struct EpochKey { }
        static readonly Unity.Burst.SharedStatic<int> s_epoch = Unity.Burst.SharedStatic<int>.GetOrCreate<VoxelReader, EpochKey>();

        /// <summary>
        /// Os buffers já lidos deixaram de valer, sem mudança de entidade nenhuma: EntityManager.CompleteAllTrackedJobs
        /// invalida todos eles como uma mudança estrutural, mas não mexe em EntityOrderVersion, que é por onde o
        /// leitor percebia. Quem chama aquilo no meio do jogo avisa aqui, e cada leitor vivo busca os seus de novo.
        /// </summary>
        public static void Invalidate() => s_epoch.Data++;

        EntityManager _em;
        BufferLookup<VoxelCell> _jobCells;
        byte _inJob;

        // Only these read-only containers cross the scheduling boundary. Each search builds
        // its own empty chunk cache, never a cached DynamicBuffer from the main thread.
        public struct JobView
        {
            public VoxelWorldConfig Config;
            public NativeHashMap<int3, Entity> Loaded, Objects;
            public NativeHashSet<int3> Passable, Barriers;
            public bool Barred;
            public BlobAssetReference<BlockDefinitionsBlob> Blocks;
            public BufferLookup<VoxelCell> Cells;
            public bool Roads;
            /// <summary>H4-6: a lava (célula com lava é chão proibido).</summary>
            // Sem lava no mundo, fica vazio: fora da conferência de segurança (o job não reclama do vazio; só se lê com IsCreated).
            [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeHashMap<int3, LavaCell> Lava;
            /// <summary>H4-6: o muro de chamas (quem é barrado, os orcs, não atravessa).</summary>
            [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public NativeHashSet<int3> FireWall;
            /// <summary>H4-4: a água (a poça do pântano atrasa o passo); sem ela, o job lê 0.</summary>
            [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] public BufferLookup<WaterCell> WaterCells;
            public byte HasWater;

            public VoxelReader Open() => new VoxelReader
            {
                _config = Config, _loaded = Loaded, _blocks = Blocks, _objects = Objects,
                _passable = Passable, _barriers = Barriers, Barred = Barred, Roads = Roads, _jobCells = Cells, _inJob = 1, _lava = Lava, _fireWall = FireWall,
                _jobWater = WaterCells, _hasJobWater = HasWater,
            };
        }

        public JobView ForJobs(BufferLookup<VoxelCell> cells) => new JobView
        {
            Config = _config, Loaded = _loaded, Blocks = _blocks, Objects = _objects,
            Passable = _passable, Barriers = _barriers, Barred = Barred, Roads = Roads, Cells = cells, Lava = _lava, FireWall = _fireWall
        };

        /// <summary>H4-4: o mesmo, com a água (o passo na poça).</summary>
        public JobView ForJobs(BufferLookup<VoxelCell> cells, BufferLookup<WaterCell> water)
        {
            JobView view = ForJobs(cells);
            view.WaterCells = water;
            view.HasWater = 1;
            return view;
        }
        [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] BufferLookup<WaterCell> _jobWater;
        byte _hasJobWater;
        [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] NativeHashMap<int3, LavaCell> _lava;
        [Unity.Collections.LowLevel.Unsafe.NativeDisableContainerSafetyRestriction] NativeHashSet<int3> _fireWall;

        /// <summary>H4-6: o muro de chamas aceso, para quem é barrado (os orcs).</summary>
        public bool IsFireWall(int3 voxel) => Barred && _fireWall.IsCreated && !_fireWall.IsEmpty && _fireWall.Contains(voxel);

        /// <summary>H4-6: há lava nesta célula (ninguém escolhe caminho por ela).</summary>
        public bool IsLava(int3 voxel) => _lava.IsCreated && !_lava.IsEmpty && _lava.ContainsKey(voxel);
        VoxelWorldConfig _config;
        NativeHashMap<int3, Entity> _loaded;
        BlobAssetReference<BlockDefinitionsBlob> _blocks;
        // Placed objects (machines, workshops, furniture): voxel to the part that reserves it.
        // Read only; a native map, so it can go into a job as [ReadOnly] with the rest of the walk.
        NativeHashMap<int3, Entity> _objects;
        NativeHashSet<int3> _passable, _barriers;
        // The last few subchunks read (a walk or a tool keeps crossing subchunk borders): eight
        // slots, one for each corner of a 2 x 2 x 2 block of subchunks, so neighbours never evict
        // each other. Only valid until a structural change, which bumps EntityOrderVersion.
        struct Cached
        {
            public int3 Sub;
            public DynamicBuffer<VoxelCell> Cells;
            public int Order, Epoch;
            public byte Valid;
        }
        FixedList4096Bytes<Cached> _cache;

        public VoxelWorldConfig Config => _config;
        /// <summary>The world has roads (see RoadIndex).</summary>
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)] public bool Roads;

        /// <summary>A reader of blocks only (no placed objects, no roads), from what a system
        /// already holds: no queries, so Burst-compiled code can make one.</summary>
        public static VoxelReader Blocks(EntityManager em, in VoxelWorldConfig config, NativeHashMap<int3, Entity> loaded,
            BlobAssetReference<BlockDefinitionsBlob> blocks) => new VoxelReader
        {
            _em = em,
            _config = config,
            _loaded = loaded,
            _blocks = blocks,
        };

        public static VoxelReader Create(EntityManager em)
        {
            using var configQuery = Lookup.Of<VoxelWorldConfig>(em);
            using var stateQuery = Lookup.Of<VoxelWorldState>(em);
            using var registryQuery = Lookup.Of<BlockRegistry>(em);
            using var objectsQuery = Lookup.Of<Mechanics.MechanicsState>(em);
            using var lavaQuery = Lookup.Of<LavaState>(em);
            using var wallQuery = Lookup.Of<Hearth.Village.FireWallState>(em);
            return new VoxelReader
            {
                _em = em,
                _config = configQuery.GetSingleton<VoxelWorldConfig>(),
                _loaded = stateQuery.GetSingleton<VoxelWorldState>().LoadedSubchunks,
                _blocks = registryQuery.GetSingleton<BlockRegistry>().Value,
                _objects = objectsQuery.IsEmpty ? default : objectsQuery.GetSingleton<Mechanics.MechanicsState>().Occupancy,
                _passable = objectsQuery.IsEmpty ? default : objectsQuery.GetSingleton<Mechanics.MechanicsState>().Passable,
                _barriers = objectsQuery.IsEmpty ? default : objectsQuery.GetSingleton<Mechanics.MechanicsState>().Barriers,
                Roads = RoadIndex.Has(em),
                _lava = lavaQuery.IsEmpty ? default : lavaQuery.GetSingleton<LavaState>().Cells,
                _fireWall = wallQuery.IsEmpty ? default : wallQuery.GetSingleton<Hearth.Village.FireWallState>().Cells,
            };
        }

        /// <summary>O mundo tem a tabela dos objetos colocados (o jogo sempre tem).</summary>
        public bool HasObjectTable => _objects.IsCreated;

        /// <summary>Is this voxel reserved by a placed object (a machine, workshop or piece of furniture)?
        /// Objects are not blocks: they never make a voxel solid, but nobody walks through them.</summary>
        public bool HasObject(int3 voxel) => _objects.IsCreated && !_objects.IsEmpty && _objects.ContainsKey(voxel)
            && (!(_passable.IsCreated && _passable.Contains(voxel)) || IsBarrier(voxel)); // a door: held, but walked through

        /// <summary>Set for raiders: doors and gates stand in their way until forced.</summary>
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.U1)] public bool Barred;

        /// <summary>A shut door or gate, to whoever is barred by them.</summary>
        public bool IsBarrier(int3 voxel) => Barred && _barriers.IsCreated && _barriers.Contains(voxel);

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
            int order = _inJob != 0 ? 0 : _em.EntityOrderVersion;
            int epoch = _inJob != 0 ? 0 : s_epoch.Data;
            if (_cache.Length == 0) _cache.Length = 8;
            int slot = (sub.x & 1) | ((sub.y & 1) << 1) | ((sub.z & 1) << 2);
            ref Cached c = ref _cache.ElementAt(slot);
            if (c.Valid == 0 || !c.Sub.Equals(sub) || c.Order != order || c.Epoch != epoch)
            {
                if (!_loaded.TryGetValue(sub, out Entity entity)) return BlockIds.Air;
                if (_inJob != 0) c.Cells = _jobCells[entity];
                else
                {
                    if (!_em.Exists(entity)) return BlockIds.Air;
                    c.Cells = _em.GetBuffer<VoxelCell>(entity, true);
                }
                c.Sub = sub;
                c.Order = order;
                c.Epoch = epoch;
                c.Valid = 1;
            }
            return c.Cells[VoxelMath.LocalIndex(voxel - sub * _config.SubchunkSize, _config.SubchunkSize)].Block;
        }

        /// <summary>How much water stands in a loaded voxel (0 if none, unloaded or the subchunk has no water layer).</summary>
        public byte Water(int3 voxel)
        {
            if (_inJob != 0)
            {
                if (_hasJobWater == 0 || !Locate(voxel, out Entity e, out int i) || !_jobWater.HasBuffer(e)) return 0;
                DynamicBuffer<WaterCell> w = _jobWater[e];
                return i < w.Length ? w[i].Amount : (byte)0;
            }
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
