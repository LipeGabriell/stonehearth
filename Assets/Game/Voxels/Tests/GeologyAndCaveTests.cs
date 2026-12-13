using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>Ore veins in the rock and the cave networks under the cliffs.</summary>
    public class GeologyAndCaveTests
    {
        /// <summary>Generate a box of subchunks (columns x columns from subchunk column first, y
        /// layers from yFrom to yTo) of a 512-voxel world and hand every voxel with its column to a
        /// visitor.</summary>
        static void Visit(ulong seed, int2 first, int columns, int yFrom, int yTo, System.Action<int3, ushort, TerrainColumn> visit)
        {
            using var terrain = new TestTerrain(seed, 512);
            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(seed);
            int3 size = config.SubchunkSize;
            TerrainContext ctx = terrain.WithSites(first * size.xz, (first + columns) * size.xz);
            var cells = new NativeArray<VoxelCell>(size.x * size.y * size.z, Allocator.Temp);
            var water = new NativeArray<WaterCell>(cells.Length, Allocator.Temp);
            for (int cz = first.y; cz < first.y + columns; cz++)
            for (int cx = first.x; cx < first.x + columns; cx++)
            {
                var columnsHere = new TerrainColumn[size.x * size.z];
                for (int z = 0; z < size.z; z++)
                for (int x = 0; x < size.x; x++)
                    columnsHere[x + z * size.x] = TerrainGenerator.Column(cx * size.x + x, cz * size.z + z, ctx);
                for (int cy = yFrom; cy <= yTo; cy++)
                {
                    var coord = new int3(cx, cy, cz);
                    TerrainGenerator.Fill(cells, water, coord, config, ctx);
                    int3 origin = VoxelMath.SubchunkOrigin(coord, size);
                    for (int i = 0; i < cells.Length; i++)
                    {
                        int3 local = VoxelMath.LocalFromIndex(i, size);
                        visit(origin + local, cells[i].Block, columnsHere[local.x + local.z * size.x]);
                    }
                }
            }
            cells.Dispose();
            water.Dispose();
            ctx.Sites.Dispose();
        }

        [TestCase(1UL)]
        [TestCase(12345UL)]
        public void Ore_LiesInRock_InChunkyVeins_RarerDeeper(ulong seed)
        {
            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(seed);
            var counts = new int[6];
            var depths = new long[6];
            int notInRock = 0, ore = 0, rock = 0;
            // 64 x 64 columns in the middle of the world, from y -64 up to 63: the ground and what
            // miners reach under it.
            const int side = 64, bottom = -64, height = 128, west = 224;
            var blocks = new ushort[side * height * side];
            ushort BlockOf(int3 q)
            {
                q -= new int3(west, bottom, west);
                return math.all(q >= 0) && math.all(q < new int3(side, height, side)) ? blocks[q.x + q.y * side + q.z * side * height] : (ushort)0;
            }
            var ores = new List<int3>();
            Visit(seed, new int2(west / 16), 4, -4, 3, (v, block, column) =>
            {
                blocks[v.x - west + (v.y - bottom) * side + (v.z - west) * side * height] = block;
                ushort plain = TerrainGenerator.BlockAt(v.y, column, config.MinY);
                if (Geology.IsHostRock(plain)) rock++;
                if (!BlockIds.IsOre(block)) return;
                ore++;
                ores.Add(v);
                int kind = block - BlockIds.Coal; // coal, copper, iron, gold, tin, silver
                counts[kind]++;
                depths[kind] += column.Surface - v.y;
                if (!Geology.IsHostRock(plain)) notInRock++;
            });

            // Chunky: each ore voxel's 2x2x2 block is all that ore, unless cut by what is not rock
            // (a cave, the soil, the surface) or by a rarer ore.
            int whole = 0;
            foreach (int3 v in ores)
            {
                ushort kind = BlockOf(v);
                int3 corner = v - ((v % 2) + 2) % 2;
                bool ok = true;
                for (int i = 0; i < 8 && ok; i++)
                {
                    ushort b = BlockOf(corner + new int3(i & 1, (i >> 1) & 1, i >> 2));
                    ok = b == kind || !BlockIds.IsOre(b) && !Geology.IsHostRock(b) || BlockIds.IsOre(b) && b > kind;
                }
                if (ok) whole++;
            }

            var mean = Enumerable.Range(0, 6).Select(k => counts[k] > 0 ? depths[k] / (float)counts[k] : float.NaN).ToArray();
            UnityEngine.Debug.Log($"[ore seed {seed}] {ore} ore in {rock} rock ({100f * ore / rock:F2}%): coal {counts[0]} (mean depth under the ground {mean[0]:F0}), copper {counts[1]} ({mean[1]:F0}), iron {counts[2]} ({mean[2]:F0}), gold {counts[3]} ({mean[3]:F0}), tin {counts[4]} ({mean[4]:F0}), silver {counts[5]} ({mean[5]:F0})");

            Assert.AreEqual(0, notInRock, "ore only ever replaces rock");
            for (int k = 0; k < 6; k++) Assert.Greater(counts[k], 0, $"ore kind {k} appears (tin and silver too)");
            Assert.That(ore / (float)rock, Is.InRange(0.005f, 0.08f), "ore is a small share of the rock");
            Assert.Less(mean[0], mean[1], "coal lies higher than copper");
            Assert.Less(mean[1], mean[2], "copper higher than iron");
            Assert.Less(mean[2], mean[3], "iron higher than gold");
            Assert.Less(counts[3], math.min(counts[0], math.min(counts[1], counts[2])), "gold is the rarest");
            Assert.AreEqual(ore, whole, "ore comes in whole 2x2x2 blocks");
        }

        [Test]
        public void OreAt_AgreesWithGeneration()
        {
            const ulong seed = 7;
            using var terrain = new TestTerrain(seed, 512);
            TerrainContext ctx = terrain.Context;
            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(seed);
            int checkedRock = 0, checkedOre = 0;
            var random = new Random(3);
            Visit(seed, new int2(14, 14), 2, -6, 1, (v, block, column) =>
            {
                if (random.NextFloat() > 0.01f) return;
                ushort plain = TerrainGenerator.BlockAt(v.y, column, config.MinY);
                if (!Geology.IsHostRock(plain)) return;
                ushort ore = Geology.OreAt(v, ctx);
                Assert.AreEqual(ore != 0 ? ore : plain, block, $"at {v}");
                checkedRock++;
                if (ore != 0) checkedOre++;
            });
            UnityEngine.Debug.Log($"[ore lookup] {checkedRock} rock voxels checked, {checkedOre} of them ore");
            Assert.Greater(checkedOre, 0);
        }

        /// <summary>The ore rating promises more ore where it is high: the richest regions hold
        /// clearly more veins than the poorest.</summary>
        [Test]
        public void RichRegions_HoldMoreOre()
        {
            using var terrain = new TestTerrain(99, 1024);
            TerrainContext ctx = terrain.Context;
            var size = new int3(32, 96, 32);
            var ore = new NativeArray<ushort>(size.x * size.y * size.z, Allocator.Temp);
            var found = new List<(float lode, int count)>();
            for (int rz = 0; rz < 8; rz++)
            for (int rx = 0; rx < 8; rx++)
            {
                var region = new int2(rx, rz);
                int2 centre = Regions.Centre(region);
                for (int i = 0; i < ore.Length; i++) ore[i] = 0;
                Geology.Stamp(ore, new int3(centre.x - 16, -60, centre.y - 16), size, ctx);
                int count = 0;
                for (int i = 0; i < ore.Length; i++) if (ore[i] != 0) count++;
                found.Add((Geology.Lode(region, ctx), count));
            }
            ore.Dispose();
            var sorted = found.OrderBy(f => f.lode).ToList();
            float poor = (float)sorted.Take(16).Average(f => f.count);
            float rich = (float)sorted.Skip(48).Average(f => f.count);
            UnityEngine.Debug.Log($"[ore richness] poorest regions {poor:F0} ore voxels, richest {rich:F0}");
            Assert.Greater(rich, poor * 2f);
        }

        /// <summary>The ore rating measures the veins within reach: a region rated 0 has none in its
        /// sample, and better rated regions hold more ore in a standard cut.</summary>
        [Test, Category("Slow")] // rates the ore of every region: a minute and a half
        public void TheOreRating_MeasuresTheVeins()
        {
            using var terrain = new TestTerrain(99, 1024);
            TerrainContext ctx = terrain.Context;
            var size = new int3(32, 96, 32);
            var ore = new NativeArray<ushort>(size.x * size.y * size.z, Allocator.Temp);
            var byRating = new List<(int rating, int count)>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int rz = 0; rz < 8; rz++)
            for (int rx = 0; rx < 8; rx++)
            {
                var region = new int2(rx, rz);
                RegionRatings r = Regions.Rate(region, ctx, 99);
                int sampled = r.Coal + r.Copper + r.Iron + r.Gold;
                if (r.Ores == 0) Assert.AreEqual(0, sampled, $"{region}: rated 0, nothing in the sample");
                else Assert.Greater(sampled, 0);
                int2 centre = Regions.Centre(region);
                for (int i = 0; i < ore.Length; i++) ore[i] = 0;
                Geology.Stamp(ore, new int3(centre.x - 16, (int)ctx.Map.HeightAt(new float2(centre)) - 60, centre.y - 16), size, ctx);
                int count = 0;
                for (int i = 0; i < ore.Length; i++) if (ore[i] != 0) count++;
                byRating.Add((r.Ores, count));
            }
            double ms = watch.Elapsed.TotalMilliseconds;
            ore.Dispose();
            var poor = byRating.Where(b => b.rating <= 2).Select(b => b.count).DefaultIfEmpty(0).Average();
            var rich = byRating.Where(b => b.rating >= 4).Select(b => b.count).DefaultIfEmpty(0).Average();
            UnityEngine.Debug.Log($"[ore rating] ratings {string.Join(",", byRating.Select(b => b.rating))}; rated <=2: {poor:F0} ore voxels, >=4: {rich:F0}; 64 regions rated in {ms:0} ms");
            Assert.Greater(rich, poor, "a better rating, more ore in a standard cut");
        }

        /// <summary>Every cave chamber has mushrooms on its floor, under the ground.</summary>
        [TestCase(1UL)]
        [TestCase(77UL)]
        public void EveryCave_HasMushrooms_OnItsFloor(ulong seed)
        {
            const int cells = 6;
            int n = cells * TerrainGenerator.FeatureCellSize;
            using var terrain = new TestTerrain(seed, n);
            TerrainContext ctx = terrain.WithSites(int2.zero, new int2(n));
            using NativeArray<TerrainColumn> columns = TerrainPreview.ComputeColumns(terrain.Context, int2.zero, new int2(n), 1, Allocator.TempJob);
            int caves = 0, withMushrooms = 0;
            for (int cz = 0; cz < cells; cz++)
            for (int cx = 0; cx < cells; cx++)
            {
                if (!ctx.Sites.TryGet(new int2(cx, cz), ctx, out FeatureSite site)) continue;
                if (site.Kind != FeatureKind.Cavern && site.Kind != FeatureKind.CaveMouth) continue;
                var centre = (int2)math.floor(site.ChamberCentre);
                if (math.any(centre < 16) || math.any(centre >= n - 16)) continue;
                caves++;
                int found = 0;
                int r = (int)site.ChamberRadius;
                for (int z = centre.y - r; z <= centre.y + r; z++)
                for (int x = centre.x - r; x <= centre.x + r; x++)
                    if (TerrainGenerator.TryMushroom(x, z, columns[x + z * n], terrain.Context.SeedOffset, out int3 at))
                    {
                        found++;
                        TerrainColumn c = columns[x + z * n];
                        Assert.AreEqual(c.CaveFloor + 1, at.y, "on the cave floor");
                        Assert.Less(at.y, c.Surface, "under the ground");
                    }
                if (found > 0) withMushrooms++;
            }
            Assert.Greater(caves, 0, "the test area holds caves");
            Assert.AreEqual(caves, withMushrooms, "every chamber has mushrooms");
        }

        /// <summary>
        /// Cave mouths and caverns have passages branching off their chamber; walking the cave
        /// floor from the chamber reaches the ends of the passages, there is room for a villager
        /// all along and rock stays above. Writes a map of the networks for a look.
        /// </summary>
        [TestCase(1UL)]
        [TestCase(12345UL)]
        public void CaveNetworks_Branch_AndCanBeWalkedEnd_ToEnd(ulong seed)
        {
            const int cells = 6;
            int n = cells * TerrainGenerator.FeatureCellSize;
            using var terrain = new TestTerrain(seed, n);
            TerrainContext ctx = terrain.WithSites(int2.zero, new int2(n));
            var sites = new List<FeatureSite>();
            for (int cz = 0; cz < cells; cz++)
            for (int cx = 0; cx < cells; cx++)
                if (ctx.Sites.TryGet(new int2(cx, cz), ctx, out FeatureSite s) && s.Kind != FeatureKind.Valley)
                    sites.Add(s);
            using NativeArray<TerrainColumn> columns = TerrainPreview.ComputeColumns(terrain.Context, int2.zero, new int2(n), 1, Allocator.TempJob);
            TerrainColumn At(int2 p) => columns[p.x + p.y * n];
            bool Inside(int2 p) => math.all(p >= 0) && math.all(p < n);
            int clearance = CharacterScale.BodyCells;

            int mouths = sites.Count(s => s.Kind == FeatureKind.CaveMouth), caverns = sites.Count(s => s.Kind == FeatureKind.Cavern);
            int branched = 0, ends = 0, reached = 0, roofless = 0, cramped = 0, cells3 = 0, deep = 0;
            foreach (FeatureSite site in sites)
            {
                if (site.Passages.Length > 0) branched++;
                var start = (int2)math.floor(site.ChamberCentre);
                if (!Inside(start)) continue;
                TerrainColumn hub = At(start);
                if (!hub.HasCave || hub.CaveFloor != site.LowerLevel) continue;
                if (site.Kind == FeatureKind.Cavern && hub.Surface - hub.CaveFloor >= 20 && hub.CaveHeight >= 6) deep++;

                // Walk the floor: neighbouring columns with this cave floor and room to stand.
                var seen = new HashSet<int2> { start };
                var queue = new Queue<int2>();
                queue.Enqueue(start);
                while (queue.Count > 0 && seen.Count < 60000)
                {
                    int2 p = queue.Dequeue();
                    TerrainColumn c = At(p);
                    cells3++;
                    if (c.Surface - (c.CaveFloor + c.CaveHeight) < TerrainGenerator.MinCaveRoof) roofless++;
                    foreach (int2 d in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
                    {
                        int2 q = p + d;
                        if (!Inside(q) || seen.Contains(q)) continue;
                        TerrainColumn o = At(q);
                        if (!o.HasCave || o.CaveFloor != site.LowerLevel || o.CaveHeight < clearance) continue;
                        seen.Add(q);
                        queue.Enqueue(q);
                    }
                }
                for (int i = 0; i < site.Passages.Length; i++)
                {
                    var end = (int2)math.floor(site.Passages[i].B);
                    if (!Inside(end)) continue;
                    TerrainColumn e = At(end);
                    if (!e.HasCave || e.CaveFloor != site.LowerLevel) continue; // runs out of the rock there
                    if (e.CaveHeight < clearance) { cramped++; continue; }
                    ends++;
                    if (seen.Contains(end)) reached++;
                }
            }

            WriteMap(seed, columns, n, sites);
            ctx.Sites.Dispose();
            UnityEngine.Debug.Log($"[caves seed {seed}] {mouths} cave mouths, {caverns} caverns ({deep} deep halls checked), {branched} with passages; passage ends reached {reached}/{ends} ({cramped} too low); {cells3} cave columns walked, {roofless} without a roof");
            Assert.Greater(mouths + caverns, 2, "caves are not rare");
            Assert.Greater(caverns, 0);
            Assert.AreEqual(sites.Count, branched, "every cave has passages");
            Assert.Greater(ends, 0);
            Assert.Greater(reached / (float)ends, 0.85f, "the ends of the passages can be walked to from the chamber");
            Assert.AreEqual(0, roofless, "rock stays above every cave");
        }

        /// <summary>Top view of the networks, as a PPM picture: caves green (lighter where taller),
        /// water blue, ground grey by height, sites marked red.</summary>
        static void WriteMap(ulong seed, NativeArray<TerrainColumn> columns, int n, List<FeatureSite> sites)
        {
            string dir = System.Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) return;
            var pixels = new byte[n * n * 3];
            void Put(int2 p, int r, int g, int b)
            {
                if (math.any(p < 0) || math.any(p >= n)) return;
                int i = (p.x + (n - 1 - p.y) * n) * 3; // north up
                pixels[i] = (byte)r; pixels[i + 1] = (byte)g; pixels[i + 2] = (byte)b;
            }
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                TerrainColumn c = columns[x + z * n];
                int grey = math.clamp(90 + c.Surface * 2, 30, 230);
                if (c.HasWater) Put(new int2(x, z), 70, 120, 180);
                else if (c.HasCave) Put(new int2(x, z), math.min(255, 40 + c.CaveHeight * 8), math.min(255, 120 + c.CaveHeight * 10), 60);
                else Put(new int2(x, z), grey, grey, grey);
            }
            foreach (FeatureSite s in sites)
            {
                var a = (int2)math.floor(s.Anchor);
                for (int d = -2; d <= 2; d++)
                {
                    Put(a + new int2(d, 0), 230, 60, 40);
                    Put(a + new int2(0, d), 230, 60, 40);
                }
            }
            System.IO.Directory.CreateDirectory(dir);
            using var file = System.IO.File.Create(System.IO.Path.Combine(dir, $"caves-map-{seed}.ppm"));
            byte[] header = System.Text.Encoding.ASCII.GetBytes($"P6\n{n} {n}\n255\n");
            file.Write(header, 0, header.Length);
            file.Write(pixels, 0, pixels.Length);
        }
    }
}
