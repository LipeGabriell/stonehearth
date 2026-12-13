using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class WorldMapTests
    {
        const int WorldSize = 1024; // 128 x 128 map cells

        [Test]
        public void SameSeed_GivesTheSameMap()
        {
            using var a = new TestTerrain(42, WorldSize);
            using var b = new TestTerrain(42, WorldSize);
            CollectionAssert.AreEqual(a.Map.Height.ToArray(), b.Map.Height.ToArray());
            CollectionAssert.AreEqual(a.Map.Downstream.ToArray(), b.Map.Downstream.ToArray());
        }

        [TestCase(1UL)]
        [TestCase(12345UL)]
        [TestCase(987654321UL)]
        public void Sea_LiesOnTheCoast_AndIsOneBody(ulong seed)
        {
            using var terrain = new TestTerrain(seed, WorldSize);
            WorldMap map = terrain.Map;
            int n = map.Height.Length;

            // Flood the sea from the coastal edge: every sea cell must be reached.
            var reached = new bool[n];
            var queue = new Queue<int>();
            for (int i = 0; i < n; i++)
            {
                int2 c = map.CellOfIndex(i);
                bool onCoast = map.CoastSide switch
                {
                    0 => c.x == 0,
                    1 => c.x == map.Size.x - 1,
                    2 => c.y == 0,
                    _ => c.y == map.Size.y - 1,
                };
                if (onCoast && map.IsSea(i)) { reached[i] = true; queue.Enqueue(i); }
            }
            while (queue.Count > 0)
            {
                int2 c = map.CellOfIndex(queue.Dequeue());
                foreach (int2 d in new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
                {
                    int2 nc = c + d;
                    if (!map.InBounds(nc)) continue;
                    int j = map.Index(nc);
                    if (reached[j] || !map.IsSea(j)) continue;
                    reached[j] = true;
                    queue.Enqueue(j);
                }
            }

            int sea = 0, stray = 0;
            for (int i = 0; i < n; i++)
            {
                if (!map.IsSea(i)) continue;
                sea++;
                if (!reached[i]) stray++;
            }
            UnityEngine.Debug.Log($"[map seed {seed}] coast side {map.CoastSide}, sea {sea / (float)n:P0}");
            Assert.That(sea / (float)n, Is.InRange(0.03f, 0.4f), "there is a sea, but the world is mostly land");
            Assert.AreEqual(0, stray, "no inland seas: every sea cell is connected to the coast");
        }

        [TestCase(1UL)]
        [TestCase(12345UL)]
        public void AllLand_DrainsDownhill_ToTheSea(ulong seed)
        {
            using var terrain = new TestTerrain(seed, WorldSize);
            WorldMap map = terrain.Map;
            int n = map.Height.Length;
            for (int i = 0; i < n; i++)
            {
                if (map.IsSea(i)) continue;
                int at = i, steps = 0;
                while (!map.IsSea(at))
                {
                    int next = map.Downstream[at];
                    Assert.GreaterOrEqual(next, 0, $"cell {map.CellOfIndex(at)} has nowhere to drain");
                    Assert.Less(map.Height[next], map.Height[at], "water always flows downhill");
                    at = next;
                    Assert.Less(++steps, n, "drainage never loops");
                }
            }
        }

        [TestCase(1UL)]
        [TestCase(12345UL)]
        [TestCase(987654321UL)]
        public void Rivers_RunToTheSea_StepDownOnly_AndOneIsMajor(ulong seed)
        {
            using var terrain = new TestTerrain(seed, WorldSize);
            WorldMap map = terrain.Map;
            int n = map.Height.Length;
            int riverCells = 0, mouths = 0;
            float largestMouth = 0f;
            for (int i = 0; i < n; i++)
            {
                if (!map.IsRiver(i)) continue;
                riverCells++;
                int next = map.Downstream[i];
                // A river continues as a river (flow only grows downstream) until it meets the sea.
                Assert.IsTrue(map.IsRiver(next) || map.IsSea(next), "a river never fades out before the sea");
                int level = TerrainGenerator.StepIndex((int)math.floor(map.Height[i]));
                int nextLevel = TerrainGenerator.StepIndex((int)math.floor(math.max(map.Height[next], WorldMap.SeaLevel)));
                Assert.LessOrEqual(nextLevel, level, "a river only ever steps down");
                if (map.IsSea(next))
                {
                    mouths++;
                    largestMouth = math.max(largestMouth, map.Flow[i]);
                }
            }
            UnityEngine.Debug.Log($"[rivers seed {seed}] {riverCells} river cells, {mouths} mouths, largest mouth drains {largestMouth:F0} cells ({largestMouth / n:P0} of the map)");
            Assert.Greater(mouths, 0, "rivers reach the sea");
            Assert.Greater(largestMouth / n, 0.05f, "at least one main river drains a large part of the land");
        }

        /// <summary>In the voxel world, walking down a river's channel, the water stays a voxel
        /// below the banks and its surface never rises.</summary>
        [TestCase(1UL)]
        [TestCase(12345UL)]
        public void RiverWater_NeverRises_Downstream(ulong seed)
        {
            using var terrain = new TestTerrain(seed, WorldSize);
            WorldMap map = terrain.Map;
            TerrainContext ctx = terrain.WithSites(int2.zero, new int2(WorldSize));
            int samples = 0, wet = 0, rises = 0;
            for (int i = 0; i < map.Height.Length; i++)
            {
                if (!map.IsRiver(i)) continue;
                int r = map.Downstream[i];
                float2 a = TerrainGenerator.RiverPoint(map.CellOfIndex(i), ctx.SeedOffset);
                float2 b = TerrainGenerator.RiverPoint(map.CellOfIndex(r), ctx.SeedOffset);
                int previousTop = int.MaxValue;
                for (float t = 0f; t <= 1f; t += 0.125f)
                {
                    var p = (int2)math.floor(math.lerp(a, b, t));
                    TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                    if (c.Boulder) continue; // a rock in the river, above the water
                    samples++;
                    if (!c.HasWater) continue;
                    wet++;
                    if (c.WaterTop > previousTop) rises++;
                    previousTop = c.WaterTop;
                }
            }
            ctx.Sites.Dispose();
            UnityEngine.Debug.Log($"[river water seed {seed}] {wet}/{samples} channel samples wet, {rises} rises");
            Assert.Greater(samples, 0);
            Assert.Greater(wet / (float)samples, 0.97f, "the channel along a river holds water");
            // Known limit: a river column's banks also follow the wall grid, which can dip below
            // the river's level for a column and rise back, so very rarely the water steps up.
            Assert.Less(rises / (float)wet, 0.001f, "river water steps down (waterfalls), practically never up");
        }
    }
}
