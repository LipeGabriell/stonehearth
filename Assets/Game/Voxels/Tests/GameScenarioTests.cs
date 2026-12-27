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
        public void ANewExpedition_BringsItsVeterans_AndItems_ToTheNextVillage()
        {
            string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aconchego-expedition-test");
            if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true);
            try
            {
                using var world = new Unity.Entities.World("Expedition");
                EntityManager em = world.EntityManager;
                Entity old = em.CreateEntity(typeof(Villager));
                var vet = new Villager { Profession = Profession.Smith, Experience = 75, Look = 4242u, Face = Appearance.FromLook(4242u), Trait = Trait.Cheerful };
                vet.Name.CopyFromTruncated("Brasa");
                em.SetComponentData(old, vet);
                var plan = Expedition.Make(em, new[] { old }, new[] { (Item.IronBar, 8), (Item.GoldOre, 5) }, "Vila Velha");
                Assert.AreEqual(Expedition.MostItems, plan.ItemCount, "never more than ten items");
                Expedition.Write(root, plan);

                var veterans = Expedition.Candidates(Expedition.Take(root));
                Assert.IsNull(Expedition.Peek(root), "the plan is used once");
                Assert.AreEqual(1, veterans.Count);

                using var next = new Unity.Entities.World("NextVillage");
                EntityManager nem = next.EntityManager;
                next.CreateSystem<BlockRegistrySystem>();
                SystemHandle streaming = next.CreateSystem<SubchunkStreamingSystem>();
                VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                VoxelWorldBootstrap.CreateWorld(nem, config);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(nem);
                var banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                VoxelWorldBootstrap.RequestLoadAroundSurface(nem, config, banner.xz / 16 - 2, banner.xz / 16 + 2, 1);
                streaming.Update(next.Unmanaged);
                var settlers = new System.Collections.Generic.List<ColonySetup.Candidate>(veterans);
                settlers.AddRange(ColonySetup.RollCandidates(3, 3));
                Entity pile = ColonySetup.StartColony(nem, banner, 3, settlers: settlers);
                Expedition.Unpack(nem.GetBuffer<StockpileSlot>(pile), plan);
                bool arrived = false;
                using (var q = nem.CreateEntityQuery(typeof(Villager)))
                using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                    foreach (Villager v in all)
                        arrived |= v.Name.ToString() == "Brasa" && v.Profession == Profession.Smith && v.Experience == 75 && v.Look == 4242u && v.Trait == Trait.Cheerful;
                Assert.IsTrue(arrived, "the veteran arrives with name, looks, trait, trade and experience");
                DynamicBuffer<StockpileSlot> slots = nem.GetBuffer<StockpileSlot>(pile);
                Assert.AreEqual(8, StockpileOps.Count(slots, Item.IronBar));
                Assert.AreEqual(2, StockpileOps.Count(slots, Item.GoldOre), "up to ten items in all");
                Assert.AreEqual(1, StockpileOps.Count(slots, Item.Hammer), "and the tool of their trade");
            }
            finally
            {
                if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true);
            }
        }

        [Test]
        public void EachOrigin_ChangesTheKit_HasItsRecipe_AndIsSaved()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (ColonySetup.Origin origin in System.Enum.GetValues(typeof(ColonySetup.Origin)))
            {
                using var world = new Unity.Entities.World("Origin");
                EntityManager em = world.EntityManager;
                world.CreateSystem<BlockRegistrySystem>();
                SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
                VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                VoxelWorldBootstrap.CreateWorld(em, config);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                var banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 2, banner.xz / 16 + 2, 1);
                streaming.Update(world.Unmanaged);
                Entity pile = ColonySetup.StartColony(em, banner, 7, origin: origin);
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
                string kit = $"{StockpileOps.Count(slots, Item.Stone)}/{StockpileOps.Count(slots, Item.Grain)}/{em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins}";
                Assert.IsTrue(seen.Add(kit), $"{origin} starts with a kit of its own");
                Assert.AreEqual(origin, ColonyOrigin.Of(em));
                int own = System.Array.FindIndex(Recipes.All, r => OriginOf(r) == "origem:" + origin);
                Assert.GreaterOrEqual(own, 0, "a recipe of its own");
                Assert.IsTrue(Recipes.ForVillage(em, own));
                for (int r = 0; r < Recipes.All.Length; r++)
                    if (OriginOf(Recipes.All[r]) != "" && OriginOf(Recipes.All[r]) != "origem:" + origin)
                        Assert.IsFalse(Recipes.ForVillage(em, r), "not the other origins' recipes");
                Assert.AreEqual((int)origin, GameSave.Capture(em).origin, "kept in the save");
            }
        }

        /// <summary>A origem dona de uma receita, como a ficha a escreve ("origem:Valley"), ou nada.</summary>
        static string OriginOf(RecipeDef r)
        {
            foreach (RecipeLock k in r.Locks) if (RecipeLocks.Text(k).StartsWith("origem:")) return RecipeLocks.Text(k);
            return "";
        }

        [TestCase(0, Item.Log, 3)]
        [TestCase(1, Item.Bread, 3)]
        public void CoraVisitsTwice(int choice, Item item, int count)
        {
            using var world = new Unity.Entities.World("Cora");
            var em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            int3 cell = new int3(10, 5, 10);
            em.AddComponentData(colony, new ColonyBanner { Cell = cell });
            em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.DayLength * 0.4 });
            Encounters.Update(em);
            Assert.AreEqual(5, Encounters.Of(em).Pending);
            Assert.IsTrue(Encounters.Choose(em, choice, out _));
            Assert.IsFalse(Encounters.Choose(em, choice, out _));
            using var q = em.CreateEntityQuery(typeof(GroundItem));
            GroundItem gift = q.GetSingleton<GroundItem>();
            Assert.AreEqual(item, gift.Item);
            Assert.AreEqual(count, gift.Count);
            Assert.AreEqual(cell, gift.Cell);
            em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.DayLength * 1.4 });
            Encounters.Update(em);
            Assert.AreEqual(6, Encounters.Of(em).Pending);
            int coins = em.GetComponentData<Treasury>(colony).Coins;
            Entity pile = StockpileOps.Create(em, cell, new int2(3, 3));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Log, 2);
            Assert.IsFalse(Encounters.Choose(em, 0, out _));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Log, 1);
            Assert.IsTrue(Encounters.Choose(em, choice, out _));
            Assert.AreEqual(coins + (choice == 0 ? 12 : 0), em.GetComponentData<Treasury>(colony).Coins);
            Assert.AreEqual(choice == 0 ? 0 : 3, StockpileOps.Count(em.GetBuffer<StockpileSlot>(pile), Item.Log));
            Encounters.Update(em);
            Assert.AreEqual(0, Encounters.Of(em).Pending);
        }

        [Test]
        public void AnEncounter_ComesOnceInItsMoment_AndEachChoiceDoesWhatItSays()
        {
            using var world = new Unity.Entities.World("Encounters");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = new int3(10, 5, 10) });
            em.SetComponentData(colony, new Treasury { Coins = 100 });
            Encounters.Update(em);
            Assert.AreEqual(0, Encounters.Of(em).Pending, "day one, no towns: nothing yet");

            // The fruit seller's day comes (day 6): the encounter waits for an answer, once.
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            time.Seconds = WorldTime.DayLength * 6.2;
            em.SetComponentData(colony, time);
            Encounters.Update(em);
            Assert.AreEqual(3, Encounters.Of(em).Pending, "the fruit seller (the third) waits");
            Assert.IsTrue(Encounters.Choose(em, 0, out _));
            Assert.AreEqual(85, em.GetComponentData<Treasury>(colony).Coins, "15 coins for the apples");
            Encounters.Update(em);
            Assert.AreEqual(0, Encounters.Of(em).Pending, "never twice");

            // A neighbour in trouble: refusing costs a little friendship, no more.
            Entity town = em.CreateEntity(typeof(Town));
            em.SetComponentData(town, new Town { Relation = 0.2f, Known = true });
            Encounters.Update(em);
            Assert.AreEqual(1, Encounters.Of(em).Pending);
            Assert.IsFalse(Encounters.Choose(em, 0, out string why), "no bread to send");
            Assert.IsNotNull(why);
            Assert.IsTrue(Encounters.Choose(em, 1, out _));
            Assert.AreEqual(0.15f, em.GetComponentData<Town>(town).Relation, 1e-4f);
        }

        [Test]
        public void AGuide_WaitsForItsMoment_AndShowsOnce()
        {
            using var world = new Unity.Entities.World("Guides");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            Entity v = em.CreateEntity(typeof(Villager));
            em.SetComponentData(v, new Villager { Profession = Profession.Worker });
            Guides.Update(em);
            Assert.AreEqual(0, Guides.Of(em).Shown & 1, "no excavation yet: the underground guide waits");
            Assert.AreEqual(0, Guides.CurrentStep(Guides.Of(em)), "the tutorial starts at its first step");

            em.SetComponentData(v, new Villager { Profession = Profession.Farmer });
            em.CreateEntity(typeof(ConstructionSite));
            Guides.Update(em);
            Assert.AreNotEqual(0, Guides.Of(em).Shown & 1, "the first construction site unlocks the guide");
            Assert.AreEqual(1, Guides.CurrentStep(Guides.Of(em)), "and a trade was given: the first step is done");
            int messages = em.GetBuffer<ColonyMessage>(colony).Length;
            Guides.Update(em);
            Assert.AreEqual(messages, em.GetBuffer<ColonyMessage>(colony).Length, "never twice");

            GuideState s = Guides.Of(em);
            s.TutorialDismissed = true;
            Guides.Set(em, s);
            Assert.AreEqual(-1, Guides.CurrentStep(Guides.Of(em)), "put away, the tutorial does not come back by itself");
        }

        [Test]
        public void EachStartingKit_FillsTheStockDifferently()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (ColonySetup.StartKit kit in System.Enum.GetValues(typeof(ColonySetup.StartKit)))
            {
                using var world = new Unity.Entities.World("Kit");
                EntityManager em = world.EntityManager;
                world.CreateSystem<BlockRegistrySystem>();
                SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
                VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                VoxelWorldBootstrap.CreateWorld(em, config);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                var banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 2, banner.xz / 16 + 2, 1);
                streaming.Update(world.Unmanaged);
                Entity pile = ColonySetup.StartColony(em, banner, 7, kit: kit);
                DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
                int food = StockpileOps.Count(slots, Item.Bread) + StockpileOps.Count(slots, Item.Berries) + StockpileOps.Count(slots, Item.Apple);
                int tools = StockpileOps.Count(slots, Item.Axe) + StockpileOps.Count(slots, Item.Pickaxe) + StockpileOps.Count(slots, Item.Hoe)
                            + StockpileOps.Count(slots, Item.Saw) + StockpileOps.Count(slots, Item.Ladle);
                int coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
                Assert.IsTrue(seen.Add($"{food}/{tools}/{coins}"), $"{kit} gives a start of its own");
            }
        }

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

            // Mornings: a few empty cells flower each day, then set and ripen in about two days a
            // stage: in two weeks a good share of it is back.
            int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            int peak = 0;
            for (int d = 1; d <= 14; d++) { fruit.Regrow(banner, day + d); Tick(); peak = math.max(peak, Hanging()); }
            Assert.Greater(peak, 0, "at least one fruit flowered, set and ripened in two weeks");

            // Left on the tree, ripe fruit falls in a few days: it lies at the tree's foot, on the
            // ground (never in the air), to be gathered.
            int dropped = 0;
            for (int d = 15; d <= 42; d++) { fruit.Regrow(banner, day + d); Tick(); }
            using (var items = em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = items.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                VoxelReader reader = VoxelReader.Create(em);
                foreach (Entity e in all)
                {
                    GroundItem g = em.GetComponentData<GroundItem>(e);
                    if (g.Item != kind || math.distance((float2)g.Cell.xz, (float2)tree.Base.xz) > 4f) continue;
                    dropped += g.Count;
                    Assert.IsTrue(reader.IsSolid(g.Cell - new int3(0, 1, 0)), "fallen fruit lies on the ground");
                    Assert.IsFalse(reader.IsSolid(g.Cell), "not inside a block");
                }
            }
            Assert.Greater(dropped, 0, "ripe fruit fell at the tree's foot");
        }

        /// <summary>The nearest point (searching outward in steps of 2) in woodland country (not rock
        /// or desert) with level ground and no water for `radius` all round: where a player would
        /// plant the banner.</summary>
        static int2 DryLevelSpotNear(in TerrainContext ctx, int2 near, int radius)
        {
            // On the same plateau as the place asked for, if there is room there; else anywhere near.
            int height = TerrainGenerator.Column(near.x, near.y, ctx).Surface;
            for (int pass = 0; pass < 2; pass++)
            for (int ring = 0; ring <= 64; ring += 2)
            for (int dz = -ring; dz <= ring; dz += 2)
            for (int dx = -ring; dx <= ring; dx += 2)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != ring) continue;
                int2 p = near + new int2(dx, dz);
                TerrainColumn centre = TerrainGenerator.Column(p.x, p.y, ctx);
                int surface = centre.Surface;
                bool good = !centre.Rocky && centre.Biome == Biome.Temperate // where trees grow
                    && (pass == 1 || surface == height);
                for (int z = -radius; z <= radius && good; z += 2)
                for (int x = -radius; x <= radius && good; x += 2)
                {
                    TerrainColumn c = TerrainGenerator.Column(p.x + x, p.y + z, ctx);
                    good = !c.HasWater && c.Surface == surface;
                }
                if (good)
                {
                    Debug.Log($"[Scenario] banner spot {p} at {surface} (asked for {near} at {height})");
                    return p;
                }
            }
            Assert.Fail($"no dry level ground near {near}");
            return near;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FirstDay_TreesAreChopped_AndTheHouseGoesUp(bool stockedCottage)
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
            // As a player would: the banner on dry, level ground (near the middle), not on a stream.
            int2 spot = DryLevelSpotNear(ctx, new int2(256, 224), 12);
            var banner = new int3(spot.x, TerrainGenerator.SurfaceHeight(spot.x, spot.y, ctx) + 1, spot.y);
            int2 column = banner.xz / 16;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 2, column + 2, 1);
            Tick();
            Entity supplies = ColonySetup.StartColony(em, banner, 12345);
            // The larger gabled cottage represents a later project with timber already set aside.
            // The starter shelter must be built entirely from the standard kit and local trees.
            if (stockedCottage) StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(supplies), Item.Log, 44);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.25f, TimeScale = 1f });

            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                // As a player would: each job to whoever has the knack for it (the card says so).
                Profession[] jobs = { Profession.Carpenter, Profession.Farmer };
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
            Assert.Greater(ColonySetup.MarkNearbyTrees(em, banner, 25, logs: 40), 0);
            RoomSpec house = RoomSpec.Cottage(banner + new int3(4, 0, 4));
            house.Size = stockedCottage ? new int2(7, 6) : new int2(5, 5);
            if (!stockedCottage)
            {
                house.WallHeight = 5;
                house.RoofStyle = RoofStyle.Flat;
            }
            Assert.IsTrue(ConstructionApi.SubmitRoom(em, house, out Entity site, builders: 0).Ok);

            int peakLogs = 0;
            VillagerSystem.LogFailures = false;
            // About two and a half game days at most: done when the house is.
            for (int i = 0; i < 7500 && em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; i++)
            {
                Tick();
                peakLogs = math.max(peakLogs, Colony.Stock(em).Log);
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
            for (int i = 0; i < 40; i++) Tick(); // the colony takes note (goals, moods)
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
                    for (int z = banner.z + 2; z <= banner.z + 10; z++)
                    {
                        for (int x = banner.x + 2; x <= banner.x + 12; x++) line.Append(r.Block(new int3(x, y, z)) switch { 0 => '.', 17 => 'S', 14 => 'P', 16 => 'R', _ => '#' });
                        line.Append(' ');
                    }
                    Debug.Log($"[Scenario] y{y}: {line}");
                }
                DynamicBuffer<ScaffoldTower> towers = em.GetBuffer<ScaffoldTower>(site);
                for (int i = 0; i < towers.Length; i++) Debug.Log($"[Scenario] tower {towers[i].Base} h{towers[i].Height}");
                if (s.Status != SiteStatus.Complete)
                {
                    // What is left of the lowest stage, and why nobody takes it: its block now, and
                    // whether anything structural touches it (support).
                    DynamicBuffer<BuildTask> left = em.GetBuffer<BuildTask>(site);
                    int lowest = int.MaxValue;
                    for (int i = 0; i < left.Length; i++) if (!left[i].Done) lowest = math.min(lowest, (int)left[i].Stage);
                    int shown = 0;
                    for (int i = 0; i < left.Length && shown < 30; i++)
                    {
                        BuildTask t = left[i];
                        if (t.Done || (int)t.Stage != lowest) continue;
                        var touching = new System.Text.StringBuilder();
                        for (int d = 0; d < 6; d++)
                        {
                            int3 n = t.Voxel + VoxelMath.FaceDirections[d];
                            touching.Append(r.IsStructural(n) ? 'S' : r.Block(n) == 0 ? '.' : 'x');
                        }
                        Debug.Log($"[Scenario] left {t.Voxel} {t.Stage} wants {t.Block} has {r.Block(t.Voxel)} touching {touching}");
                        shown++;
                    }
                }
            }
            if (!stockedCottage) Assert.Greater(peakLogs, 6, "workers stocked wood beyond the starting kit");
            Assert.AreEqual(SiteStatus.Complete, s.Status, "the house is finished: " + s.Describe());
            ColonyMilestones reached = em.GetComponentData<ColonyMilestones>(Colony.Ensure(em));
            Assert.IsTrue(reached.Has(0), "goal: wood and a farmer");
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
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Stone, 7); // millstone + oven cost 11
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
                // The cook grows from an experienced farmer (the trade tree): this one farmed before.
                var farmed = new TradeExperience();
                farmed.Set(Profession.Farmer, 200);
                em.SetComponentData(all[1], farmed);
                em.SetComponentData(all[1], new ProfessionRequest { Wanted = Profession.Cook, Pending = true });
            }
            Entity order = ProductionApi.AddOrder(em, Recipes.Making(Item.Bread), OrderMode.Repeat, 1); // bread, again and again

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

        // Wall-clock frame times: with other Unity runs sharing the machine they say nothing about
        // the game, so it runs with the stress benchmarks, on a quiet machine.
        [Test, Category("Stress"), Category("Slow")]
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
            double worst = 0, cpu = 0;
            int slow = 0;
            void Tick(bool measure)
            {
                streaming.Update(world.Unmanaged);
                construction.Update();
                stock.Update();
                long before = watch.ElapsedTicks;
                double cpuBefore = MedidaDeTempo.ProcessadorMs();
                watch.Start();
                villagers.Update();
                watch.Stop();
                if (measure)
                {
                    cpu += MedidaDeTempo.ProcessadorMs() - cpuBefore;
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
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Log, 60);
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
            MedidaDeTempo.Conferir("os aldeões por quadro, com 12", average, cpu / frames, 6.0, slow, 3, frames);
        }
    }
}
