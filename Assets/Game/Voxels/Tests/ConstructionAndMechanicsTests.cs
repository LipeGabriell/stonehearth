using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Construction and machines in a hall carved out of the solid rock deep underground
    /// (voxels 16..47 x 16..31, y -124..-113, floor of stone at y -125), so shapes are exact.
    /// </summary>
    public class ConstructionAndMechanicsTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit, _water;
        ConstructionSystem _construction;
        MechanicsSystem _mechanics;

        const int Floor = -124;          // first air voxel above the stone floor
        const int Ceiling = -113;        // last carved voxel
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, Ceiling, 31);
        const float Dt = 0.25f;

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("ColonyTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _construction = _world.CreateSystemManaged<ConstructionSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _water = _world.CreateSystem<WaterSimulationSystem>();
            _mechanics = _world.CreateSystemManaged<MechanicsSystem>();

            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            using (var q = _em.CreateEntityQuery(typeof(WaterSettings)))
            {
                var settings = q.GetSingleton<WaterSettings>();
                settings.FixedStepsPerUpdate = 1;
                q.SetSingleton(settings);
            }
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
            Colony.SetStock(_em, default);

            for (int sx = 1; sx <= 2; sx++)
                VoxelWorldBootstrap.RequestLoad(_em, new int3(sx, -8, 1));
            Tick();
            for (int x = HallMin.x; x <= HallMax.x; x++)
            for (int y = HallMin.y; y <= HallMax.y; y++)
            for (int z = HallMin.z; z <= HallMax.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
        }

        [TearDown]
        public void TearDown()
        {
            if (_world != null && _world.IsCreated)
                _world.Dispose();
        }

        [Test]
        public void DraftUndo_RestoresJoinedWallsAndStopsAtBuild()
        {
            var h = new DraftHistory();
            var p = new int3(20, Floor, 21);
            ConstructionApi.Drafting = true;
            try
            {
                h.Begin(_em);
                Assert.IsTrue(ConstructionApi.SubmitWall(_em, p, p + new int3(4,0,0), 4, BlockIds.Planks, out var site).Ok);
                h.End(_em);
                h.Begin(_em);
                Assert.IsTrue(ConstructionApi.SubmitWall(_em, p, p + new int3(0,0,4), 4, BlockIds.Planks, out var same).Ok);
                h.End(_em);
                Assert.AreEqual(site, same);
                Assert.IsTrue(h.Undo(_em));
                Assert.AreEqual(1, _em.GetBuffer<ManualWall>(site).Length);
                Assert.AreEqual(20, _em.GetBuffer<BuildTask>(site).Length);
                ConstructionApi.BuildDrafts(_em);
                Assert.IsFalse(h.Undo(_em));
                Assert.IsTrue(_em.Exists(site));
            }
            finally { ConstructionApi.Drafting = false; }
        }

        [Test]
        public void Floor_LevelsNaturalSlopeOnlyAfterConfirmation()
        {
            int3 p = new int3(23, Floor - 1, 21);
            int3 up = new int3(0, 1, 0);
            VoxelWorldBootstrap.RequestEdit(_em, p + up, BlockIds.Dirt);
            VoxelWorldBootstrap.RequestEdit(_em, p + up * 2, BlockIds.Grass);
            Tick();
            Colony.SetStock(_em, new ColonyStock { Log = 10 });
            ConstructionApi.Drafting = true;
            Entity site;
            try { Assert.IsTrue(ConstructionApi.SubmitFloor(_em, p, p + new int3(2,0,0), BlockIds.Planks, out site).Ok); }
            finally { ConstructionApi.Drafting = false; }
            Tick(8);
            Assert.AreEqual(BlockIds.Grass, Block(p + up * 2));
            ConstructionApi.BuildDrafts(_em);
            Tick(100);
            Assert.AreEqual(BlockIds.Air, Block(p + up * 2));
            Assert.AreEqual(BlockIds.Air, Block(p + up));
            Assert.AreEqual(BlockIds.Planks, Block(p));
            Assert.AreEqual(PlanProblem.Occupied, ConstructionApi.SubmitFloor(_em, p, p, BlockIds.StoneBrick, out _).Problem);
        }

        [Test]
        public void TransformDraft_RotatesContentsAndRebuildsFoundationWithoutDrift()
        {
            var room = SmallHouse();
            room.Wall1 = BlockIds.StoneBrick;
            ConstructionApi.Drafting = true;
            Entity site;
            try { Assert.IsTrue(ConstructionApi.SubmitRoom(_em, room, out site).Ok); }
            finally { ConstructionApi.Drafting = false; }
            var spot = room.Corner + new int3(2,1,2);
            _em.AddBuffer<SiteFixture>(site).Add(new SiteFixture { Kind = PartKind.Bed, Anchor = spot });
            var door = _em.GetBuffer<SiteOpening>(site)[0];
            int count = _em.GetBuffer<BuildTask>(site).Length;
            var move = new int3(1,1,1);
            var h = new DraftHistory();
            h.Begin(_em);
            var check = ConstructionApi.TransformDraft(_em, site, move, 1);
            Assert.IsTrue(check.Ok, check.ToString());
            h.End(_em);
            var turned = _em.GetComponentData<BuildingSpec>(site).Room;
            Assert.AreEqual(1, turned.DoorSide);
            Assert.AreEqual(room.Wall1, turned.WallOf(2));
            Assert.AreEqual(room.Size.yx, turned.Size);
            Assert.AreEqual(count + room.Size.x * room.Size.y, _em.GetBuffer<BuildTask>(site).Length);
            Assert.AreEqual(2, _em.GetBuffer<SiteFixture>(site)[0].Orientation);
            Assert.AreEqual(6, _em.GetBuffer<SiteOpening>(site)[0].Orientation);
            Assert.IsFalse(ConstructionApi.TransformDraft(_em, site, new int3(100,0,0), 0).Ok);
            Assert.AreEqual(turned.Corner, _em.GetComponentData<BuildingSpec>(site).Room.Corner);
            Assert.IsTrue(h.Undo(_em));
            Assert.AreEqual(spot, _em.GetBuffer<SiteFixture>(site)[0].Anchor);
            for (int i = 0; i < 4; i++) Assert.IsTrue(ConstructionApi.TransformDraft(_em, site, default, 1).Ok);
            Assert.AreEqual(room.Corner, _em.GetComponentData<BuildingSpec>(site).Room.Corner);
            Assert.AreEqual(door.Cell, _em.GetBuffer<SiteOpening>(site)[0].Cell);
            Assert.AreEqual(spot, _em.GetBuffer<SiteFixture>(site)[0].Anchor);
            ConstructionApi.BuildDrafts(_em);
            Assert.IsFalse(ConstructionApi.TransformDraft(_em, site, move, 0).Ok);
        }

        [Test]
        public void ManualDraft_MovesWallAndFloorTogetherAndRejectsOccupiedDestination()
        {
            int3 p = new int3(23, Floor - 1, 21);
            int3 up = new int3(0, 1, 0);
            int3 shift = new int3(5, 0, 0);
            ConstructionApi.Drafting = true;
            Entity site;
            try
            {
                Assert.IsTrue(ConstructionApi.SubmitFloor(_em, p, p + new int3(3,0,2), BlockIds.Planks, out site).Ok);
                Assert.IsTrue(ConstructionApi.SubmitWall(_em, p + up, p + up + new int3(3,0,0), 4, BlockIds.Planks, out var same).Ok);
                Assert.AreEqual(site, same);
            }
            finally { ConstructionApi.Drafting = false; }
            VoxelWorldBootstrap.RequestEdit(_em, p + shift + up, BlockIds.StoneBrick);
            Tick();
            Assert.AreEqual(PlanProblem.Occupied, ConstructionApi.TransformDraft(_em, site, shift, 0).Problem);
            Assert.AreEqual(p + up, _em.GetBuffer<ManualWall>(site)[0].Segment.A);
            VoxelWorldBootstrap.RequestEdit(_em, p + shift + up, BlockIds.Dirt);
            Tick();
            Assert.IsTrue(ConstructionApi.TransformDraft(_em, site, shift, 0).Ok);
            Assert.AreEqual(p + shift + up, _em.GetBuffer<ManualWall>(site)[0].Segment.A);
            Assert.AreEqual(28, _em.GetBuffer<BuildTask>(site).Length);
            Assert.IsTrue(ConstructionApi.TransformDraft(_em, site, up, -1).Ok);
            var wall = _em.GetBuffer<ManualWall>(site)[0].Segment;
            Assert.AreEqual(3, math.abs(wall.B.z - wall.A.z));
            Assert.AreEqual(Floor + 1, wall.A.y);
            Assert.AreEqual(28, _em.GetBuffer<BuildTask>(site).Length);
        }

        void Tick(int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                _streaming.Update(_world.Unmanaged);
                _construction.Update();
                _edit.Update(_world.Unmanaged);
                _water.Update(_world.Unmanaged);
                _mechanics.Update();
            }
        }

        ushort Block(int3 v)
        {
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(_em, v, out ushort block));
            return block;
        }

        static RoomSpec SmallHouse() => new RoomSpec
        {
            Corner = new int3(20, Floor, 20),
            Size = new int2(7, 6),
            WallHeight = 5,
            Floor = BlockIds.StoneBrick,
            Wall = BlockIds.Planks,
            Roof = BlockIds.RoofTiles,
            Foundation = BlockIds.StoneBrick,
            RoofStyle = RoofStyle.Gable,
            DoorSide = 0,
            Windows = true,
        };

        NativeList<PlannedVoxel> Plan(in RoomSpec spec)
        {
            VoxelReader reader = VoxelReader.Create(_em);
            var plan = new NativeList<PlannedVoxel>(512, Allocator.Temp);
            BuildPlanner.Room(spec, ref reader, plan);
            return plan;
        }

        // ---------------- Plans ----------------

        [Test]
        public void Room_HasFloorWallsDoorAndRoof_InStageOrder()
        {
            RoomSpec spec = SmallHouse();
            using NativeList<PlannedVoxel> plan = Plan(spec);
            int floor = 0, walls = 0, roof = 0;
            var cells = new NativeHashSet<int3>(plan.Length, Allocator.Temp);
            foreach (PlannedVoxel p in plan)
            {
                Assert.IsTrue(cells.Add(p.Voxel), $"no voxel planned twice ({p.Voxel})");
                if (p.Stage == BuildStage.Foundation && p.Block != BlockIds.Air) floor++;
                if (p.Stage == BuildStage.Walls) walls++;
                if (p.Stage == BuildStage.Roof) roof++;
            }
            Assert.AreEqual(7 * 6, floor, "the floor covers the footprint; the stone floor needs no foundation");
            Assert.Greater(walls, 2 * (7 + 6 - 2) * 4 - 10, "walls all round, minus the openings");
            Assert.Greater(roof, 7 * 6, "the roof covers the room with an overhang");

            // Door: middle of the -z wall, four tall and three wide (a villager with a hat fits).
            int doorX = (20 + 26) / 2;
            for (int h = 1; h <= BuildPlanner.DoorHeight; h++)
                Assert.IsFalse(cells.Contains(new int3(doorX, Floor + h, 20)), "door is open");
            Assert.IsTrue(cells.Contains(new int3(doorX, Floor + BuildPlanner.DoorHeight + 1, 20)), "lintel above the door");
            cells.Dispose();
        }

        [Test]
        public void Check_RejectsFloatingPlans_AndAcceptsARoom()
        {
            using NativeList<PlannedVoxel> room = Plan(SmallHouse());
            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsTrue(BuildPlanner.Check(room.AsArray(), ref reader).Ok);

            var floating = new NativeList<PlannedVoxel>(Allocator.Temp)
            {
                new PlannedVoxel { Voxel = new int3(30, Floor + 5, 25), Block = BlockIds.Planks, Stage = BuildStage.Walls },
                new PlannedVoxel { Voxel = new int3(31, Floor + 5, 25), Block = BlockIds.Planks, Stage = BuildStage.Walls },
            };
            PlanCheck check = BuildPlanner.Check(floating.AsArray(), ref reader);
            Assert.AreEqual(PlanProblem.Floating, check.Problem);
            Assert.AreEqual(2, check.ProblemCount);

            // The same beam on a column down to the floor is fine.
            for (int y = Floor; y < Floor + 5; y++)
                floating.Add(new PlannedVoxel { Voxel = new int3(30, y, 25), Block = BlockIds.Planks, Stage = BuildStage.Walls });
            Assert.IsTrue(BuildPlanner.Check(floating.AsArray(), ref reader).Ok);
            floating.Dispose();
        }

        // ---------------- Building ----------------

        [Test]
        public void Site_BuildsTheWholeHouse_InOrder_NeverFloating_AndCleansUpItsScaffolding()
        {
            RoomSpec spec = SmallHouse();
            using NativeList<PlannedVoxel> plan = Plan(spec);
            int planks = 0, stone = 0;
            foreach (PlannedVoxel p in plan)
            {
                if (p.Block == BlockIds.StoneBrick) stone++;
                else if (p.Block != BlockIds.Air) planks++; // planks and roof tiles
            }
            Colony.SetStock(_em, new ColonyStock { Log = BuildCredit.Resources(planks) + 40, Stone = BuildCredit.Resources(stone) });

            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 4).Ok);
            bool sawScaffold = false;
            BuildStage highestStageSeen = BuildStage.Foundation;
            for (int tick = 0; tick < 3000; tick++)
            {
                Tick();
                ConstructionSite state = _em.GetComponentData<ConstructionSite>(site);
                if (state.Status == SiteStatus.Complete) break;
                Assert.AreNotEqual(SiteStatus.Blocked, state.Status, $"blocked: {state.Describe()} at {state.ReasonVoxel}");

                // Stages never go backwards: a later stage starts only when earlier ones are done.
                Assert.GreaterOrEqual(state.Stage, highestStageSeen);
                highestStageSeen = state.Stage;
                sawScaffold |= _em.GetBuffer<ScaffoldTower>(site).Length > 0;
                if (tick % 10 == 0) AssertNothingFloats(plan);
            }

            ConstructionSite done = _em.GetComponentData<ConstructionSite>(site);
            Assert.AreEqual(SiteStatus.Complete, done.Status, done.Describe());
            foreach (PlannedVoxel p in plan)
                Assert.AreEqual(p.Block, Block(p.Voxel), $"built as planned at {p.Voxel}");
            Assert.IsTrue(sawScaffold, "the roof is out of reach from the ground: scaffolding went up");
            Assert.AreEqual(0, _em.GetBuffer<ScaffoldTower>(site).Length);
            for (int x = HallMin.x; x <= HallMax.x; x++)
            for (int y = HallMin.y; y <= HallMax.y; y++)
            for (int z = HallMin.z; z <= HallMax.z; z++)
                Assert.AreNotEqual(BlockIds.Scaffold, Block(new int3(x, y, z)), "all scaffolding taken down");

            ColonyStock stock = Colony.Stock(_em);
            Assert.AreEqual(40, stock.Log, "structural cost and recovered scaffold logs match the estimate");
            Assert.AreEqual(0, stock.Stone);
        }

        void AssertNothingFloats(NativeList<PlannedVoxel> plan)
        {
            var built = new NativeList<PlannedVoxel>(plan.Length, Allocator.Temp);
            foreach (PlannedVoxel p in plan)
                if (p.Block != BlockIds.Air && Block(p.Voxel) == p.Block)
                    built.Add(p);
            if (built.Length > 0)
            {
                VoxelReader reader = VoxelReader.Create(_em);
                PlanCheck check = BuildPlanner.Check(built.AsArray(), ref reader);
                Assert.IsTrue(check.Ok, "what is built so far stands on the ground: " + check);
            }
            built.Dispose();
        }

        [Test]
        public void Site_WithoutMaterial_IsBlockedWithTheReason_AndResumesWhenStocked()
        {
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, SmallHouse(), out Entity site).Ok);
            Tick(4);
            ConstructionSite state = _em.GetComponentData<ConstructionSite>(site);
            Assert.AreEqual(SiteStatus.Blocked, state.Status);
            Assert.AreEqual(BlockReason.NoMaterial, state.Reason);
            DynamicBuffer<BuildTask> tasks = _em.GetBuffer<BuildTask>(site);
            for (int i = 0; i < tasks.Length; i++)
                Assert.IsFalse(tasks[i].Done && tasks[i].Block != BlockIds.Air, "nothing built without material");

            Colony.SetStock(_em, new ColonyStock { Log = 500, Stone = 500 });
            Tick(20);
            state = _em.GetComponentData<ConstructionSite>(site);
            Assert.AreNotEqual(SiteStatus.Blocked, state.Status);
            Assert.Greater(state.Total - state.Remaining, 0, "work resumed");
        }

        [Test]
        public void DarkBricks_TakeOnlyDarkStone_AndEachRockGivesItsOwnStone()
        {
            Assert.AreEqual(Item.DarkStone, Hearth.Village.VillagerSystem.DropFor(BlockIds.StoneDark), "dark rock gives dark stone");
            Assert.AreEqual(Item.Sandstone, Hearth.Village.VillagerSystem.DropFor(BlockIds.SandstoneDark), "yellow rock gives sandstone");
            Assert.AreEqual(Item.Stone, Hearth.Village.VillagerSystem.DropFor(BlockIds.Stone));
            Assert.IsTrue(Colony.CostOf(BlockIds.StoneBrickDark, out Item cost));
            Assert.AreEqual(Item.DarkStone, cost);

            var plan = new NativeList<PlannedVoxel>(Allocator.Temp);
            for (int x = 30; x < 33; x++)
                plan.Add(new PlannedVoxel { Voxel = new int3(x, Floor, 24), Block = BlockIds.StoneBrickDark, Stage = BuildStage.Walls });
            Colony.SetStock(_em, new ColonyStock { Stone = 50 });
            Assert.IsTrue(ConstructionApi.Submit(_em, plan, out Entity site).Ok);
            plan.Dispose();
            Tick(20);
            Assert.AreEqual(BlockReason.NoMaterial, _em.GetComponentData<ConstructionSite>(site).Reason, "plain stone will not do for dark bricks");
            ColonyStock stock = Colony.Stock(_em);
            stock.Add(Item.DarkStone, 3);
            Colony.SetStock(_em, stock);
            Tick(60);
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status, "with dark stone the wall goes up");
            Assert.AreEqual(50, Colony.Stock(_em).Get(Item.Stone), "and the plain stone is untouched");
        }

        [Test]
        public void ABlueprint_RebuildsTheSamePlan_Shifted_AndTurnsItsDoorWithItsWall()
        {
            string folder = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "plantas-test");
            string old = Blueprints.Folder;
            Blueprints.Folder = folder;
            try
            {
                Assert.IsTrue(ConstructionApi.SubmitRoom(_em, SmallHouse(), out Entity site).Ok);
                RoomSpec kept = _em.GetComponentData<BuildingSpec>(site).Room;
                string path = Blueprints.Write(Blueprints.FromRooms("Casinha do teste", new[] { kept }));
                Blueprint read = Blueprints.Read(path, out string error);
                Assert.IsNull(error);
                Assert.AreEqual("Casinha do teste", read.name);

                // The same plan, only shifted.
                var shift = new int3(6, 0, 3);
                RoomSpec again = Blueprints.Place(read, kept.Corner + shift, 0)[0];
                VoxelReader world = VoxelReader.Create(_em);
                var a = new NativeList<PlannedVoxel>(Allocator.Temp);
                var b = new NativeList<PlannedVoxel>(Allocator.Temp);
                BuildPlanner.Room(kept, ref world, a);
                BuildPlanner.Room(again, ref world, b);
                var shifted = new System.Collections.Generic.HashSet<(int3, ushort)>();
                foreach (PlannedVoxel p in a) shifted.Add((p.Voxel + shift, p.Block));
                int same = 0;
                foreach (PlannedVoxel p in b) if (shifted.Contains((p.Voxel, p.Block))) same++;
                Assert.Greater(same, b.Length * 9 / 10, "the same plan, moved (the ground below may differ a little)");
                a.Dispose();
                b.Dispose();

                // Turned a quarter: the footprint swaps and the door follows its wall.
                RoomSpec turned = Blueprints.Place(read, kept.Corner, 1)[0];
                Assert.AreEqual(new int2(kept.Size.y, kept.Size.x), turned.Size);
                Assert.AreEqual((kept.DoorSide + 1) % 4, turned.DoorSide);
                RoomSpec round = Blueprints.Place(read, kept.Corner, 4)[0];
                Assert.AreEqual(kept.Corner, round.Corner, "four quarters: back where it was");

                // A broken file: an error, no exception.
                string broken = System.IO.Path.Combine(folder, "estragada.json");
                System.IO.File.WriteAllText(broken, "{ isto não é json");
                Assert.IsNull(Blueprints.Read(broken, out error));
                Assert.IsNotNull(error);
                Assert.AreEqual(1, Blueprints.List().Count, "the broken one is left out of the list");
            }
            finally
            {
                Blueprints.Folder = old;
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }

        [Test]
        public void AWallLine_HasItsColumns_AndComesDownForItsMaterial_UnlessSomethingRestsOnIt()
        {
            var plan = new NativeList<PlannedVoxel>(Allocator.Temp);
            BuildPlanner.WallLine(new int3(30, Floor, 24), new int3(35, Floor, 24), 4, BlockIds.Planks, plan);
            Assert.AreEqual(6 * 4, plan.Length, "|B-A|+1 columns times the height");
            plan.Dispose();

            Colony.SetStock(_em, new ColonyStock { Log = 40 });
            Assert.IsTrue(ConstructionApi.SubmitWall(_em, new int3(30, Floor, 24), new int3(35, Floor, 24), 4, BlockIds.Planks, out Entity site).Ok);
            Tick(120);
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status);
            Assert.AreEqual(39, Colony.Stock(_em).Get(Item.Log), "twenty-four blocks use one log");
            Assert.IsTrue(ConstructionApi.TryWallAt(_em, new int3(32, Floor + 2, 24), out WallSegment wall, out _));

            // A beam resting only on this wall: taking the wall down is refused.
            VoxelWorldBootstrap.RequestEdit(_em, new int3(32, Floor + 4, 24), BlockIds.Planks);
            VoxelWorldBootstrap.RequestEdit(_em, new int3(32, Floor + 4, 25), BlockIds.Planks);
            Tick();
            Assert.AreEqual(PlanProblem.Floating, ConstructionApi.SubmitRemoveWall(_em, wall, out _).Problem, "the beam would hang");
            VoxelWorldBootstrap.RequestEdit(_em, new int3(32, Floor + 4, 24), BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(_em, new int3(32, Floor + 4, 25), BlockIds.Air);
            Tick();

            Assert.IsTrue(ConstructionApi.SubmitRemoveWall(_em, wall, out Entity down).Ok);
            Tick(120);
            for (int x = 30; x <= 35; x++) Assert.AreEqual(BlockIds.Air, Block(new int3(x, Floor + 1, 24)));
            Assert.AreEqual(40, Colony.Stock(_em).Get(Item.Log), "one log came back for twenty-four blocks");
        }

        /// <summary>H4-5 e H4-6: os blocos de obsidiana e de madeira ancestral, pelo que custam.</summary>
        [TestCase(BlockIds.Obsidian, Item.Obsidian)]
        [TestCase(BlockIds.AncientPlanks, Item.AncientLog)]
        public void ObsidianAndAncientWoodBlocks_AreBuiltFromTheirOwnMaterial(ushort block, Item item)
        {
            Colony.SetStock(_em, new ColonyStock { Log = 5, Stone = 5 });
            var cells = new System.Collections.Generic.List<int3>();
            for (int x = 30; x < 35; x++) cells.Add(new int3(x, Floor, 24));
            Assert.IsTrue(ConstructionApi.SubmitBlocks(_em, cells, block, out Entity site).Ok);
            Tick(60);
            Assert.AreNotEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status, "sem o material, espera");
            Colony.AddToStock(_em, item, 1);
            Tick(60);
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status);
            Assert.AreEqual(block, Block(cells[0]));
            Assert.AreEqual(0, Colony.Stock(_em).Get(item), "uma unidade para os cinco");
        }

        [Test]
        public void FiveBricks_TakeOneStone_AndABlockInMidAirIsRefused()
        {
            Colony.SetStock(_em, new ColonyStock { Stone = 9 });
            var cells = new System.Collections.Generic.List<int3>();
            for (int x = 30; x < 35; x++) cells.Add(new int3(x, Floor, 24));
            Assert.IsTrue(ConstructionApi.SubmitBlocks(_em, cells, BlockIds.StoneBrick, out Entity site).Ok);
            Tick(60);
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status);
            Assert.AreEqual(8, Colony.Stock(_em).Get(Item.Stone), "the first stone covers the five bricks");
            PlanCheck floating = ConstructionApi.SubmitBlocks(_em, new[] { new int3(30, Floor + 6, 28) }, BlockIds.StoneBrick, out _);
            Assert.AreEqual(PlanProblem.Floating, floating.Problem);
            StringAssert.Contains("sem apoio", floating.ToString());
        }

        /// <summary>Builds a site to the end, checking on the way that nothing built floats.</summary>
        void BuildToTheEnd(Entity site, NativeList<PlannedVoxel> plan, int most = 6000)
        {
            for (int tick = 0; tick < most; tick++)
            {
                Tick();
                ConstructionSite state = _em.GetComponentData<ConstructionSite>(site);
                if (state.Status == SiteStatus.Complete) break;
                Assert.AreNotEqual(SiteStatus.Blocked, state.Status, $"blocked: {state.Describe()} at {state.ReasonVoxel}");
                if (tick % 20 == 0) AssertNothingFloats(plan);
            }
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status);
        }

        [Test]
        public void ADraggedRoom_IsTheSizeDragged_AndAHipRoofCoversItWithoutFloating()
        {
            RoomSpec style = SmallHouse();
            style.RoofStyle = RoofStyle.Hip;
            // Dragged from the far corner back: seven by five.
            RoomSpec room = RoomSpec.FromDrag(new int3(28, Floor, 26), new int3(22, Floor, 22), style);
            Assert.AreEqual(new int2(7, 5), room.Size);
            Assert.AreEqual(new int3(22, Floor, 22), room.Corner);
            Assert.AreEqual(new int2(RoomSpec.MinDrag, RoomSpec.MinDrag), RoomSpec.FromDrag(new int3(30, Floor, 30), new int3(30, Floor, 30), style).Size, "a click is the smallest room");

            NativeList<PlannedVoxel> plan = Plan(room);
            int3 lo = new int3(int.MaxValue), hi = new int3(int.MinValue);
            var covered = new System.Collections.Generic.HashSet<int2>();
            foreach (PlannedVoxel p in plan)
            {
                if (p.Stage == BuildStage.Walls && p.Block == room.Wall && p.Voxel.y <= Floor + room.WallHeight)
                {
                    lo = math.min(lo, p.Voxel);
                    hi = math.max(hi, p.Voxel);
                }
                if (p.Stage == BuildStage.Roof) covered.Add(p.Voxel.xz);
            }
            Assert.AreEqual(new int2(22, 22), lo.xz, "the walls stand where the drag began");
            Assert.AreEqual(new int2(28, 26), hi.xz, "and end where it ended: 7 × 5");
            for (int x = 21; x <= 29; x++)
            for (int z = 21; z <= 27; z++)
                Assert.IsTrue(covered.Contains(new int2(x, z)), $"the four-sided roof covers ({x}, {z}), overhang included");
            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsTrue(BuildPlanner.Check(plan.AsArray(), ref reader).Ok, "nothing floats");

            Colony.SetStock(_em, new ColonyStock { Log = 2000, Stone = 2000 });
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, room, out Entity site, builders: 4).Ok);
            BuildToTheEnd(site, plan);
            Assert.AreEqual(BlockIds.RoofTiles, Block(new int3(25, Floor + room.WallHeight + 3, 24)), "the ridge is up");
            plan.Dispose();
        }

        [Test]
        public void AnOpenSide_KeepsItsCornerPostsAndABeam_AndTheRoofStillStands()
        {
            RoomSpec room = SmallHouse(); // 7 × 6 at (20, 20), the door at the front
            room.OpenSides = 1 << 2;      // the back left open: a porch
            int top = Floor + room.WallHeight, back = room.Corner.z + room.Size.y - 1;
            NativeList<PlannedVoxel> plan = Plan(room);
            bool leftPost = false, rightPost = false;
            foreach (PlannedVoxel p in plan)
            {
                if (p.Block != room.Wall || p.Voxel.z != back || p.Voxel.y > top) continue;
                bool corner = p.Voxel.x == 20 || p.Voxel.x == 26;
                Assert.IsTrue(corner || p.Voxel.y == top, $"only posts and the beam on the open side, not {p.Voxel}");
                if (p.Voxel.x == 20 && p.Voxel.y == Floor + 1) leftPost = true;
                if (p.Voxel.x == 26 && p.Voxel.y == Floor + 1) rightPost = true;
            }
            Assert.IsTrue(leftPost && rightPost, "both corner posts reach the floor");
            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsTrue(BuildPlanner.Check(plan.AsArray(), ref reader).Ok, "the roof rests on posts and beam");
            plan.Dispose();

            // Blueprints keep it, and turning a blueprint turns the open side with its wall.
            Blueprint bp = Blueprints.FromRooms("varanda", new[] { room });
            RoomSpec turned = Blueprints.Place(bp, room.Corner, 1)[0];
            Assert.AreEqual(1 << 3, turned.OpenSides, "the back, turned a quarter, is the left");
        }

        [Test]
        public void ARoofAlone_RestsOnWallsAlreadyStanding_ButNotOnAir()
        {
            RoomSpec walls = SmallHouse();
            walls.RoofStyle = RoofStyle.None;
            Colony.SetStock(_em, new ColonyStock { Log = 2000, Stone = 2000 });
            NativeList<PlannedVoxel> plan = Plan(walls);
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, walls, out Entity site, builders: 4).Ok);
            BuildToTheEnd(site, plan);
            plan.Dispose();

            int top = walls.Corner.y + walls.WallHeight;
            int3 far = walls.Corner + new int3(walls.Size.x - 1, 0, walls.Size.y - 1);
            RoomSpec roof = RoomSpec.RoofOver(new int3(walls.Corner.x, top, walls.Corner.z), new int3(far.x, top, far.z), top, RoofStyle.Hip, BlockIds.RoofTiles, BlockIds.Planks);
            Assert.AreEqual(walls.Size, roof.Size);
            var roofPlan = new NativeList<PlannedVoxel>(256, Allocator.Temp);
            BuildPlanner.Roof(roof, roofPlan);
            Assert.IsTrue(ConstructionApi.SubmitRoof(_em, roof, out Entity roofSite, builders: 4).Ok, "a roof on the walls");
            BuildToTheEnd(roofSite, roofPlan);
            Assert.AreEqual(BlockIds.RoofTiles, Block(new int3(23, top + 1, 20)), "it sits on the front wall");
            roofPlan.Dispose();

            RoomSpec loose = RoomSpec.RoofOver(new int3(36, 0, 18), new int3(40, 0, 22), Floor + 5, RoofStyle.Flat, BlockIds.RoofTiles, BlockIds.Planks);
            Assert.AreEqual(PlanProblem.Floating, ConstructionApi.SubmitRoof(_em, loose, out _).Problem, "over bare ground it would float");
        }

        [Test]
        public void ATwoStoreyHouse_IsBuiltWithoutFloating_AndItsStairsLeadUp()
        {
            RoomSpec spec = SmallHouse();
            spec.Size = new int2(9, 7);
            spec.WallHeight = 4; // two storeys inside the test hall's height
            spec.RoofStyle = RoofStyle.Flat;
            Assert.IsTrue(BuildPlanner.FitsStairs(spec));
            VoxelReader world = VoxelReader.Create(_em);
            var plan = new NativeList<PlannedVoxel>(Allocator.Temp);
            BuildPlanner.TwoStoreys(spec, ref world, plan);
            Assert.IsTrue(BuildPlanner.Check(plan.AsArray(), ref world).Ok, "the whole house checks out");
            Colony.SetStock(_em, new ColonyStock { Log = 2000, Stone = 2000 });
            Assert.IsTrue(ConstructionApi.SubmitTwoStoreys(_em, spec, out Entity site, builders: 4).Ok);
            for (int tick = 0; tick < 6000; tick++)
            {
                Tick();
                ConstructionSite state = _em.GetComponentData<ConstructionSite>(site);
                if (state.Status == SiteStatus.Complete) break;
                Assert.AreNotEqual(SiteStatus.Blocked, state.Status, $"blocked: {state.Describe()} at {state.ReasonVoxel}");
                if (tick % 20 == 0) AssertNothingFloats(plan);
            }
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status);
            plan.Dispose();

            // From the ground floor up the stairs to the upper floor.
            world = VoxelReader.Create(_em);
            RoomSpec upper = BuildPlanner.UpperOf(spec);
            var path = new System.Collections.Generic.List<int3>();
            int3 below = new int3(spec.Corner.x + 3, spec.Corner.y + 1, spec.Corner.z + 2);
            int3 above = new int3(spec.Corner.x + 2, upper.Corner.y + 1, spec.Corner.z + 2);
            Assert.IsTrue(Hearth.Village.Nav.IsWalkable(ref world, below), "room to stand downstairs");
            Assert.IsTrue(Hearth.Village.Nav.IsWalkable(ref world, above), "and upstairs");
            Assert.IsTrue(Hearth.Village.Nav.FindPath(ref world, below, new[] { above }, path), "a way up the stairs");
            int highest = int.MinValue;
            foreach (int3 p in path) highest = math.max(highest, p.y);
            Assert.AreEqual(upper.Corner.y + 1, highest, "and it reaches the upper floor");
        }

        [Test]
        public void ThePreview_ShowsTheBill_AndWhereItWouldFloat()
        {
            Colony.SetStock(_em, new ColonyStock { Log = 1, Stone = 500 });
            var cost = new PlanCost();
            var problems = new NativeList<int3>(16, Allocator.Temp);
            PlanCheck check = ConstructionApi.PreviewRoom(_em, SmallHouse(), cost, problems);
            Assert.IsTrue(check.Ok, check.ToString());
            Assert.AreEqual(0, problems.Length);
            Assert.Greater(cost.Need(Item.Log), 1, "the walls take more than one log");
            Assert.Greater(cost.Need(Item.Stone), 0, "the floor and foundation take stone");
            Assert.IsFalse(cost.Covered, "not enough logs yet");
            StringAssert.Contains("(tem 1)", cost.Describe());

            // A beam in mid-air: every voxel of it shows as floating.
            var plan = new NativeList<PlannedVoxel>(Allocator.Temp);
            for (int x = 30; x < 34; x++) plan.Add(new PlannedVoxel { Voxel = new int3(x, Floor + 6, 24), Block = BlockIds.Planks, Stage = BuildStage.Walls });
            check = ConstructionApi.Preview(_em, plan, cost, problems);
            Assert.AreEqual(PlanProblem.Floating, check.Problem);
            Assert.AreEqual(4, problems.Length, "each floating voxel is listed");
            Assert.AreEqual(1, cost.Need(Item.Log), "four blocks: one log");
            plan.Dispose();
            problems.Dispose();
        }

        [Test]
        public void ARoad_ResurfacesTheGround_StoneByStone()
        {
            Colony.SetStock(_em, new ColonyStock { Stone = 10 });
            Assert.IsTrue(ConstructionApi.SubmitRoad(_em, new int3(30, Floor - 1, 24), new int3(34, Floor - 1, 24), out Entity site).Ok);
            Assert.AreEqual(5, _em.GetBuffer<BuildTask>(site).Length, "one gravel block per column, on top of the ground");
            Tick(80);
            for (int x = 30; x <= 34; x++)
            {
                Assert.AreEqual(BlockIds.Road, Block(new int3(x, Floor - 1, 24)), "the ground's top became road");
                Assert.AreEqual(BlockIds.Air, Block(new int3(x, Floor, 24)), "nothing piled on it");
            }
            Assert.AreEqual(9, Colony.Stock(_em).Get(Item.Stone), "the first stone covers all five blocks");
            Assert.AreEqual(SiteStatus.Complete, _em.GetComponentData<ConstructionSite>(site).Status);
        }

        [Test]
        public void Site_NeedsALogForScaffolding_WhenTheWorkIsHigh()
        {
            // A column eight voxels tall: the top half is out of reach from the floor.
            var plan = new NativeList<PlannedVoxel>(Allocator.Temp);
            for (int y = Floor; y < Floor + 8; y++)
                plan.Add(new PlannedVoxel { Voxel = new int3(30, y, 24), Block = BlockIds.StoneBrick, Stage = BuildStage.Walls });
            Colony.SetStock(_em, new ColonyStock { Stone = 8 });
            Assert.IsTrue(ConstructionApi.Submit(_em, plan, out Entity site).Ok);
            plan.Dispose();

            Tick(80);
            ConstructionSite state = _em.GetComponentData<ConstructionSite>(site);
            Assert.AreEqual(SiteStatus.Blocked, state.Status);
            Assert.AreEqual(BlockReason.NoScaffoldMaterial, state.Reason);
            Assert.AreEqual(Floor + CharacterScale.Reach + 1, state.ReasonVoxel.y,
                "built up to the reach of a villager standing on the floor beside it");

            Colony.AddToStock(_em, Item.Log, 1);
            Tick(200);
            state = _em.GetComponentData<ConstructionSite>(site);
            Assert.AreEqual(SiteStatus.Complete, state.Status, state.Describe());
            Assert.AreEqual(1, Colony.Stock(_em).Log, "the scaffold's log came back");
        }

        // ---------------- Mechanics ----------------

        Entity Place(PartKind kind, int3 anchor, byte orientation = 0)
        {
            PlaceError error = MechanicsApi.TryPlace(_em, kind, anchor, orientation, out Entity part);
            Assert.AreEqual(PlaceError.None, error, $"{kind} at {anchor}");
            return part;
        }

        [Test]
        public void Gearbox_ClosedSides_RefuseConnections()
        {
            int y = Floor;
            // crank -> shaft -> gearbox A | gearbox B -> shaft; and a shaft off A's +z side.
            Entity crank = Place(PartKind.HandCrank, new int3(20, y, 30));
            Place(PartKind.Shaft, new int3(21, y, 30));
            Entity a = Place(PartKind.Gearbox, new int3(22, y, 30));
            Entity b = Place(PartKind.Gearbox, new int3(23, y, 30));
            Entity beyond = Place(PartKind.Shaft, new int3(24, y, 30));
            Entity side = Place(PartKind.Shaft, new int3(22, y, 31), 2);
            Entity diagonal = Place(PartKind.Shaft, new int3(23, y, 31), 1); // +x+z of A
            Tick();
            int net = _em.GetComponentData<MechanicalPart>(crank).Network;
            Assert.AreEqual(net, _em.GetComponentData<MechanicalPart>(beyond).Network, "open gearboxes side by side join");

            // A closes its +x side: B and what is past it stop turning with the crank; the +z side
            // stays; the diagonal between +x (closed) and +z (open) closes too.
            MechanicsApi.SetClosed(_em, a, 1 << 0);
            Tick();
            net = _em.GetComponentData<MechanicalPart>(crank).Network;
            Assert.AreEqual(net, _em.GetComponentData<MechanicalPart>(a).Network);
            Assert.AreEqual(net, _em.GetComponentData<MechanicalPart>(side).Network, "an open side still connects");
            Assert.AreNotEqual(net, _em.GetComponentData<MechanicalPart>(b).Network, "a closed side refuses the gearbox beside it");
            Assert.AreNotEqual(net, _em.GetComponentData<MechanicalPart>(beyond).Network);
            Assert.AreNotEqual(net, _em.GetComponentData<MechanicalPart>(diagonal).Network, "a diagonal next to a closed side is closed");

            // Closing also works from the other gearbox's side alone.
            MechanicsApi.SetClosed(_em, a, 0);
            MechanicsApi.SetClosed(_em, b, 1 << 4);
            Tick();
            Assert.AreNotEqual(_em.GetComponentData<MechanicalPart>(a).Network, _em.GetComponentData<MechanicalPart>(b).Network);
            Assert.AreEqual(1 << 4, _em.GetComponentData<MechanicalPart>(b).Closed);
        }

        [Test]
        public void AChain_JoinsTwoParallelAxles_AndComesOffWithItsSprocket()
        {
            int y = Floor;
            // A crank turning an axle with a sprocket on it; three blocks off, a second sprocket on
            // an axle of its own.
            Entity crank = Place(PartKind.HandCrank, new int3(20, y, 20));
            Entity near = Place(PartKind.ChainSprocket, new int3(21, y, 20));
            Entity far = Place(PartKind.ChainSprocket, new int3(21, y, 23));
            Entity beyond = Place(PartKind.Shaft, new int3(22, y, 23));
            Tick();
            int Net(Entity e) => _em.GetComponentData<MechanicalPart>(e).Network;
            Assert.AreEqual(Net(crank), Net(near), "the sprocket is a piece of the axle");
            Assert.AreNotEqual(Net(crank), Net(beyond), "apart, nothing joins them");

            Assert.AreEqual(ChainError.None, Chains.Link(_em, near, far, takeChain: false));
            Tick();
            Assert.AreEqual(Net(crank), Net(far), "the chain carries the turning across the gap");
            Assert.AreEqual(Net(crank), Net(beyond), "and on along the far axle");
            Assert.IsTrue(Chains.Partner(_em, new int3(21, y, 20), out int3 other) && other.Equals(new int3(21, y, 23)));
            Assert.AreEqual(ChainError.AlreadyChained, Chains.Check(_em, near, Place(PartKind.ChainSprocket, new int3(21, y, 25))));

            // What a chain cannot do.
            Entity p = Place(PartKind.ChainSprocket, new int3(36, y, 22));
            Assert.AreEqual(ChainError.NotParallel, Chains.Check(_em, p, Place(PartKind.ChainSprocket, new int3(36, y, 27), 2)), "axles must be parallel");
            Assert.AreEqual(ChainError.NotInLine, Chains.Check(_em, p, Place(PartKind.ChainSprocket, new int3(37, y, 26))), "in one plane across the axles");
            Assert.AreEqual(ChainError.TooFar, Chains.Check(_em, p, Place(PartKind.ChainSprocket, new int3(36, y, 31))), "at most eight blocks apart");
            Entity behind = Place(PartKind.ChainSprocket, new int3(36, y, 18));
            VoxelWorldBootstrap.RequestEdit(_em, new int3(36, y, 20), BlockIds.Stone);
            Tick();
            Assert.AreEqual(ChainError.Blocked, Chains.Check(_em, p, behind), "nothing solid in the way");
            Assert.AreEqual(ChainError.NoChain, Chains.Link(_em, p, Place(PartKind.ChainSprocket, new int3(36, y, 25))), "a chain comes from the stock");

            // Taking a sprocket away: its chain drops beside it, and the far axle stops turning with the crank.
            int items = 0;
            MechanicsApi.Remove(_em, far);
            Tick();
            using (var q = _em.CreateEntityQuery(typeof(Hearth.Village.GroundItem)))
            using (var all = q.ToComponentDataArray<Hearth.Village.GroundItem>(Unity.Collections.Allocator.Temp))
                foreach (Hearth.Village.GroundItem g in all) if (g.Item == Item.Chain) items += g.Count;
            Assert.AreEqual(1, items, "the chain is back, on the ground");
            Assert.IsFalse(Chains.Partner(_em, new int3(21, y, 20), out _));
            Assert.AreNotEqual(Net(crank), Net(beyond));
        }

        [Test]
        public void Parts_ConnectOnlyThroughFacingPorts()
        {
            int y = Floor;
            Entity crank = Place(PartKind.HandCrank, new int3(20, y, 20));
            Entity a = Place(PartKind.Shaft, new int3(21, y, 20));
            Entity gear = Place(PartKind.Gearbox, new int3(22, y, 20));
            Entity diagonal = Place(PartKind.Shaft, new int3(23, y, 21), 1);       // +x+z from the gearbox
            Entity diagonal2 = Place(PartKind.Shaft, new int3(24, y, 22), 1);
            Entity cornerOnly = Place(PartKind.Shaft, new int3(23, y, 19), 0);     // touches the gearbox's corner, points along x
            Tick();

            int net = _em.GetComponentData<MechanicalPart>(crank).Network;
            Assert.AreEqual(net, _em.GetComponentData<MechanicalPart>(a).Network);
            Assert.AreEqual(net, _em.GetComponentData<MechanicalPart>(gear).Network);
            Assert.AreEqual(net, _em.GetComponentData<MechanicalPart>(diagonal).Network, "diagonal shaft facing the gearbox");
            Assert.AreEqual(net, _em.GetComponentData<MechanicalPart>(diagonal2).Network, "diagonal shafts chain");
            Assert.AreNotEqual(net, _em.GetComponentData<MechanicalPart>(cornerOnly).Network, "a corner touch is not a connection");

            MechanicsApi.Remove(_em, a);
            Tick();
            Assert.AreNotEqual(_em.GetComponentData<MechanicalPart>(crank).Network,
                _em.GetComponentData<MechanicalPart>(gear).Network, "removing the shaft splits the network");
        }

        [Test]
        public void BigParts_CannotTurnDiagonally_OrOverlap()
        {
            Assert.AreEqual(PlaceError.BadOrientation, MechanicsApi.TryPlace(_em, PartKind.Millstone, new int3(30, Floor, 24), 1, out _));
            Place(PartKind.Millstone, new int3(30, Floor, 24));
            Assert.AreEqual(PlaceError.Occupied, MechanicsApi.TryPlace(_em, PartKind.Shaft, new int3(31, Floor + 1, 25), 0, out _));
            Assert.AreEqual(PlaceError.Blocked, MechanicsApi.TryPlace(_em, PartKind.Shaft, new int3(31, Floor - 1, 20), 0, out _));
        }

        [Test]
        public void Power_IsSharedBetweenMachines_AndRaisesTheirRate()
        {
            Colony.SetStock(_em, new ColonyStock { Grain = 100 });
            // Crank (2) -> shaft -> gearbox, mills on both sides of the gearbox (4 each).
            int y = Floor;
            Place(PartKind.HandCrank, new int3(20, y, 24));
            Place(PartKind.Shaft, new int3(21, y, 24));
            Place(PartKind.Gearbox, new int3(22, y, 24));
            Place(PartKind.Shaft, new int3(23, y, 24));
            Entity mill = Place(PartKind.Millstone, new int3(25, y, 24));          // port at x 24 facing -x
            Place(PartKind.Shaft, new int3(22, y, 25), 2);
            Entity other = Place(PartKind.Millstone, new int3(22, y, 27), 2);      // turned 90°: port at z 26 facing -z
            Entity unpowered = Place(PartKind.Millstone, new int3(40, y, 24));
            Tick(2);

            NetworkInfo net = MechanicsApi.NetworkOf(_em, mill);
            Assert.AreEqual(2f, net.Supply, 1e-4f);
            Assert.AreEqual(8f, net.Demand, 1e-4f);
            Assert.AreEqual(0.25f, net.Satisfaction, 1e-4f);
            Assert.AreEqual(0.25f, _em.GetComponentData<Machine>(other).Satisfaction, 1e-4f, "both mills get the same share");

            Machine powered = _em.GetComponentData<Machine>(mill);
            Machine manual = _em.GetComponentData<Machine>(unpowered);
            Assert.AreEqual(MachineStatus.PartlyPowered, powered.Status);
            Assert.AreEqual(MachineStatus.Manual, manual.Status);
            Assert.AreEqual(10f + 20f * 0.25f, powered.RatePerMinute, 1e-3f);
            Assert.AreEqual(10f, manual.RatePerMinute, 1e-3f);

            Tick(4 * 60); // one minute
            Assert.Greater(_em.GetComponentData<Machine>(mill).Produced, _em.GetComponentData<Machine>(unpowered).Produced);
            Assert.AreEqual(Colony.Stock(_em).Flour,
                _em.GetComponentData<Machine>(mill).Produced + _em.GetComponentData<Machine>(other).Produced
                + _em.GetComponentData<Machine>(unpowered).Produced, "everything made went to the stock");
        }

        /// <summary>A windmill gives power from the wind blowing into its sails: in the open facing
        /// the wind it turns well; turned across the wind it gives next to nothing; just downwind of
        /// a wall it gets little. The wind is held steady (toward +x) for the test.</summary>
        [Test]
        public void Windmill_TurnsFacingTheWind_NotAcrossIt_AndLittleBehindAWall()
        {
            var wind = _world.CreateSystemManaged<WindSimSystem>();
            WindSimSystem.Forced = new WindState { Angle = 0f, Strength = 1f };
            try
            {
                // Sails square to x (axle along x) for the open and the sheltered one, along z for
                // the turned one; a wall 3 blocks upwind of the sheltered one.
                Entity open = Place(PartKind.Windmill, new int3(44, Floor + 4, 19));
                Entity sheltered = Place(PartKind.Windmill, new int3(44, Floor + 4, 24));
                Entity turned = Place(PartKind.Windmill, new int3(36, Floor + 4, 28), 2);
                for (int y = Floor; y <= Floor + 8; y++)
                for (int z = 22; z <= 26; z++)
                    VoxelWorldBootstrap.RequestEdit(_em, new int3(38, y, z), BlockIds.Stone);
                for (int i = 0; i < 60; i++)
                {
                    wind.Update();
                    Tick();
                }
                float openPower = _em.GetComponentData<PowerSource>(open).Output;
                float shelteredPower = _em.GetComponentData<PowerSource>(sheltered).Output;
                float turnedPower = _em.GetComponentData<PowerSource>(turned).Output;
                UnityEngine.Debug.Log($"[Windmill] open {openPower:F2}, behind a wall {shelteredPower:F2}, turned across {turnedPower:F2}");
                Assert.Greater(openPower, 1f, "the wind turns a windmill facing it");
                Assert.LessOrEqual(openPower, PartCatalog.WindCapacity);
                Assert.Less(turnedPower, openPower * 0.1f, "turned across the wind it barely turns");
                Assert.Less(shelteredPower, openPower * 0.3f, "a wall upwind takes most of the wind");
                Assert.Greater(MechanicsApi.NetworkOf(_em, open).Speed, 0f, "its axle turns");
            }
            finally
            {
                WindSimSystem.Forced = null;
            }
        }

        /// <summary>A pen is what a fence closes in: a ring of fence pieces (a gate in it) around a
        /// rectangle closes it; a missing piece opens it; ground not in a rectangle is refused.</summary>
        [Test]
        public void AFenceRing_ClosesInARectangle_AGateKeepsItClosed_AGapOpensIt()
        {
            // Fence round x 20..25, z 20..24: inside 21..24 by 21..23 (4 x 3).
            var ring = new System.Collections.Generic.List<int3>();
            for (int x = 20; x <= 25; x++) { ring.Add(new int3(x, Floor, 20)); ring.Add(new int3(x, Floor, 24)); }
            for (int z = 21; z <= 23; z++) { ring.Add(new int3(20, Floor, z)); ring.Add(new int3(25, Floor, z)); }
            var pieces = new System.Collections.Generic.Dictionary<int3, Entity>();
            foreach (int3 c in ring)
            {
                bool gate = c.Equals(new int3(22, Floor, 20));
                pieces[c] = Place(gate ? PartKind.Gate : PartKind.Fence, c, (byte)(c.z == 20 || c.z == 24 ? 0 : 2));
            }
            Tick();
            Assert.AreEqual(Hearth.Village.Enclosures.Result.Closed, Hearth.Village.Enclosures.Find(_em, new int3(22, Floor, 22), out int3 min, out int2 size));
            Assert.AreEqual(new int3(21, Floor, 21), min);
            Assert.AreEqual(new int2(4, 3), size);
            // A piece taken away: the ground runs out.
            MechanicsApi.Remove(_em, pieces[new int3(25, Floor, 22)]);
            Tick();
            Assert.AreEqual(Hearth.Village.Enclosures.Result.Open, Hearth.Village.Enclosures.Find(_em, new int3(22, Floor, 22), out _, out _));
            // Closed again with a wall block, but the ground inside is not a rectangle any more once
            // a corner is fenced off inside.
            VoxelWorldBootstrap.RequestEdit(_em, new int3(25, Floor, 22), BlockIds.Stone);
            Place(PartKind.Fence, new int3(24, Floor, 23), 0);
            Tick(2);
            Assert.AreEqual(Hearth.Village.Enclosures.Result.NotARectangle, Hearth.Village.Enclosures.Find(_em, new int3(22, Floor, 22), out _, out _));
        }

        /// <summary>A tree's trunk or leaves where a wall goes do not count as the wall (the tree is
        /// felled and they go with it); and a block the building had that goes away (felled, dug)
        /// is work to do again, so nothing above it waits for support for ever.</summary>
        [Test]
        public void TreeBlocks_DoNotStandInForAWall_AndABlockThatGoesIsLaidAgain()
        {
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, SmallHouse(), out Entity site, builders: 0).Ok);
            Tick();
            DynamicBuffer<BuildTask> tasks = _em.GetBuffer<BuildTask>(site);
            int wall = -1;
            for (int i = 0; i < tasks.Length && wall < 0; i++)
                if (tasks[i].Stage == BuildStage.Walls && tasks[i].Block != BlockIds.Air) wall = i;
            Assert.GreaterOrEqual(wall, 0);
            int3 at = tasks[wall].Voxel;
            ushort block = tasks[wall].Block;
            foreach (ushort tree in new[] { BlockIds.Log, BlockIds.OakLeaves })
            {
                VoxelWorldBootstrap.RequestEdit(_em, at, tree);
                Tick(2);
                Assert.IsFalse(_em.GetBuffer<BuildTask>(site)[wall].Done, $"a tree's {tree} is not the wall");
            }
            VoxelWorldBootstrap.RequestEdit(_em, at, block);
            Tick(2);
            Assert.IsTrue(_em.GetBuffer<BuildTask>(site)[wall].Done, "the wall's own block: done");
            VoxelWorldBootstrap.RequestEdit(_em, at, BlockIds.Air);
            Tick(2);
            Assert.IsFalse(_em.GetBuffer<BuildTask>(site)[wall].Done, "a block that went is to be laid again");
        }

        /// <summary>The four windmills: bigger sails give more power in the same wind, and a low
        /// wall upwind takes most of a small one's wind but only the lower part of a big one's.</summary>
        [Test]
        public void BiggerWindmills_GiveMore_AndALowWallShadesOnlyTheirLowerSails([Values(false, true)] bool lowWall)
        {
            Assert.AreEqual(new[] { 2, 3, 4, 6 }, new[] { PartCatalog.SailRadiusOf(PartKind.Windmill), PartCatalog.SailRadiusOf(PartKind.Windmill2),
                PartCatalog.SailRadiusOf(PartKind.Windmill3), PartCatalog.SailRadiusOf(PartKind.Windmill4) }, "5×5, 7×7, 9×9, 13×13");
            Assert.Less(PartCatalog.WindCapacityOf(PartKind.Windmill), PartCatalog.WindCapacityOf(PartKind.Windmill2));
            Assert.Less(PartCatalog.WindCapacityOf(PartKind.Windmill2), PartCatalog.WindCapacityOf(PartKind.Windmill3));
            Assert.Less(PartCatalog.WindCapacityOf(PartKind.Windmill3), PartCatalog.WindCapacityOf(PartKind.Windmill4));
            var footprint = new NativeList<int3>(Allocator.Temp);
            PartCatalog.Footprint(PartKind.Windmill4, int3.zero, 0, footprint);
            Assert.AreEqual(13 * 13 + 2, footprint.Length, "the great one's sails turn in 13×13, its bowsprit two blocks ahead");
            Assert.IsTrue(footprint.Contains(new int3(2, 0, 0)));
            footprint.Dispose();

            var wind = _world.CreateSystemManaged<WindSimSystem>();
            WindSimSystem.Forced = new WindState { Angle = 0f, Strength = 1f }; // toward +x
            try
            {
                if (lowWall) // five blocks tall, three to six blocks upwind of the sails
                    for (int y = Floor; y <= Floor + 4; y++)
                    for (int z = 17; z <= 30; z++)
                        VoxelWorldBootstrap.RequestEdit(_em, new int3(38, y, z), BlockIds.Stone);
                Tick();
                Entity small = Place(PartKind.Windmill, new int3(44, Floor + 4, 19));    // sails Floor+2..+6
                Entity big = Place(PartKind.Windmill3, new int3(44, Floor + 6, 26));     // sails Floor+2..+10
                for (int i = 0; i < 60; i++)
                {
                    wind.Update();
                    Tick();
                }
                float Share(Entity mill) => _em.GetComponentData<PowerSource>(mill).Output
                    / (_em.GetComponentData<PowerSource>(mill).Capacity * _em.GetComponentData<Windmill>(mill).Exposure);
                float smallPower = _em.GetComponentData<PowerSource>(small).Output, bigPower = _em.GetComponentData<PowerSource>(big).Output;
                UnityEngine.Debug.Log($"[Windmill] {(lowWall ? "behind a low wall" : "open")}: small {smallPower:F2} ({Share(small):P0}), big {bigPower:F2} ({Share(big):P0})");
                if (!lowWall)
                {
                    Assert.Greater(bigPower, smallPower * 2f, "bigger sails, more power");
                    Assert.Greater(Share(small), 0.9f);
                    Assert.Greater(Share(big), 0.9f);
                }
                else
                {
                    Assert.Less(Share(small), 0.6f, "the low wall takes most of the small one's wind");
                    Assert.Greater(Share(big), Share(small) + 0.15f, "the big one's upper sails stand in the wind above it");
                }
            }
            finally
            {
                WindSimSystem.Forced = null;
            }
        }

        /// <summary>The land shapes the wind: up high it blows harder than down in a valley.</summary>
        [Test]
        public void Wind_BlowsHarderUpHigh_ThanDownInTheValleys()
        {
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(_em);
            var at = new int3(30, 0, 30);
            int ground = (int)ctx.Map.HeightAt(at.xz);
            float low = WindField.Exposure(new int3(at.x, ground - 20, at.z), ctx);
            float level = WindField.Exposure(new int3(at.x, ground, at.z), ctx);
            float high = WindField.Exposure(new int3(at.x, ground + 30, at.z), ctx);
            Assert.Less(low, level);
            Assert.Less(level, high);
            Assert.Greater(high, 1.1f);
        }

        [Test]
        public void WaterWheel_TurnsOnlyWithFallingWater_AndDrivesAMillstone()
        {
            Colony.SetStock(_em, new ColonyStock { Grain = 50 });
            // Wheel axle at y Floor+4 (spans Floor+2..Floor+6), a pit under it so water drains away.
            var axle = new int3(24, Floor + 4, 24);
            Entity wheel = Place(PartKind.WaterWheel, axle);
            Place(PartKind.Shaft, axle + new int3(1, 0, 0));
            Place(PartKind.Shaft, axle + new int3(2, 0, 0));
            Entity saw = Place(PartKind.Millstone, axle + new int3(4, 0, 0));
            for (int d = 1; d <= 7; d++)
            for (int z = 22; z <= 26; z++)
            for (int x = 23; x <= 25; x++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - d, z), BlockIds.Air); // a deep sump
            Tick(8);
            Assert.AreEqual(0f, _em.GetComponentData<PowerSource>(wheel).Output, "no water, no power");
            Assert.AreEqual(MachineStatus.Manual, _em.GetComponentData<Machine>(saw).Status);

            using (var q = _em.CreateEntityQuery(typeof(WaterState)))
                q.GetSingleton<WaterState>().Springs.Add(new WaterSpring { Voxel = axle + new int3(0, 4, 0), RatePerStep = 16 });
            Tick(40);

            float power = _em.GetComponentData<PowerSource>(wheel).Output;
            // 16 units a step at 8 steps a second is 2 voxels of water a second, falling through
            // the 5 voxels of the wheel: about 10 before efficiency (0.7).
            Assert.Greater(power, 3f, "falling water turns the wheel");
            Assert.LessOrEqual(power, PartCatalog.WheelCapacity);
            Machine machine = _em.GetComponentData<Machine>(saw);
            Assert.AreNotEqual(MachineStatus.Manual, machine.Status);
            Assert.Greater(machine.RatePerMinute, 10f);
            Assert.Greater(MechanicsApi.NetworkOf(_em, saw).Speed, 0f, "the axles turn");
        }

        /// <summary>A drought weakens the river's spring, and the wheel it turns gives less (H2-5).</summary>
        [Test]
        public void WaterWheel_GivesLess_InADrought()
        {
            var axle = new int3(24, Floor + 4, 24);
            Entity wheel = Place(PartKind.WaterWheel, axle);
            for (int d = 1; d <= 7; d++)
            for (int z = 22; z <= 26; z++)
            for (int x = 23; x <= 25; x++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - d, z), BlockIds.Air); // a deep sump
            Tick(8);
            using (var q = _em.CreateEntityQuery(typeof(WaterState)))
                q.GetSingleton<WaterState>().Springs.Add(new WaterSpring { Voxel = axle + new int3(0, 4, 0), RatePerStep = 16 });
            Hearth.Village.WeatherRules.ApplyToSprings(_em, 20f);
            Tick(40);
            float wet = _em.GetComponentData<PowerSource>(wheel).Output;
            Hearth.Village.WeatherRules.ApplyToSprings(_em, 100f);
            Tick(40);
            float dry = _em.GetComponentData<PowerSource>(wheel).Output;
            Assert.Greater(wet, 3f, "the river turns the wheel");
            Assert.Less(dry, wet * 0.6f, "a drought's river turns it less");
            Assert.Greater(dry, 0f, "but still turns it");
        }

        /// <summary>Os blocos de chão de uma peça (a camada da âncora), postos em cada giro.</summary>
        static System.Collections.Generic.HashSet<int3> GroundCells(PartKind kind, int3 at, byte turn, out int all)
        {
            var cells = new NativeList<int3>(32, Allocator.Temp);
            PartCatalog.Footprint(kind, at, turn, cells);
            all = cells.Length;
            var ground = new System.Collections.Generic.HashSet<int3>();
            foreach (int3 c in cells) if (c.y == at.y) ground.Add(c);
            cells.Dispose();
            return ground;
        }

        /// <summary>Nada se põe nos blocos de chão de uma peça, ninguém anda por eles, e quem a usa
        /// fica numa célula ao lado deles (não dentro).</summary>
        void UsedFromBeside(Entity part, System.Collections.Generic.HashSet<int3> ground)
        {
            foreach (int3 c in ground)
                Assert.AreEqual(PlaceError.Occupied, MechanicsApi.CanPlace(_em, PartKind.Chair, c, 0), $"nada em {c}");
            VoxelReader w = VoxelReader.Create(_em);
            foreach (int3 c in ground) Assert.IsFalse(Hearth.Village.Nav.IsWalkable(ref w, c), $"ninguém atravessa {c}");
            var spots = new System.Collections.Generic.List<int3>();
            Hearth.Village.Workplaces.Spots(_em, ref w, part, spots);
            Assert.Greater(spots.Count, 0, "um lugar para usar");
            foreach (int3 spot in spots)
            {
                Assert.IsFalse(ground.Contains(spot), $"o lugar {spot} fica fora da peça");
                bool beside = false;
                foreach (int3 c in ground) beside |= math.csum(math.abs(spot.xz - c.xz)) == 1;
                Assert.IsTrue(beside, $"o lugar {spot} fica ao lado");
            }
        }

        /// <summary>F-003 (22/12): o poço ocupa 2 × 2 e 3 de altura, em todo giro, e quem tira água
        /// fica ao lado.</summary>
        [Test]
        public void TheWell_HoldsTwoByTwo_InEveryTurn_AndIsUsedFromBeside()
        {
            foreach (byte turn in new byte[] { 0, 2, 4, 6 })
            {
                int3 at = new int3(20 + turn * 2, Floor, 22);
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Well, at, turn, out Entity well, built: true), $"giro {turn}");
                var ground = GroundCells(PartKind.Well, at, turn, out int all);
                Assert.AreEqual(12, all, "2 × 2 × 3");
                Assert.AreEqual(4, ground.Count, "2 × 2 no chão");
                UsedFromBeside(well, ground);
            }
        }

        /// <summary>F-003 (22/12): o suporte de armas ocupa 3 × 1 × 2 em todo giro e é usado de fora; as
        /// lanças em pé chegam a 4,5 blocos, então ele só vai onde há 5 blocos livres acima do chão:
        /// sob um teto de 3, não (nem posto, nem movido para lá); sob um de 5, sim.</summary>
        [Test]
        public void TheWeaponRack_HoldsThreeByOneByTwo_AndNeedsFiveBlocksOfHeadroom()
        {
            Entity first = Entity.Null;
            foreach (byte turn in new byte[] { 0, 2, 4, 6 })
            {
                int3 at = new int3(20 + turn * 2, Floor, 18);
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.WeaponRack, at, turn, out Entity rack, built: true), $"giro {turn}");
                if (first == Entity.Null) first = rack;
                var ground = GroundCells(PartKind.WeaponRack, at, turn, out int all);
                Assert.AreEqual(6, all, "3 × 1 × 2");
                Assert.AreEqual(3, ground.Count, "3 × 1 no chão");
                UsedFromBeside(rack, ground);
            }
            Assert.AreEqual(5, PartCatalog.Headroom(PartKind.WeaponRack));
            // Um teto a 3 blocos do chão, e outro a 5.
            for (int x = 33; x <= 39; x++)
            for (int z = 24; z <= 28; z++)
            {
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor + 3, z), BlockIds.Stone);
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x + 8, Floor + 5, z), BlockIds.Stone);
            }
            Tick();
            Assert.AreEqual(PlaceError.LowCeiling, MechanicsApi.CanPlace(_em, PartKind.WeaponRack, new int3(36, Floor, 26), 0), "teto de 3: as lanças atravessariam");
            Assert.AreEqual(PlaceError.LowCeiling, MechanicsApi.TryMove(_em, first, new int3(36, Floor, 26), 0), "nem movido para lá");
            Assert.AreEqual(PlaceError.None, MechanicsApi.CanPlace(_em, PartKind.WeaponRack, new int3(44, Floor, 26), 0), "teto de 5: cabe");
            Assert.AreEqual(PlaceError.None, MechanicsApi.CanPlace(_em, PartKind.Chair, new int3(36, Floor, 26), 0), "a cadeira cabe sob o teto de 3");
        }
    }
}
