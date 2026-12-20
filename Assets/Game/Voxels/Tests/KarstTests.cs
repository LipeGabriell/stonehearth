using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>The natural relief's underground: caverns under a roof, skylights open to the sky,
    /// tunnels between them and out to hillsides, rivers' arms falling into the holes.</summary>
    public class KarstTests
    {
        static readonly ulong[] Seeds = { 777, 12345, 4242 };
        static readonly int2 Size = new int2(512);

        [Test]
        public void Highlands_HaveMoreDryBuildingPlotsAcrossSeeds()
        {
            int Plots(byte style)
            {
                int plots = 0;
                foreach (ulong seed in Seeds)
                {
                    using var map = WorldMap.Create(seed, Size, Allocator.TempJob, TerrainGenerator.CurrentVersion, style);
                    var ctx = TerrainContext.For(seed, map);
                    using var columns = TerrainPreview.ComputeColumns(ctx, int2.zero, Size, 1, Allocator.TempJob);
                    for (int z = 0; z <= Size.y - 16; z += 8)
                    for (int x = 0; x <= Size.x - 16; x += 8)
                    {
                        int level = columns[x + z * Size.x].Surface;
                        bool flat = true;
                        for (int i = 0; i < 256 && flat; i++)
                        {
                            var cell = columns[x + i % 16 + (z + i / 16) * Size.x];
                            flat = cell.Surface == level && cell.WaterTop <= level;
                        }
                        if (flat) plots++;
                    }
                }
                return plots;
            }
            int natural = Plots(TerrainStyles.Natural), wide = Plots(TerrainStyles.Highlands);
            TestContext.WriteLine($"Dry 16x16 samples: {natural} natural, {wide} highlands");
            Assert.Greater(wide, natural);
        }

        [Test]
        public void Caverns_KeepARoof_SkylightsOpen_TunnelsJoinThem_RiversFallIn()
        {
            int caverns = 0, skylights = 0, tunnels = 0, sinks = 0, cavernColumns = 0, openColumns = 0, wet = 0, mouths = 0;
            foreach (ulong seed in Seeds)
            {
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                TerrainContext ctx = TerrainContext.For(seed, map);
                caverns += map.Caverns.Length;
                tunnels += map.Tunnels.Length;
                sinks += map.Sinks.Length;
                foreach (Cavern cv in map.Caverns)
                {
                    if (cv.SkyRadius > 0f) skylights++;
                    int r = (int)math.ceil(math.cmax(cv.Radii) * 1.2f);
                    int2 origin = (int2)math.floor(cv.Centre) - r, count = new int2(2 * r + 1);
                    using NativeArray<TerrainColumn> columns = TerrainPreview.ComputeColumns(ctx, origin, count, 1, Allocator.TempJob);
                    foreach (TerrainColumn c in columns)
                    {
                        if (c.CaveKind == 1)
                        {
                            cavernColumns++;
                            Assert.GreaterOrEqual(c.Surface - (c.CaveFloor + c.CaveHeight), 3, $"seed {seed}: a cavern keeps a roof of three");
                            if (c.HasCaveWater) wet++;
                        }
                        if (c.CaveKind == 3)
                        {
                            openColumns++;
                            Assert.IsFalse(c.HasCave, "a skylight's floor is open to the sky");
                        }
                    }
                }
                foreach (CaveTunnel t in map.Tunnels)
                {
                    // A mouth: the tunnel's far end is open to the sky (cut down to its floor).
                    TerrainColumn end = TerrainGenerator.Column((int)t.B.x, (int)t.B.y, ctx);
                    if (!end.HasCave && end.Surface <= t.FloorB + 2) mouths++;
                }
                foreach (Sinkhole s in map.Sinks)
                {
                    float2 mid = math.lerp(s.From, s.To, 0.6f);
                    TerrainColumn ch = TerrainGenerator.Column((int)math.floor(mid.x), (int)math.floor(mid.y), ctx);
                    Assert.IsTrue(ch.HasWater, $"seed {seed}: the river's arm carries water to the hole");
                }
            }
            UnityEngine.Debug.Log($"[karst] {caverns} caverns ({skylights} skylit), {tunnels} tunnels ({mouths} cave mouths), {sinks} rivers falling in; "
                                  + $"{cavernColumns} cavern columns ({wet} with a lake), {openColumns} under the sky");
            Assert.Greater(caverns, 6, "caverns in the worlds");
            Assert.Greater(skylights, 1, "some roofs fell in");
            Assert.Greater(tunnels, caverns / 2, "tunnels join them");
            Assert.Greater(mouths, 0, "some open on a hillside");
            Assert.Greater(cavernColumns, 1000, "the caverns are great halls");
        }

        [Test]
        public void ACavern_HasStalactitesAndStalagmites()
        {
            using var map = WorldMap.Create(777, Size, Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
            TerrainContext ctx = TerrainContext.For(777, map);
            Assert.Greater(map.Caverns.Length, 0);
            Cavern cv = map.Caverns[0];
            for (int i = 1; i < map.Caverns.Length && cv.SkyRadius > 0f; i++) cv = map.Caverns[i];
            var config = VoxelWorldBootstrap.DefaultConfig(777);
            config.TerrainStyle = TerrainStyles.Natural;
            int3 size = config.SubchunkSize;
            int formations = 0;
            var cells = new NativeArray<VoxelCell>(size.x * size.y * size.z, Allocator.Temp);
            var water = new NativeArray<WaterCell>(cells.Length, Allocator.Temp);
            TerrainContext withSites = ctx.WithSites((int2)cv.Centre - 64, (int2)cv.Centre + 64, Allocator.TempJob);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = 0; dy <= 2; dy++)
            {
                var sub = new int3((int)math.floor(cv.Centre.x / size.x) + dx, (int)math.floor((cv.Floor + dy * size.y) / (float)size.y), (int)math.floor(cv.Centre.y / size.z) + dz);
                TerrainGenerator.Fill(cells, water, sub, config, withSites);
                foreach (VoxelCell c in cells) if (c.Block == BlockIds.Dripstone) formations++;
            }
            withSites.Sites.Dispose();
            cells.Dispose();
            water.Dispose();
            UnityEngine.Debug.Log($"[karst] {formations} blocks of dripstone around a cavern");
            Assert.Greater(formations, 8, "stalactites and stalagmites in the hall");
        }
    }
}
