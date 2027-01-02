using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>H4-6, Parte B: o vulcão gerado (aceite 8).</summary>
    public class VolcanoGenerationTests
    {
        const int Seeds = 30;

        /// <summary>Aceite 8: em 30 sementes de cada tamanho há um vulcão com cratera, lago de lava, de
        /// 3 a 5 túneis, ninho e de 8 a 14 cristais ígneos, longe dos outros lugares especiais pela
        /// separação de BASE-4; o cone cobre o terreno e a cratera fica abaixo da borda.</summary>
        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        [Timeout(1800000)]
        public void InThirtySeeds_TheVolcanoHasACraterALakeTunnelsANestAndCrystals(WorldSize size)
        {
            int2 side = new int2(WorldSizes.Side(size));
            int crystals = 0, tunnels = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                using var map = WorldMap.Create(seed, side, Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                string at = $"{size}, semente {seed}";
                VolcanoSite s = map.Volcano;
                Assert.IsTrue(s.Has, $"{at}: sem vulcão");
                Assert.That(s.BaseRadius, Is.EqualTo(WorldPlanRules.Radius(PlaceKind.Volcano, size)), $"{at}: raio da base pelo tamanho");
                Assert.That(s.PeakY - s.BaseY, Is.InRange(VolcanoRules.HeightMin, VolcanoRules.HeightMax), $"{at}: altura do cone");
                Assert.That(s.CraterRadius, Is.InRange(VolcanoRules.CraterMin, VolcanoRules.CraterMax), $"{at}: cratera");
                Assert.Greater(s.LakeTop, s.CraterFloor, $"{at}: lago de lava");
                Assert.Less(s.LakeTop, s.RimLow, $"{at}: o lago abaixo do lado baixo da borda");
                Assert.That(s.Tunnels.Length, Is.InRange(VolcanoRules.TunnelsMin, VolcanoRules.TunnelsMax), $"{at}: túneis");
                Assert.IsTrue(s.Tunnels[0].ToNest, $"{at}: um túnel leva ao ninho");
                Assert.AreEqual(VolcanoRules.NestRadius, s.NestRadius, $"{at}: ninho");
                Assert.Less(s.Nest.y + s.NestHeight, s.CraterFloor, $"{at}: o ninho sob a cratera");
                Assert.That(s.Crystals.Length, Is.InRange(VolcanoRules.CrystalsMin, VolcanoRules.CrystalsMax), $"{at}: cristais ígneos");
                for (int k = 0; k < s.Crystals.Length; k++)
                    Assert.IsTrue(map.DeepProps.TryGetValue(s.Crystals[k], out ushort b) && b == BlockIds.IgneousCrystal, $"{at}: cristal {k}");
                Assert.That(s.Fumaroles.Length, Is.InRange(VolcanoRules.FumarolesMin, VolcanoRules.FumarolesMax), $"{at}: fumarolas");
                Assert.AreEqual(WorldPlanRules.DragonTerritory(size), s.Territory, $"{at}: território do dragão");
                // A separação de BASE-4 dos outros lugares especiais.
                foreach (PlanPlace q in map.Plan)
                    if (q.IsSpecial && q.Kind != PlaceKind.Volcano)
                        Assert.GreaterOrEqual(math.distance(q.Centre, s.Centre), WorldPlanRules.SpecialSeparation(size) - 0.5f, $"{at}: longe do {q.Kind}");
                // O cone na coluna: a cratera é escavada abaixo da borda; a encosta cobre o terreno.
                TerrainContext ctx = TerrainContext.For(seed, map);
                TerrainColumn middle = TerrainGenerator.Column((int)math.floor(s.Centre.x), (int)math.floor(s.Centre.y), ctx);
                Assert.AreEqual(VolcanoShape.Crater, middle.Volcano, $"{at}: o meio é cratera");
                Assert.Less(middle.Surface, s.LakeTop, $"{at}: o fundo da cratera sob o lago");
                float2 rim = s.Centre - s.Notch * (s.CraterRadius + 2f);
                Assert.GreaterOrEqual(TerrainGenerator.Column((int)math.floor(rim.x), (int)math.floor(rim.y), ctx).Surface, s.RimLow, $"{at}: a borda alta");
                crystals += s.Crystals.Length;
                tunnels += s.Tunnels.Length;
            }
            Debug.Log($"[Vulcão] {size}: {Seeds} sementes, {tunnels} túneis, {crystals} cristais ígneos");
        }

        /// <summary>O vulcão não desloca o resto do mundo: com ou sem ele, os outros lugares e o
        /// maciço saem iguais (o sorteio dele é próprio).</summary>
        [Test]
        public void TheVolcano_LeavesTheRestOfTheWorldAsItWas()
        {
            using var map = WorldMap.Create(7, new int2(WorldSizes.Side(WorldSize.Small)), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
            Assert.IsTrue(map.Volcano.Has);
            Assert.IsTrue(map.Massif.Has, "o maciço ainda gerado");
            // Uma coluna longe do vulcão não sabe dele.
            TerrainContext ctx = TerrainContext.For(7, map);
            Assert.IsTrue(WorldPlan.TryFind(map.Plan, PlaceKind.Cradle, out PlanPlace cradle));
            TerrainColumn home = TerrainGenerator.Column((int)cradle.Centre.x, (int)cradle.Centre.y, ctx);
            Assert.AreEqual(VolcanoShape.None, home.Volcano, "o berço fora do vulcão");
        }
    }
}
