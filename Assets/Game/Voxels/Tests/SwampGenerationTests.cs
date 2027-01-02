using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>H4-4, aceite 1: o pântano gerado. Pelo mapa geral em 30 sementes de cada tamanho (o
    /// coração no meio do pântano da planta, três raízes a cerca de 25 em direções diferentes, tudo em
    /// terra, a mancha de partida com raio 40); o mundo inteiro, bloco a bloco, numa semente dos tamanhos
    /// Pequeno e Médio: lama, poças, ilhotas, turfa, coração, raízes, palafita, salgueiros, plantas e a
    /// mancha corrompendo o chão até o raio 40.</summary>
    public class SwampGenerationTests
    {
        static int2 Side(WorldSize size) => new int2(WorldSizes.Side(size));

        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        [Timeout(1800000)]
        public void EveryWorld_HasItsSwamp_AHeart_ThreeRootsAboutTwentyFiveAway_AndTheBlightAtForty_InThirtySeeds(WorldSize size)
        {
            for (ulong seed = 1; seed <= 30; seed++)
            {
                using var map = WorldMap.CreateRelief(seed, Side(size), Allocator.TempJob);
                string at = $"{size} semente {seed}";
                Assert.IsTrue(WorldPlan.TryFind(map.Plan, PlaceKind.Swamp, out PlanPlace swamp), $"{at}: o pântano na planta");
                Assert.AreEqual(WorldPlanRules.Radius(PlaceKind.Swamp, size), swamp.Radius, $"{at}: o tamanho de BASE-4");
                Assert.IsTrue(SwampGen.LayMacro(map, TerrainGenerator.SeedOffset(seed), out float2 heart, out float2 r0, out float2 r1, out float2 r2), at);
                Assert.Less(math.distance(heart, swamp.Centre), 18f, $"{at}: o coração no meio (ou no chão seco mais perto)");
                float2[] roots = { r0, r1, r2 };
                for (int i = 0; i < 3; i++)
                {
                    float d = math.distance(roots[i], heart);
                    Assert.That(d, Is.InRange(SwampRules.RootDistance - SwampRules.RootJitter - 17f, SwampRules.RootDistance + SwampRules.RootJitter + 17f), $"{at}: raiz {i} a cerca de 25 ({d:0})");
                    Assert.GreaterOrEqual(map.HeightAt(roots[i]), WorldMap.SeaLevel, $"{at}: raiz {i} em terra");
                    for (int j = i + 1; j < 3; j++)
                    {
                        float2 a = math.normalize(roots[i] - heart), b = math.normalize(roots[j] - heart);
                        Assert.Less(math.dot(a, b), 0.7f, $"{at}: raízes {i} e {j} em direções diferentes");
                    }
                }
                Assert.GreaterOrEqual(map.HeightAt(heart), WorldMap.SeaLevel, $"{at}: o coração em terra");
            }
            Assert.AreEqual(40f, SwampRules.BlightStart, "a mancha começa com raio 40");
        }

        [TestCase(WorldSize.Small, 42ul)]
        [TestCase(WorldSize.Medium, 777ul)]
        public void TheWholeWorld_LaysTheMud_ThePools_TheHeart_TheRoots_TheHut_AndTheBlight(WorldSize size, ulong seed)
        {
            using var map = WorldMap.Create(seed, Side(size), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
            string at = $"{size} semente {seed}";
            Debug.Log($"[pântano] {at}: {WorldMapTimes.Last}");
            Assert.IsTrue(map.Swamp.Exists, $"{at}: o pântano");
            Check(map, TerrainContext.For(seed, map), at);
        }

        /// <summary>Num mundo de teste, o pântano pelo gancho dos testes (o que os testes de regra usam).</summary>
        [Test]
        public void ATestWorld_GetsASwamp_OnlyWhenAsked()
        {
            SwampTest.Swamp = null;
            using (var none = WorldMap.Create(11, new int2(48 * 16), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural))
                Assert.IsFalse(none.Swamp.Exists);
            try
            {
                SwampTest.Swamp = new float3(384f, 384f, 120f);
                using var map = WorldMap.Create(11, new int2(48 * 16), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                Assert.IsTrue(map.Swamp.Exists);
                Check(map, TerrainContext.For(11, map), "teste");
            }
            finally { SwampTest.Swamp = null; }
        }

        static ushort BlockOf(int3 v, in VoxelWorldConfig config, in TerrainContext ctx) => AncientForestGenerationTests.BlockOf(v, config, ctx);

        static void Check(in WorldMap map, in TerrainContext ctx, string at)
        {
            SwampSite s = map.Swamp;
            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(1);
            Assert.AreEqual(SwampRules.BlightStart, s.Blight, $"{at}: a mancha de partida");
            Assert.AreEqual(3, s.Roots.Length, $"{at}: três raízes");

            // O coração: tronco morto de 12 com o núcleo escuro na face.
            int2 mid = s.Heart + 1;
            Assert.AreEqual(BlockIds.HeartWood, BlockOf(new int3(mid.x, s.HeartBase + SwampRules.HeartHeight, mid.y), config, ctx), $"{at}: o topo do coração (12)");
            Assert.AreEqual(BlockIds.HeartCore, BlockOf(Swamp.Core(s), config, ctx), $"{at}: o núcleo");
            for (int i = 0; i < 3; i++)
            {
                float d = math.distance((float2)s.Roots[i] + 1f, s.HeartCentre);
                Assert.That(d, Is.InRange(15f, 40f), $"{at}: raiz {i} a cerca de 25 ({d:0})");
                Assert.AreEqual(BlockIds.RootWood, BlockOf(Swamp.RootFoot(s, i), config, ctx), $"{at}: o pé da raiz {i}");
            }
            // A palafita de pé, fora da mancha de partida.
            Assert.Greater(math.distance((float2)s.HutA, s.HeartCentre), SwampRules.BlightStart + 20f, $"{at}: a palafita fora da mancha");
            Assert.AreEqual(BlockIds.Planks, BlockOf(new int3(s.HutA.x, s.HutABase + SwampRules.HutFloor, s.HutA.y), config, ctx), $"{at}: o assoalho da palafita");

            // Lama, poças (cerca de um terço), ilhotas, turfa; dentro da mancha, lama corrompida.
            int mud = 0, pools = 0, islets = 0, inBlight = 0, corrupt = 0, outsideSound = 0, outside = 0, peat = 0, willows = 0, plants = 0;
            for (float z = -s.Radius; z <= s.Radius; z += 3f)
            for (float x = -s.Radius; x <= s.Radius; x += 3f)
            {
                int2 p = (int2)math.floor(s.Centre + new float2(x, z));
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                if (c.Swamp == SwampGround.None) continue;
                if (c.Swamp == SwampGround.Pool) { pools++; Assert.IsTrue(c.HasWater && c.WaterTop == c.Surface + 1, $"{at}: poça de 1 de fundo em {p}"); }
                else if (c.Swamp == SwampGround.Islet) islets++;
                else mud++;
                if (c.Swamp != SwampGround.Islet && TerrainGenerator.BlockAt(c.Surface - 1, c, config.MinY) == BlockIds.Peat) peat++;
                ushort top = TerrainGenerator.TopBlock(c);
                float d = math.distance((float2)p + 0.5f, s.HeartCentre);
                if (d < s.Blight - 1f && c.Swamp != SwampGround.Islet) { inBlight++; if (top == BlockIds.CorruptMud) corrupt++; }
                if (d > s.Blight + 1f && c.Swamp != SwampGround.Islet) { outside++; if (top == BlockIds.Mud) outsideSound++; }
                if (Swamp.PlantAt(s, c, p, ctx.SeedOffset) != BlockIds.Air) plants++;
                int2 cell = (int2)math.floor((float2)p / SwampRules.WillowGrid);
                if (Swamp.WillowOfCell(s, cell, ctx.SeedOffset, out int2 trunk, out _, out _) && math.all(trunk == p)) willows++;
            }
            int swamp = mud + pools + islets;
            Debug.Log($"[pântano] {at}: lama {mud}, poças {pools}, ilhotas {islets}, turfa {peat}, mancha {corrupt}/{inBlight}, sã {outsideSound}/{outside}, plantas {plants}");
            Assert.Greater(swamp, 100, $"{at}: chão de pântano");
            float poolShare = pools / (float)(mud + pools);
            Assert.That(poolShare, Is.InRange(0.15f, 0.55f), $"{at}: poças cobrem cerca de um terço da lama");
            Assert.Greater(islets, 0, $"{at}: ilhotas de terra firme");
            Assert.Greater(peat, (mud + pools) * 0.9f, $"{at}: turfa sob a lama");
            Assert.AreEqual(inBlight, corrupt, $"{at}: dentro do raio 40, lama corrompida");
            Assert.AreEqual(outside, outsideSound, $"{at}: fora do raio, lama sã");
            Assert.Greater(plants, 0, $"{at}: junco, flor-do-brejo, fungo ou erva-de-bruxa");

            // Um salgueiro inteiro, bloco a bloco: tronco e copa (fora da mancha).
            bool checkedWillow = false;
            for (int cz = -20; cz <= 20 && !checkedWillow; cz++)
            for (int cx = -20; cx <= 20 && !checkedWillow; cx++)
            {
                int2 cell = (int2)math.floor(s.Centre / SwampRules.WillowGrid) + new int2(cx, cz);
                if (!Swamp.WillowOfCell(s, cell, ctx.SeedOffset, out int2 trunk, out int height, out _)) continue;
                TerrainColumn c = TerrainGenerator.Column(trunk.x, trunk.y, ctx);
                if (c.Swamp == SwampGround.None || c.Swamp == SwampGround.Pool || c.Blight) continue;
                Assert.AreEqual(BlockIds.WillowWood, BlockOf(new int3(trunk.x, c.Surface + 1, trunk.y), config, ctx), $"{at}: tronco do salgueiro");
                Assert.AreEqual(BlockIds.WillowLeaves, BlockOf(new int3(trunk.x, c.Surface + height + 1, trunk.y), config, ctx), $"{at}: copa do salgueiro");
                checkedWillow = true;
            }
            Assert.IsTrue(checkedWillow, $"{at}: um salgueiro-do-brejo de pé");
        }
    }
}
