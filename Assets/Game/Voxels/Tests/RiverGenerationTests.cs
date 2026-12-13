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
                Assert.IsTrue(map.RiversFollowTerraces);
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
                    int highest = TerrainGenerator.TerraceLevel(map.RiverIn[i]) - TerrainGenerator.RiverWaterDepth;
                    int lowest = TerrainGenerator.TerraceLevel(map.RiverOut[i]) - TerrainGenerator.RiverWaterDepth;
                    foreach (float t in new[] { 0.2f, 0.5f, 0.8f })
                    {
                        var p = (int2)math.floor(math.lerp(a, b, t));
                        if (math.any(p < 0) || math.any(p >= Size)) continue;
                        TerrainColumn column = TerrainGenerator.Column(p.x, p.y, ctx);
                        if (column.Surface < WorldMap.SeaLevel) continue; // reached the sea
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

        /// <summary>The exact terrain of generator 15 for a medium world of seed 777, hashed with
        /// the code from before rivers followed the terraces: old saves keep their world.</summary>
        [Test]
        public void Version15_GeneratesExactlyTheTerrainItAlwaysDid()
        {
            Assert.IsTrue(TerrainGenerator.Supports(15));
            const ulong seed = 777;
            using var map = WorldMap.Create(seed, Size, Allocator.TempJob, 15);
            Assert.IsFalse(map.RiversFollowTerraces);
            Assert.AreEqual(WorldMap.LegacyRiverMinFlow, map.MinRiverFlow);
            TerrainContext ctx = TerrainContext.For(seed, map);
            using NativeArray<TerrainColumn> columns = TerrainPreview.ComputeColumns(ctx, int2.zero, Size, 1, Allocator.TempJob);
            ulong h = 1469598103934665603UL;
            for (int i = 0; i < columns.Length; i++)
            {
                TerrainColumn c = columns[i];
                h = (h ^ (ulong)(uint)c.Surface) * 1099511628211UL;
                h = (h ^ (ulong)(uint)c.WaterTop) * 1099511628211UL;
                h = (h ^ (ulong)(uint)c.CaveFloor) * 1099511628211UL;
                h = (h ^ (ulong)(uint)c.CaveHeight) * 1099511628211UL;
                h = (h ^ (ulong)(c.Clay ? 1 : 0) ^ ((ulong)c.Biome << 8)) * 1099511628211UL;
            }
            Assert.AreEqual(0x63057CEB2F8C0EFEUL, h, "version 15 terrain changed: worlds saved with it would no longer match their edits");
        }

        /// <summary>Rivers that follow the terraces look around further (three map cells, for banks,
        /// valley floor and river mouths): the whole terrain of a medium world must still generate
        /// about as fast as before.</summary>
        [Test, Category("Stress")]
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
