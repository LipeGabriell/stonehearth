using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// Finite water as a cellular simulation over the loaded voxels.
    ///
    /// Each voxel holds 0..Water.Max units. Each step, every active cell first lets its water
    /// fall into the cell below (as much as fits), then shares with lateral face neighbours that
    /// hold at least two units less, splitting the difference with all of them. Units move from
    /// one cell to another and are never created or destroyed, except by springs (which top up
    /// their own voxel at a limited rate) and the sea (which swallows water that falls into it).
    /// Neighbours are face neighbours only: water never crosses a corner.
    ///
    /// Only active cells are processed; a cell that moved nothing falls asleep, and any change
    /// wakes the cell and its six neighbours. Generated water (rivers, sea) starts asleep, so an
    /// untouched world costs nothing. Unloaded subchunks act as walls.
    ///
    /// Known limits of this first version: there is no current, so water does not travel along
    /// a flat river channel; water edits are not saved yet; displaced water is pushed up one
    /// voxel or lost.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(VoxelEditSystem))]
    public partial struct WaterSimulationSystem : ISystem
    {
        Entity _entity;
        WaterState _owned;
        bool _springsBuilt;
        /// <summary>How many springs are the rivers' heads (those after are dams').</summary>
        int _heads;
        double _pendingSteps;
        BufferLookup<VoxelCell> _cells;
        BufferLookup<WaterCell> _water;
        ComponentLookup<WaterMeshDirty> _dirty;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<VoxelWorldConfig>();
            state.RequireForUpdate<VoxelWorldState>();
            state.RequireForUpdate<BlockRegistry>();
            state.RequireForUpdate<WorldMapData>();

            _owned = new WaterState
            {
                Active = new NativeParallelHashSet<int3>(4096, Allocator.Persistent),
                Springs = new NativeList<WaterSpring>(64, Allocator.Persistent),
                FlowProbes = new NativeParallelHashMap<int3, int>(64, Allocator.Persistent),
            };
            _entity = state.EntityManager.CreateEntity(typeof(WaterState), typeof(WaterSettings));
            state.EntityManager.SetName(_entity, "WaterSimulation");
            state.EntityManager.SetComponentData(_entity, _owned);
            state.EntityManager.SetComponentData(_entity, WaterSettings.Default);

            _cells = state.GetBufferLookup<VoxelCell>(true);
            _water = state.GetBufferLookup<WaterCell>();
            _dirty = state.GetComponentLookup<WaterMeshDirty>();
        }

        public void OnDestroy(ref SystemState state)
        {
            if (_owned.Active.IsCreated) _owned.Active.Dispose();
            if (_owned.Springs.IsCreated) _owned.Springs.Dispose();
            if (_owned.FlowProbes.IsCreated) _owned.FlowProbes.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            var world = SystemAPI.GetSingleton<VoxelWorldState>();
            var registry = SystemAPI.GetSingleton<BlockRegistry>();
            var map = SystemAPI.GetSingleton<WorldMapData>().Map;
            var settings = state.EntityManager.GetComponentData<WaterSettings>(_entity);
            var waterState = state.EntityManager.GetComponentData<WaterState>(_entity);

            if (!_springsBuilt)
            {
                BuildSprings(TerrainContext.For(config.Seed, map), _owned.Springs);
                _heads = _owned.Springs.Length;
                _springsBuilt = true;
            }
            // Springs from a save (dams), after the rivers' own.
            if (world.PendingSprings.IsCreated && world.PendingSprings.Length > 0)
            {
                for (int i = 0; i < world.PendingSprings.Length; i++)
                {
                    WaterSpring spring = world.PendingSprings[i];
                    bool there = false;
                    for (int j = 0; j < _owned.Springs.Length; j++) there |= _owned.Springs[j].Voxel.Equals(spring.Voxel);
                    if (!there) _owned.Springs.Add(spring);
                }
                world.PendingSprings.Clear();
            }

            _cells.Update(ref state);
            _water.Update(ref state);
            _dirty.Update(ref state);
            var access = new WaterAccess
            {
                Loaded = world.LoadedSubchunks,
                Cells = _cells,
                Water = _water,
                Dirty = _dirty,
                Changed = world.WaterChanged,
                Blocks = registry.Value,
                Map = map,
                Config = config,
            };

            // Requests first: tools and tests setting water directly.
            Entity worldEntity = SystemAPI.GetSingletonEntity<VoxelWorldState>();
            DynamicBuffer<WaterEditRequest> edits = state.EntityManager.GetBuffer<WaterEditRequest>(worldEntity);
            for (int i = 0; i < edits.Length; i++)
            {
                WaterEditRequest edit = edits[i];
                if (!access.IsOpen(edit.Voxel)) continue;
                access.Set(edit.Voxel, (byte)math.min((int)edit.Amount, Water.Max));
                WaterAccess.Wake(_owned.Active, edit.Voxel);
            }
            edits.Clear();

            int steps;
            if (settings.FixedStepsPerUpdate > 0)
            {
                steps = settings.FixedStepsPerUpdate;
            }
            else
            {
                _pendingSteps += SystemAPI.Time.DeltaTime * settings.StepsPerSecond;
                steps = (int)math.min(math.floor(_pendingSteps), 4); // never more than 4 per frame
                _pendingSteps -= math.floor(_pendingSteps);
            }

            for (int s = 0; s < steps; s++)
            {
                new WaterStepJob
                {
                    Access = access,
                    Active = _owned.Active,
                    Springs = _owned.Springs,
                    Probes = _owned.FlowProbes,
                    MaxCells = settings.MaxCellsPerStep,
                    Step = waterState.Step,
                    SpringFactor = math.saturate(1f - settings.SpringSlowdown),
                }.Run();
                waterState.Step++;
            }
            waterState.Active = _owned.Active;
            waterState.Springs = _owned.Springs;
            waterState.HeadSprings = _heads;
            waterState.FlowProbes = _owned.FlowProbes;
            state.EntityManager.SetComponentData(_entity, waterState);
        }

        /// <summary>A spring at the head of every river: where its channel starts, at its water surface.</summary>
        static void BuildSprings(in TerrainContext ctx, NativeList<WaterSpring> springs)
        {
            springs.Clear();
            WorldMap map = ctx.Map;
            var hasUpstream = new NativeArray<bool>(map.Height.Length, Allocator.Temp);
            for (int i = 0; i < map.Height.Length; i++)
                if (map.IsRiver(i)) hasUpstream[map.Downstream[i]] = true;

            for (int i = 0; i < map.Height.Length; i++)
            {
                if (!map.IsRiver(i) || hasUpstream[i]) continue;
                var p = (int2)math.floor(TerrainGenerator.RiverPoint(map.CellOfIndex(i), ctx.SeedOffset));
                if (map.Blocks.Made) p = (int2)math.floor(map.RiverAt[i]);
                TerrainColumn column = TerrainGenerator.Column(p.x, p.y, ctx);
                // Na geração nova o canal não passa pelo ponto sorteado da célula: a primeira coluna de água dela.
                if (!column.HasWater && map.Blocks.Made)
                {
                    int2 corner = map.CellOfIndex(i) * WorldMap.CellSize;
                    for (int k = 0; k < WorldMap.CellSize * WorldMap.CellSize && !column.HasWater; k++)
                    {
                        p = corner + new int2(k % WorldMap.CellSize, k / WorldMap.CellSize);
                        column = TerrainGenerator.Column(p.x, p.y, ctx);
                    }
                }
                if (!column.HasWater) continue;
                springs.Add(new WaterSpring { Voxel = new int3(p.x, column.WaterTop, p.y), RatePerStep = 4 }); // half a voxel a second at 8 steps/s
            }
        }
    }

    /// <summary>Reads and writes water and solidity of world voxels across loaded subchunks.</summary>
    public struct WaterAccess
    {
        [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
        [ReadOnly] public BufferLookup<VoxelCell> Cells;
        public BufferLookup<WaterCell> Water;
        public ComponentLookup<WaterMeshDirty> Dirty;
        /// <summary>Subchunks whose water changed (VoxelWorldState.WaterChanged).</summary>
        public NativeParallelHashSet<int3> Changed;
        [ReadOnly] public BlobAssetReference<BlockDefinitionsBlob> Blocks;
        [ReadOnly] public WorldMap Map;
        public VoxelWorldConfig Config;

        bool Locate(int3 voxel, out Entity entity, out int index)
        {
            entity = Entity.Null;
            index = 0;
            if (!VoxelMath.IsVoxelInWorld(voxel, Config)) return false;
            int3 sub = VoxelMath.WorldToSubchunk(voxel, Config.SubchunkSize);
            if (!Loaded.TryGetValue(sub, out entity)) return false;
            index = VoxelMath.LocalIndex(voxel - sub * Config.SubchunkSize, Config.SubchunkSize);
            return true;
        }

        /// <summary>Loaded and not solid: water can be there.</summary>
        public bool IsOpen(int3 voxel)
        {
            if (!Locate(voxel, out Entity entity, out int index)) return false;
            ushort block = Cells[entity][index].Block;
            ref BlockDefinitionsBlob blocks = ref Blocks.Value;
            return block < blocks.Blocks.Length && !blocks.Blocks[block].IsSolid;
        }

        /// <summary>The sea: below its surface over the map's sea cells. Always full; swallows water that falls in.</summary>
        public bool IsSea(int3 voxel)
        {
            if (voxel.y > WorldMap.SeaWaterTop) return false;
            int2 cell = WorldMap.CellOf(voxel.xz);
            return Map.InBounds(cell) && Map.IsSea(Map.Index(cell));
        }

        public byte Get(int3 voxel)
        {
            if (!Locate(voxel, out Entity entity, out int index)) return 0;
            DynamicBuffer<WaterCell> water = Water[entity];
            return water.Length == 0 ? (byte)0 : water[index].Amount;
        }

        public void Set(int3 voxel, byte amount)
        {
            if (!Locate(voxel, out Entity entity, out int index)) return;
            DynamicBuffer<WaterCell> water = Water[entity];
            if (water.Length == 0)
            {
                if (amount == 0) return;
                water.Resize(Config.SubchunkVolume, NativeArrayOptions.ClearMemory);
            }
            if (water[index].Amount == amount) return;
            water[index] = new WaterCell { Amount = amount };

            Dirty.SetComponentEnabled(entity, true);
            // A change on a border also changes which water faces the neighbour shows.
            int3 sub = VoxelMath.WorldToSubchunk(voxel, Config.SubchunkSize);
            if (Changed.IsCreated) Changed.Add(sub);
            int3 local = voxel - sub * Config.SubchunkSize;
            int3 size = Config.SubchunkSize;
            for (int axis = 0; axis < 3; axis++)
            {
                if (local[axis] == 0) MarkDirty(sub, axis, -1);
                if (local[axis] == size[axis] - 1) MarkDirty(sub, axis, 1);
            }
        }

        void MarkDirty(int3 sub, int axis, int sign)
        {
            sub[axis] += sign;
            if (Loaded.TryGetValue(sub, out Entity neighbour))
                Dirty.SetComponentEnabled(neighbour, true);
        }

        public static void Wake(NativeParallelHashSet<int3> active, int3 voxel)
        {
            active.Add(voxel);
            active.Add(voxel + new int3(1, 0, 0));
            active.Add(voxel + new int3(-1, 0, 0));
            active.Add(voxel + new int3(0, 1, 0));
            active.Add(voxel + new int3(0, -1, 0));
            active.Add(voxel + new int3(0, 0, 1));
            active.Add(voxel + new int3(0, 0, -1));
        }
    }

    [BurstCompile]
    struct WaterStepJob : IJob
    {
        public WaterAccess Access;
        public NativeParallelHashSet<int3> Active;
        [ReadOnly] public NativeList<WaterSpring> Springs;
        public NativeParallelHashMap<int3, int> Probes;
        public int MaxCells;
        public long Step;
        /// <summary>The share of their rate the springs give now (the weather's dryness).</summary>
        public float SpringFactor;

        public void Execute()
        {
            // Springs top up their voxel, never past full. A weakened spring gives the fraction of its
            // rate spread over the steps (whole units, the same total over time).
            for (int i = 0; i < Springs.Length; i++)
            {
                WaterSpring spring = Springs[i];
                if (!Access.IsOpen(spring.Voxel)) continue;
                int amount = Access.Get(spring.Voxel);
                if (amount >= Water.Max) continue;
                double rate = spring.RatePerStep * (double)SpringFactor;
                int add = (int)(math.floor((Step + 1) * rate) - math.floor(Step * rate));
                if (add <= 0) continue;
                Access.Set(spring.Voxel, (byte)math.min(Water.Max, amount + add));
                WaterAccess.Wake(Active, spring.Voxel);
            }

            // H4-6: o passo é o comum (FluidStep), com os números da água; a lava usa o mesmo.
            var cells = new WaterCells { Access = Access, Probes = Probes };
            FluidStep.Run(ref cells, Active, Step, MaxCells, FluidRules.Water);
        }
    }

    /// <summary>A água vista pelo passo comum: o mar engole, e o que cai conta nas rodas d'água.</summary>
    struct WaterCells : IFluidCells
    {
        public WaterAccess Access;
        public NativeParallelHashMap<int3, int> Probes;

        public bool IsOpen(int3 voxel) => Access.IsOpen(voxel);
        public bool IsSea(int3 voxel) => Access.IsSea(voxel);
        public byte Get(int3 voxel) => Access.Get(voxel);
        public void Set(int3 voxel, byte amount) => Access.Set(voxel, amount);

        public void Fell(int3 p, int amount)
        {
            if (Probes.TryGetValue(p, out int counted))
                Probes[p] = counted + amount;
        }

        public void IntoSea(int3 p, int amount) { } // o mar engole a água
    }
}
