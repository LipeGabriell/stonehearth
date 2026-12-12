using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>A real start on generated terrain (seed 12345), without rendering: the first day's work gets done.</summary>
    public class GameScenarioTests
    {
        /// <summary>A fruit tree near the village: its fruit is picked into the stockpile as food,
        /// and grows back on it the next mornings.</summary>
        [Test]
        public void FruitTrees_ArePicked_AndGrowBack()
        {
            using var world = new Unity.Entities.World("Fruit");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var construction = world.CreateSystemManaged<ConstructionSystem>();
            var stock = world.CreateSystemManaged<StockSystem>();
            var villagers = world.CreateSystemManaged<VillagerSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            var fruit = world.CreateSystemManaged<FruitSystem>();
            void Tick()
            {
                streaming.Update(world.Unmanaged);
                construction.Update();
                stock.Update();
                villagers.Update();
                edit.Update(world.Unmanaged);
            }

            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            // The fruit tree nearest the middle of the map, and the village a few steps from it.
            var middle = new int2(256, 224);
            TreeSite tree = default;
            foreach (TreeSite t in TreeScanJob.Scan(ctx, (middle - 120) / Flora.Grid, (middle + 120) / Flora.Grid))
                if (t.BearsFruit && (!tree.Exists || math.lengthsq(t.Base.xz - middle) < math.lengthsq(tree.Base.xz - middle)))
                    tree = t;
            Assert.IsTrue(tree.Exists, "fruit trees grow in the world");
            int2 at = tree.Base.xz + new int2(6, 0);
            var banner = new int3(at.x, TerrainGenerator.SurfaceHeight(at.x, at.y, ctx) + 1, at.y);
            int2 column = banner.xz / 16;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 2, column + 2, 1);
            Tick();
            ColonySetup.StartColony(em, banner, 12345);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.25f, TimeScale = 1f });
            for (int i = 0; i < 20; i++) Tick();

            var cells = new System.Collections.Generic.List<int3>();
            Flora.FruitCells(tree, cells);
            int Hanging()
            {
                VoxelReader r = VoxelReader.Create(em);
                int n = 0;
                foreach (int3 c in cells) n += r.Block(c) == BlockIds.Fruit ? 1 : 0;
                return n;
            }
            int before = Hanging();
            Assert.Greater(before, 0, $"the {tree.Kind} tree at {tree.Base} bears fruit");
            Item kind = tree.Kind == TreeKind.Orange ? Item.Orange : Item.Apple;
            int stockBefore = Colony.Stock(em).Get(kind);
            Assert.Greater(ColonySetup.MarkNearbyFruitTrees(em, tree.Base, 1), 0, "the fruit tree is marked for picking");

            VillagerSystem.LogFailures = false;
            for (int i = 0; i < 3000 && Hanging() > 0; i++) Tick();
            for (int i = 0; i < 1500 && Colony.Stock(em).Get(kind) <= stockBefore; i++) Tick();
            Assert.AreEqual(0, Hanging(), "all its fruit picked");
            Assert.Greater(Colony.Stock(em).Get(kind), stockBefore, $"{ItemCatalog.Name(kind)} in the stockpile");
            Assert.IsTrue(ItemCatalog.IsFood(kind));

            // Mornings: about half the fruit grows back each day.
            int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            for (int d = 1; d <= 3; d++) fruit.Regrow(banner, day + d);
            Tick();
            Assert.Greater(Hanging(), before / 3, "fruit grew back");
        }

        [Test]
        public void FirstDay_TreesAreChopped_AndTheHouseGoesUp()
        {
            using var world = new Unity.Entities.World("Scenario");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var construction = world.CreateSystemManaged<ConstructionSystem>();
            var stock = world.CreateSystemManaged<StockSystem>();
            var villagers = world.CreateSystemManaged<VillagerSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            var towns = world.CreateSystemManaged<TownSystem>();
            var milestones = world.CreateSystemManaged<MilestoneSystem>();
            world.CreateSystemManaged<Hearth.Voxels.Mechanics.MechanicsSystem>();
            void Tick()
            {
                streaming.Update(world.Unmanaged);
                construction.Update();
                stock.Update();
                villagers.Update();
                edit.Update(world.Unmanaged);
                towns.Update();
                milestones.Update();
            }

            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var banner = new int3(256, TerrainGenerator.SurfaceHeight(256, 224, ctx) + 1, 224);
            int2 column = banner.xz / 16;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 2, column + 2, 1);
            Tick();
            ColonySetup.StartColony(em, banner, 12345);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.25f, TimeScale = 1f });

            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                // As a player would: each job to whoever has the knack for it (the card says so).
                Profession[] jobs = { Profession.Carpenter, Profession.Woodcutter, Profession.Farmer };
                var taken = new System.Collections.Generic.HashSet<int>();
                foreach (Profession job in jobs)
                {
                    int best = -1;
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (taken.Contains(i)) continue;
                        float aptitude = em.GetComponentData<Hearth.Village.Villager>(all[i]).Stats.Aptitude(job);
                        if (best < 0 || aptitude > em.GetComponentData<Hearth.Village.Villager>(all[best]).Stats.Aptitude(job)) best = i;
                    }
                    taken.Add(best);
                    em.SetComponentData(all[best], new ProfessionRequest { Wanted = job, Pending = true });
                }
            }
            // The trees nearest the banner, one order each (a tree has many log blocks).
            int trees = ColonySetup.MarkNearbyTrees(em, banner, 14, logs: 30);
            RoomSpec house = RoomSpec.Cottage(banner + new int3(4, 0, 4));
            house.Size = new int2(7, 6);
            Assert.IsTrue(ConstructionApi.SubmitRoom(em, house, out Entity site, builders: 0).Ok);

            int logsBefore = Colony.Stock(em).Log;
            VillagerSystem.LogFailures = false;
            for (int i = 0; i < 6000; i++) // about two game days
            {
                Tick();
                if (i % 1000 == 999)
                {
                    Debug.Log($"[Scenario] {em.GetComponentData<WorldTime>(Colony.Ensure(em))}: house {em.GetComponentData<ConstructionSite>(site).Describe()} reason at {em.GetComponentData<ConstructionSite>(site).ReasonVoxel}; stock {Colony.Stock(em)}");
                    using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerStatus));
                    using var all = q.ToEntityArray(Allocator.Temp);
                    foreach (Entity v in all)
                    {
                        VillagerTask t = em.GetComponentData<VillagerTask>(v);
                        Hearth.Village.Villager who = em.GetComponentData<Hearth.Village.Villager>(v);
                        Debug.Log($"[Scenario]   {who.Name} ({who.Profession}, mente {who.Stats.Mind} corpo {who.Stats.Body} espírito {who.Stats.Spirit}): {em.GetComponentData<VillagerStatus>(v).Text} at {em.GetComponentData<VillagerBody>(v).Feet}"
                                  + $" task {t.Kind}/{t.Step} timer {t.Timer:F1} target {t.Target} carrying {em.GetComponentData<Carrying>(v).Count} {em.GetComponentData<Carrying>(v).Item} queue {em.GetBuffer<QueuedCraft>(v).Length} path {em.GetComponentData<PathState>(v).Active}");
                    }
                }
            }
            ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
            {
                VoxelReader r = VoxelReader.Create(em);
                var goal = new System.Collections.Generic.List<int3> { banner + new int3(2, 0, -2) };
                var path = new System.Collections.Generic.List<int3>();
                using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerBody));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity v in all)
                {
                    int3 feet = em.GetComponentData<VillagerBody>(v).Feet;
                    bool ok = Nav.FindPath(ref r, feet, goal, path);
                    Debug.Log($"[Scenario] path from {feet} (walkable {Nav.IsWalkable(ref r, feet)}) to stockpile: {ok}");
                }
                for (int y = banner.y; y <= banner.y + 3; y++)
                {
                    var line = new System.Text.StringBuilder();
                    for (int z = 226; z <= 234; z++)
                    {
                        for (int x = 258; x <= 268; x++) line.Append(r.Block(new int3(x, y, z)) switch { 0 => '.', 17 => 'S', 14 => 'P', 16 => 'R', _ => '#' });
                        line.Append(' ');
                    }
                    Debug.Log($"[Scenario] y{y}: {line}");
                }
                DynamicBuffer<ScaffoldTower> towers = em.GetBuffer<ScaffoldTower>(site);
                for (int i = 0; i < towers.Length; i++) Debug.Log($"[Scenario] tower {towers[i].Base} h{towers[i].Height}");
            }
            Assert.Greater(Colony.Stock(em).Log, logsBefore, "the woodcutter brought logs home");
            Assert.AreEqual(SiteStatus.Complete, s.Status, "the house is finished: " + s.Describe());
            ColonyMilestones reached = em.GetComponentData<ColonyMilestones>(Colony.Ensure(em));
            Assert.IsTrue(reached.Has(0), "goal: a woodcutter and a farmer");
            Assert.IsTrue(reached.Has(1), "goal: the first house");
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerNeeds)))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity v in all)
                {
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    Assert.Greater(n.Food, 0.1f, "nobody starves with food in the stockpile");
                    Assert.Greater(n.Energy, 0.1f, "everybody sleeps");
                }
            }
        }

        [Test]
        public void FoodChain_GrainBecomesBread()
        {
            using var world = new Unity.Entities.World("FoodChain");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var construction = world.CreateSystemManaged<ConstructionSystem>();
            var stock = world.CreateSystemManaged<StockSystem>();
            var villagers = world.CreateSystemManaged<VillagerSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            var mechanics = world.CreateSystemManaged<Hearth.Voxels.Mechanics.MechanicsSystem>();
            void Tick()
            {
                streaming.Update(world.Unmanaged);
                construction.Update();
                stock.Update();
                villagers.Update();
                edit.Update(world.Unmanaged);
                mechanics.Update();
            }

            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 2, banner.xz / 16 + 2, 1);
            Tick();
            Entity pile = ColonySetup.StartColony(em, banner, 5, villagers: 3);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Ladle, 1);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.5f, TimeScale = 1f });
            // A mill and an oven next to the stockpile, already built.
            Assert.AreEqual(Hearth.Voxels.Mechanics.PlaceError.None,
                Hearth.Voxels.Mechanics.MechanicsApi.TryPlace(em, Hearth.Voxels.Mechanics.PartKind.Millstone, banner + new int3(-6, 0, 4), 0, out _));
            Assert.AreEqual(Hearth.Voxels.Mechanics.PlaceError.None,
                Hearth.Voxels.Mechanics.MechanicsApi.TryPlace(em, Hearth.Voxels.Mechanics.PartKind.Oven, banner + new int3(-3, 0, 6), 0, out _));
            Entity field = em.CreateEntity(typeof(Field), typeof(FieldCell));
            em.SetComponentData(field, new Field { Min = banner + new int3(4, -1, 4), Size = new int2(4, 4) });
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
            cells.ResizeUninitialized(16);
            for (int i = 0; i < 16; i++) cells[i] = default;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                em.SetComponentData(all[0], new ProfessionRequest { Wanted = Profession.Farmer, Pending = true });
                em.SetComponentData(all[1], new ProfessionRequest { Wanted = Profession.Cook, Pending = true });
            }
            Entity order = ProductionApi.AddOrder(em, 11, OrderMode.Repeat, 1); // bread, again and again

            int breadMade = 0;
            for (int i = 0; i < 4 * 1440 && breadMade == 0; i++) // up to four game days
            {
                Tick();
                breadMade = em.GetComponentData<ProductionOrder>(order).Made;
                if (i % 1440 == 1439)
                    Debug.Log($"[FoodChain] {em.GetComponentData<WorldTime>(Colony.Ensure(em))}: stock {Colony.Stock(em)}; order {em.GetComponentData<ProductionOrder>(order).Blocked}");
            }
            Assert.Greater(breadMade, 0, "grain was grown, milled and baked: " + em.GetComponentData<ProductionOrder>(order).Blocked);
        }

        [Test]
        public void TwelveVillagers_StayWithinTheFrameBudget()
        {
            using var world = new Unity.Entities.World("Twelve");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var construction = world.CreateSystemManaged<ConstructionSystem>();
            var stock = world.CreateSystemManaged<StockSystem>();
            var villagers = world.CreateSystemManaged<VillagerSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            var mechanics = world.CreateSystemManaged<Hearth.Voxels.Mechanics.MechanicsSystem>();
            var watch = new System.Diagnostics.Stopwatch();
            double worst = 0;
            int slow = 0;
            void Tick(bool measure)
            {
                streaming.Update(world.Unmanaged);
                construction.Update();
                stock.Update();
                long before = watch.ElapsedTicks;
                watch.Start();
                villagers.Update();
                watch.Stop();
                if (measure)
                {
                    double ms = (watch.ElapsedTicks - before) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    worst = System.Math.Max(worst, ms);
                    if (ms > 16.0) slow++;
                }
                edit.Update(world.Unmanaged);
                mechanics.Update();
            }

            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 3, banner.xz / 16 + 3, 1);
            Tick(false);
            Entity pile = ColonySetup.StartColony(em, banner, 9, villagers: 12);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Plank, 60);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 1f / 30f, TimeScale = 1f });
            Assert.IsTrue(ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(banner + new int3(5, 0, 5)), out _, builders: 0).Ok);
            RoomSpec second = RoomSpec.Cottage(banner + new int3(-14, 0, 6));
            ConstructionApi.SubmitRoom(em, second, out _, builders: 0);
            ColonySetup.MarkNearbyTrees(em, banner, 12);

            for (int i = 0; i < 60; i++) Tick(false); // warm up
            watch.Reset();
            worst = 0;
            const int frames = 1800; // one minute of 30 fps play
            for (int i = 0; i < frames; i++) Tick(true);
            double average = watch.Elapsed.TotalMilliseconds / frames;
            Debug.Log($"[Scale] 12 villagers: VillagerSystem {average:0.00} ms on average, worst frame {worst:0.0} ms, {slow} frames over 16 ms");
            Assert.Less(average, 6.0, "average villager cost per frame");
            Assert.LessOrEqual(slow, 3, "at most a rare hitch (first use of a code path) in a minute of play");
        }
    }
}
