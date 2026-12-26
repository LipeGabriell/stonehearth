using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Mechanics
{
    public enum PlaceError : byte
    {
        None,
        /// <summary>Big parts turn only in 90° steps.</summary>
        BadOrientation,
        NotLoaded,
        /// <summary>A voxel of the part is solid.</summary>
        Blocked,
        /// <summary>Another part is already there.</summary>
        Occupied,
        InvalidPart,
        LinkedPart,
        /// <summary>H3-1: só uma mesa do prefeito por assentamento.</summary>
        OnePerPlace,
        /// <summary>H4-6: o altar ígneo só a até 2 blocos de lava.</summary>
        NeedsLava,
        /// <summary>F-003: sem os blocos livres acima que a peça pede (PartCatalog.Headroom: o suporte com as lanças).</summary>
        LowCeiling = 10,
        /// <summary>H4-7: o astrolábio só a céu aberto (nada sólido acima dele).</summary>
        NeedsSky = 9,
        /// <summary>EXTRA-10: a peça de parede pede uma parede atrás dela.</summary>
        NeedsWall = 11,
        /// <summary>EXTRA-10: alto demais para alguém pendurar do chão.</summary>
        TooHigh = 12,
    }

    /// <summary>
    /// Mechanical power as an abstract network, not a physics simulation:
    ///  - parts connect through facing ports; networks are found again only when a part is
    ///    placed or removed;
    ///  - sources (cranks, water wheels) give power; machines with work ask for power; every
    ///    machine on a network gets the same share, supply / demand, capped at 1;
    ///  - a water wheel's power is the water that falls through it (flow times drop, measured by
    ///    the water simulation), times its efficiency, capped by the wheel;
    ///  - a machine works at its manual rate without power and up to its powered rate with full
    ///    power, in between with partial power.
    /// Placeholder until villagers exist: machines take inputs from and put outputs into the
    /// colony stock directly, and are assumed to be staffed.
    /// </summary>
    [UpdateInGroup(typeof(VoxelWorldSystemGroup))]
    [UpdateAfter(typeof(WaterSimulationSystem))]
    public partial class MechanicsSystem : SystemBase
    {
        /// <summary>Seconds over which a wheel's power follows the water.</summary>
        public const float WheelSmoothing = 1.5f;
        /// <summary>Visual speed of a network with all the power it needs, radians per second.</summary>
        public const float FullSpeed = 1.6f;

        Entity _entity;
        MechanicsState _owned;
        EntityQuery _parts;
        readonly Hearth.Village.StockBook _stocks = new Hearth.Village.StockBook();

        protected override void OnCreate()
        {
            _owned = new MechanicsState
            {
                Occupancy = new NativeHashMap<int3, Entity>(256, Allocator.Persistent),
                Passable = new NativeHashSet<int3>(16, Allocator.Persistent),
                Barriers = new NativeHashSet<int3>(16, Allocator.Persistent),
                Networks = new NativeList<NetworkInfo>(16, Allocator.Persistent),
            };
            _entity = EntityManager.CreateEntity(typeof(MechanicsState));
            EntityManager.SetName(_entity, "Mechanics");
            EntityManager.SetComponentData(_entity, _owned);
            _parts = GetEntityQuery(typeof(MechanicalPart));
            RequireForUpdate(_parts);
            Colony.Ensure(EntityManager);
        }

        protected override void OnDestroy()
        {
            if (_owned.Occupancy.IsCreated) _owned.Occupancy.Dispose();
            if (_owned.Passable.IsCreated) _owned.Passable.Dispose();
            if (_owned.Barriers.IsCreated) _owned.Barriers.Dispose();
            if (_owned.Networks.IsCreated) _owned.Networks.Dispose();
        }

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            Entity colony = Colony.Ensure(em);
            float dt = em.GetComponentData<ColonyClock>(colony).DeltaTime(SystemAPI.Time.DeltaTime);
            MechanicsState state = em.GetComponentData<MechanicsState>(_entity);
            if (state.Dirty)
            {
                RebuildNetworks();
                state.Dirty = false;
                em.SetComponentData(_entity, state);
            }

            using NativeArray<Entity> parts = _parts.ToEntityArray(Allocator.Temp);
            NativeList<NetworkInfo> networks = _owned.Networks;
            for (int n = 0; n < networks.Length; n++)
            {
                NetworkInfo info = networks[n];
                info.Supply = 0f;
                info.Demand = 0f;
                networks[n] = info;
            }

            // Sources.
            bool hasWater = SystemAPI.TryGetSingleton(out WaterState water);
            float stepsPerSecond = hasWater ? SystemAPI.GetSingleton<WaterSettings>().StepsPerSecond : 0f;
            var footprint = new NativeList<int3>(32, Allocator.Temp);
            foreach (Entity entity in parts)
            {
                if (!em.HasComponent<PowerSource>(entity)) continue;
                MechanicalPart part = em.GetComponentData<MechanicalPart>(entity);
                PowerSource source = em.GetComponentData<PowerSource>(entity);
                if (part.Kind == PartKind.WaterWheel)
                {
                    WaterWheel wheel = em.GetComponentData<WaterWheel>(entity);
                    if (hasWater)
                        ReadWheel(part, ref wheel, water, stepsPerSecond, footprint);
                    else
                        wheel.Smoothed = 0f;
                    em.SetComponentData(entity, wheel);
                    source.Output = math.min(source.Capacity, wheel.Smoothed);
                }
                else if (PartCatalog.IsWindmill(part.Kind))
                {
                    Windmill mill = em.GetComponentData<Windmill>(entity);
                    source.Output = ReadWindmill(em, part, ref mill, dt) * source.Capacity;
                    em.SetComponentData(entity, mill);
                }
                else
                {
                    source.Output = source.Capacity;
                }
                if (!IsBuilt(em, entity)) source.Output = 0f;
                em.SetComponentData(entity, source);
                AddTo(networks, part.Network, source.Output, 0f);
            }
            footprint.Dispose();

            // Machines: fetch inputs, then say whether they want power. With villagers doing the
            // work, the villager operating a machine marks it as having work instead.
            _stocks.Begin(em); // a machine works from its settlement's stock (BASE-3)
            bool villagers = em.HasComponent<Hearth.Village.ColonyRules>(colony)
                && em.GetComponentData<Hearth.Village.ColonyRules>(colony).VillagersDoTheWork;
            foreach (Entity entity in parts)
            {
                if (!em.HasComponent<Machine>(entity)) continue;
                Machine machine = em.GetComponentData<Machine>(entity);
                Recipe recipe = machine.Recipe;
                if (!villagers)
                {
                    Entity owner = _stocks.OwnerOf(em.GetComponentData<MechanicalPart>(entity).Anchor);
                    ColonyStock stock = _stocks.Get(owner);
                    while (machine.Input < recipe.InputCount * 2 && stock.TryTake(recipe.Input, recipe.InputCount))
                        machine.Input += recipe.InputCount;
                    _stocks.Put(owner, stock);
                    machine.HasWork = machine.Input >= recipe.InputCount;
                }
                em.SetComponentData(entity, machine);
                if (machine.HasWork)
                    AddTo(networks, em.GetComponentData<MechanicalPart>(entity).Network, 0f, recipe.Demand);
            }

            for (int n = 0; n < networks.Length; n++)
            {
                NetworkInfo info = networks[n];
                info.Satisfaction = info.Demand > 0f ? math.saturate(info.Supply / info.Demand) : 0f;
                info.Speed = info.Supply <= 0f ? 0f
                    : info.Demand <= 0f ? FullSpeed
                    : FullSpeed * math.max(0.15f, info.Satisfaction);
                info.Angle = math.fmod(info.Angle + info.Speed * dt, 2f * math.PI);
                networks[n] = info;
            }

            // Production.
            foreach (Entity entity in parts)
            {
                if (!em.HasComponent<Machine>(entity)) continue;
                Machine machine = em.GetComponentData<Machine>(entity);
                Recipe recipe = machine.Recipe;
                int network = em.GetComponentData<MechanicalPart>(entity).Network;
                float share = machine.HasWork && network >= 0 && network < networks.Length ? networks[network].Satisfaction : 0f;
                machine.Satisfaction = share;
                machine.RatePerMinute = machine.HasWork ? math.lerp(recipe.ManualPerMinute, recipe.PoweredPerMinute, share) : 0f;
                machine.Status = !machine.HasWork ? MachineStatus.NoInput
                    : share <= 0f ? MachineStatus.Manual
                    : share >= 0.999f ? MachineStatus.Powered
                    : MachineStatus.PartlyPowered;
                if (villagers)
                {
                    // The operator's craft job reads Satisfaction this frame; it marks work again next frame.
                    machine.HasWork = false;
                }
                else if (machine.HasWork)
                {
                    machine.Progress += machine.RatePerMinute / 60f * dt;
                    Entity owner = _stocks.OwnerOf(em.GetComponentData<MechanicalPart>(entity).Anchor);
                    ColonyStock stock = _stocks.Get(owner);
                    while (machine.Progress >= 1f && machine.Input >= recipe.InputCount)
                    {
                        machine.Progress -= 1f;
                        machine.Input -= recipe.InputCount;
                        stock.Add(recipe.Output, recipe.OutputCount);
                        machine.Produced++;
                    }
                    _stocks.Put(owner, stock);
                    if (machine.Input < recipe.InputCount)
                        machine.Progress = math.min(machine.Progress, 1f);
                }
                em.SetComponentData(entity, machine);
            }
            _stocks.End();
        }

        public static bool IsBuilt(EntityManager em, Entity part) =>
            !em.HasComponent<Hearth.Village.ObjectBuild>(part) || em.GetComponentData<Hearth.Village.ObjectBuild>(part).Built;

        static void AddTo(NativeList<NetworkInfo> networks, int network, float supply, float demand)
        {
            if (network < 0 || network >= networks.Length) return;
            NetworkInfo info = networks[network];
            info.Supply += supply;
            info.Demand += demand;
            networks[network] = info;
        }

        /// <summary>Power from the water that fell through the wheel since the last read:
        /// units × one voxel of drop each, per second, in voxels of water dropping one voxel per second.</summary>
        /// <summary>
        /// What share of its capacity a windmill gives now: the wind's strength, times how squarely
        /// it blows into the sails (along the axle, from either side), times how exposed the place
        /// is (the land) and how much reaches it past what stands upwind (walls, houses, trees,
        /// cliffs). The land and the things upwind are looked at again every few seconds and when the
        /// wind turns; the power follows over a second or two.
        /// </summary>
        static float ReadWindmill(EntityManager em, in MechanicalPart part, ref Windmill mill, float dt)
        {
            using var windQuery = em.CreateEntityQuery(typeof(WindState));
            if (windQuery.IsEmpty) { mill.Smoothed = 0f; return 0f; }
            WindState wind = windQuery.GetSingleton<WindState>();
            double now = 0;
            using (var clock = em.CreateEntityQuery(typeof(Hearth.Village.WorldTime)))
                if (!clock.IsEmpty) now = clock.GetSingleton<Hearth.Village.WorldTime>().Seconds;
            float turned = math.abs(math.atan2(math.sin(wind.Angle - mill.LookedAngle), math.cos(wind.Angle - mill.LookedAngle)));
            if (now >= mill.NextLook || turned > 0.2f)
            {
                VoxelReader w = VoxelReader.Create(em);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                mill.Exposure = WindField.Exposure(part.Anchor, ctx);
                // Upwind of the sails' square, not through the mill's own blocks, and across the
                // whole of it: a low wall shades a small mill, not the top of a great one.
                float2 dir = wind.Direction;
                int sails = PartCatalog.SailRadiusOf(part.Kind);
                int3 front = part.Anchor + new int3((int)math.round(-dir.x * (sails + 1)), 0, (int)math.round(-dir.y * (sails + 1)));
                mill.Shelter = WindField.Shelter(ref w, front, dir, sails - 1);
                mill.NextLook = now + 4.0;
                mill.LookedAngle = wind.Angle;
            }
            float3 axle = math.mul(Directions.Rotation(part.Orientation), new float3(1f, 0f, 0f));
            float facing = math.abs(math.dot(math.normalizesafe(axle.xz), wind.Direction));
            float target = math.saturate(wind.Strength * facing * mill.Exposure * mill.Shelter);
            mill.Smoothed = math.lerp(mill.Smoothed, target, math.saturate(dt / WheelSmoothing));
            return mill.Smoothed;
        }

        static void ReadWheel(in MechanicalPart part, ref WaterWheel wheel, WaterState water, float stepsPerSecond,
            NativeList<int3> footprint)
        {
            footprint.Clear();
            PartCatalog.Footprint(part.Kind, part.Anchor, part.Orientation, footprint);
            long fell = 0;
            foreach (int3 cell in footprint)
            {
                if (!water.FlowProbes.TryGetValue(cell, out int count))
                {
                    water.FlowProbes.TryAdd(cell, 0); // registered late (water system created after the part)
                    continue;
                }
                fell += count;
                water.FlowProbes[cell] = 0;
            }

            long steps = water.Step - wheel.LastWaterStep;
            if (steps <= 0 || stepsPerSecond <= 0f)
                return;
            wheel.LastWaterStep = water.Step;
            float seconds = steps / stepsPerSecond;
            float raw = PartCatalog.WheelEfficiency * fell / Water.Max / seconds;
            float blend = 1f - math.exp(-seconds / WheelSmoothing);
            wheel.Smoothed += (raw - wheel.Smoothed) * blend;
        }

        /// <summary>Flood fill over facing ports. Every part ends up in exactly one network.</summary>
        void RebuildNetworks()
        {
            EntityManager em = EntityManager;
            using NativeArray<Entity> parts = _parts.ToEntityArray(Allocator.Temp);
            var network = new NativeHashMap<Entity, int>(parts.Length, Allocator.Temp);
            var queue = new NativeQueue<Entity>(Allocator.Temp);
            var ports = new NativeList<Port>(16, Allocator.Temp);
            var otherPorts = new NativeList<Port>(16, Allocator.Temp);
            NativeList<NetworkInfo> networks = _owned.Networks;
            var previousAngles = new NativeList<float>(networks.Length, Allocator.Temp);
            foreach (NetworkInfo info in networks) previousAngles.Add(info.Angle);
            networks.Clear();

            foreach (Entity start in parts)
            {
                if (network.ContainsKey(start)) continue;
                int id = networks.Length;
                networks.Add(new NetworkInfo { Angle = id < previousAngles.Length ? previousAngles[id] : 0f });
                network.Add(start, id);
                queue.Enqueue(start);
                while (queue.TryDequeue(out Entity current))
                {
                    NetworkInfo info = networks[id];
                    info.Parts++;
                    networks[id] = info;

                    MechanicalPart part = em.GetComponentData<MechanicalPart>(current);
                    if (!IsBuilt(em, current)) continue; // a part still being built passes nothing on
                    ports.Clear();
                    PartCatalog.Ports(part, ports);
                    foreach (Port port in ports)
                    {
                        int3 next = port.Cell + Directions.Offset(port.Direction);
                        if (!_owned.Occupancy.TryGetValue(next, out Entity other) || other == current || network.ContainsKey(other))
                            continue;
                        if (!IsBuilt(em, other)) continue;
                        MechanicalPart otherPart = em.GetComponentData<MechanicalPart>(other);
                        otherPorts.Clear();
                        PartCatalog.Ports(otherPart, otherPorts);
                        byte facing = Directions.Opposite(port.Direction);
                        bool connects = false;
                        foreach (Port o in otherPorts)
                            connects |= o.Cell.Equals(next) && o.Direction == facing;
                        if (!connects) continue;
                        network.Add(other, id);
                        queue.Enqueue(other);
                    }
                    // A chain round this sprocket and another: the other's axle turns with it.
                    if (part.Kind == PartKind.ChainSprocket && Chains.Partner(em, part.Anchor, out int3 far)
                        && _owned.Occupancy.TryGetValue(far, out Entity chained) && !network.ContainsKey(chained)
                        && IsBuilt(em, chained) && em.GetComponentData<MechanicalPart>(chained).Kind == PartKind.ChainSprocket)
                    {
                        network.Add(chained, id);
                        queue.Enqueue(chained);
                    }
                }
            }

            foreach (Entity entity in parts)
            {
                MechanicalPart part = em.GetComponentData<MechanicalPart>(entity);
                part.Network = network[entity];
                em.SetComponentData(entity, part);
            }
            network.Dispose();
            queue.Dispose();
            ports.Dispose();
            otherPorts.Dispose();
            previousAngles.Dispose();
        }
    }

    /// <summary>Placing and removing parts. Tools and tests go through here.</summary>
    public static class MechanicsApi
    {
        static Entity StateEntity(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(MechanicsState));
            return query.GetSingletonEntity();
        }

        public static MechanicsState State(EntityManager em) => em.GetComponentData<MechanicsState>(StateEntity(em));

        public static PlaceError CanPlace(EntityManager em, PartKind kind, int3 anchor, byte orientation)
        {
            if (orientation > 7 || (!PartCatalog.AllowsDiagonal(kind) && (orientation & 1) != 0))
                return PlaceError.BadOrientation;
            MechanicsState state = State(em);
            VoxelReader world = VoxelReader.Create(em);
            var cells = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(kind, anchor, orientation, cells);
            PlaceError error = PlaceError.None;
            foreach (int3 cell in cells)
            {
                if (!world.IsLoaded(cell)) { error = PlaceError.NotLoaded; break; }
                if (world.IsSolid(cell)) { error = PlaceError.Blocked; break; }
                if (state.Occupancy.ContainsKey(cell)) { error = PlaceError.Occupied; break; }
            }
            if (error == PlaceError.None) error = Headroom(kind, cells, anchor, world, state, Entity.Null);
            cells.Dispose();
            return error == PlaceError.None ? Rule(em, kind, anchor, orientation) : error;
        }

        /// <summary>A regra própria da peça naquele lugar (o espaço à parte): também vale para a peça
        /// desenhada na planta de uma casa.</summary>
        public static PlaceError Rule(EntityManager em, PartKind kind, int3 anchor, byte orientation) => kind switch
        {
            // H3-1: uma mesa do prefeito por assentamento.
            PartKind.MayorDesk => Hearth.Village.Cities.DeskTaken(em, anchor) ? PlaceError.OnePerPlace : PlaceError.None,
            // H4-6: o altar ígneo, um por mundo, só a até 2 blocos de lava.
            PartKind.IgneousAltar => Hearth.Village.Altar.CanPlace(em, anchor, orientation),
            // H4-7: o astrolábio, a céu aberto.
            PartKind.Astrolabe => Hearth.Village.WorldEvents.CanPlaceAstrolabe(em, anchor, orientation),
            _ => OnWall(em, kind, anchor, orientation),
        };

        /// <summary>EXTRA-10: a peça de parede pede a parede atrás dela.</summary>
        static PlaceError OnWall(EntityManager em, PartKind kind, int3 anchor, byte orientation)
        {
            if (!PartCatalog.OnWall(kind)) return PlaceError.None;
            VoxelReader world = VoxelReader.Create(em);
            return Hearth.Village.WallPieces.CanPlace(ref world, kind, anchor, orientation);
        }

        /// <summary>
        /// F-003: os blocos acima da ocupação, até PartCatalog.Headroom do chão da peça, livres de
        /// bloco sólido e de outra peça (o suporte: as lanças em pé passam da ocupação).
        /// </summary>
        static PlaceError Headroom(PartKind kind, NativeList<int3> cells, int3 anchor, VoxelReader world, MechanicsState state, Entity self)
        {
            int room = PartCatalog.Headroom(kind);
            if (room <= 0) return PlaceError.None;
            foreach (int3 cell in cells)
            {
                if (cell.y != anchor.y) continue;
                for (int y = 1; y < room; y++)
                {
                    int3 above = cell + new int3(0, y, 0);
                    if (cells.Contains(above)) continue;
                    if (!world.IsLoaded(above)) return PlaceError.NotLoaded;
                    if (world.IsSolid(above)) return PlaceError.LowCeiling;
                    if (state.Occupancy.TryGetValue(above, out Entity other) && other != self) return PlaceError.LowCeiling;
                }
            }
            return PlaceError.None;
        }

        /// <summary>Move an existing object without replacing its entity, so linked stock,
        /// ownership and machine state stay attached to it.</summary>
        public static PlaceError TryMove(EntityManager em, Entity part, int3 anchor, byte orientation)
        {
            if (!em.Exists(part) || !em.HasComponent<MechanicalPart>(part)) return PlaceError.InvalidPart;
            MechanicalPart value = em.GetComponentData<MechanicalPart>(part);
            if (orientation > 7 || (!PartCatalog.AllowsDiagonal(value.Kind) && (orientation & 1) != 0)) return PlaceError.BadOrientation;
            MechanicsState state = State(em);
            VoxelReader world = VoxelReader.Create(em);
            var next = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(value.Kind, anchor, orientation, next);
            foreach (int3 cell in next)
            {
                if (!world.IsLoaded(cell)) { next.Dispose(); return PlaceError.NotLoaded; }
                if (world.IsSolid(cell)) { next.Dispose(); return PlaceError.Blocked; }
                if (state.Occupancy.TryGetValue(cell, out Entity other) && other != part)
                { next.Dispose(); return PlaceError.Occupied; }
            }
            // H4-6: o altar não se muda para longe da lava.
            if (value.Kind == PartKind.IgneousAltar && !Hearth.Village.Altar.NearLava(em, anchor, orientation)) { next.Dispose(); return PlaceError.NeedsLava; }
            if (PartCatalog.OnWall(value.Kind))
            {
                PlaceError wall = Hearth.Village.WallPieces.CanPlace(ref world, value.Kind, anchor, orientation);
                if (wall != PlaceError.None) { next.Dispose(); return wall; }
            }
            PlaceError ceiling = Headroom(value.Kind, next, anchor, world, state, part);
            if (ceiling != PlaceError.None) { next.Dispose(); return ceiling; }

            var previous = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(value.Kind, value.Anchor, value.Orientation, previous);
            if (value.Kind == PartKind.ChainSprocket) Chains.Unlink(em, value.Anchor, dropChain: true);
            foreach (int3 cell in previous) state.Occupancy.Remove(cell);
            var oldPassable = new NativeList<int3>(16, Allocator.Temp);
            PartCatalog.PassableCells(value.Kind, value.Anchor, value.Orientation, oldPassable);
            foreach (int3 cell in oldPassable) { state.Passable.Remove(cell); state.Barriers.Remove(cell); }
            var newPassable = new NativeList<int3>(16, Allocator.Temp);
            PartCatalog.PassableCells(value.Kind, anchor, orientation, newPassable);
            using (var waterQuery = em.CreateEntityQuery(typeof(WaterState)))
            {
                if (value.Kind == PartKind.WaterWheel && !waterQuery.IsEmpty)
                {
                    WaterState water = waterQuery.GetSingleton<WaterState>();
                    foreach (int3 cell in previous) water.FlowProbes.Remove(cell);
                    foreach (int3 cell in next) water.FlowProbes.TryAdd(cell, 0);
                }
            }
            foreach (int3 cell in next) state.Occupancy[cell] = part;
            foreach (int3 cell in newPassable) { state.Passable.Add(cell); if (PartCatalog.Bars(value.Kind)) state.Barriers.Add(cell); }
            if (Hearth.Village.StockSystem.IsContainer(value.Kind))
            {
                using var q = em.CreateEntityQuery(typeof(Hearth.Village.Stockpile));
                using var piles = q.ToEntityArray(Allocator.Temp);
                foreach (var e in piles)
                {
                    var sp = em.GetComponentData<Hearth.Village.Stockpile>(e);
                    if (sp.Container != part) continue;
                    sp.Min = anchor;
                    em.SetComponentData(e, sp);
                }
            }
            value.Anchor = anchor;
            value.Orientation = orientation;
            value.Network = -1;
            em.SetComponentData(part, value);
            state.Dirty = true;
            em.SetComponentData(StateEntity(em), state);
            previous.Dispose(); next.Dispose(); oldPassable.Dispose(); newPassable.Dispose();
            return PlaceError.None;
        }

        public static PlaceError TryPlace(EntityManager em, PartKind kind, int3 anchor, byte orientation, out Entity part, bool built = true, bool check = true, byte style = 0)
        {
            part = Entity.Null;
            PlaceError error = check ? CanPlace(em, kind, anchor, orientation) : PlaceError.None;
            if (error != PlaceError.None)
                return error;

            part = em.CreateEntity(typeof(MechanicalPart));
            em.SetName(part, PartCatalog.Name(kind));
            em.SetComponentData(part, new MechanicalPart { Kind = kind, Anchor = anchor, Orientation = orientation, Network = -1, OpeningStyle = style });
            if (PartCatalog.IsSource(kind))
            {
                em.AddComponentData(part, new PowerSource
                {
                    Capacity = kind == PartKind.WaterWheel ? PartCatalog.WheelCapacity : PartCatalog.IsWindmill(kind) ? PartCatalog.WindCapacityOf(kind) : PartCatalog.CrankPower,
                });
            }
            if (kind == PartKind.WaterWheel)
            {
                using var waterQuery = em.CreateEntityQuery(typeof(WaterState));
                long step = waterQuery.IsEmpty ? 0 : waterQuery.GetSingleton<WaterState>().Step;
                em.AddComponentData(part, new WaterWheel { LastWaterStep = step });
            }
            if (PartCatalog.IsWindmill(kind))
                em.AddComponentData(part, new Windmill());
            if (PartCatalog.IsMachine(kind))
                em.AddComponentData(part, new Machine { Recipe = PartCatalog.RecipeOf(kind) });
            if (kind == PartKind.Window || kind == PartKind.Door)
                em.AddComponentData(part, new Hinged());
            if (!built)
                em.AddComponentData(part, Hearth.Village.ObjectCosts.For(kind, style));

            Entity stateEntity = StateEntity(em);
            MechanicsState state = em.GetComponentData<MechanicsState>(stateEntity);
            var cells = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(kind, anchor, orientation, cells);
            using (var waterQuery = em.CreateEntityQuery(typeof(WaterState)))
            {
                bool probes = kind == PartKind.WaterWheel && !waterQuery.IsEmpty;
                WaterState water = probes ? waterQuery.GetSingleton<WaterState>() : default;
                foreach (int3 cell in cells)
                {
                    state.Occupancy[cell] = part;
                    if (probes) water.FlowProbes.TryAdd(cell, 0);
                }
                var through = new NativeList<int3>(16, Allocator.Temp);
                PartCatalog.PassableCells(kind, anchor, orientation, through);
                foreach (int3 cell in through) { state.Passable.Add(cell); if (PartCatalog.Bars(kind)) state.Barriers.Add(cell); }
                through.Dispose();
            }
            cells.Dispose();
            state.Dirty = true;
            em.SetComponentData(stateEntity, state);
            return PlaceError.None;
        }

        /// <summary>The placed part holding this cell (Entity.Null if none).</summary>
        public static Entity PartAt(EntityManager em, int3 cell)
        {
            MechanicsState state = State(em);
            return state.Occupancy.IsCreated && state.Occupancy.TryGetValue(cell, out Entity part) ? part : Entity.Null;
        }

        public static void Remove(EntityManager em, Entity part)
        {
            if (!em.Exists(part) || !em.HasComponent<MechanicalPart>(part))
                return;
            MechanicalPart p = em.GetComponentData<MechanicalPart>(part);
            // A sprocket's chain comes off with it and drops below (it goes back to the stock).
            if (p.Kind == PartKind.ChainSprocket) Chains.Unlink(em, p.Anchor, dropChain: true);
            Entity stateEntity = StateEntity(em);
            MechanicsState state = em.GetComponentData<MechanicsState>(stateEntity);
            var cells = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(p.Kind, p.Anchor, p.Orientation, cells);
            using (var waterQuery = em.CreateEntityQuery(typeof(WaterState)))
            {
                bool probes = p.Kind == PartKind.WaterWheel && !waterQuery.IsEmpty;
                WaterState water = probes ? waterQuery.GetSingleton<WaterState>() : default;
                foreach (int3 cell in cells)
                {
                    if (state.Occupancy.TryGetValue(cell, out Entity e) && e == part)
                    {
                        state.Occupancy.Remove(cell);
                        state.Passable.Remove(cell);
                        state.Barriers.Remove(cell);
                    }
                    if (probes) water.FlowProbes.Remove(cell);
                }
            }
            cells.Dispose();
            em.DestroyEntity(part);
            state.Dirty = true;
            em.SetComponentData(stateEntity, state);
        }

        /// <summary>Open or close a configurable part's sides (a bit per direction, as
        /// MechanicalPart.Closed); the networks are rebuilt to match.</summary>
        public static void SetClosed(EntityManager em, Entity part, ushort closed)
        {
            if (!em.Exists(part) || !em.HasComponent<MechanicalPart>(part)) return;
            MechanicalPart p = em.GetComponentData<MechanicalPart>(part);
            if (!PartCatalog.Configurable(p.Kind) || p.Closed == closed) return;
            p.Closed = closed;
            em.SetComponentData(part, p);
            Entity stateEntity = StateEntity(em);
            MechanicsState state = em.GetComponentData<MechanicsState>(stateEntity);
            state.Dirty = true;
            em.SetComponentData(stateEntity, state);
        }

        public static NetworkInfo NetworkOf(EntityManager em, Entity part)
        {
            int network = em.GetComponentData<MechanicalPart>(part).Network;
            MechanicsState state = State(em);
            return network >= 0 && network < state.Networks.Length ? state.Networks[network] : default;
        }
    }
}
