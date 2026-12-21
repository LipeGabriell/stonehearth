using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// A lava (H4-6, Parte A): o mesmo passo da água (<see cref="FluidStep"/>) com os números da lava
    /// (1 passo por segundo, 12 de diferença para andar de lado, 2 048 células por passo), as bocas
    /// que repõem, e o que a lava faz ao que toca: queima a madeira a até 1 bloco (arde 10 s e
    /// some), vira obsidiana ao encontrar água e basalto ao cair no mar, derrete gelo e neve,
    /// seca a lavoura e a grama. Lava rasa e parada vira basalto em 1 dia; lava cheia parada cria
    /// crosta em 3. Só se mexe em subchunk carregado; fora fica parada como estava.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(WaterSimulationSystem))]
    public partial struct LavaSimulationSystem : ISystem
    {
        Entity _entity;
        LavaState _owned;
        double _pendingSteps;
        NativeHashSet<int3> _pendingSolid;
        NativeList<int3> _touched;
        NativeList<VoxelEditRequest> _edits;
        BufferLookup<VoxelCell> _cells;
        BufferLookup<WaterCell> _water;
        ComponentLookup<WaterMeshDirty> _waterDirty;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<VoxelWorldConfig>();
            state.RequireForUpdate<VoxelWorldState>();
            state.RequireForUpdate<BlockRegistry>();
            state.RequireForUpdate<WorldMapData>();
            _owned = new LavaState
            {
                Cells = new NativeHashMap<int3, LavaCell>(1024, Allocator.Persistent),
                Active = new NativeParallelHashSet<int3>(1024, Allocator.Persistent),
                Vents = new NativeList<LavaVent>(8, Allocator.Persistent),
                Burning = new NativeHashMap<int3, LavaBurning>(64, Allocator.Persistent),
                Events = new NativeList<LavaEvent>(64, Allocator.Persistent),
                Changed = new NativeParallelHashSet<int3>(64, Allocator.Persistent),
                Requests = new NativeList<LavaRequest>(16, Allocator.Persistent),
                Melted = new NativeList<int3>(16, Allocator.Persistent),
            };
            _pendingSolid = new NativeHashSet<int3>(64, Allocator.Persistent);
            _touched = new NativeList<int3>(256, Allocator.Persistent);
            _edits = new NativeList<VoxelEditRequest>(64, Allocator.Persistent);
            _entity = state.EntityManager.CreateEntity(typeof(LavaState), typeof(LavaSettings));
            state.EntityManager.SetName(_entity, "LavaSimulation");
            state.EntityManager.SetComponentData(_entity, _owned);
            state.EntityManager.SetComponentData(_entity, LavaSettings.Default);
            _cells = state.GetBufferLookup<VoxelCell>(true);
            _water = state.GetBufferLookup<WaterCell>();
            _waterDirty = state.GetComponentLookup<WaterMeshDirty>();
        }

        public void OnDestroy(ref SystemState state)
        {
            if (_owned.Cells.IsCreated) _owned.Cells.Dispose();
            if (_owned.Active.IsCreated) _owned.Active.Dispose();
            if (_owned.Vents.IsCreated) _owned.Vents.Dispose();
            if (_owned.Burning.IsCreated) _owned.Burning.Dispose();
            if (_owned.Events.IsCreated) _owned.Events.Dispose();
            if (_owned.Changed.IsCreated) _owned.Changed.Dispose();
            if (_owned.Requests.IsCreated) _owned.Requests.Dispose();
            if (_owned.Melted.IsCreated) _owned.Melted.Dispose();
            if (_pendingSolid.IsCreated) _pendingSolid.Dispose();
            if (_touched.IsCreated) _touched.Dispose();
            if (_edits.IsCreated) _edits.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            EntityManager em = state.EntityManager;
            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            var world = SystemAPI.GetSingleton<VoxelWorldState>();
            var registry = SystemAPI.GetSingleton<BlockRegistry>();
            WorldMap map = SystemAPI.GetSingleton<WorldMapData>().Map;
            LavaSettings settings = em.GetComponentData<LavaSettings>(_entity);
            LavaState lava = em.GetComponentData<LavaState>(_entity);
            float sps = math.max(0.01f, settings.StepsPerSecond);

            // O relógio: o do mundo quando há colônia; sem ela (testes do mundo), os passos.
            bool hasTime = SystemAPI.TryGetSingleton(out Hearth.Village.WorldTime time);
            double Clock(long step) => hasTime ? time.Seconds : step / (double)sps;
            lava.Now = Clock(lava.Step);

            // A lava gerada do vulcão (uma vez; um save a traz pronta).
            if (!lava.Seeded)
            {
                if (map.Volcano.Has) VolcanoLava.Seed(map.Volcano, TerrainContext.For(config.Seed, map), _owned.Cells, _owned.Vents, _owned.Active, lava.Now, config.SubchunkSize, _owned.Changed);
                lava.Seeded = true;
            }

            _cells.Update(ref state);
            _water.Update(ref state);
            _waterDirty.Update(ref state);
            bool hasWater = SystemAPI.TryGetSingleton(out WaterState waterState);
            var waterAccess = new WaterAccess
            {
                Loaded = world.LoadedSubchunks, Cells = _cells, Water = _water, Dirty = _waterDirty,
                Changed = world.WaterChanged, Blocks = registry.Value, Map = map, Config = config,
            };

            // Sem quem leia os acontecimentos (um mundo sem colônia), eles não se acumulam.
            if (_owned.Events.Length > 4096) _owned.Events.Clear();
            int eventsStart = _owned.Events.Length;

            // Os pedidos primeiro (ferramentas, testes, o Mago).
            for (int i = 0; i < _owned.Requests.Length; i++)
                Apply(_owned.Requests[i], ref lava, waterAccess, config);
            _owned.Requests.Clear();

            int steps;
            if (settings.FixedStepsPerUpdate > 0) steps = settings.FixedStepsPerUpdate;
            else
            {
                float dt = SystemAPI.Time.DeltaTime;
                if (SystemAPI.TryGetSingleton(out Hearth.Voxels.Construction.ColonyClock clock)) dt = clock.DeltaTime(dt);
                _pendingSteps += dt * sps;
                steps = (int)math.min(math.floor(_pendingSteps), 4);
                _pendingSteps -= math.floor(_pendingSteps);
            }

            var job = new LavaStepJob
            {
                Cells = _owned.Cells, Active = _owned.Active, Vents = _owned.Vents, Changed = _owned.Changed,
                PendingSolid = _pendingSolid, Touched = _touched, Edits = _edits, Events = _owned.Events,
                Loaded = world.LoadedSubchunks, Blocks = _cells, Registry = registry.Value, Map = map, Config = config,
                MaxCells = settings.MaxCellsPerStep,
            };
            for (int s = 0; s < steps; s++)
            {
                job.Step = lava.Step;
                job.Now = Clock(lava.Step);
                job.Run();
                lava.Step++;
            }
            lava.Now = Clock(lava.Step);

            // O que a lava toca: as células que acabaram de receber lava e uma fatia de todas por vez.
            new LavaReactJob
            {
                Cells = _owned.Cells, Touched = _touched, Burning = _owned.Burning, Edits = _edits, Events = _owned.Events,
                Melted = _owned.Melted, PendingSolid = _pendingSolid, Changed = _owned.Changed, Active = _owned.Active,
                Loaded = world.LoadedSubchunks, Blocks = _cells, Water = _water, Map = map, Config = config,
                Now = lava.Now, Sweep = lava.SweepCursor, SweepCount = steps > 0 ? LavaRules.SweepPerStep * steps : 0,
                Volcano = map.Volcano,
                DoCool = lava.Now >= lava.NextCoolLook,
            }.Run();
            if (steps > 0) lava.SweepCursor += LavaRules.SweepPerStep * steps;
            if (lava.Now >= lava.NextCoolLook) lava.NextCoolLook = lava.Now + LavaRules.CoolLookSeconds;
            _touched.Clear();

            // A água que a lava apagou (obsidiana) e o gelo derretido que virou água.
            if (hasWater) ClearWaterAndMelt(eventsStart, waterAccess, waterState);

            // As edições vão ao sistema de edição (aplicadas na próxima atualização dele).
            if (_edits.Length > 0)
            {
                Entity worldEntity = SystemAPI.GetSingletonEntity<VoxelWorldState>();
                DynamicBuffer<VoxelEditRequest> requests = em.GetBuffer<VoxelEditRequest>(worldEntity);
                for (int i = 0; i < _edits.Length; i++) requests.Add(_edits[i]);
                _edits.Clear();
            }
            _pendingSolid.Clear();

            lava.Cells = _owned.Cells; lava.Active = _owned.Active; lava.Vents = _owned.Vents; lava.Burning = _owned.Burning;
            lava.Events = _owned.Events; lava.Changed = _owned.Changed; lava.Requests = _owned.Requests; lava.Melted = _owned.Melted;
            em.SetComponentData(_entity, lava);
        }

        void Apply(in LavaRequest r, ref LavaState lava, WaterAccess water, in VoxelWorldConfig config)
        {
            switch (r.Kind)
            {
                case LavaRequestKind.Set:
                {
                    if (r.Amount == 0) { _owned.Cells.Remove(r.Voxel); }
                    else
                    {
                        if (!water.IsOpen(r.Voxel)) return;
                        _owned.Cells[r.Voxel] = new LavaCell { Amount = r.Amount, Fed = lava.Now, Moved = lava.Now };
                        _touched.Add(r.Voxel);
                    }
                    FluidStep.Wake(_owned.Active, r.Voxel);
                    _owned.Changed.Add(VoxelMath.WorldToSubchunk(r.Voxel, config.SubchunkSize));
                    return;
                }
                case LavaRequestKind.Solidify:
                {
                    var gone = new NativeList<int3>(64, Allocator.Temp);
                    foreach (KVPair<int3, LavaCell> pair in _owned.Cells)
                        if (math.distance((float3)pair.Key, (float3)r.Voxel) <= r.Radius + 0.01f) gone.Add(pair.Key);
                    for (int i = 0; i < gone.Length; i++)
                    {
                        _owned.Cells.Remove(gone[i]);
                        _edits.Add(new VoxelEditRequest { Voxel = gone[i], Block = BlockIds.Basalt });
                        _owned.Events.Add(new LavaEvent { Voxel = gone[i], Was = BlockIds.Air, Kind = LavaEventKind.Basalt });
                        _owned.Changed.Add(VoxelMath.WorldToSubchunk(gone[i], config.SubchunkSize));
                        FluidStep.Wake(_owned.Active, gone[i]);
                    }
                    gone.Dispose();
                    return;
                }
                case LavaRequestKind.OpenVent:
                    for (int i = 0; i < _owned.Vents.Length; i++)
                    {
                        LavaVent v = _owned.Vents[i];
                        if (v.Always || math.distance((float3)v.Voxel, (float3)r.Voxel) > r.Radius + 0.01f) continue;
                        v.Until = math.max(v.Until, r.Until);
                        _owned.Vents[i] = v;
                    }
                    return;
                case LavaRequestKind.AddVent:
                    _owned.Vents.Add(new LavaVent
                    {
                        Voxel = r.Voxel, RatePerStep = r.Amount > 0 ? r.Amount : LavaRules.OpenVentRate,
                        Always = r.Until < 0, Until = math.max(0, r.Until),
                    });
                    return;
                case LavaRequestKind.Ignite:
                {
                    if (!TryBlock(water, r.Voxel, out ushort block) || !Lava.Burns(block) || _owned.Burning.ContainsKey(r.Voxel)) return;
                    _owned.Burning[r.Voxel] = new LavaBurning { Voxel = r.Voxel, Until = lava.Now + LavaRules.BurnSeconds, Block = block };
                    _owned.Changed.Add(VoxelMath.WorldToSubchunk(r.Voxel, config.SubchunkSize));
                    return;
                }
            }
        }

        static bool TryBlock(in WaterAccess w, int3 voxel, out ushort block)
        {
            block = BlockIds.Air;
            if (!VoxelMath.IsVoxelInWorld(voxel, w.Config)) return false;
            int3 sub = VoxelMath.WorldToSubchunk(voxel, w.Config.SubchunkSize);
            if (!w.Loaded.TryGetValue(sub, out Entity e)) return false;
            block = w.Cells[e][VoxelMath.LocalIndex(voxel - sub * w.Config.SubchunkSize, w.Config.SubchunkSize)].Block;
            return true;
        }

        /// <summary>A água que tocou lava some (ela virou obsidiana); o gelo derretido vira água quando é ar.</summary>
        void ClearWaterAndMelt(int eventsStart, WaterAccess water, in WaterState waterState)
        {
            for (int i = eventsStart; i < _owned.Events.Length; i++)
            {
                LavaEvent e = _owned.Events[i];
                if (e.Kind != LavaEventKind.Obsidian) continue;
                water.Set(e.Voxel, 0);
                for (int d = 0; d < 6; d++)
                {
                    int3 n = e.Voxel + Face(d);
                    if (water.IsSea(n) || water.Get(n) == 0) continue;
                    water.Set(n, 0);
                    WaterAccess.Wake(waterState.Active, n);
                }
            }
            for (int i = _owned.Melted.Length - 1; i >= 0; i--)
            {
                int3 m = _owned.Melted[i];
                if (!TryBlock(water, m, out ushort block)) { _owned.Melted.RemoveAtSwapBack(i); continue; }
                if (block != BlockIds.Air) continue; // a edição ainda não chegou
                water.Set(m, Water.Max);
                WaterAccess.Wake(waterState.Active, m);
                _owned.Melted.RemoveAtSwapBack(i);
            }
        }

        static int3 Face(int d) => d switch
        {
            0 => new int3(1, 0, 0), 1 => new int3(-1, 0, 0), 2 => new int3(0, 1, 0),
            3 => new int3(0, -1, 0), 4 => new int3(0, 0, 1), _ => new int3(0, 0, -1),
        };
    }

    /// <summary>Lê blocos de subchunks carregados dentro de um job.</summary>
    public struct LavaWorld
    {
        [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
        [ReadOnly] public BufferLookup<VoxelCell> Blocks;
        [ReadOnly] public BlobAssetReference<BlockDefinitionsBlob> Registry;
        public VoxelWorldConfig Config;

        public bool TryBlock(int3 voxel, out ushort block)
        {
            block = BlockIds.Air;
            if (!VoxelMath.IsVoxelInWorld(voxel, Config)) return false;
            int3 sub = VoxelMath.WorldToSubchunk(voxel, Config.SubchunkSize);
            if (!Loaded.TryGetValue(sub, out Entity e)) return false;
            block = Blocks[e][VoxelMath.LocalIndex(voxel - sub * Config.SubchunkSize, Config.SubchunkSize)].Block;
            return true;
        }

        public bool IsSolidBlock(ushort block)
        {
            ref BlockDefinitionsBlob blocks = ref Registry.Value;
            return block < blocks.Blocks.Length && blocks.Blocks[block].IsSolid;
        }
    }

    /// <summary>A lava vista pelo passo comum: o mapa de células, o relógio e o que cai no mar (basalto).</summary>
    struct LavaCells : IFluidCells
    {
        public NativeHashMap<int3, LavaCell> Cells;
        public NativeHashSet<int3> PendingSolid;
        public NativeList<int3> Touched;
        public NativeList<VoxelEditRequest> Edits;
        public NativeList<LavaEvent> Events;
        public NativeParallelHashSet<int3> Changed;
        public LavaWorld World;
        public WorldMap Map;
        public double Now;

        public bool IsOpen(int3 voxel)
        {
            if (PendingSolid.Contains(voxel)) return false;
            if (!World.TryBlock(voxel, out ushort block)) return false;
            return !World.IsSolidBlock(block);
        }

        public bool IsSea(int3 voxel)
        {
            if (voxel.y > WorldMap.SeaWaterTop) return false;
            int2 cell = WorldMap.CellOf(voxel.xz);
            return Map.InBounds(cell) && Map.IsSea(Map.Index(cell));
        }

        public byte Get(int3 voxel) => Cells.TryGetValue(voxel, out LavaCell c) ? c.Amount : (byte)0;

        public void Set(int3 voxel, byte amount)
        {
            bool had = Cells.TryGetValue(voxel, out LavaCell c);
            if (had && c.Amount == amount) return;
            if (amount == 0)
            {
                if (had) Cells.Remove(voxel);
            }
            else
            {
                if (!had || amount > c.Amount) c.Fed = Now;
                if (!had) Touched.Add(voxel);
                c.Amount = amount;
                c.Moved = Now;
                Cells[voxel] = c;
            }
            Changed.Add(VoxelMath.WorldToSubchunk(voxel, World.Config.SubchunkSize));
        }

        public void Fell(int3 p, int amount) { }

        /// <summary>A lava que cai no mar vira basalto onde estava.</summary>
        public void IntoSea(int3 p, int amount)
        {
            if (!PendingSolid.Add(p)) return;
            Edits.Add(new VoxelEditRequest { Voxel = p, Block = BlockIds.Basalt });
            Events.Add(new LavaEvent { Voxel = p, Was = BlockIds.Air, Kind = LavaEventKind.Basalt });
        }
    }

    [BurstCompile]
    struct LavaStepJob : IJob
    {
        public NativeHashMap<int3, LavaCell> Cells;
        public NativeParallelHashSet<int3> Active;
        public NativeList<LavaVent> Vents;
        public NativeParallelHashSet<int3> Changed;
        public NativeHashSet<int3> PendingSolid;
        public NativeList<int3> Touched;
        public NativeList<VoxelEditRequest> Edits;
        public NativeList<LavaEvent> Events;
        [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
        [ReadOnly] public BufferLookup<VoxelCell> Blocks;
        [ReadOnly] public BlobAssetReference<BlockDefinitionsBlob> Registry;
        [ReadOnly] public WorldMap Map;
        public VoxelWorldConfig Config;
        public int MaxCells;
        public long Step;
        public double Now;

        public void Execute()
        {
            var cells = new LavaCells
            {
                Cells = Cells, PendingSolid = PendingSolid, Touched = Touched, Edits = Edits, Events = Events, Changed = Changed,
                World = new LavaWorld { Loaded = Loaded, Blocks = Blocks, Registry = Registry, Config = Config },
                Map = Map, Now = Now,
            };
            // As bocas abertas repõem a célula delas, nunca além de cheia.
            for (int i = 0; i < Vents.Length; i++)
            {
                LavaVent vent = Vents[i];
                if (!vent.Open(Now) || !cells.IsOpen(vent.Voxel)) continue;
                int amount = cells.Get(vent.Voxel);
                if (amount >= LavaRules.Max) continue;
                cells.Set(vent.Voxel, (byte)math.min(LavaRules.Max, amount + vent.RatePerStep));
                FluidStep.Wake(Active, vent.Voxel);
            }
            FluidStep.Run(ref cells, Active, Step, MaxCells, FluidRules.Lava);
        }
    }

    /// <summary>
    /// O que a lava faz ao que está em volta, e o que esfria: para cada célula que acabou de receber
    /// lava (e uma fatia das outras a cada passo), a água vira obsidiana, o mar basalto, a madeira a
    /// até 1 bloco pega fogo, o gelo e a neve derretem, a lavoura, a grama e as flores somem. A
    /// madeira em chamas some no fim dos 10 s. De tempo em tempo, a lava rasa parada vira basalto e
    /// a cheia parada ganha crosta.
    /// </summary>
    [BurstCompile]
    struct LavaReactJob : IJob
    {
        public NativeHashMap<int3, LavaCell> Cells;
        public NativeList<int3> Touched;
        public NativeHashMap<int3, LavaBurning> Burning;
        public NativeList<VoxelEditRequest> Edits;
        public NativeList<LavaEvent> Events;
        public NativeList<int3> Melted;
        public NativeHashSet<int3> PendingSolid;
        public NativeParallelHashSet<int3> Changed;
        public NativeParallelHashSet<int3> Active;
        [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
        [ReadOnly] public BufferLookup<VoxelCell> Blocks;
        [ReadOnly] public BufferLookup<WaterCell> Water;
        [ReadOnly] public WorldMap Map;
        public VoxelWorldConfig Config;
        public VolcanoSite Volcano;
        public double Now;
        public int Sweep, SweepCount;
        public bool DoCool;

        bool TryBlock(int3 voxel, out ushort block)
        {
            block = BlockIds.Air;
            if (!VoxelMath.IsVoxelInWorld(voxel, Config)) return false;
            int3 sub = VoxelMath.WorldToSubchunk(voxel, Config.SubchunkSize);
            if (!Loaded.TryGetValue(sub, out Entity e)) return false;
            block = Blocks[e][VoxelMath.LocalIndex(voxel - sub * Config.SubchunkSize, Config.SubchunkSize)].Block;
            return true;
        }

        byte WaterAt(int3 voxel)
        {
            if (!VoxelMath.IsVoxelInWorld(voxel, Config)) return 0;
            int3 sub = VoxelMath.WorldToSubchunk(voxel, Config.SubchunkSize);
            if (!Loaded.TryGetValue(sub, out Entity e) || !Water.HasBuffer(e)) return 0;
            DynamicBuffer<WaterCell> w = Water[e];
            int i = VoxelMath.LocalIndex(voxel - sub * Config.SubchunkSize, Config.SubchunkSize);
            return i < w.Length ? w[i].Amount : (byte)0;
        }

        bool IsSea(int3 voxel)
        {
            if (voxel.y > WorldMap.SeaWaterTop) return false;
            int2 cell = WorldMap.CellOf(voxel.xz);
            return Map.InBounds(cell) && Map.IsSea(Map.Index(cell));
        }

        static int3 Face(int d) => d switch
        {
            0 => new int3(1, 0, 0), 1 => new int3(-1, 0, 0), 2 => new int3(0, 1, 0),
            3 => new int3(0, -1, 0), 4 => new int3(0, 0, 1), _ => new int3(0, 0, -1),
        };

        void Edit(int3 voxel, ushort block) => Edits.Add(new VoxelEditRequest { Voxel = voxel, Block = block });

        void Solidify(int3 p, ushort block, LavaEventKind kind)
        {
            if (!PendingSolid.Add(p)) return;
            Cells.Remove(p);
            Edit(p, block);
            Events.Add(new LavaEvent { Voxel = p, Was = BlockIds.Air, Kind = kind });
            Changed.Add(VoxelMath.WorldToSubchunk(p, Config.SubchunkSize));
            FluidStep.Wake(Active, p);
        }

        public void Execute()
        {
            for (int i = 0; i < Touched.Length; i++) React(Touched[i]);
            if (SweepCount > 0 && Cells.Count > 0)
            {
                NativeArray<int3> keys = Cells.GetKeyArray(Allocator.Temp);
                int n = math.min(SweepCount, keys.Length);
                for (int k = 0; k < n; k++) React(keys[(int)((uint)(Sweep + k) % (uint)keys.Length)]);
                keys.Dispose();
            }
            Burn();
            if (DoCool) Cool();
        }

        void React(int3 p)
        {
            if (!Cells.TryGetValue(p, out LavaCell c) || c.Amount == 0 || PendingSolid.Contains(p)) return;
            if (!TryBlock(p, out ushort here)) return; // fora do carregado: parada
            // Mar: basalto. Água (na célula ou de face): obsidiana, e a água some.
            bool sea = IsSea(p), wet = WaterAt(p) > 0;
            for (int d = 0; d < 6 && !sea; d++)
            {
                int3 n = p + Face(d);
                if (IsSea(n)) sea = true;
                else if (WaterAt(n) > 0 && !Cells.ContainsKey(n)) wet = true;
            }
            if (sea) { Solidify(p, BlockIds.Basalt, LavaEventKind.Basalt); return; }
            if (wet) { Solidify(p, BlockIds.Obsidian, LavaEventKind.Obsidian); return; }

            // Flor, arbusto e cogumelo na própria célula somem; o chão vivo de baixo vira terra.
            if (Lava.Withers(here)) Edit(p, BlockIds.Air);
            int3 below = p + new int3(0, -1, 0);
            if (TryBlock(below, out ushort floor) && Lava.Scorches(floor)) Edit(below, BlockIds.Dirt);
            // Gelo e neve de face viram água.
            for (int d = 0; d < 6; d++)
            {
                int3 n = p + Face(d);
                if (!TryBlock(n, out ushort b) || !Lava.Melts(b) || PendingSolid.Contains(n)) continue;
                PendingSolid.Add(n);
                Edit(n, BlockIds.Air);
                Melted.Add(n);
            }
            // A madeira a até 1 bloco (e na própria célula: a escada) pega fogo.
            for (int y = -LavaRules.BurnReach; y <= LavaRules.BurnReach; y++)
            for (int z = -LavaRules.BurnReach; z <= LavaRules.BurnReach; z++)
            for (int x = -LavaRules.BurnReach; x <= LavaRules.BurnReach; x++)
            {
                int3 n = p + new int3(x, y, z);
                if (Burning.ContainsKey(n) || !TryBlock(n, out ushort b) || !Lava.Burns(b)) continue;
                Burning[n] = new LavaBurning { Voxel = n, Until = Now + LavaRules.BurnSeconds, Block = b };
                Changed.Add(VoxelMath.WorldToSubchunk(n, Config.SubchunkSize));
            }
        }

        void Burn()
        {
            if (Burning.Count == 0) return;
            NativeArray<LavaBurning> all = Burning.GetValueArray(Allocator.Temp);
            for (int i = 0; i < all.Length; i++)
            {
                LavaBurning b = all[i];
                if (b.Until > Now) continue;
                Burning.Remove(b.Voxel);
                Changed.Add(VoxelMath.WorldToSubchunk(b.Voxel, Config.SubchunkSize));
                if (!TryBlock(b.Voxel, out ushort now) || !Lava.Burns(now)) continue; // já não é madeira
                Edit(b.Voxel, BlockIds.Air);
                Events.Add(new LavaEvent { Voxel = b.Voxel, Was = now, Kind = LavaEventKind.Burned });
                FluidStep.Wake(Active, b.Voxel);
            }
            all.Dispose();
        }

        void Cool()
        {
            NativeArray<int3> keys = Cells.GetKeyArray(Allocator.Temp);
            for (int i = 0; i < keys.Length; i++)
            {
                int3 p = keys[i];
                if (!Cells.TryGetValue(p, out LavaCell c) || PendingSolid.Contains(p)) continue;
                if (!TryBlock(p, out _)) continue; // fora do carregado, fica como estava
                double day = Hearth.Village.WorldTime.DayLength;
                if (c.Amount <= LavaRules.ThinAmount && Now - c.Fed >= LavaRules.CoolDays * day)
                {
                    Solidify(p, BlockIds.Basalt, LavaEventKind.Basalt);
                    continue;
                }
                if (c.Amount < LavaRules.Max || Now - c.Moved < LavaRules.CrustDays * day) continue;
                // A boca da cratera mantém o lago vivo: sem crosta no interior da cratera.
                if (Volcano.Has && VolcanoShape.InCrater(Volcano, p)) continue;
                int3 up = p + new int3(0, 1, 0);
                if (Cells.ContainsKey(up) || !TryBlock(up, out ushort above) || above != BlockIds.Air || PendingSolid.Contains(up)) continue;
                PendingSolid.Add(up);
                Edit(up, BlockIds.Crust);
                Events.Add(new LavaEvent { Voxel = up, Was = BlockIds.Air, Kind = LavaEventKind.Crust });
            }
            keys.Dispose();
        }
    }
}
