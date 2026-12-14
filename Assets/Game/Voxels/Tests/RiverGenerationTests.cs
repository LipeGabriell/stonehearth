using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>Generator 16's rivers: born in the hills, running at the level of the terraces
    /// they cross, never back up, stepping down only at their drops, reaching the sea; and
    /// generator 15's terrain left exactly as it was, so old saves load as they were.</summary>
    public class RiverGenerationTests
    {
        static readonly ulong[] Seeds = { 777, 12345, 4242 };
        static readonly int2 Size = new int2(512); // a medium world

        [Test]
        public void Rivers_NeverRunUphill_AndStepDownOnlyAtTheirDrops()
        {
            foreach (ulong seed in Seeds)
            {
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob);
                int rivers = 0, drops = 0;
                for (int i = 0; i < map.Height.Length; i++)
                {
                    if (!map.IsRiver(i)) continue;
                    rivers++;
                    Assert.LessOrEqual(map.RiverOut[i], map.RiverIn[i], $"seed {seed}: a river only steps down along a segment");
                    Assert.AreEqual(map.RiverOut[i] < map.RiverIn[i], map.RiverDrop[i] <= 1f, $"seed {seed}: a drop exactly where it steps down");
                    Assert.GreaterOrEqual(map.RiverOut[i], -1, $"seed {seed}: never below the shore");
                    if (map.RiverOut[i] < map.RiverIn[i]) drops++;
                    int r = map.Downstream[i];
                    if (map.IsRiver(r))
                        Assert.LessOrEqual(map.RiverIn[r], map.RiverOut[i], $"seed {seed}: it goes on no higher than it arrived");
                }
                Debug.Log($"[Rivers] seed {seed}: {rivers} river cells, {drops} waterfalls");
                Assert.Greater(rivers, 80, $"seed {seed}: rivers and their streams, not one lonely river");
                Assert.Greater(drops, 2, $"seed {seed}: some of them step down cliffs");
            }
        }

        [Test]
        public void Rivers_AreBornUpInTheHills()
        {
            int high = 0, sources = 0;
            foreach (ulong seed in Seeds)
            {
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob);
                var fed = new bool[map.Height.Length];
                for (int i = 0; i < map.Height.Length; i++)
                    if (map.IsRiver(i)) fed[map.Downstream[i]] = true;
                for (int i = 0; i < map.Height.Length; i++)
                {
                    if (!map.IsRiver(i) || fed[i]) continue;
                    sources++;
                    if (map.RiverIn[i] >= 2) high++; // terrace level 25 and up
                }
            }
            Debug.Log($"[Rivers] {sources} sources, {high} of them at level 25 or higher");
            Assert.GreaterOrEqual(high, 6, "streams start up in the hills, not only in the lowlands");
        }

        /// <summary>Generator 20: no river rises out of a flat (it looked like a river splitting):
        /// every source is up in the hills, as high as the lower of MountainBase and the land's
        /// 70th height percentile.</summary>
        [Test]
        public void Rivers_AreNeverBornOnTheFlats()
        {
            foreach (ulong seed in Seeds)
            {
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob);
                var land = new System.Collections.Generic.List<float>();
                for (int i = 0; i < map.Height.Length; i++)
                    if (map.Height[i] >= WorldMap.SeaLevel) land.Add(map.Height[i]);
                land.Sort();
                float hills = math.min(TerrainGenerator.MountainBase, land[(int)(land.Count * 0.7f)]);
                var fed = new bool[map.Height.Length];
                for (int i = 0; i < map.Height.Length; i++)
                    if (map.IsRiver(i)) fed[map.Downstream[i]] = true;
                int sources = 0;
                for (int i = 0; i < map.Height.Length; i++)
                {
                    if (!map.IsRiver(i) || fed[i]) continue;
                    sources++;
                    Assert.GreaterOrEqual(map.Height[i], hills, $"seed {seed}: a river born on the flats at cell {map.CellOfIndex(i)}");
                }
                Assert.Greater(sources, 0, $"seed {seed}: there are still rivers");
            }
        }

        [Test]
        public void RiverWater_RunsAlongTheChannel_AtTheLevelOfItsSegment()
        {
            foreach (ulong seed in Seeds)
            {
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob);
                TerrainContext ctx = TerrainContext.For(seed, map);
                int checkedPoints = 0;
                for (int i = 0; i < map.Height.Length && checkedPoints < 400; i += 3)
                {
                    if (!map.IsRiver(i)) continue;
                    TerrainGenerator.RiverSegment(map, i, ctx.SeedOffset, out float2 a, out float2 b);
                    int highest = TerrainGenerator.LevelHeight(map.RiverIn[i], map) - TerrainGenerator.RiverWaterDepth;
                    int lowest = TerrainGenerator.LevelHeight(map.RiverOut[i], map) - TerrainGenerator.RiverWaterDepth;
                    foreach (float t in new[] { 0.2f, 0.5f, 0.8f })
                    {
                        var p = (int2)math.floor(math.lerp(a, b, t));
                        if (math.any(p < 0) || math.any(p >= Size)) continue;
                        TerrainColumn column = TerrainGenerator.Column(p.x, p.y, ctx);
                        if (column.Surface < WorldMap.SeaLevel) continue; // reached the sea
                        if (column.Boulder) continue;                     // a rock in the river
                        Assert.IsTrue(column.HasWater, $"seed {seed}: water along the river at {p}");
                        Assert.LessOrEqual(column.WaterTop, highest, $"seed {seed}: no higher than where the segment enters, at {p}");
                        Assert.GreaterOrEqual(column.WaterTop, math.min(lowest, highest), $"seed {seed}: no lower than where it leaves, at {p}");
                        checkedPoints++;
                    }
                }
                Assert.Greater(checkedPoints, 100);
            }
        }

        [Test]
        public void Rivers_ReachTheSea_WithWaterAllTheWay()
        {
            foreach (ulong seed in Seeds)
            {
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob);
                TerrainContext ctx = TerrainContext.For(seed, map);
                int mouths = 0;
                for (int i = 0; i < map.Height.Length; i++)
                {
                    if (!map.IsRiver(i) || !map.IsSea(map.Downstream[i])) continue;
                    TerrainGenerator.RiverSegment(map, i, ctx.SeedOffset, out float2 a, out float2 b);
                    var end = (int2)math.floor(math.lerp(a, b, 0.97f));
                    if (math.any(end < 0) || math.any(end >= Size)) continue;
                    mouths++;
                    Assert.IsTrue(TerrainGenerator.Column(end.x, end.y, ctx).HasWater, $"seed {seed}: the river mouth at {end} reaches the water");
                }
                Assert.Greater(mouths, 0, $"seed {seed}: rivers end in the sea");
            }
        }

        /// <summary>Lakes: most worlds have some. Their water stands a voxel below the ground of
        /// their level and never spills: beside every water column the ground is as high as the
        /// water, or it is water at the same height. Reeds and lily pads grow in them.</summary>
        [Test]
        public void Lakes_StandStillOnTheirLevel_AndNeverSpill([Values(0, 1)] int style)
        {
            int lakes = 0, worlds = 0, water = 0, deep = 0, plants = 0, riverLakes = 0;
            foreach (ulong seed in Seeds)
            {
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob, TerrainGenerator.CurrentVersion, (byte)style);
                if (map.Lakes.Length > 0) worlds++;
                TerrainContext ctx = TerrainContext.For(seed, map);
                foreach (Lake lake in map.Lakes)
                {
                    lakes++;
                    int r = (int)math.ceil(TerrainGenerator.LakeWater(lake.Radius)) + 2;
                    int2 origin = (int2)math.floor(lake.Centre) - r, count = new int2(2 * r + 1);
                    using NativeArray<TerrainColumn> columns = TerrainPreview.ComputeColumns(ctx, origin, count, 1, Allocator.TempJob);
                    int here = 0;
                    for (int z = 0; z < count.y; z++)
                    for (int x = 0; x < count.x; x++)
                    {
                        TerrainColumn c = columns[x + z * count.x];
                        if (!c.HasWater) continue;
                        // The lake's own water (a river coming in from above may fall into it).
                        if (TerrainGenerator.LakeEdge(new float2(origin + new int2(x, z)) + 0.5f, lake, ctx.SeedOffset) >= 0f) continue;
                        if (c.WaterTop > lake.Level - TerrainGenerator.RiverWaterDepth) continue; // a river falling into it from a level above
                        here++;
                        Assert.AreEqual(lake.Level - TerrainGenerator.RiverWaterDepth, c.WaterTop, $"seed {seed}: lake water at {origin + new int2(x, z)} a voxel below its level");
                        if (c.WaterTop - c.Surface >= 2) deep++;
                        if (GroundCover.TryPlant(origin + new int2(x, z), ctx, out _)) plants++;
                        foreach (int2 d in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
                        {
                            int2 n = new int2(x, z) + d;
                            if (math.any(n < 0) || math.any(n >= count)) continue;
                            TerrainColumn o = columns[n.x + n.y * count.x];
                            Assert.IsTrue(o.Surface >= c.WaterTop || o.HasWater && o.WaterTop == c.WaterTop,
                                $"seed {seed}: lake water at {origin + new int2(x, z)} (top {c.WaterTop}) spills to {origin + n} (ground {o.Surface})");
                        }
                    }
                    Assert.Greater(here, 20, $"seed {seed}: the lake at {lake.Centre} holds water");
                    water += here;
                    int2 cell = WorldMap.CellOf(lake.Centre);
                    bool onRiver = false;
                    for (int dz = -2; dz <= 2; dz++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int2 n = cell + new int2(dx, dz);
                        if (map.InBounds(n) && map.IsRiver(map.Index(n))) onRiver = true;
                    }
                    if (onRiver) riverLakes++;
                }
            }
            // Why the squares that tried for a lake got none (for tuning).
            var why = new int[7];
            foreach (ulong seed in Seeds)
            {
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob);
                TerrainContext ctx = TerrainContext.For(seed, map);
                for (int z = 0; z < Size.y / TerrainGenerator.LakeGrid; z++)
                for (int x = 0; x < Size.x / TerrainGenerator.LakeGrid; x++)
                for (int k = 0; k < 4; k++)
                {
                    float2 c = (new float2(x, z) + 0.25f + 0.5f * new float2(k & 1, k >> 1)) * TerrainGenerator.LakeGrid;
                    why[TerrainGenerator.LakeFit(c, 11f, ctx, out _)]++;
                }
            }
            UnityEngine.Debug.Log($"[lakes] fit {why[0]}, edge {why[1]}, shore {why[2]}, river {why[3]}, spill {why[4]}, hill {why[5]}, uneven {why[6]}");
            UnityEngine.Debug.Log($"[lakes] relief {style}: {riverLakes} of them on rivers; {lakes} lakes in {Seeds.Length} worlds, {water} columns of water ({deep} deeper), {plants} reeds and lily pads");
            Assert.GreaterOrEqual(worlds, Seeds.Length - 1, "most worlds have lakes");
            Assert.Greater(riverLakes, 0, "rivers open into lakes");
            Assert.Greater(deep, water / 4, "deeper in the middle");
            Assert.Greater(plants, 0, "reeds and lily pads grow in the lakes");
        }

        /// <summary>Mountains stand out. Up a mountain the levels come in half steps,
        /// so the highest ground climbs through many ledges; the peaks are snowy, their slopes rock.</summary>
        [Test]
        public void Mountains_RiseInHalfSteps_ToSnowyPeaks()
        {
            int2 size = Size;
            int highest = int.MinValue, snowy = 0, halfLevels = 0, rocky = 0;
            var levels = new System.Collections.Generic.HashSet<int>();
            foreach (ulong seed in Seeds)
            {
                using var map = WorldMap.Create(seed, size, Allocator.TempJob);
                TerrainContext ctx = TerrainContext.For(seed, map);
                using NativeArray<TerrainColumn> columns = TerrainPreview.ComputeColumns(ctx, int2.zero, size, 2, Allocator.TempJob);
                foreach (TerrainColumn c in columns)
                {
                    highest = math.max(highest, c.Surface);
                    if (c.SnowCap) snowy++;
                    if (c.Rocky) rocky++;
                    if (c.Surface > TerrainGenerator.MountainBase && !TerrainGenerator.IsTerraceLevel(c.Surface)
                        && TerrainGenerator.IsLevel(c.Surface, true)) halfLevels++;
                    if (c.Surface > TerrainGenerator.MountainBase && c.WaterTop <= c.Surface) levels.Add(c.Surface);
                }
            }
            Debug.Log($"[Mountains] highest ground {highest}, {levels.Count} levels above {TerrainGenerator.MountainBase}, {halfLevels} columns on half steps, {rocky} rocky, {snowy} snowy");
            Assert.Greater(highest, TerrainGenerator.SnowCapFrom, "peaks rise above the snow line");
            Assert.Greater(levels.Count, 6, "a mountain climbs through many levels");
            Assert.Greater(halfLevels, 500, "the half steps are there");
            Assert.Greater(snowy, 50, "snow on the peaks");
            Assert.Greater(rocky, snowy, "rock below the snow");
        }

        /// <summary>Rivers that follow the terraces look around further (three map cells, for banks,
        /// valley floor and river mouths): the whole terrain of a medium world must still generate
        /// about as fast as before.</summary>
        [Test, Category("Stress"), Category("Slow")]
        public void GeneratingAWorld_WithRiversFollowingTheTerraces_CostsAboutTheSame()
        {
            const ulong seed = 777;
            double Time(int version, out double mapMs)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob, version);
                mapMs = watch.Elapsed.TotalMilliseconds;
                TerrainContext ctx = TerrainContext.For(seed, map);
                watch.Restart();
                using NativeArray<TerrainColumn> columns = TerrainPreview.ComputeColumns(ctx, int2.zero, Size, 1, Allocator.TempJob);
                return watch.Elapsed.TotalMilliseconds;
            }
            Time(15, out _);
            Time(TerrainGenerator.CurrentVersion, out _); // warm up (Burst, caches)
            double old = Time(15, out double oldMap);
            double now = Time(TerrainGenerator.CurrentVersion, out double nowMap);
            Debug.Log($"[Rivers] medium world terrain: version 15 {old:F0} ms (map {oldMap:F0} ms), version {TerrainGenerator.CurrentVersion} {now:F0} ms (map {nowMap:F0} ms)");
            Assert.Less(now, old * 1.5 + 50, "the terrain costs about what it did");
            Assert.Less(nowMap, oldMap * 2 + 100, "and so does the world map");
        }
    }
}
