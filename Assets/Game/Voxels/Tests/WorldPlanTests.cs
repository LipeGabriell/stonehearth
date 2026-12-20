using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-4: the three world sizes and their plan. The plan's rules over 30 seeds of each size
    /// (plan and eroded relief only, which is what the plan and its check need); the terrain (the
    /// cradle's biomes, the massif's peak, the swamp's lowland, the same world twice) over a few
    /// whole worlds; the towns a planned world gets; and how long a world takes to make.
    /// </summary>
    public class WorldPlanTests
    {
        const int PlanSeeds = 30;
        static readonly ulong[] TerrainSeeds = { 42, 777 };

        static int2 Side(WorldSize size) => new int2(WorldSizes.Side(size));

        static List<PlanPlace> Of(in WorldMap map, PlaceKind kind)
        {
            var found = new List<PlanPlace>();
            foreach (PlanPlace p in map.Plan) if (p.Kind == kind) found.Add(p);
            return found;
        }

        [Test]
        public void TheSizes_AreTheThreeOfTheSpecification_AndAnyOtherWidthIsATestWorld()
        {
            Assert.AreEqual(1536, WorldSizes.Side(WorldSize.Small));
            Assert.AreEqual(2304, WorldSizes.Side(WorldSize.Medium));
            Assert.AreEqual(3072, WorldSizes.Side(WorldSize.Large));
            Assert.AreEqual(3, WorldSizes.Towns(WorldSize.Small));
            Assert.AreEqual(5, WorldSizes.Towns(WorldSize.Medium));
            Assert.AreEqual(7, WorldSizes.Towns(WorldSize.Large));
            foreach (int columns in new[] { 4, 24, 32, 44 })
                Assert.AreEqual(WorldSize.Test, WorldSizes.Of(VoxelWorldBootstrap.ConfigForTest(1, columns)));
            Assert.AreEqual("1 536 × 1 536 blocos, 3 vilas vizinhas.", WorldSizes.Description(WorldSize.Small));

            // A test world has no plan, and its map is the one the generator made before plans.
            using var map = WorldMap.Create(42, new int2(24 * 16), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
            Assert.IsFalse(map.HasPlan);
            Assert.AreEqual(0, map.PlanFailures);
        }

        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        public void ThePlan_HoldsInThirtySeeds(WorldSize size)
        {
            float rc = WorldPlanRules.CradleRadius(size);
            var retried = new List<string>();
            var failed = new List<string>();
            double slowest = 0, total = 0;
            for (ulong seed = 1; seed <= PlanSeeds; seed++)
            {
                using var map = WorldMap.CreateRelief(seed, Side(size), Allocator.TempJob);
                WorldMapTimes times = WorldMapTimes.Last;
                total += times.Total;
                slowest = math.max(slowest, times.Total);
                if (map.PlanAttempts > 1) retried.Add($"{seed} ({map.PlanAttempts})");
                if (map.PlanFailures != 0) { failed.Add($"{seed} (falhas {map.PlanFailures}: {Diagnose(map)})"); continue; }

                string at = $"{size} seed {seed}";
                Assert.AreEqual(1, Of(map, PlaceKind.Cradle).Count, at);
                foreach (PlaceKind special in WorldPlan.Specials) Assert.AreEqual(1, Of(map, special).Count, $"{at}: {special}");
                List<PlanPlace> near = Of(map, PlaceKind.NearTown), far = Of(map, PlaceKind.FarTown);
                Assert.AreEqual(WorldPlanRules.NearTowns(size), near.Count, at);
                Assert.AreEqual(WorldPlanRules.FarTowns(size), far.Count, at);

                PlanPlace cradle = Of(map, PlaceKind.Cradle)[0];
                Assert.LessOrEqual(math.distance(cradle.Centre, (float2)Side(size) / 2f), WorldPlanRules.CradleOffset * WorldSizes.Side(size) + 0.5f, $"{at}: the cradle is round the middle");
                var specials = new List<PlanPlace>();
                foreach (PlaceKind kind in WorldPlan.Specials) specials.Add(Of(map, kind)[0]);
                for (int i = 0; i < specials.Count; i++)
                for (int j = i + 1; j < specials.Count; j++)
                    Assert.GreaterOrEqual(math.distance(specials[i].Centre, specials[j].Centre), WorldPlanRules.SpecialSeparation(size) - 0.5f, $"{at}: {specials[i].Kind} and {specials[j].Kind} apart");
                PlanPlace volcano = Of(map, PlaceKind.Volcano)[0];
                Assert.GreaterOrEqual(math.distance(volcano.Centre, cradle.Centre), volcano.Territory + rc - 0.5f, $"{at}: the dragon's territory does not touch the cradle");

                var towns = new List<PlanPlace>(near);
                towns.AddRange(far);
                for (int i = 0; i < towns.Count; i++)
                {
                    for (int j = i + 1; j < towns.Count; j++)
                        Assert.GreaterOrEqual(math.distance(towns[i].Centre, towns[j].Centre), WorldPlanRules.TownSeparation - 0.5f, $"{at}: towns apart");
                    foreach (PlanPlace s in specials)
                        Assert.GreaterOrEqual(math.distance(towns[i].Centre, s.Centre), s.Keep + towns[i].Radius - 0.5f, $"{at}: no town inside {s.Kind}");
                }

                // A river near the cradle's centre (the check's own rule, read here again).
                bool river = false;
                for (int i = 0; i < map.Height.Length && !river; i++)
                    river = map.IsRiver(i) && math.distance(WorldMap.CellCentre(map.CellOfIndex(i)), cradle.Centre) <= WorldPlanRules.RiverReach;
                Assert.IsTrue(river, $"{at}: a river by the cradle");
            }
            Debug.Log($"[Plan] {size}: {PlanSeeds} seeds, relief {total / PlanSeeds:F0} ms on average, slowest {slowest:F0} ms; "
                      + $"laid again in {retried.Count}: {string.Join(", ", retried)}; failed all {WorldPlanRules.MaxAttempts}: {failed.Count} {string.Join(", ", failed)}");
            Assert.IsEmpty(failed, $"{size}: seeds whose plan failed every try (a defect to fix)");
        }

        /// <summary>What a failed plan looks like: the swamp's low share and height, how far its
        /// water runs to the sea, the coast side, and each place's dry share.</summary>
        static string Diagnose(in WorldMap map)
        {
            var parts = new List<string> { $"costa {map.CoastSide}" };
            foreach (PlanPlace q in map.Plan)
            {
                int total = 0, land = 0, low = 0;
                float lowest = float.MaxValue, highest = float.MinValue;
                for (int i = 0; i < map.Height.Length; i++)
                {
                    if (math.distance(WorldMap.CellCentre(map.CellOfIndex(i)), q.Centre) > q.Radius) continue;
                    total++;
                    if (map.IsSea(i)) continue;
                    land++;
                    if (map.Height[i] < WorldMap.SeaLevel + WorldPlanRules.SwampAbove) low++;
                    lowest = math.min(lowest, map.Height[i]);
                    highest = math.max(highest, map.Height[i]);
                }
                string extra = "";
                if (q.Kind == PlaceKind.Swamp)
                {
                    int i = map.Index(WorldMap.CellOf(q.Centre)), steps = 0;
                    while (i >= 0 && !map.IsSea(i) && steps < map.Height.Length) { i = map.Downstream[i]; steps++; }
                    extra = $" baixo {low}/{total} alturas {lowest:F1}..{highest:F1} até o mar {steps} células";
                }
                parts.Add($"{q.Kind} {q.Centre} terra {land}/{total}{extra}");
            }
            return string.Join("; ", parts);
        }

        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        public void TheTerrain_FollowsThePlan(WorldSize size)
        {
            foreach (ulong seed in TerrainSeeds)
            {
                using var map = WorldMap.Create(seed, Side(size), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                Debug.Log($"[Plan] {size} seed {seed}: {WorldMapTimes.Last}");
                string at = $"{size} seed {seed}";
                Assert.AreEqual(0, map.PlanFailures, $"{at}: the plan passed its check");
                TerrainContext ctx = TerrainContext.For(seed, map);

                // No cold and no desert anywhere in the cradle.
                PlanPlace cradle = Of(map, PlaceKind.Cradle)[0];
                int columns = 0;
                for (float z = -cradle.Radius; z <= cradle.Radius; z += 12f)
                for (float x = -cradle.Radius; x <= cradle.Radius; x += 12f)
                {
                    if (x * x + z * z > cradle.Radius * cradle.Radius) continue;
                    int2 p = (int2)math.floor(cradle.Centre + new float2(x, z));
                    Biome biome = TerrainGenerator.Column(p.x, p.y, ctx).Biome;
                    Assert.AreEqual(Biome.Temperate, biome, $"{at}: column {p} of the cradle");
                    columns++;
                }

                // The massif peaks above 95; most of the swamp lies within 4 of the sea.
                PlanPlace massif = Of(map, PlaceKind.FrozenMassif)[0], swamp = Of(map, PlaceKind.Swamp)[0];
                int peak = int.MinValue, low = 0, swampColumns = 0;
                for (float z = -massif.Radius; z <= massif.Radius; z += 6f)
                for (float x = -massif.Radius; x <= massif.Radius; x += 6f)
                {
                    if (x * x + z * z > massif.Radius * massif.Radius) continue;
                    int2 p = (int2)math.floor(massif.Centre + new float2(x, z));
                    peak = math.max(peak, TerrainGenerator.Column(p.x, p.y, ctx).Surface);
                }
                for (float z = -swamp.Radius; z <= swamp.Radius; z += 8f)
                for (float x = -swamp.Radius; x <= swamp.Radius; x += 8f)
                {
                    if (x * x + z * z > swamp.Radius * swamp.Radius) continue;
                    int2 p = (int2)math.floor(swamp.Centre + new float2(x, z));
                    swampColumns++;
                    if (TerrainGenerator.Column(p.x, p.y, ctx).Surface < WorldMap.SeaLevel + WorldPlanRules.SwampAbove) low++;
                }
                Debug.Log($"[Plan] {at}: {columns} cradle columns temperate; massif peak {peak}; swamp {low} of {swampColumns} low");
                Assert.Greater(peak, WorldPlanRules.MassifPeak, $"{at}: the massif's peak");
                Assert.GreaterOrEqual(low, swampColumns * WorldPlanRules.SwampShare, $"{at}: the swamp's lowland");

                // Each region knows its place.
                Assert.AreEqual(PlaceKind.Cradle, map.Plan[Regions.PlaceOf(Regions.Of((int2)cradle.Centre), map)].Kind, $"{at}: the cradle's region");
            }
        }

        [Test]
        public void TheSameSeedAndSize_GiveTheSameWorld_AndAnotherSizeAnother()
        {
            int2 side = Side(WorldSize.Small);
            using var a = WorldMap.Create(42, side, Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
            using var b = WorldMap.Create(42, side, Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
            Assert.AreEqual(a.Plan.Length, b.Plan.Length);
            for (int i = 0; i < a.Plan.Length; i++)
            {
                Assert.AreEqual(a.Plan[i].Centre, b.Plan[i].Centre);
                Assert.AreEqual(a.Plan[i].Kind, b.Plan[i].Kind);
            }
            Assert.AreEqual(a.PlanAttempts, b.PlanAttempts);
            for (int i = 0; i < a.Height.Length; i++) Assert.AreEqual(a.Height[i], b.Height[i], "the same relief");
            Assert.AreEqual(a.Lakes.Length, b.Lakes.Length);
            Assert.AreEqual(a.Caverns.Length, b.Caverns.Length);
            TerrainContext ca = TerrainContext.For(42, a), cb = TerrainContext.For(42, b);
            for (int z = 0; z < side.y; z += 37)
            for (int x = 0; x < side.x; x += 37)
            {
                TerrainColumn p = TerrainGenerator.Column(x, z, ca), q = TerrainGenerator.Column(x, z, cb);
                Assert.AreEqual(p.Surface, q.Surface);
                Assert.AreEqual(p.Biome, q.Biome);
                Assert.AreEqual(p.WaterTop, q.WaterTop);
            }

            using var medium = WorldMap.CreateRelief(42, Side(WorldSize.Medium), Allocator.TempJob);
            Assert.AreNotEqual(Of(a, PlaceKind.Cradle)[0].Centre, Of(medium, PlaceKind.Cradle)[0].Centre, "another size, another world");
        }

        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        public void APlannedWorld_GetsThePlansTowns_NamedApart_AndTheFarOnesBigger(WorldSize size)
        {
            using var world = new World("Planned towns");
            EntityManager em = world.EntityManager;
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor(42, size);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            Assert.IsTrue(WorldPlan.TryFind(ctx.Map.Plan, PlaceKind.Cradle, out PlanPlace cradle));
            int2 home = (int2)math.round(cradle.Centre);
            Entity colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = new int3(home.x, TerrainGenerator.SurfaceHeight(home.x, home.y, ctx) + 1, home.y) });
            world.CreateSystemManaged<TownSystem>().Update();
            using var q = em.CreateEntityQuery(typeof(Town));
            using var all = q.ToComponentDataArray<Town>(Allocator.Temp);
            Assert.AreEqual(WorldSizes.Towns(size), all.Length);
            var names = new HashSet<string>();
            var planned = new List<PlanPlace>();
            foreach (PlanPlace p in ctx.Map.Plan) if (p.IsTown) planned.Add(p);
            var kinds = new List<string>();
            for (int i = 0; i < all.Length; i++)
            {
                Town t = all[i];
                Assert.IsTrue(names.Add(t.Name.ToString()), $"{t.Name}: no name twice");
                bool onItsPlace = false;
                foreach (PlanPlace p in planned)
                    if (math.distance((float2)t.Location, p.Centre) < 1f) { onItsPlace = true; Assert.AreEqual(p.Kind == PlaceKind.FarTown, t.Far); }
                Assert.IsTrue(onItsPlace, $"{t.Name} stands on its place of the plan");
                if (t.Far) Assert.GreaterOrEqual(t.Population, TownKinds.FarPopulation.x);
                float[] scores = TownKinds.Scores((float2)t.Location, ctx);
                kinds.Add($"{t.Name}: {t.Description}{(t.Far ? " (longe)" : "")} [{string.Join(" ", System.Array.ConvertAll(scores, x => x.ToString("F2")))}]");
            }
            Debug.Log($"[Plan] {size} towns: {string.Join("; ", kinds)}");
            Assert.GreaterOrEqual(TownKinds.Names.Length, 24);
        }

        [Test]
        public void TheBanner_GoesOnlyInTheCradle()
        {
            using var map = WorldMap.CreateRelief(42, Side(WorldSize.Small), Allocator.TempJob);
            Assert.IsTrue(WorldPlan.TryFind(map.Plan, PlaceKind.Cradle, out PlanPlace cradle));
            Assert.IsTrue(WorldPlan.InCradle(cradle.Centre, map.Plan));
            Assert.IsTrue(WorldPlan.InCradle(cradle.Centre + new float2(cradle.Radius - 1f, 0f), map.Plan));
            Assert.IsFalse(WorldPlan.InCradle(cradle.Centre + new float2(cradle.Radius + 1f, 0f), map.Plan), "just outside: refused");
            foreach (PlanPlace p in map.Plan)
                if (p.IsSpecial) Assert.IsFalse(WorldPlan.InCradle(p.Centre, map.Plan), $"{p.Kind}: refused");
            using var test = WorldMap.Create(42, new int2(32 * 16), Allocator.TempJob);
            Assert.IsTrue(WorldPlan.InCradle(new float2(100f, 100f), test.Plan), "a test world has no cradle: anywhere goes");
        }

        /// <summary>Acceptance 7: making the world's map, by stage (logged), within the limits.</summary>
        [Test]
        public void MakingTheWorld_StaysWithinItsTime()
        {
            using (WorldMap.Create(5, Side(WorldSize.Small), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural)) { } // warm up (Burst)
            var limits = new Dictionary<WorldSize, double> { { WorldSize.Small, 6000 }, { WorldSize.Large, 20000 } };
            var report = new List<string>();
            foreach (WorldSize size in WorldSizes.Playable)
            {
                using var map = WorldMap.Create(42, Side(size), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                WorldMapTimes times = WorldMapTimes.Last;
                report.Add($"{size}: {times}");
            }
            Debug.Log("[Plan] making the world: " + string.Join(" | ", report));
            using (WorldMap.Create(42, Side(WorldSize.Small), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural))
                Assert.LessOrEqual(WorldMapTimes.Last.Total, limits[WorldSize.Small], "a small world in 6 s");
            using (WorldMap.Create(42, Side(WorldSize.Large), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural))
                Assert.LessOrEqual(WorldMapTimes.Last.Total, limits[WorldSize.Large], "a large world in 20 s");
        }
    }
}
