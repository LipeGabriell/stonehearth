using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>H4-5, Parte A: a floresta ancestral gerada (aceite 1). A conta pelo mapa geral em 30
    /// sementes de cada tamanho (como os testes da planta); o mundo inteiro, bloco a bloco, em duas
    /// sementes de cada tamanho: as árvores, a árvore-mãe, as sete pedras, o musgo, a flor-da-lua e
    /// o arco das raízes por onde se passa.</summary>
    public class AncientForestGenerationTests
    {
        static int2 Side(WorldSize size) => new int2(WorldSizes.Side(size));

        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        public void EveryWorld_HasItsForest_WithRoomForTwentyFiveToFiftyTrees_InThirtySeeds(WorldSize size)
        {
            for (ulong seed = 1; seed <= 30; seed++)
            {
                using var map = WorldMap.CreateRelief(seed, Side(size), Allocator.TempJob);
                Assert.IsTrue(WorldPlan.TryFind(map.Plan, PlaceKind.AncientForest, out PlanPlace forest), $"{size} semente {seed}: a floresta na planta");
                Assert.AreEqual(WorldPlanRules.Radius(PlaceKind.AncientForest, size), forest.Radius, "o raio da planta");
                int trees = AncientGrove.LayMacro(map, TerrainGenerator.SeedOffset(seed)) - 1;
                Assert.That(trees, Is.InRange(AncientGroveRules.TreesMin, AncientGroveRules.TreesMax), $"{size} semente {seed}: árvores pelo mapa geral");
            }
        }

        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        public void TheWholeWorld_GrowsTheTrees_TheMother_TheCircle_MossAndMoonflowers(WorldSize size)
        {
            foreach (ulong seed in new ulong[] { 42, 777 })
            {
                using var map = WorldMap.Create(seed, Side(size), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                string at = $"{size} semente {seed}";
                Debug.Log($"[floresta] {at}: {WorldMapTimes.Last}");
                Assert.IsTrue(map.Forest.Exists, $"{at}: a floresta");
                TerrainContext ctx = TerrainContext.For(seed, map);
                Check(map, ctx, at);
            }
        }

        /// <summary>Num mundo de teste, a floresta pelo gancho dos testes (o que os testes de regra usam).</summary>
        [Test]
        public void ATestWorld_GetsAForest_OnlyWhenAsked()
        {
            AncientGroveTest.Forest = null;
            using (var none = WorldMap.Create(11, new int2(48 * 16), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural))
            {
                Assert.IsFalse(none.Forest.Exists);
                Assert.AreEqual(0, none.AncientTrees.Length);
            }
            try
            {
                AncientGroveTest.Forest = new float3(384f, 384f, 150f);
                using var map = WorldMap.Create(11, new int2(48 * 16), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                Assert.IsTrue(map.Forest.Exists);
                Assert.Greater(map.AncientTrees.Length, 5, "árvores no mundo de teste");
                Check(map, TerrainContext.For(11, map), "teste", countRange: false);
            }
            finally { AncientGroveTest.Forest = null; }
        }

        static void Check(in WorldMap map, in TerrainContext ctx, string at, bool countRange = true)
        {
            ForestSite site = map.Forest;
            int n = map.AncientTrees.Length - 1;
            if (countRange) Assert.That(n, Is.InRange(AncientGroveRules.TreesMin, AncientGroveRules.TreesMax), $"{at}: árvores ancestrais");
            AncientTree mother = map.AncientTrees[site.Mother];
            Assert.IsTrue(mother.Mother, $"{at}: a primeira é a árvore-mãe");
            Assert.AreEqual(AncientGroveRules.MotherTrunk, mother.Trunk);
            Assert.AreEqual(AncientGroveRules.MotherHeight, mother.Height);
            Assert.AreEqual(AncientGroveRules.Stones, site.Stones.Length, $"{at}: as sete pedras");
            for (int i = 0; i < map.AncientTrees.Length; i++)
            {
                AncientTree t = map.AncientTrees[i];
                Assert.LessOrEqual(math.distance(t.Centre, site.Centre), site.Radius, $"{at}: árvore {i} dentro da floresta");
                if (!t.Mother)
                {
                    Assert.That((int)t.Trunk, Is.InRange(3, 5), $"{at}: tronco");
                    Assert.That((int)t.Height, Is.InRange(28, 45), $"{at}: altura");
                }
                for (int j = i + 1; j < map.AncientTrees.Length; j++)
                {
                    AncientTree o = map.AncientTrees[j];
                    float gap = math.distance(t.Centre, o.Centre) - (t.Trunk + o.Trunk) * 0.5f;
                    Assert.GreaterOrEqual(gap, AncientGroveRules.Spacing - 0.01f, $"{at}: árvores {i} e {j} a 14 ou mais");
                }
            }

            // Bloco a bloco, a árvore-mãe e mais duas: tronco do chão ao topo, copa, e uma raiz em arco.
            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(1);
            for (int k = 0; k < 3 && k < map.AncientTrees.Length; k++)
            {
                AncientTree t = map.AncientTrees[k * (map.AncientTrees.Length / 3)];
                int3 foot = AncientGrove.Foot(t);
                Assert.AreEqual(BlockIds.AncientWood, BlockOf(foot, config, ctx), $"{at}: o pé do tronco");
                int2 mid = t.Corner + t.Trunk / 2;
                Assert.AreEqual(BlockIds.AncientWood, BlockOf(new int3(mid.x, t.Top, mid.y), config, ctx), $"{at}: o topo do tronco");
                Assert.AreEqual(BlockIds.AncientLeaves, BlockOf(new int3(mid.x, t.Top + 1, mid.y), config, ctx), $"{at}: a copa sobre o tronco");
                for (int d = 0; d < 4; d++)
                {
                    if ((t.Roots & (1 << d)) == 0) continue;
                    AncientGrove.RootFoot(t, d, out int2 lo, out _);
                    int ground = TerrainGenerator.Column(lo.x, lo.y, ctx).Surface;
                    Assert.AreEqual(BlockIds.AncientWood, BlockOf(new int3(lo.x, ground + 1, lo.y), config, ctx), $"{at}: o pé da raiz {d}");
                    // Debaixo da viga, entre o tronco e o pé: quatro de vão.
                    int2 under = d switch
                    {
                        0 => new int2(t.Corner.x + t.Trunk + 1, lo.y),
                        1 => new int2(t.Corner.x - 2, lo.y),
                        2 => new int2(lo.x, t.Corner.y + t.Trunk + 1),
                        _ => new int2(lo.x, t.Corner.y - 2),
                    };
                    int g = TerrainGenerator.Column(under.x, under.y, ctx).Surface;
                    for (int y = g + 1; y <= t.Base + AncientGroveRules.RootRise - 1; y++)
                    {
                        ushort b = BlockOf(new int3(under.x, y, under.y), config, ctx);
                        Assert.IsTrue(b == BlockIds.Air || b == BlockIds.LooseStone, $"{at}: vão debaixo da raiz {d} em {y} ({b})");
                    }
                    Assert.AreEqual(BlockIds.AncientWood, BlockOf(new int3(under.x, t.Base + AncientGroveRules.RootRise, under.y), config, ctx), $"{at}: a viga da raiz {d}");
                    break;
                }
            }
            int2 stone = site.Stones[0];
            Assert.AreEqual(BlockIds.RuneStone, BlockOf(new int3(stone.x, site.StoneBase[0] + 1, stone.y), config, ctx), $"{at}: a pedra de pé");

            // Musgo no chão e flor-da-lua nas clareiras.
            int moss = 0, ground2 = 0, flowers = 0;
            for (float z = -site.Radius * 0.8f; z <= site.Radius * 0.8f; z += 3f)
            for (float x = -site.Radius * 0.8f; x <= site.Radius * 0.8f; x += 3f)
            {
                if (x * x + z * z > site.Radius * site.Radius * 0.64f) continue;
                int2 p = (int2)math.floor(site.Centre + new float2(x, z));
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                if (c.HasWater || c.Rocky || c.Beach || c.Boulder) continue;
                ground2++;
                if (TerrainGenerator.TopBlock(c) == BlockIds.Moss) moss++;
                if (AncientGrove.MoonflowerAt(map, p, ctx.SeedOffset)) flowers++;
            }
            Debug.Log($"[floresta] {at}: {n} árvores, musgo {moss}/{ground2}, flores {flowers}");
            Assert.Greater(moss, ground2 * 0.8f, $"{at}: musgo no chão");
            Assert.Greater(flowers, 0, $"{at}: flor-da-lua nas clareiras");
        }

        /// <summary>O bloco gerado num voxel (o pedaço dele, gerado à parte).</summary>
        internal static ushort BlockOf(int3 v, in VoxelWorldConfig config, in TerrainContext ctx)
        {
            int3 size = config.SubchunkSize;
            int3 sub = VoxelMath.WorldToSubchunk(v, size);
            using var cells = new NativeArray<VoxelCell>(size.x * size.y * size.z, Allocator.Temp);
            using var water = new NativeArray<WaterCell>(cells.Length, Allocator.Temp);
            TerrainGenerator.Fill(cells, water, sub, config, ctx);
            return cells[VoxelMath.LocalIndex(VoxelMath.WorldToLocal(v, size), size)].Block;
        }
    }
}
