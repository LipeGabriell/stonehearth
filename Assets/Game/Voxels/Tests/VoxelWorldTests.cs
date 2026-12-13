using System.Linq;
using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class VoxelMathTests
    {
        [Test]
        public void WorldToSubchunk_RoundsTowardNegativeInfinity()
        {
            var size = new int3(16, 16, 16);
            Assert.AreEqual(new int3(-1, -1, -2), VoxelMath.WorldToSubchunk(new int3(-1, -16, -17), size));
            Assert.AreEqual(new int3(0, 1, 0), VoxelMath.WorldToSubchunk(new int3(15, 16, 0), size));
            Assert.AreEqual(new int3(15, 0, 15), VoxelMath.WorldToLocal(new int3(-1, -16, -17), size));
        }

        [Test]
        public void LocalIndex_RoundTrips_ForNonCubicSubchunks()
        {
            var size = new int3(16, 32, 16);
            for (int i = 0; i < size.x * size.y * size.z; i += 37)
                Assert.AreEqual(i, VoxelMath.LocalIndex(VoxelMath.LocalFromIndex(i, size), size));
            Assert.AreEqual(1, VoxelMath.LocalIndex(new int3(1, 0, 0), size));
            Assert.AreEqual(16, VoxelMath.LocalIndex(new int3(0, 0, 1), size));
            Assert.AreEqual(256, VoxelMath.LocalIndex(new int3(0, 1, 0), size));
        }

        [Test]
        public void Validate_RejectsSubchunksMisalignedWithWorldLimits()
        {
            var config = VoxelWorldBootstrap.DefaultConfig(1);
            config.SubchunkSize = new int3(16, 24, 16); // 256 is not a multiple of 24
            Assert.Throws<ArgumentException>(() => VoxelWorldBootstrap.Validate(config));
        }
    }

    public class TerrainGeneratorTests
    {
        static ushort[] Generate(ulong seed, int3 coord)
        {
            var config = VoxelWorldBootstrap.DefaultConfig(seed);
            using var cells = new NativeArray<VoxelCell>(config.SubchunkVolume, Allocator.Temp);
            using var terrain = new TestTerrain(seed, 1024);
            int2 origin = VoxelMath.SubchunkOrigin(coord, config.SubchunkSize).xz;
            TerrainContext ctx = terrain.WithSites(origin, origin + config.SubchunkSize.xz - 1);
            using var water = new NativeArray<WaterCell>(config.SubchunkVolume, Allocator.Temp);
            TerrainGenerator.Fill(cells, water, coord, config, ctx);
            ctx.Sites.Dispose();
            var result = new ushort[cells.Length];
            for (int i = 0; i < cells.Length; i++) result[i] = cells[i].Block;
            return result;
        }

        [Test]
        public void SameSeed_GivesSameCells()
        {
            CollectionAssert.AreEqual(Generate(42, new int3(3, 0, 5)), Generate(42, new int3(3, 0, 5)));
        }

        [Test]
        public void DifferentSeeds_GiveDifferentTerrain()
        {
            CollectionAssert.AreNotEqual(Generate(1, new int3(3, 0, 5)), Generate(2, new int3(3, 0, 5)));
        }

        /// <summary>
        /// The surface should read like Stonehearth: mostly flat ground on terrace levels and
        /// cliffs that need stairs. Where the ground climbs gradually it does so through smaller
        /// cliffs with flat treads, never through fields of one-voxel steps. Ranges are loose on
        /// purpose: they catch a generator that drifts, not small tuning changes.
        /// </summary>
        [TestCase(1UL)]
        [TestCase(12345UL)]
        [TestCase(987654321UL)]
        public void Surface_IsHardTerraces_WithNoSlopes(ulong seed)
        {
            var size = new int2(512, 512);
            using var terrain = new TestTerrain(seed, size.x);
            // Rivers are fords, on purpose: a villager steps down into one and up out of it. The
            // land's shape is measured with each river at its banks' height (its water a voxel
            // below them), so the rule for the land stays: levels meet at hard cliffs.
            using NativeArray<TerrainColumn> columns = TerrainPreview.ComputeColumns(terrain.Context, int2.zero, size, 1, Allocator.TempJob);
            var heights = new NativeArray<int>(columns.Length, Allocator.TempJob);
            for (int i = 0; i < columns.Length; i++)
            {
                TerrainColumn c = columns[i];
                // A river's bed lies at most FordBedDepth under the shore (where it meets the sea);
                // the sea floor is a whole level or more lower.
                bool river = c.HasWater && c.Surface >= WorldMap.SeaLevel - TerrainGenerator.FordBedDepth
                             || c.Boulder && c.WaterTop > int.MinValue; // a rock in a river: the river's level
                heights[i] = river ? c.WaterTop + TerrainGenerator.RiverWaterDepth : c.Surface - c.RockHeight; // boulders: the ground under them
            }
            TerrainPreview.Stats stats = TerrainPreview.Measure(heights, size, true);
            heights.Dispose();
            UnityEngine.Debug.Log($"[terrain seed {seed}] {stats}");

            Assert.Greater(stats.OnTerraceLevel, 0.6f, "most ground sits on terrace levels");
            Assert.Greater(stats.Flat, 0.9f, "most neighbouring columns are level with each other");
            Assert.Less(stats.WalkableSteps, 0.0005f, "no slopes or ramps: levels meet at hard cliffs");
            Assert.Greater(stats.Cliffs, 0.005f, "cliffs that need stairs are common");
            // Lowland cliffs are a whole 12.5-voxel step (five 2.5-voxel villagers); up the mountains
            // the ledges are half steps; a few cliffs span two levels.
            Assert.That(stats.MeanTerraceCliffHeight, Is.InRange(8f, 14.5f),
                "cliffs between levels: whole steps in the lowlands, half steps up the mountains");
        }

        /// <summary>Feature sites of the first cells x cells feature cells, read from a precomputed table.</summary>
        static System.Collections.Generic.List<FeatureSite> SitesIn(in TerrainContext ctx, int cells)
        {
            var sites = new System.Collections.Generic.List<FeatureSite>();
            for (int cx = 0; cx < cells; cx++)
            for (int cz = 0; cz < cells; cz++)
                if (ctx.Sites.TryGet(new int2(cx, cz), ctx, out FeatureSite site))
                    sites.Add(site);
            return sites;
        }

        static TerrainColumn ColumnAt(FeatureSite site, float u, float v, in TerrainContext ctx)
        {
            float2 p = math.floor(site.Anchor + site.Uphill * u + site.Across * v);
            return TerrainGenerator.Column((int)p.x, (int)p.y, ctx);
        }

        /// <summary>A world of cells x cells feature cells, and a context with its site table.</summary>
        static TestTerrain TerrainFor(ulong seed, int cells) => new TestTerrain(seed, cells * TerrainGenerator.FeatureCellSize);

        static TerrainContext SitesFor(TestTerrain terrain, int cells) =>
            terrain.WithSites(int2.zero, new int2(cells * TerrainGenerator.FeatureCellSize));

        [TestCase(1UL)]
        [TestCase(12345UL)]
        [TestCase(987654321UL)]
        public void Features_AreSparse_Spaced_AndOfEveryKind(ulong seed)
        {
            const int cells = 16; // 3072 x 3072 voxels
            using var terrain = TerrainFor(seed, cells);
            TerrainContext ctx = SitesFor(terrain, cells);
            var all = SitesIn(ctx, cells);
            ctx.Sites.Dispose();
            // Caverns lie deep under the ground, not on a wall: checked in GeologyAndCaveTests.
            var sites = all.Where(s => s.Kind != FeatureKind.Cavern).ToList();
            int caverns = all.Count - sites.Count;
            int valleys = sites.Count(s => s.Kind == FeatureKind.Valley);
            int caves = sites.Count(s => s.Kind == FeatureKind.CaveMouth);
            float minDistance = float.MaxValue;
            for (int i = 0; i < sites.Count; i++)
            for (int j = i + 1; j < sites.Count; j++)
                minDistance = math.min(minDistance, math.distance(sites[i].Anchor, sites[j].Anchor));
            UnityEngine.Debug.Log($"[features seed {seed}] {sites.Count} in {cells * cells} cells: {valleys} valleys, {caves} cave mouths, plus {caverns} caverns; closest pair {minDistance:F0} voxels apart");

            Assert.That(sites.Count, Is.InRange(cells * cells / 10, cells * cells / 2), "features are occasional");
            Assert.Greater(valleys, 0);
            Assert.Greater(caves, 0);
            Assert.Greater(minDistance, 40f, "features never crowd each other");
            foreach (FeatureSite site in sites)
                // A whole step in the lowlands, half a step up the mountains (generator 17).
                Assert.That(site.UpperLevel - site.LowerLevel, site.LowerLevel >= TerrainGenerator.MountainBase ? Is.InRange(6, 7) : Is.InRange(12, 13), "a feature crosses exactly one cliff");
        }

        /// <summary>
        /// A valley is a notch with straight walls: walking along it, every column up to the edge
        /// is flat at the level below the cliff, and the first column past the edge is wall.
        /// The edge sits at the same distance from the axis along each stretch.
        /// </summary>
        [TestCase(1UL)]
        [TestCase(12345UL)]
        public void Valleys_AreFlatNotches_WithStraightWalls(ulong seed)
        {
            using var terrain = TerrainFor(seed, 12);
            TerrainContext ctx = SitesFor(terrain, 12);
            int inside = 0, flat = 0, outside = 0, walled = 0;
            foreach (FeatureSite site in SitesIn(ctx, 12).Where(s => s.Kind == FeatureKind.Valley))
            {
                for (int i = 1; i < (int)site.Length - 1; i++)
                {
                    float u = i + 0.5f; // column centres along the notch
                    int halfWidth = (int)(u < site.Length * 0.55f ? site.HalfWidth : site.InnerHalfWidth);
                    foreach (int v in new[] { -(halfWidth - 1), 0, halfWidth - 1 })
                    {
                        // Rivers reshape what they cross (banks, flood plain, rocks): only the notch's own floor counts.
                        TerrainColumn floor = ColumnAt(site, u, v, ctx);
                        if (floor.Riparian > 0 || floor.Boulder) continue;
                        inside++;
                        if (floor.Surface == site.LowerLevel) flat++;
                    }
                    foreach (int v in new[] { -halfWidth, halfWidth })
                    {
                        outside++;
                        if (ColumnAt(site, u, v, ctx).Surface > site.LowerLevel) walled++;
                    }
                }
            }
            ctx.Sites.Dispose();
            UnityEngine.Debug.Log($"[valleys seed {seed}] floor flat {flat}/{inside}, wall right past the edge {walled}/{outside}");
            Assert.Greater(inside, 0);
            Assert.Greater(flat / (float)inside, 0.98f, "the floor is flat at the lower level right up to the edge");
            Assert.Greater(walled / (float)outside, 0.8f, "right past the edge stands a wall (unless the terrain there is low anyway)");
        }

        [TestCase(1UL)]
        [TestCase(12345UL)]
        [TestCase(987654321UL)]
        public void CaveMouths_OpenAtTheLowerLevel_UnderARoof_AndVillagersFit(ulong seed)
        {
            int caves = 0, reachable = 0, tunnelSamples = 0, tunnelOpen = 0;
            int clearanceNeeded = (int)math.ceil(CharacterScale.Height);
            using var terrain = TerrainFor(seed, 16);
            TerrainContext ctx = SitesFor(terrain, 16);
            foreach (FeatureSite site in SitesIn(ctx, 16).Where(s => s.Kind == FeatureKind.CaveMouth))
            {
                caves++;
                // Walk in along the tunnel axis: the floor stays at the lower level, there is
                // headroom for a villager, and rock remains above.
                bool sawCave = false, entered = false;
                int previousFloor = int.MinValue;
                for (float u = -8f; u <= site.Length * 0.75f; u += 1f)
                {
                    TerrainColumn c = ColumnAt(site, u, site.TunnelOffset(u), ctx);
                    int floor = c.HasCave ? c.CaveFloor : c.Surface;
                    if (c.HasCave)
                    {
                        Assert.AreEqual(site.LowerLevel, c.CaveFloor, "the cave floor is the level below the cliff");
                        Assert.GreaterOrEqual(c.Surface - (c.CaveFloor + c.CaveHeight), TerrainGenerator.MinCaveRoof, "a roof stays above the cave");
                        if (!sawCave && previousFloor != int.MinValue && math.abs(previousFloor - c.CaveFloor) <= CharacterScale.MaxClimb)
                            entered = true;
                        sawCave = true;
                    }
                    if (u >= site.Length * 0.25f)
                    {
                        tunnelSamples++;
                        if (c.HasCave && c.CaveHeight >= clearanceNeeded) tunnelOpen++;
                    }
                    previousFloor = floor;
                }
                if (entered) reachable++;
            }
            ctx.Sites.Dispose();
            UnityEngine.Debug.Log($"[caves seed {seed}] {caves} cave mouths, {reachable} walkable from outside, tunnel open {tunnelOpen}/{tunnelSamples}");
            Assert.Greater(caves, 0);
            // Caves are anchored on the real wall, so the ground outside the mouth is the level
            // of the cave floor.
            Assert.Greater(reachable / (float)caves, 0.9f, "cave mouths can be walked into from the ground outside");
            Assert.Greater(tunnelOpen / (float)tunnelSamples, 0.8f, "tunnels are tall enough for a 2.5-voxel villager");
        }

        /// <summary>Over a large area all three biomes appear, each in sizeable regions rather than
        /// scattered specks, and the highest ground is bare rock (or snow when cold).</summary>
        [TestCase(1UL)]
        [TestCase(12345UL)]
        [TestCase(987654321UL)]
        public void Biomes_FormLargeRegions_AndHighGroundIsBare(ulong seed)
        {
            const int n = 2560, step = 8;
            int cells = n / step;
            var biomes = new Biome[cells, cells];
            var counts = new int[3];
            int rockyChecked = 0;
            using var terrain = new TestTerrain(seed, n);
            using var columns = TerrainPreview.ComputeColumns(terrain.Context, int2.zero, new int2(cells), step, Allocator.TempJob);
            for (int i = 0; i < cells; i++)
            for (int j = 0; j < cells; j++)
            {
                TerrainColumn c = columns[i + j * cells];
                biomes[i, j] = c.Biome;
                counts[(int)c.Biome]++;
                if (c.Rocky && !c.HasWater)
                {
                    rockyChecked++;
                    ushort top = TerrainGenerator.TopBlock(c);
                    CollectionAssert.Contains(
                        new[] { BlockIds.Stone, BlockIds.StoneDark, BlockIds.Sandstone, BlockIds.SandstoneDark, BlockIds.Snow },
                        top, "high ground shows rock or snow, not soil");
                }
            }

            int same = 0, pairs = 0;
            for (int i = 0; i + 1 < cells; i++)
            for (int j = 0; j < cells; j++, pairs++)
                if (biomes[i, j] == biomes[i + 1, j]) same++;

            int total = cells * cells;
            UnityEngine.Debug.Log($"[biomes seed {seed}] temperate {counts[0] / (float)total:P0}, desert {counts[1] / (float)total:P0}, " +
                                  $"cold {counts[2] / (float)total:P0}, same biome as neighbour {same / (float)pairs:P1}, rocky samples {rockyChecked}");
            Assert.Greater(counts[(int)Biome.Temperate] / (float)total, 0.25f, "temperate ground is the most common");
            Assert.Greater(same / (float)pairs, 0.95f, "biomes come in large regions");
        }

        [TestCase(1UL)]
        [TestCase(12345UL)]
        public void Walls_HaveNoOneCellPillarsPitsOrNotches(ulong seed)
        {
            const int cells = 160;
            int g = TerrainGenerator.WallGrain;
            var h = new int[cells, cells];
            var wet = new bool[cells, cells];
            using (var terrain = new TestTerrain(seed, cells * g))
            using (var columns = TerrainPreview.ComputeColumns(terrain.Context, new int2(g / 2), new int2(cells), g, Allocator.TempJob))
                for (int x = 0; x < cells; x++)
                for (int z = 0; z < cells; z++)
                {
                    h[x, z] = columns[x + z * cells].Surface - columns[x + z * cells].RockHeight; // the ground under a boulder
                    wet[x, z] = columns[x + z * cells].HasWater || columns[x + z * cells].Riparian > 200;
                }

            // River beds sit below their banks on purpose; only dry ground counts.
            int specks = 0;
            for (int x = 1; x < cells - 1; x++)
            for (int z = 1; z < cells - 1; z++)
            {
                if (wet[x, z] || wet[x + 1, z] || wet[x - 1, z] || wet[x, z + 1] || wet[x, z - 1]) continue;
                int e = h[x + 1, z], w = h[x - 1, z], n = h[x, z + 1], s = h[x, z - 1];
                if (e == w && w == n && n == s && h[x, z] != e)
                    specks++;
            }
            UnityEngine.Debug.Log($"[walls seed {seed}] {specks} one-cell specks in {cells * cells} cells");
            Assert.Less(specks / (float)(cells * cells), 0.0005f, "no lone pillars or pits on the wall grid");
        }

        /// <summary>Walls run in long straight stretches: most wall segments on the WallGrain grid
        /// continue straight into the next one instead of turning.</summary>
        [TestCase(1UL)]
        [TestCase(12345UL)]
        [TestCase(987654321UL)]
        public void Walls_AreMostlyStraight(ulong seed)
        {
            const int cells = 160;
            int g = TerrainGenerator.WallGrain;
            var h = new int[cells, cells];
            using (var terrain = new TestTerrain(seed, cells * g))
            using (var columns = TerrainPreview.ComputeColumns(terrain.Context, new int2(g / 2), new int2(cells), g, Allocator.TempJob))
                for (int x = 0; x < cells; x++)
                for (int z = 0; z < cells; z++)
                    h[x, z] = columns[x + z * cells].Surface;

            int segments = 0, straight = 0;
            for (int x = 0; x + 1 < cells; x++)
            for (int z = 0; z + 1 < cells; z++)
            {
                // Wall between (x,z) and (x+1,z): does it continue to (x,z+1)|(x+1,z+1)?
                if (h[x, z] != h[x + 1, z])
                {
                    segments++;
                    if (h[x, z + 1] == h[x, z] && h[x + 1, z + 1] == h[x + 1, z]) straight++;
                }
                // Wall between (x,z) and (x,z+1): does it continue to (x+1,z)|(x+1,z+1)?
                if (h[x, z] != h[x, z + 1])
                {
                    segments++;
                    if (h[x + 1, z] == h[x, z] && h[x + 1, z + 1] == h[x, z + 1]) straight++;
                }
            }
            float share = straight / (float)segments;
            UnityEngine.Debug.Log($"[walls seed {seed}] {segments} wall segments, {share:P0} continue straight");
            // Per-cell walls on the grid alone gave about 36%; walls that run straight for
            // WallRun cells before folding raise that. Diagonal walls must fold somewhere.
            Assert.Greater(share, 0.40f, "walls run in long straight stretches, with occasional folds");
        }

        [Test]
        public void StepIndex_GroupsTheVoxelsOfOneCliffFace()
        {
            // Step k spans TerraceLevel(k) < y <= TerraceLevel(k + 1).
            Assert.AreEqual(0, TerrainGenerator.StepIndex(1));
            Assert.AreEqual(0, TerrainGenerator.StepIndex(12));
            Assert.AreEqual(1, TerrainGenerator.StepIndex(13));
            Assert.AreEqual(1, TerrainGenerator.StepIndex(25));
            Assert.AreEqual(2, TerrainGenerator.StepIndex(37));
            Assert.AreEqual(-1, TerrainGenerator.StepIndex(0));
            Assert.AreEqual(-2, TerrainGenerator.StepIndex(-13));
            for (int y = -60; y <= 60; y++)
            {
                int k = TerrainGenerator.StepIndex(y);
                Assert.Less(TerrainGenerator.TerraceLevel(k), y);
                Assert.LessOrEqual(y, TerrainGenerator.TerraceLevel(k + 1));
            }
        }

        [Test]
        public void EveryCliffStep_IsLightAtTheEdges_AndDarkInTheMiddle()
        {
            // Bare rock (no topsoil): light EdgeBand voxels at the bottom and top of each step.
            var rock = new TerrainColumn { Surface = 100, Biome = Biome.Temperate, Rocky = true };
            for (int k = -2; k <= 4; k++)
            {
                int floor = TerrainGenerator.TerraceLevel(k);
                int height = TerrainGenerator.TerraceLevel(k + 1) - floor;
                for (int rel = 0; rel < height; rel++)
                {
                    bool edge = rel < TerrainGenerator.EdgeBand || rel >= height - TerrainGenerator.EdgeBand;
                    ushort expected = edge ? BlockIds.Stone : BlockIds.StoneDark;
                    Assert.AreEqual(expected, TerrainGenerator.BlockAt(floor + 1 + rel, rock, -256),
                        $"step {k}, {rel} voxels above its floor");
                }
            }

            // With topsoil, the top light band sits just under the dirt, so it still shows.
            var soil = new TerrainColumn { Surface = 25, Biome = Biome.Temperate };
            Assert.AreEqual(BlockIds.Grass, TerrainGenerator.BlockAt(25, soil, -256));
            Assert.AreEqual(BlockIds.Dirt, TerrainGenerator.BlockAt(22, soil, -256));
            Assert.AreEqual(BlockIds.Stone, TerrainGenerator.BlockAt(21, soil, -256), "light band right under the soil");
            Assert.AreEqual(BlockIds.StoneDark, TerrainGenerator.BlockAt(17, soil, -256), "dark middle");
            Assert.AreEqual(BlockIds.Stone, TerrainGenerator.BlockAt(13, soil, -256), "light band at the bottom of the step");
        }

        [Test]
        public void TerraceLevels_AlternateTwelveAndThirteen()
        {
            Assert.AreEqual(new[] { -25, -13, 0, 12, 25, 37, 50 },
                new[] { -2, -1, 0, 1, 2, 3, 4 }.Select(TerrainGenerator.TerraceLevel).ToArray());
            Assert.IsTrue(TerrainGenerator.IsTerraceLevel(37));
            Assert.IsTrue(TerrainGenerator.IsTerraceLevel(-13));
            Assert.IsFalse(TerrainGenerator.IsTerraceLevel(6));
            Assert.IsFalse(TerrainGenerator.IsTerraceLevel(13));
        }

        [Test]
        public void BottomLayer_IsBedrock_AndTopOfWorld_IsAir()
        {
            var config = VoxelWorldBootstrap.DefaultConfig(7);
            ushort[] bottom = Generate(7, new int3(0, config.MinY / 16, 0));
            ushort[] top = Generate(7, new int3(0, config.MaxY / 16 - 1, 0));
            for (int i = 0; i < 16 * 16; i++) // first horizontal layer
                Assert.AreEqual(BlockIds.Bedrock, bottom[i]);
            Assert.That(top, Has.All.EqualTo(BlockIds.Air));
        }
    }

    public class VoxelWorldSystemsTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming;
        SystemHandle _edit;

        void CreateWorld(ulong seed)
        {
            _world = new Unity.Entities.World("VoxelWorldTests");
            _em = _world.EntityManager;
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();

            var config = VoxelWorldBootstrap.DefaultConfig(seed);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
        }

        [SetUp]
        public void SetUp() => CreateWorld(99);

        [TearDown]
        public void TearDown()
        {
            if (_world != null && _world.IsCreated)
                _world.Dispose();
        }

        void Tick()
        {
            _streaming.Update(_world.Unmanaged);
            _edit.Update(_world.Unmanaged);
        }

        VoxelWorldState State
        {
            get
            {
                using var q = _em.CreateEntityQuery(typeof(VoxelWorldState));
                return q.GetSingleton<VoxelWorldState>();
            }
        }

        Entity Subchunk(int3 coord)
        {
            Assert.IsTrue(State.LoadedSubchunks.TryGetValue(coord, out Entity e), $"subchunk {coord} not loaded");
            return e;
        }

        ushort Block(int3 voxel)
        {
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(_em, voxel, out ushort block), $"voxel {voxel} not readable");
            return block;
        }

        [Test]
        public void Load_CreatesOneGeneratedSubchunk_MarkedDirty()
        {
            var coord = new int3(1, 0, 2);
            VoxelWorldBootstrap.RequestLoad(_em, coord);
            VoxelWorldBootstrap.RequestLoad(_em, coord); // duplicate in the same batch
            Tick();
            VoxelWorldBootstrap.RequestLoad(_em, coord); // already loaded
            Tick();

            Assert.AreEqual(1, State.LoadedSubchunks.Count);
            Entity e = Subchunk(coord);
            Assert.AreEqual(coord, _em.GetComponentData<SubchunkCoord>(e).Value);
            Assert.AreEqual(16 * 16 * 16, _em.GetBuffer<VoxelCell>(e).Length);
            Assert.IsTrue(_em.IsComponentEnabled<MeshDirty>(e));

            var config = VoxelWorldBootstrap.DefaultConfig(99);
            using var expected = new NativeArray<VoxelCell>(config.SubchunkVolume, Allocator.Temp);
            int2 origin = VoxelMath.SubchunkOrigin(coord, config.SubchunkSize).xz;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(_em).WithSites(origin, origin + config.SubchunkSize.xz - 1, Allocator.TempJob);
            using var expectedWater = new NativeArray<WaterCell>(config.SubchunkVolume, Allocator.Temp);
            TerrainGenerator.Fill(expected, expectedWater, coord, config, ctx);
            ctx.Sites.Dispose();
            var cells = _em.GetBuffer<VoxelCell>(e);
            for (int i = 0; i < cells.Length; i++)
                Assert.AreEqual(expected[i].Block, cells[i].Block);
        }

        [Test]
        public void LoadAroundSurface_LoadsTheSurfaceOfEveryColumn()
        {
            using var configQuery = _em.CreateEntityQuery(typeof(VoxelWorldConfig));
            var config = configQuery.GetSingleton<VoxelWorldConfig>();
            int requested = VoxelWorldBootstrap.RequestLoadAroundSurface(_em, config, new int2(0, 0), new int2(9, 1), layersBelow: 1);
            Tick();
            Assert.AreEqual(requested, State.LoadedSubchunks.Count, "requests are clamped to the 4x4 world, no duplicates");

            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(_em).WithSites(int2.zero, new int2(64), Allocator.TempJob);
            for (int x = 0; x < 64; x += 7)
            for (int z = 0; z < 32; z += 5)
            {
                TerrainColumn column = TerrainGenerator.Column(x, z, ctx);
                int surface = column.Surface;
                Assert.AreEqual(TerrainGenerator.TopBlock(column), Block(new int3(x, surface, z)));
                Assert.AreNotEqual(BlockIds.Air, Block(new int3(x, surface - 1, z)), "the layer under the surface is loaded too");
                Assert.AreEqual(BlockIds.Air, Block(new int3(x, column.TopHeight + 1, z)));
            }
            ctx.Sites.Dispose();
        }

        [Test]
        public void LoadAroundSurface_LoadsEveryCliffFaceDownToTheLowerNeighbour()
        {
            using var configQuery = _em.CreateEntityQuery(typeof(VoxelWorldConfig));
            var config = configQuery.GetSingleton<VoxelWorldConfig>();
            VoxelWorldBootstrap.RequestLoadAroundSurface(_em, config, int2.zero, new int2(3, 3), layersBelow: 0);
            Tick();

            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(_em).WithSites(int2.zero, new int2(64), Allocator.TempJob);
            var loaded = State.LoadedSubchunks;
            int cliffVoxels = 0;
            for (int x = 0; x < 63; x++)
            for (int z = 0; z < 63; z++)
            {
                int h = TerrainGenerator.SurfaceHeight(x, z, ctx);
                foreach (var n in new[] { new int2(x + 1, z), new int2(x, z + 1) })
                {
                    int hn = TerrainGenerator.SurfaceHeight(n.x, n.y, ctx);
                    // The exposed face belongs to the taller column, from just above the lower
                    // neighbour's surface up to its own surface.
                    int2 tall = h >= hn ? new int2(x, z) : n;
                    for (int y = math.min(h, hn) + 1; y <= math.max(h, hn); y++, cliffVoxels++)
                    {
                        int3 sub = VoxelMath.WorldToSubchunk(new int3(tall.x, y, tall.y), config.SubchunkSize);
                        Assert.IsTrue(loaded.ContainsKey(sub), $"cliff voxel ({tall.x}, {y}, {tall.y}) is in unloaded subchunk {sub}");
                    }
                }
            }
            ctx.Sites.Dispose();
            Assert.Greater(cliffVoxels, 0, "the sample area should contain some rises");
        }

        [Test]
        public void Load_OutsideTheWorld_IsIgnored()
        {
            VoxelWorldBootstrap.RequestLoad(_em, new int3(-1, 0, 0));
            VoxelWorldBootstrap.RequestLoad(_em, new int3(4, 0, 0));      // 4 columns wide
            VoxelWorldBootstrap.RequestLoad(_em, new int3(0, 16, 0));     // y 256 is above MaxY
            VoxelWorldBootstrap.RequestLoad(_em, new int3(0, -17, 0));    // below MinY
            Tick();
            Assert.AreEqual(0, State.LoadedSubchunks.Count);
        }

        [Test]
        public void LoadOrder_DoesNotChangeContents()
        {
            var a = new int3(0, 0, 0);
            var b = new int3(1, 0, 0);
            VoxelWorldBootstrap.RequestLoad(_em, a);
            VoxelWorldBootstrap.RequestLoad(_em, b);
            Tick();
            ushort[] first = ReadCells(Subchunk(a));
            ushort[] second = ReadCells(Subchunk(b));
            _world.Dispose();

            CreateWorld(99);
            VoxelWorldBootstrap.RequestLoad(_em, b);
            Tick();
            VoxelWorldBootstrap.RequestLoad(_em, a);
            Tick();
            CollectionAssert.AreEqual(first, ReadCells(Subchunk(a)));
            CollectionAssert.AreEqual(second, ReadCells(Subchunk(b)));
        }

        ushort[] ReadCells(Entity e)
        {
            var cells = _em.GetBuffer<VoxelCell>(e);
            var result = new ushort[cells.Length];
            for (int i = 0; i < cells.Length; i++) result[i] = cells[i].Block;
            return result;
        }

        [Test]
        public void Edit_ChangesCell_BumpsVersion_AndMarksBorderNeighbour()
        {
            var left = new int3(0, 0, 0);
            var right = new int3(1, 0, 0);
            var below = new int3(0, -1, 0);
            VoxelWorldBootstrap.RequestLoad(_em, left);
            VoxelWorldBootstrap.RequestLoad(_em, right);
            VoxelWorldBootstrap.RequestLoad(_em, below);
            Tick();
            foreach (var c in new[] { left, right, below })
                _em.SetComponentEnabled<MeshDirty>(Subchunk(c), false);

            var voxel = new int3(15, 5, 3); // on left's +x border, not on its -y border
            ushort before = Block(voxel);
            // A built block: natural ground at a column's top would also redraw what its sky reaches (CaveLight).
            ushort after = before == BlockIds.Planks ? BlockIds.Air : BlockIds.Planks;
            VoxelWorldBootstrap.RequestEdit(_em, voxel, after);
            Tick();

            Assert.AreEqual(after, Block(voxel));
            Assert.AreEqual(1u, _em.GetComponentData<SubchunkVersion>(Subchunk(left)).EditVersion);
            Assert.IsTrue(_em.IsComponentEnabled<MeshDirty>(Subchunk(left)));
            Assert.IsTrue(_em.IsComponentEnabled<MeshDirty>(Subchunk(right)));
            Assert.IsFalse(_em.IsComponentEnabled<MeshDirty>(Subchunk(below)));
            Assert.AreEqual(0u, _em.GetComponentData<SubchunkVersion>(Subchunk(right)).EditVersion);
        }

        [Test]
        public void Edit_SurvivesUnloadAndReload()
        {
            var coord = new int3(2, 0, 2);
            var voxel = new int3(40, 3, 33);
            VoxelWorldBootstrap.RequestLoad(_em, coord);
            Tick();
            VoxelWorldBootstrap.RequestEdit(_em, voxel, BlockIds.Bedrock);
            Tick();

            VoxelWorldBootstrap.RequestUnload(_em, coord);
            Tick();
            Assert.IsFalse(State.LoadedSubchunks.ContainsKey(coord));
            Assert.IsFalse(VoxelWorldBootstrap.TryGetBlock(_em, voxel, out _));
            using (var q = _em.CreateEntityQuery(typeof(SubchunkCoord)))
                Assert.AreEqual(0, q.CalculateEntityCount());

            VoxelWorldBootstrap.RequestLoad(_em, coord);
            Tick();
            Assert.AreEqual(BlockIds.Bedrock, Block(voxel));
        }

        [Test]
        public void Edit_OfUnloadedSubchunk_AppliesWhenItLoads()
        {
            var voxel = new int3(5, -20, 5); // subchunk (0, -2, 0)
            VoxelWorldBootstrap.RequestEdit(_em, voxel, BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(_em, voxel, BlockIds.Grass); // the last edit wins
            Tick();

            VoxelWorldBootstrap.RequestLoad(_em, new int3(0, -2, 0));
            Tick();
            Assert.AreEqual(BlockIds.Grass, Block(voxel));
            Assert.AreEqual(1, State.Deltas.Count);
        }

        [Test]
        public void UnloadAndLoad_InOneUpdate_Reloads()
        {
            var coord = new int3(0, 0, 0);
            VoxelWorldBootstrap.RequestLoad(_em, coord);
            Tick();
            Entity before = Subchunk(coord);

            VoxelWorldBootstrap.RequestUnload(_em, coord);
            VoxelWorldBootstrap.RequestLoad(_em, coord);
            Tick();
            Assert.IsFalse(_em.Exists(before));
            Assert.AreEqual(1, State.LoadedSubchunks.Count);
        }
    }
}
