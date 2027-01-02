using System.Runtime.InteropServices;
using Hearth.Voxels;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>Why a stretch of the world is kept loaded.</summary>
    public enum AnchorKind : byte
    {
        Camera,
        Banner,
        Villager,
        OrcCamp,
        Outpost,
        Encounter,
        /// <summary>Uma frente de obra trabalhando fora da vila (H2-2), enquanto dura.</summary>
        Works,
        /// <summary>Invasores a pé no mundo longe do estandarte (o cerco a uma muralha distante).</summary>
        Raiders,
        /// <summary>O ponto de ronda de um acampamento longe, enquanto a patrulha está fora.</summary>
        Patrol,
    }

    /// <summary>
    /// One reason to keep part of the world loaded: the columns within <see cref="Radius"/> of
    /// <see cref="Column"/> (a square, in subchunk columns). Only the camera's anchor draws; the
    /// rest keep the ground as data, simulated and not meshed. Not saved: every owner puts its own
    /// back (see <see cref="StreamAnchorSystem"/>).
    /// </summary>
    public struct StreamAnchor : IBufferElementData
    {
        public int2 Column;
        public int Radius;
        public AnchorKind Kind;
        /// <summary>Who owns it; an anchor whose owner is gone is dropped.</summary>
        public Entity Owner;
        [MarshalAs(UnmanagedType.U1)] public bool Draws;
    }

    /// <summary>Where the camera looks and how far it sees (in columns), as the client tells it.</summary>
    public struct StreamCamera : IComponentData
    {
        public int2 Column;
        public int Radius;
        [MarshalAs(UnmanagedType.U1)] public bool Active;
    }

    /// <summary>How far each anchor reaches and how fast the world loads (BASE-1).</summary>
    public static class StreamRules
    {
        /// <summary>Columns kept round the banner.</summary>
        public const int BannerRadius = 4;
        /// <summary>Columns kept round each villager in the world (not away, not captive).</summary>
        public const int VillagerRadius = 2;
        public const int OrcCampRadius = 2;
        public const int OutpostRadius = 3;
        /// <summary>H3-1: a cidade, o posto com carta, mantém mais colunas.</summary>
        public const int CityRadius = 4;
        /// <summary>Outposts in a world, each with its anchor.</summary>
        public const int MaxOutposts = 3;
        /// <summary>A meeting on the road (BASE-2), for as long as it lasts.</summary>
        public const int EncounterRadius = 1;
        /// <summary>Colunas em volta de invasores a pé no mundo, onde nenhuma outra âncora segura.</summary>
        public const int RaidersRadius = 2;
        /// <summary>Columns past the camera's radius that stay loaded (and drawn) before they go.</summary>
        public const int CameraUnloadMargin = 3;
        /// <summary>Columns the camera asks for a frame, in rings from its centre.</summary>
        public const int CameraColumnsPerFrame = 3;
        /// <summary>Columns every other anchor together asks for a frame, nearest to its centre first.</summary>
        public const int OtherColumnsPerFrame = 1;
        /// <summary>Subchunk layers loaded under a column's lowest floor.</summary>
        public const int LayersBelow = 1;

        public static int RadiusOf(AnchorKind kind) => kind switch
        {
            AnchorKind.Banner => BannerRadius,
            AnchorKind.Villager => VillagerRadius,
            AnchorKind.OrcCamp => OrcCampRadius,
            AnchorKind.Outpost => OutpostRadius,
            AnchorKind.Encounter => EncounterRadius,
            AnchorKind.Works => EncounterRadius,
            AnchorKind.Raiders => RaidersRadius,
            AnchorKind.Patrol => OrcCampRadius,
            _ => 0,
        };
    }

    /// <summary>Putting anchors down and taking them away (outposts, encounters), and the camera's.</summary>
    public static class StreamAnchors
    {
        /// <summary>The world's single anchor entity (made on first use).</summary>
        public static Entity Ensure(EntityManager em)
        {
            using (var q = Lookup.Of<StreamAnchor>(em))
                if (!q.IsEmpty) return q.GetSingletonEntity();
            Entity e = em.CreateEntity(typeof(StreamAnchor), typeof(StreamCamera));
            em.SetName(e, "StreamAnchors");
            return e;
        }

        /// <summary>The client: where the camera looks (a voxel column) and its view radius in columns.</summary>
        public static void SetCamera(EntityManager em, int2 column, int radius)
        {
            Entity e = Ensure(em);
            em.SetComponentData(e, new StreamCamera { Column = column, Radius = radius, Active = true });
        }

        /// <summary>
        /// Keep the columns round a spot loaded for an owner (an outpost, an encounter). One anchor
        /// per owner and kind: putting it again moves it. False when the outposts are already at
        /// <see cref="StreamRules.MaxOutposts"/>, or for a kind the anchor system keeps itself.
        /// </summary>
        public static bool Put(EntityManager em, Entity owner, AnchorKind kind, int2 column)
        {
            if (StreamAnchorSystem.Derived(kind)) return false;
            DynamicBuffer<StreamAnchor> anchors = em.GetBuffer<StreamAnchor>(Ensure(em));
            int outposts = 0;
            for (int i = 0; i < anchors.Length; i++)
            {
                if (anchors[i].Owner == owner && anchors[i].Kind == kind)
                {
                    StreamAnchor moved = anchors[i];
                    moved.Column = column;
                    anchors[i] = moved;
                    return true;
                }
                if (anchors[i].Kind == AnchorKind.Outpost) outposts++;
            }
            if (kind == AnchorKind.Outpost && outposts >= MostOutposts(em)) return false;
            anchors.Add(new StreamAnchor { Column = column, Radius = StreamRules.RadiusOf(kind), Kind = kind, Owner = owner });
            return true;
        }

        /// <summary>H3-3: os postos com âncora: 3, ou 4 com o caminho Expansão (sem criar a colônia).</summary>
        static int MostOutposts(EntityManager em)
        {
            using var q = Lookup.Of<ColonyPaths>(em);
            if (q.CalculateEntityCount() != 1) return StreamRules.MaxOutposts;
            return (q.GetSingleton<ColonyPaths>().Chosen & (1 << (int)TownPath.Expansion)) != 0 ? GovernmentRules.ExpansionPosts : StreamRules.MaxOutposts;
        }

        /// <summary>H3-1: muda o raio da âncora de um dono (o posto que vira cidade e volta).</summary>
        public static void SetRadius(EntityManager em, Entity owner, AnchorKind kind, int radius)
        {
            DynamicBuffer<StreamAnchor> anchors = em.GetBuffer<StreamAnchor>(Ensure(em));
            for (int i = 0; i < anchors.Length; i++)
            {
                if (anchors[i].Owner != owner || anchors[i].Kind != kind) continue;
                StreamAnchor a = anchors[i];
                a.Radius = radius;
                anchors[i] = a;
            }
        }

        /// <summary>Take an owner's anchor of a kind away (its columns go, unless another anchor keeps them).</summary>
        public static void Remove(EntityManager em, Entity owner, AnchorKind kind)
        {
            DynamicBuffer<StreamAnchor> anchors = em.GetBuffer<StreamAnchor>(Ensure(em));
            for (int i = anchors.Length - 1; i >= 0; i--)
                if (anchors[i].Owner == owner && anchors[i].Kind == kind) anchors.RemoveAt(i);
        }

        /// <summary>The subchunk column a voxel position is in.</summary>
        public static int2 ColumnOf(float3 position, in VoxelWorldConfig config) =>
            new int2((int)math.floor(position.x / config.SubchunkSize.x), (int)math.floor(position.z / config.SubchunkSize.z));
    }

    /// <summary>
    /// Decides what part of the world is loaded, instead of the camera (BASE-1). Every frame it
    /// refreshes the anchors it keeps itself (the camera from <see cref="StreamCamera"/>, the
    /// banner, the orc camp while not cleared, and every villager in the world), drops anchors
    /// whose owner is gone, and then: asks to load what the anchors want and is missing (the
    /// camera a few columns a frame in rings, the others one column a frame, nearest first), asks
    /// to unload the columns it loaded that no anchor wants any more, and marks each of its columns
    /// drawn (within the camera's reach) or only data (loaded, simulated, no mesh).
    ///
    /// Columns loaded by someone else (tests, the loading screen) are left alone until an anchor
    /// wants them; from then on they are this system's to keep and drop.
    /// </summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(VoxelWorldSystemGroup))]
    public partial class StreamAnchorSystem : SystemBase
    {
        Entity _entity;
        /// <summary>Columns this system asked for (or took over): the ones it unloads when unwanted.</summary>
        NativeHashSet<int2> _owned;
        /// <summary>Of those, the ones loaded only as data (shared with the streaming system).</summary>
        NativeHashSet<int2> _dataOnly;
        /// <summary>Columns some anchor wants kept this frame.</summary>
        NativeHashSet<int2> _keep;
        NativeList<int2> _drop;
        /// <summary>Columns to ask for this frame (their heights are worked out together).</summary>
        NativeList<int2> _asked;
        NativeList<StreamAnchor> _last;
        bool _pending;
        EntityQuery _villagers, _banners, _camps, _raiders;

        /// <summary>Anchors this system puts down itself every frame.</summary>
        public static bool Derived(AnchorKind kind) =>
            kind == AnchorKind.Camera || kind == AnchorKind.Banner || kind == AnchorKind.Villager || kind == AnchorKind.OrcCamp || kind == AnchorKind.Raiders;

        protected override void OnCreate()
        {
            RequireForUpdate<VoxelWorldConfig>();
            RequireForUpdate<VoxelWorldState>();
            _owned = new NativeHashSet<int2>(256, Allocator.Persistent);
            _dataOnly = new NativeHashSet<int2>(256, Allocator.Persistent);
            _keep = new NativeHashSet<int2>(1024, Allocator.Persistent);
            _drop = new NativeList<int2>(64, Allocator.Persistent);
            _asked = new NativeList<int2>(8, Allocator.Persistent);
            _last = new NativeList<StreamAnchor>(64, Allocator.Persistent);
            // Not away, not captive, not on the road (BASE-2: a traveller loads nothing on the way).
            _villagers = GetEntityQuery(ComponentType.ReadOnly<VillagerBody>(), ComponentType.Exclude<Captive>(),
                ComponentType.Exclude<Travelling>(), ComponentType.Exclude<TownFigurant>()); // H3-2: o figurante não segura a área da vila dele
            _banners = GetEntityQuery(ComponentType.ReadOnly<ColonyBanner>());
            _camps = GetEntityQuery(ComponentType.ReadOnly<OrcCamp>());
            _raiders = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Raider>() },
                Any = new[] { ComponentType.ReadOnly<Warband>(), ComponentType.ReadOnly<NeighbourSoldier>() },
                None = new[] { ComponentType.ReadOnly<Travelling>(), ComponentType.ReadOnly<AtCamp>() },
            });
            _entity = StreamAnchors.Ensure(EntityManager);
            EntityManager.AddComponentData(_entity, new DataOnlyColumns { Columns = _dataOnly });
        }

        protected override void OnDestroy()
        {
            if (_owned.IsCreated) _owned.Dispose();
            if (_dataOnly.IsCreated) _dataOnly.Dispose();
            if (_keep.IsCreated) _keep.Dispose();
            if (_drop.IsCreated) _drop.Dispose();
            if (_asked.IsCreated) _asked.Dispose();
            if (_last.IsCreated) _last.Dispose();
        }

        /// <summary>For the developer overlay and tests: loaded columns (all of them, whoever
        /// loaded them), how many of this system's are only data, and the anchors by kind.</summary>
        public void Counts(out int loaded, out int dataOnly, out string anchors)
        {
            EntityManager em = EntityManager;
            dataOnly = _dataOnly.Count;
            loaded = 0;
            using (var q = Lookup.Of<VoxelWorldState>(em))
            {
                if (!q.IsEmpty)
                {
                    VoxelWorldState world = q.GetSingleton<VoxelWorldState>();
                    var columns = new NativeHashSet<int2>(1024, Allocator.Temp);
                    foreach (var pair in world.LoadedSubchunks) columns.Add(pair.Key.xz);
                    loaded = columns.Count;
                    columns.Dispose();
                }
            }
            var byKind = new int[9];
            if (em.Exists(_entity))
                foreach (StreamAnchor a in em.GetBuffer<StreamAnchor>(_entity, true)) byKind[(int)a.Kind]++;
            anchors = $"câmera {byKind[0]}, estandarte {byKind[1]}, aldeões {byKind[2]}, acampamento {byKind[3]}, postos {byKind[4]}, encontros {byKind[5]}";
        }

        /// <summary>Is this column one this system keeps only as data (no mesh)?</summary>
        public bool IsDataOnly(int2 column) => _dataOnly.Contains(column);

        protected override void OnUpdate()
        {
            EntityManager em = EntityManager;
            var config = SystemAPI.GetSingleton<VoxelWorldConfig>();
            var world = SystemAPI.GetSingleton<VoxelWorldState>();
            if (!em.Exists(_entity)) return;

            RefreshAnchors(em, config);
            DynamicBuffer<StreamAnchor> anchors = em.GetBuffer<StreamAnchor>(_entity, true);
            if (!_pending && Same(anchors)) return; // nothing moved and nothing left to load
            _last.Clear();
            _last.AddRange(anchors.AsNativeArray());
            NativeArray<StreamAnchor> list = _last.AsArray();

            // What stays: the union of every anchor (the camera's with its margin).
            _keep.Clear();
            int2 size = config.WorldSizeInColumns;
            for (int i = 0; i < list.Length; i++)
            {
                StreamAnchor a = list[i];
                if (!InWorld(a.Column, size)) continue;
                int r = a.Radius + (a.Draws ? StreamRules.CameraUnloadMargin : 0);
                int2 min = math.max(a.Column - r, 0), max = math.min(a.Column + r, size - 1);
                for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                    _keep.Add(new int2(x, z));
            }

            // Load: the camera's rings a few columns a frame, the others one column a frame in all.
            _pending = false;
            for (int i = 0; i < list.Length; i++)
                if (list[i].Draws && InWorld(list[i].Column, size))
                    LoadRings(config, world, list[i], StreamRules.CameraColumnsPerFrame);
            for (int n = 0; n < StreamRules.OtherColumnsPerFrame; n++)
            {
                int best = -1, bestRing = int.MaxValue;
                int2 bestColumn = default;
                for (int i = 0; i < list.Length; i++)
                {
                    if (list[i].Draws || !InWorld(list[i].Column, size)) continue;
                    if (NearestMissing(config, world, list[i], out int2 column, out int ring) && ring < bestRing)
                    {
                        best = i;
                        bestRing = ring;
                        bestColumn = column;
                    }
                }
                if (best < 0) break;
                Request(bestColumn);
            }
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, _asked.AsArray(), StreamRules.LayersBelow);
            _asked.Clear();
            for (int i = 0; i < list.Length && !_pending; i++)
                if (!list[i].Draws && InWorld(list[i].Column, size) && NearestMissing(config, world, list[i], out _, out _))
                    _pending = true;

            // Unload what no anchor keeps any more.
            _drop.Clear();
            foreach (int2 c in _owned)
                if (!_keep.Contains(c)) _drop.Add(c);
            for (int i = 0; i < _drop.Length; i++)
            {
                int2 c = _drop[i];
                for (int y = config.MinY / config.SubchunkSize.y; y < config.MaxY / config.SubchunkSize.y; y++)
                    VoxelWorldBootstrap.RequestUnload(em, new int3(c.x, y, c.y));
                _owned.Remove(c);
                _dataOnly.Remove(c);
            }

            // Drawn within the camera's reach (radius plus margin), only data elsewhere.
            _drop.Clear();
            foreach (int2 c in _owned) _drop.Add(c);
            for (int i = 0; i < _drop.Length; i++)
            {
                int2 c = _drop[i];
                bool hidden = !Drawn(list, c);
                if (hidden == _dataOnly.Contains(c)) continue;
                if (hidden) _dataOnly.Add(c);
                else _dataOnly.Remove(c);
                SetColumn(em, config, world, c, hidden);
            }
        }

        /// <summary>The anchors this system keeps itself, put down again from where things are
        /// now, and the others dropped when their owner is gone.</summary>
        void RefreshAnchors(EntityManager em, in VoxelWorldConfig config)
        {
            StreamCamera camera = em.GetComponentData<StreamCamera>(_entity);
            using var villagers = _villagers.ToEntityArray(Allocator.Temp);
            using var bodies = _villagers.ToComponentDataArray<VillagerBody>(Allocator.Temp);
            using var bannerOwners = _banners.ToEntityArray(Allocator.Temp);
            using var banners = _banners.ToComponentDataArray<ColonyBanner>(Allocator.Temp);
            using var campOwners = _camps.ToEntityArray(Allocator.Temp);
            using var camps = _camps.ToComponentDataArray<OrcCamp>(Allocator.Temp);

            DynamicBuffer<StreamAnchor> anchors = em.GetBuffer<StreamAnchor>(_entity);
            for (int i = anchors.Length - 1; i >= 0; i--)
                if (Derived(anchors[i].Kind) || !em.Exists(anchors[i].Owner)) anchors.RemoveAt(i);
            if (camera.Active)
                anchors.Add(new StreamAnchor { Column = camera.Column, Radius = camera.Radius, Kind = AnchorKind.Camera, Draws = true });
            for (int i = 0; i < banners.Length; i++)
                anchors.Add(new StreamAnchor
                {
                    Column = StreamAnchors.ColumnOf(banners[i].Cell, config), Radius = StreamRules.BannerRadius,
                    Kind = AnchorKind.Banner, Owner = bannerOwners[i],
                });
            for (int i = 0; i < camps.Length; i++)
            {
                if (camps[i].Cleared || (camps[i].Far && !camps[i].Awake)) continue; // EXTRA-11: só o de frente fica vivo sempre
                anchors.Add(new StreamAnchor
                {
                    Column = StreamAnchors.ColumnOf(new float3(camps[i].Location.x, 0f, camps[i].Location.y), config),
                    Radius = CampTiers.AnchorRadius(camps[i].Tier), Kind = AnchorKind.OrcCamp, Owner = campOwners[i],
                });
            }
            for (int i = 0; i < bodies.Length; i++)
                anchors.Add(new StreamAnchor
                {
                    Column = StreamAnchors.ColumnOf(bodies[i].Position, config), Radius = StreamRules.VillagerRadius,
                    Kind = AnchorKind.Villager, Owner = villagers[i],
                });
            // Os invasores a pé: uma âncora por coluna que nada mais segura inteira.
            using var raiders = _raiders.ToEntityArray(Allocator.Temp);
            using var orcs = _raiders.ToComponentDataArray<Raider>(Allocator.Temp);
            for (int i = 0; i < orcs.Length; i++)
            {
                if (em.HasComponent<NeighbourSoldier>(raiders[i]) && em.GetComponentData<NeighbourSoldier>(raiders[i]).AtHome) continue;
                int2 column = StreamAnchors.ColumnOf(orcs[i].Position, config);
                bool held = false;
                for (int k = 0; k < anchors.Length && !held; k++)
                    held = !anchors[k].Draws && math.cmax(math.abs(anchors[k].Column - column)) <= anchors[k].Radius - (anchors[k].Kind == AnchorKind.Raiders ? StreamRules.RaidersRadius : 1);
                if (!held)
                    anchors.Add(new StreamAnchor { Column = column, Radius = StreamRules.RaidersRadius, Kind = AnchorKind.Raiders, Owner = raiders[i] });
            }
        }

        bool Same(DynamicBuffer<StreamAnchor> anchors)
        {
            if (anchors.Length != _last.Length) return false;
            for (int i = 0; i < anchors.Length; i++)
            {
                StreamAnchor a = anchors[i], b = _last[i];
                if (!a.Column.Equals(b.Column) || a.Radius != b.Radius || a.Kind != b.Kind || a.Owner != b.Owner || a.Draws != b.Draws)
                    return false;
            }
            return true;
        }

        static bool InWorld(int2 column, int2 size) => math.all(column >= 0) && math.all(column < size);

        bool Drawn(NativeArray<StreamAnchor> list, int2 column)
        {
            for (int i = 0; i < list.Length; i++)
                if (list[i].Draws && math.cmax(math.abs(column - list[i].Column)) <= list[i].Radius + StreamRules.CameraUnloadMargin)
                    return true;
            return false;
        }

        /// <summary>Is any subchunk of this column loaded (by anyone)?</summary>
        static bool AnyLoaded(in VoxelWorldConfig config, in VoxelWorldState world, int2 column)
        {
            for (int y = config.MinY / config.SubchunkSize.y; y < config.MaxY / config.SubchunkSize.y; y++)
                if (world.LoadedSubchunks.ContainsKey(new int3(column.x, y, column.y))) return true;
            return false;
        }

        /// <summary>A column an anchor wants that is not this system's yet: taken over when it is
        /// already loaded (no request), false; otherwise true (it has to be asked for).</summary>
        bool Missing(in VoxelWorldConfig config, in VoxelWorldState world, int2 column)
        {
            if (_owned.Contains(column)) return false;
            if (!AnyLoaded(config, world, column)) return true;
            _owned.Add(column);
            return false;
        }

        void Request(int2 column)
        {
            _owned.Add(column);
            _asked.Add(column);
        }

        /// <summary>The camera: rings outwards from its centre, up to a budget of new columns.</summary>
        void LoadRings(in VoxelWorldConfig config, in VoxelWorldState world, in StreamAnchor a, int budget)
        {
            int2 size = config.WorldSizeInColumns;
            for (int r = 0; r <= a.Radius; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 c = a.Column + new int2(dx, dz);
                if (!InWorld(c, size) || !Missing(config, world, c)) continue;
                if (budget == 0) { _pending = true; return; }
                Request(c);
                budget--;
            }
        }

        /// <summary>An anchor's nearest column still to load, and its ring (distance from the centre).</summary>
        bool NearestMissing(in VoxelWorldConfig config, in VoxelWorldState world, in StreamAnchor a, out int2 column, out int ring)
        {
            int2 size = config.WorldSizeInColumns;
            for (int r = 0; r <= a.Radius; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 c = a.Column + new int2(dx, dz);
                if (!InWorld(c, size) || !Missing(config, world, c)) continue;
                column = c;
                ring = r;
                return true;
            }
            column = default;
            ring = 0;
            return false;
        }

        /// <summary>Turn a loaded column's subchunks into data only (mesh dropped) or drawn (meshed again).</summary>
        static void SetColumn(EntityManager em, in VoxelWorldConfig config, in VoxelWorldState world, int2 column, bool hidden)
        {
            for (int y = config.MinY / config.SubchunkSize.y; y < config.MaxY / config.SubchunkSize.y; y++)
            {
                if (!world.LoadedSubchunks.TryGetValue(new int3(column.x, y, column.y), out Entity e) || !em.HasComponent<DataOnly>(e))
                    continue;
                em.SetComponentEnabled<DataOnly>(e, hidden);
                em.SetComponentEnabled<MeshDirty>(e, !hidden);
                em.SetComponentEnabled<WaterMeshDirty>(e, !hidden);
            }
        }
    }
}
