using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// A small world of real terrain where the stream anchors decide what is loaded (BASE-1): the
    /// camera (the only anchor that draws), the banner, villagers, the orc camp and outposts. The
    /// tests drive the anchor system, the streaming, the simulation and the terrain renderer.
    /// </summary>
    public sealed class StreamWorld : System.IDisposable
    {
        public readonly World World;
        public EntityManager Em => World.EntityManager;
        public readonly StreamAnchorSystem Anchors;
        public readonly SubchunkRenderSystem Render;
        readonly SystemHandle _streaming, _edit;
        readonly System.Collections.Generic.List<SystemBase> _simulation = new System.Collections.Generic.List<SystemBase>();
        public VoxelWorldConfig Config;
        public TerrainContext Context;
        /// <summary>The village's banner, and a spot 300 blocks away from it.</summary>
        public int3 Banner;
        public int2 Far;

        public StreamWorld(string name)
        {
            World = new World(name);
            World.CreateSystem<BlockRegistrySystem>();
            Anchors = World.CreateSystemManaged<StreamAnchorSystem>();
            _streaming = World.CreateSystem<SubchunkStreamingSystem>();
            _simulation.Add(World.CreateSystemManaged<ConstructionSystem>());
            _simulation.Add(World.CreateSystemManaged<StockSystem>());
            _simulation.Add(World.CreateSystemManaged<VillagerSystem>());
            _edit = World.CreateSystem<VoxelEditSystem>();
            _simulation.Add(World.CreateSystemManaged<MechanicsSystem>());
            Render = World.CreateSystemManaged<SubchunkRenderSystem>();

            Config = VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(Em, Config);
            Context = VoxelWorldBootstrap.TerrainContextOf(Em);
            Banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, Context) + 1, 368);
            Far = OpenLandAway(300);
        }

        /// <summary>Open dry land (no water, no bare rock) about this far from the banner, inside the world
        /// (H3-1: from another angle, for a second place far away).</summary>
        public int2 OpenLandAway(int distance, float fromDegrees = 90f)
        {
            int2 size = Config.WorldSizeInColumns * Config.SubchunkSize.xz;
            for (int k = 0; k < 72; k++)
            for (int step = 0; step < 4; step++)
            {
                float angle = (k * 5f + fromDegrees) * math.PI / 180f;
                int2 at = Banner.xz + (int2)math.round(new float2(math.cos(angle), math.sin(angle)) * (distance + step * 4));
                if (math.any(at < 64) || math.any(at >= size - 64)) continue;
                bool open = true;
                for (int dz = -12; dz <= 12 && open; dz += 4)
                for (int dx = -12; dx <= 12 && open; dx += 4)
                {
                    TerrainColumn c = TerrainGenerator.Column(at.x + dx, at.y + dz, Context);
                    open = !c.HasWater && !c.Rocky;
                }
                if (open) return at;
            }
            Assert.Fail("no open land 300 blocks from the banner");
            return default;
        }

        public void Tick(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                Anchors.Update();
                _streaming.Update(World.Unmanaged);
                _simulation[0].Update();
                _simulation[1].Update();
                _simulation[2].Update();
                _edit.Update(World.Unmanaged);
                _simulation[3].Update();
                Render.Update();
            }
        }

        public int2 Column(int2 voxel) => voxel / Config.SubchunkSize.xz;

        /// <summary>The surface voxel of a column's middle (as generated).</summary>
        public int3 SurfaceOf(int2 column)
        {
            int2 middle = column * Config.SubchunkSize.xz + Config.SubchunkSize.xz / 2;
            return new int3(middle.x, TerrainGenerator.SurfaceHeight(middle.x, middle.y, Context), middle.y);
        }

        public int3 SurfaceSubchunk(int2 column) => VoxelMath.WorldToSubchunk(SurfaceOf(column), Config.SubchunkSize);

        /// <summary>Is any subchunk of the column loaded?</summary>
        public bool Loaded(int2 column)
        {
            VoxelWorldState state;
            using (var q = Em.CreateEntityQuery(typeof(VoxelWorldState))) state = q.GetSingleton<VoxelWorldState>();
            for (int y = Config.MinY / Config.SubchunkSize.y; y < Config.MaxY / Config.SubchunkSize.y; y++)
                if (state.LoadedSubchunks.ContainsKey(new int3(column.x, y, column.y))) return true;
            return false;
        }

        /// <summary>Has the column any terrain mesh?</summary>
        public bool Meshed(int2 column)
        {
            for (int y = Config.MinY / Config.SubchunkSize.y; y < Config.MaxY / Config.SubchunkSize.y; y++)
                if (Render.TryGetMesh(new int3(column.x, y, column.y), out _)) return true;
            return false;
        }

        public Entity Subchunk(int3 coord)
        {
            using var q = Em.CreateEntityQuery(typeof(VoxelWorldState));
            return q.GetSingleton<VoxelWorldState>().LoadedSubchunks.TryGetValue(coord, out Entity e) ? e : Entity.Null;
        }

        public void Dispose() => World.Dispose();
    }

    public class StreamAnchorTests
    {
        StreamWorld _w;
        EntityManager Em => _w.Em;
        int2 BannerColumn => _w.Column(_w.Banner.xz);
        int2 FarColumn => _w.Column(_w.Far);
        const int View = 4;

        [SetUp]
        public void SetUp() => _w = new StreamWorld("StreamAnchorTests");

        [TearDown]
        public void TearDown() => _w?.Dispose();

        /// <summary>The camera on the village and an outpost's anchor at the far spot, both loaded.</summary>
        Entity CameraHomeAndAnOutpostFar()
        {
            StreamAnchors.SetCamera(Em, BannerColumn, View);
            Entity post = Em.CreateEntity();
            Assert.IsTrue(StreamAnchors.Put(Em, post, AnchorKind.Outpost, FarColumn));
            _w.Tick(160);
            return post;
        }

        [Test]
        public void AnOutpostFarFromTheCamera_IsLoaded_AndHasNoMesh()
        {
            CameraHomeAndAnOutpostFar();
            VoxelReader reader = VoxelReader.Create(Em);
            Assert.IsTrue(reader.IsLoaded(_w.SurfaceOf(FarColumn)), "the outpost's ground is loaded");
            Assert.IsTrue(_w.Anchors.IsDataOnly(FarColumn), "only as data");
            Assert.IsFalse(_w.Meshed(FarColumn), "and not meshed");
            Entity sub = _w.Subchunk(_w.SurfaceSubchunk(FarColumn));
            Assert.IsTrue(Em.IsComponentEnabled<DataOnly>(sub));
            Assert.IsFalse(Em.IsComponentEnabled<MeshDirty>(sub));
            Assert.IsTrue(_w.Meshed(BannerColumn), "the village, under the camera, is drawn");
            Assert.IsFalse(_w.Anchors.IsDataOnly(BannerColumn));
            for (int r = 1; r <= StreamRules.OutpostRadius; r++)
                Assert.IsTrue(_w.Loaded(FarColumn + new int2(r, -r)), $"the outpost's ring {r} too");
            Assert.IsFalse(_w.Loaded(FarColumn + new int2(StreamRules.OutpostRadius + 1, 0)), "and nothing past its radius");
        }

        [Test]
        public void TheCameraComing_MeshesTheOutpost_AndLeaving_FreesTheMeshButKeepsTheData()
        {
            CameraHomeAndAnOutpostFar();
            StreamAnchors.SetCamera(Em, FarColumn, View);
            _w.Tick(120);
            Assert.IsTrue(_w.Meshed(FarColumn), "under the camera the outpost is drawn");
            Assert.IsFalse(_w.Anchors.IsDataOnly(FarColumn));
            Assert.IsFalse(_w.Loaded(BannerColumn), "the village (no banner in this world) is kept by nothing now and goes");

            StreamAnchors.SetCamera(Em, BannerColumn, View);
            _w.Tick(120);
            Assert.IsTrue(VoxelReader.Create(Em).IsLoaded(_w.SurfaceOf(FarColumn)), "the outpost's data stays");
            Assert.IsFalse(_w.Meshed(FarColumn), "its mesh goes");
            Assert.IsTrue(_w.Anchors.IsDataOnly(FarColumn));
        }

        [Test]
        public void RemovingTheOutpostsAnchor_UnloadsWhatNoOtherAnchorKeeps()
        {
            Entity post = CameraHomeAndAnOutpostFar();
            StreamAnchors.Remove(Em, post, AnchorKind.Outpost);
            _w.Tick(2);
            Assert.IsFalse(_w.Loaded(FarColumn), "the outpost's ground goes");
            Assert.IsFalse(_w.Anchors.IsDataOnly(FarColumn));
            Assert.IsTrue(_w.Loaded(BannerColumn), "the camera's stays");
        }

        [Test]
        public void AnAnchorWhoseOwnerIsGone_IsDropped()
        {
            Entity post = CameraHomeAndAnOutpostFar();
            Em.DestroyEntity(post);
            _w.Tick(2);
            Assert.IsFalse(_w.Loaded(FarColumn));
            Assert.AreEqual(0, CountAnchors(AnchorKind.Outpost));
        }

        [Test]
        public void TwoAnchorsOnOneColumn_KeepItUntilBothGo()
        {
            Entity post = CameraHomeAndAnOutpostFar();
            Entity meeting = Em.CreateEntity();
            Assert.IsTrue(StreamAnchors.Put(Em, meeting, AnchorKind.Encounter, FarColumn));
            _w.Tick(2);
            StreamAnchors.Remove(Em, post, AnchorKind.Outpost);
            _w.Tick(2);
            Assert.IsTrue(_w.Loaded(FarColumn), "the encounter still keeps it");
            Assert.IsFalse(_w.Loaded(FarColumn + new int2(StreamRules.OutpostRadius, 0)), "but not the outpost's edge");
            StreamAnchors.Remove(Em, meeting, AnchorKind.Encounter);
            _w.Tick(2);
            Assert.IsFalse(_w.Loaded(FarColumn));
        }

        [Test]
        public void AnAnchorOutsideTheWorld_IsIgnored_AndOutpostsStopAtThree()
        {
            StreamAnchors.SetCamera(Em, BannerColumn, View);
            _w.Tick(40);
            _w.Anchors.Counts(out int before, out _, out _);
            Assert.IsTrue(StreamAnchors.Put(Em, Em.CreateEntity(), AnchorKind.Outpost, new int2(-20, -20)));
            Assert.IsTrue(StreamAnchors.Put(Em, Em.CreateEntity(), AnchorKind.Outpost, _w.Config.WorldSizeInColumns + 10));
            Assert.IsTrue(StreamAnchors.Put(Em, Em.CreateEntity(), AnchorKind.Outpost, new int2(-1, 5)));
            Assert.IsFalse(StreamAnchors.Put(Em, Em.CreateEntity(), AnchorKind.Outpost, FarColumn), $"at most {StreamRules.MaxOutposts} outposts");
            _w.Tick(20);
            _w.Anchors.Counts(out int after, out int dataOnly, out _);
            Assert.AreEqual(before, after, "nothing loaded for anchors off the map");
            Assert.AreEqual(0, dataOnly);
        }

        [Test]
        public void AnEditInADataOnlyColumn_ChangesTheData_AndAsksForNoMesh()
        {
            CameraHomeAndAnOutpostFar();
            int3 top = _w.SurfaceOf(FarColumn);
            ushort was = VoxelReader.Create(Em).Block(top);
            ushort put = was == BlockIds.Stone ? BlockIds.Planks : BlockIds.Stone;
            VoxelWorldBootstrap.RequestEdit(Em, top, put);
            _w.Tick();
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(Em, top, out ushort now));
            Assert.AreEqual(put, now, "the data changes");
            Entity sub = _w.Subchunk(VoxelMath.WorldToSubchunk(top, _w.Config.SubchunkSize));
            Assert.IsFalse(Em.IsComponentEnabled<MeshDirty>(sub), "no mesh is asked for");
            Assert.IsFalse(_w.Meshed(FarColumn));

            StreamAnchors.SetCamera(Em, FarColumn, View);
            _w.Tick(60);
            Assert.IsTrue(_w.Meshed(FarColumn), "drawn once the camera comes, with the edit in it");
        }

        [Test]
        public void TheOrcCamp_IsKeptLoaded_UntilItIsCleared()
        {
            StreamAnchors.SetCamera(Em, BannerColumn, View);
            Entity colony = Colony.Ensure(Em);
            Em.AddComponentData(colony, new OrcCamp { Location = _w.Far, Built = true });
            _w.Tick(60);
            Assert.AreEqual(1, CountAnchors(AnchorKind.OrcCamp));
            Assert.IsTrue(_w.Loaded(FarColumn), "the camp's ground is loaded by its anchor");
            Assert.IsTrue(_w.Loaded(FarColumn + StreamRules.OrcCampRadius), "out to its radius");
            Assert.IsTrue(_w.Anchors.IsDataOnly(FarColumn), "and not drawn, far from the camera");

            OrcCamp camp = Em.GetComponentData<OrcCamp>(colony);
            camp.Cleared = true;
            Em.SetComponentData(colony, camp);
            _w.Tick(2);
            Assert.AreEqual(0, CountAnchors(AnchorKind.OrcCamp));
            Assert.IsFalse(_w.Loaded(FarColumn), "a cleared camp no longer keeps its ground");
        }

        [Test]
        public void TheBannerAndTheVillagers_KeepTheirGroundWithoutTheCamera()
        {
            StreamAnchors.SetCamera(Em, BannerColumn, View);
            _w.Tick(40);
            ColonySetup.StartColony(Em, _w.Banner, 7, villagers: 2);
            StreamAnchors.SetCamera(Em, FarColumn, View);
            _w.Tick(120);
            Assert.AreEqual(1, CountAnchors(AnchorKind.Banner));
            Assert.AreEqual(2, CountAnchors(AnchorKind.Villager));
            Assert.IsTrue(_w.Loaded(BannerColumn + StreamRules.BannerRadius), "the banner keeps its four columns");
            Assert.IsFalse(_w.Loaded(BannerColumn + StreamRules.BannerRadius + 1), "and no more (the camera is away)");
            Assert.IsTrue(_w.Anchors.IsDataOnly(BannerColumn), "only as data while the camera is away");
            Assert.IsFalse(_w.Meshed(BannerColumn));
        }

        /// <summary>
        /// A villager working in ground loaded only as data, far from the camera: finds the way and
        /// the building goes up as in the village (BASE-1, acceptance 4).
        /// </summary>
        [Test]
        public void AVillagerInADataOnlyArea_FindsTheWayAndBuilds()
        {
            StreamAnchors.SetCamera(Em, BannerColumn, View);
            Entity post = Em.CreateEntity();
            Assert.IsTrue(StreamAnchors.Put(Em, post, AnchorKind.Outpost, FarColumn));
            _w.Tick(160);
            Entity colony = Colony.Ensure(Em);
            Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = 0.25f, TimeScale = 1f });
            Assert.IsTrue(_w.Anchors.IsDataOnly(FarColumn));

            VoxelReader reader = VoxelReader.Create(Em);
            int y = TerrainGenerator.SurfaceHeight(_w.Far.x, _w.Far.y, _w.Context) + 1;
            Assert.IsTrue(Nav.TryStandNear(ref reader, _w.Far + new int2(-6, 0), y, 12, out int3 pileAt), $"room for a pile near {_w.Far}");
            Entity pile = StockpileOps.Create(Em, pileAt, new int2(3, 3));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Log, 80);
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Stone, 60);
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Grain, 20);

            Entity site = Entity.Null;
            for (int i = 0; i < 40 && site == Entity.Null; i++)
            {
                int2 at = _w.Far + new int2(i % 8 - 2, i / 8 * 2);
                reader = VoxelReader.Create(Em);
                if (!Nav.TryStandNear(ref reader, at, y, 4, out int3 corner)) continue;
                var spec = new RoomSpec
                {
                    Corner = corner, Size = new int2(4, 4), WallHeight = 3,
                    Floor = BlockIds.StoneBrick, Wall = BlockIds.Planks, Roof = BlockIds.RoofTiles, Foundation = BlockIds.StoneBrick,
                    RoofStyle = RoofStyle.Flat, DoorSide = 0, Windows = false,
                };
                if (ConstructionApi.SubmitRoom(Em, spec, out Entity made, builders: 0).Ok) site = made;
            }
            Assert.AreNotEqual(Entity.Null, site, "a small house fits near the outpost");

            reader = VoxelReader.Create(Em);
            var team = new Entity[2];
            for (int i = 0; i < team.Length; i++)
            {
                Assert.IsTrue(Nav.TryStandNear(ref reader, _w.Far + new int2(-4, i * 2), y, 6, out int3 feet));
                team[i] = ColonySetup.SpawnVillager(Em, "Posto", feet, Profession.Worker, (uint)(3 + i));
            }
            int total = Em.GetComponentData<ConstructionSite>(site).Total;
            int done = 0;
            for (int tick = 0; tick < 6000 && done < 12; tick++)
            {
                foreach (Entity v in team)
                {
                    VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                    n.Food = 1f; n.Energy = 1f;
                    Em.SetComponentData(v, n);
                }
                _w.Tick();
                ConstructionSite s = Em.GetComponentData<ConstructionSite>(site);
                done = s.Total - s.Remaining;
            }
            ConstructionSite end = Em.GetComponentData<ConstructionSite>(site);
            Debug.Log($"[Stream] house at the outpost: {end.Describe()}");
            Assert.GreaterOrEqual(done, 12, $"the building goes up in data-only ground ({end.Describe()} at {end.ReasonVoxel}, of {total})");
            Assert.IsTrue(_w.Anchors.IsDataOnly(FarColumn), "and the ground there was never drawn");
            Assert.IsFalse(_w.Meshed(FarColumn));
        }

        int CountAnchors(AnchorKind kind)
        {
            using var q = Em.CreateEntityQuery(typeof(StreamAnchor));
            int n = 0;
            foreach (StreamAnchor a in Em.GetBuffer<StreamAnchor>(q.GetSingletonEntity(), true)) if (a.Kind == kind) n++;
            return n;
        }

        /// <summary>Not a rule: how many subchunks a column has (BASE-1 asks for the number).</summary>
        [Test]
        public void Measure_SubchunksPerColumn()
        {
            StreamAnchors.SetCamera(Em, BannerColumn, 6);
            _w.Tick(80);
            VoxelWorldState state;
            using (var q = Em.CreateEntityQuery(typeof(VoxelWorldState))) state = q.GetSingleton<VoxelWorldState>();
            var perColumn = new NativeHashMap<int2, int>(256, Allocator.Temp);
            foreach (var pair in state.LoadedSubchunks)
            {
                perColumn.TryGetValue(pair.Key.xz, out int n);
                perColumn[pair.Key.xz] = n + 1;
            }
            int columns = perColumn.Count, subchunks = 0, most = 0, fewest = int.MaxValue;
            foreach (var pair in perColumn)
            {
                subchunks += pair.Value;
                most = math.max(most, pair.Value);
                fewest = math.min(fewest, pair.Value);
            }
            perColumn.Dispose();
            Debug.Log($"[Stream] {columns} columns, {subchunks} subchunks: {subchunks / (float)math.max(1, columns):0.0} a column on average (from {fewest} to {most})");
            Assert.Greater(columns, 0);
        }
    }
}
