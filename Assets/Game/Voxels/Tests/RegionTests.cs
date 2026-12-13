using System.Collections.Generic;
using NUnit.Framework;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>The 0–5 game and ore ratings shown while choosing where to plant the banner.</summary>
    public class RegionTests
    {
        const ulong Seed = 12345;
        const int WorldSize = 512;

        [Test, Timeout(600000), Category("Slow")] // every region of the world, twice: about two minutes
        public void Ratings_AreInRange_Deterministic_AndVaryAcrossTheWorld()
        {
            using var terrain = new TestTerrain(Seed, WorldSize);
            var fauna = new HashSet<int>();
            var ores = new HashSet<int>();
            int regions = WorldSize / Regions.Size;
            for (int z = 0; z < regions; z++)
            for (int x = 0; x < regions; x++)
            {
                var region = new int2(x, z);
                RegionRatings r = Regions.Rate(region, terrain.Context, Seed);
                Assert.That(r.Fauna, Is.InRange(0, Regions.MaxRating), $"fauna in {region}");
                Assert.That(r.Ores, Is.InRange(0, Regions.MaxRating), $"ores in {region}");
                Assert.That(r.Land, Is.InRange(0f, 1f));
                RegionRatings again = Regions.Rate(region, terrain.Context, Seed);
                Assert.AreEqual(r.Fauna, again.Fauna, "the same world gives the same ratings");
                Assert.AreEqual(r.Ores, again.Ores);
                if (r.Land == 0f)
                {
                    Assert.AreEqual(0, r.Fauna, $"open sea {region}: no game");
                    Assert.AreEqual(0, r.Ores, $"open sea {region}: no ore");
                }
                fauna.Add(r.Fauna);
                ores.Add(r.Ores);
            }
            UnityEngine.Debug.Log($"[RegionTests] fauna ratings seen: {string.Join(",", fauna)}; ores: {string.Join(",", ores)}");
            Assert.GreaterOrEqual(fauna.Count, 3, "regions differ in game");
            Assert.GreaterOrEqual(ores.Count, 3, "regions differ in ore");
        }

        [Test]
        public void Regions_CoverTheWorldInSquares()
        {
            Assert.AreEqual(new int2(0, 0), Regions.Of(new int2(0, 0)));
            Assert.AreEqual(new int2(0, 0), Regions.Of(new int2(Regions.Size - 1, Regions.Size - 1)));
            Assert.AreEqual(new int2(1, 2), Regions.Of(new int2(Regions.Size, Regions.Size * 2 + 5)));
            Assert.AreEqual(new int2(-1, 0), Regions.Of(new int2(-1, 3)));
            Assert.AreEqual(new int2(Regions.Size / 2, Regions.Size * 3 / 2), Regions.Centre(new int2(0, 1)));
        }
    }
}
