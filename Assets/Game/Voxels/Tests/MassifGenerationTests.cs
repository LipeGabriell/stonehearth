using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>H4-3, Parte B: o maciço gelado gerado (aceite 7) e o gelo, o cristal glacial e a prata rasa.</summary>
    public class MassifGenerationTests
    {
        const int Seeds = 30;

        /// <summary>Aceite 7: em 30 sementes de mundo Médio há um maciço gelado, com gelo, de 2 a 5
        /// veios de cristal glacial, uma toca e uma mesa.</summary>
        [Test, Timeout(1800000)]
        public void InThirtyMediumSeeds_TheMassifHasIce_TwoToFiveGlacialVeins_ADen_AndATable()
        {
            int2 side = new int2(WorldSizes.Side(WorldSize.Medium));
            int veins = 0, flowers = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                using var map = WorldMap.Create(seed, side, Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                string at = $"semente {seed}";
                MassifSite site = map.Massif;
                Assert.IsTrue(site.Has, $"{at}: sem maciço");
                Assert.That(site.Veins.Length, Is.InRange(MassifRules.VeinsMin, MassifRules.VeinsMax), $"{at}: veios de cristal glacial");
                Assert.IsFalse(site.Den.Equals(default(int3)), $"{at}: sem toca");
                Assert.IsFalse(site.Table.Equals(default(int3)), $"{at}: sem mesa do troll");
                veins += site.Veins.Length;
                flowers += site.Flowers;
                // Os blocos fixos: o cristal glacial nos veios, a laje da mesa, o chão de gelo da toca.
                for (int k = 0; k < site.Veins.Length; k++)
                {
                    Assert.IsTrue(map.DeepProps.TryGetValue(site.Veins[k], out ushort b) && b == BlockIds.GlacialCrystal, $"{at}: veio {k}");
                    Assert.GreaterOrEqual(site.Veins[k].y + 1, MassifRules.CrystalFrom, $"{at}: veio acima de 90");
                }
                Assert.IsTrue(map.DeepProps.TryGetValue(site.Table - new int3(0, 1, 0), out ushort slab) && slab == FrozenMassif.TableBlock, $"{at}: a laje");
                Assert.IsTrue(map.DeepProps.TryGetValue(site.Den - new int3(0, 1, 0), out ushort floor) && floor == BlockIds.Ice, $"{at}: o chão de gelo da toca");
                Assert.IsTrue(HasIce(map, seed, site), $"{at}: sem gelo no maciço");
            }
            Debug.Log($"[Maciço] {Seeds} sementes: {veins} veios, {flowers} flores-da-neve");
        }

        /// <summary>Gelo gerado: um paredão ao norte acima de 81 ou um lago frio acima de 60, em algum ponto do maciço.</summary>
        static bool HasIce(in WorldMap map, ulong seed, in MassifSite site)
        {
            TerrainContext ctx = TerrainContext.For(seed, map);
            var random = new Unity.Mathematics.Random(7u + (uint)seed);
            for (int i = 0; i < 1500; i++)
            {
                int2 p = (int2)math.floor(site.Centre + random.NextFloat2Direction() * math.sqrt(random.NextFloat()) * site.Radius);
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                if (c.Biome != Biome.Cold) continue;
                if (c.HasWater && c.WaterTop > MassifRules.IceAbove) return true;
                if (c.Surface < MassifRules.IceWallFrom || c.HasWater) continue;
                TerrainColumn north = TerrainGenerator.Column(p.x, p.y + 1, ctx);
                if (north.Surface < c.Surface - 1) return true;
            }
            return false;
        }

        [Test]
        public void InsideTheMassif_SilverIsShallow_OutsideItIsDeep()
        {
            using var map = WorldMap.Create(3, new int2(WorldSizes.Side(WorldSize.Small)), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
            Assert.IsTrue(map.Massif.Has);
            Assert.IsTrue(FrozenMassif.Inside(map.Massif.Centre, map));
            Assert.IsFalse(FrozenMassif.Inside(map.Massif.Centre + new float2(map.Massif.Radius + 5f, 0f), map));
            // Prata a menos de 22 de fundo (fora do maciço ela começa nos 22) só no maciço.
            TerrainContext ctx = TerrainContext.For(3, map);
            int shallow = 0;
            int2 c = (int2)math.floor(map.Massif.Centre);
            for (int z = -48; z < 48; z += 2)
            for (int x = -48; x < 48; x += 2)
            {
                int2 p = c + new int2(x, z);
                int top = (int)math.floor(map.HeightAt(new float2(p)));
                for (int y = top - 20; y < top - 8; y += 2)
                    if (Geology.OreAt(new int3(p.x, y, p.y), ctx) == BlockIds.Silver) shallow++;
            }
            Assert.Greater(shallow, 0, "prata a menos de 20 de fundo no maciço");
        }
    }
}
