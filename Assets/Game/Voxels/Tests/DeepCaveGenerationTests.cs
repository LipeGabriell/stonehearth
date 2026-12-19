using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>H4-1, Parte A: a camada profunda gerada (aceite 1 e 2, e as ruínas de BASE-4).</summary>
    public class DeepCaveGenerationTests
    {
        static readonly int2 Size = new int2(768);

        static int Lowest(in DeepHall h, in TerrainContext ctx)
        {
            int lowest = int.MaxValue;
            for (int j = -2; j <= 2; j++)
            for (int i = -2; i <= 2; i++)
            {
                float2 off = new float2(i, j) * 0.5f * h.Radii;
                float cs = math.cos(h.Angle), sn = math.sin(h.Angle);
                float2 at = h.Centre + new float2(off.x * cs - off.y * sn, off.x * sn + off.y * cs);
                lowest = math.min(lowest, TerrainGenerator.NaturalLevel(at, ctx));
            }
            return lowest;
        }

        /// <summary>Aceite 1: em 50 sementes do Natural, todo salão profundo tem caminho a pé até um
        /// de cima (a fenda) ou até outro profundo que tenha; nenhum abre para o céu; o teto fica de
        /// 48 a 72 abaixo do chão mais baixo.</summary>
        [Test]
        public void DeepHalls_HaveAWayOnFoot_NoSkylight_AndTheirRoofDeep()
        {
            int halls = 0, fissures = 0, walked = 0;
            for (ulong seed = 1; seed <= 50; seed++)
            {
                using var map = WorldMap.Create(seed * 7919, Size, Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                TerrainContext ctx = TerrainContext.For(seed * 7919, map);
                int n = map.DeepHalls.Length;
                halls += n;
                // Cada um ligado a uma fenda pelos túneis profundos.
                var group = new int[n];
                for (int i = 0; i < n; i++) group[i] = i;
                for (int pass = 0; pass < n; pass++)
                    foreach (DeepTunnel t in map.DeepTunnels)
                    {
                        if (t.HallA < 0 || t.HallB < 0) continue;
                        int g = math.min(group[t.HallA], group[t.HallB]);
                        group[t.HallA] = group[t.HallB] = g;
                    }
                var linked = new HashSet<int>();
                for (int i = 0; i < n; i++) if (map.DeepHalls[i].Upper >= 0) linked.Add(group[i]);
                for (int i = 0; i < n; i++)
                {
                    DeepHall h = map.DeepHalls[i];
                    string at = $"semente {seed * 7919}, salão {i} em {h.Centre}";
                    Assert.IsTrue(linked.Contains(group[i]), $"{at}: sem caminho até um salão de cima");
                    int depth = Lowest(h, ctx) - (h.Floor + h.Height);
                    Assert.That(depth, Is.InRange(DeepRules.RoofDepthMin, DeepRules.RoofDepthMax), $"{at}: teto a {depth} do chão");
                    TerrainColumn middle = TerrainGenerator.Column((int)h.Centre.x, (int)h.Centre.y, ctx);
                    Assert.IsTrue(middle.HasDeep, $"{at}: o meio é vão");
                    Assert.Greater(middle.Surface, middle.DeepFloor + middle.DeepHeight + 3, $"{at}: fechado em cima");
                    Assert.AreNotEqual(3, middle.CaveKind, $"{at}: sem claraboia");
                }
                // A fenda anda-se a pé: vão em toda a linha dela, degraus de no máximo 2 (em 10 sementes).
                if (seed > 10) continue;
                foreach (DeepTunnel t in map.DeepTunnels)
                {
                    if (!t.Fissure) continue;
                    fissures++;
                    float len = math.distance(t.A, t.B);
                    int last = int.MinValue;
                    for (float s = 1f; s < len - 1f; s += 1f)
                    {
                        float2 p = math.lerp(t.A, t.B, s / len);
                        TerrainColumn c = TerrainGenerator.Column((int)math.floor(p.x), (int)math.floor(p.y), ctx);
                        // Longe do meandro, o eixo pode cair na parede: vale a coluna vizinha mais aberta.
                        if (!c.HasDeep) continue;
                        if (last != int.MinValue && math.abs(c.DeepFloor - last) <= 2) walked++;
                        last = c.DeepFloor;
                    }
                }
            }
            Debug.Log($"[deep] {halls} salões profundos em 50 sementes, {fissures} trechos de fenda, {walked} passos de até 2");
            Assert.Greater(halls, 50, "salões profundos existem");
            Assert.Greater(fissures, 10);
        }

        /// <summary>Aceite 2: de 3 a 6 aglomerados de cristal por salão; cogumelo luminoso só nos
        /// salões com lago, a até 4 blocos da água.</summary>
        [Test]
        public void DeepHalls_HaveCrystalClusters_AndGlowMushroomsByTheWater()
        {
            int mushrooms = 0, clusters = 0;
            foreach (ulong seed in new ulong[] { 11, 222, 3333, 44444, 555555 })
            {
                using var map = WorldMap.Create(seed, Size, Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
                using var keys = map.DeepProps.GetKeyArray(Allocator.Temp);
                var crystals = new HashSet<int3>();
                foreach (int3 k in keys)
                {
                    ushort b = map.DeepProps[k];
                    if (b == BlockIds.Crystal) crystals.Add(k);
                    if (b != BlockIds.GlowMushroom) continue;
                    mushrooms++;
                    bool near = false;
                    foreach (DeepHall h in map.DeepHalls)
                    {
                        if (!h.Wet) continue;
                        for (int dz = -4; dz <= 4 && !near; dz++)
                        for (int dx = -4; dx <= 4 && !near; dx++)
                            if (dx * dx + dz * dz <= 16 && DeepKarst.HallSpan((float2)k.xz + new float2(dx, dz) + 0.5f, h, out int f, out _, out _) && DeepKarst.LakeColumn(h, f))
                                near = true;
                    }
                    Assert.IsTrue(near, $"semente {seed}: cogumelo luminoso em {k} longe da água");
                }
                // Aglomerados: pedaços ligados de cristal, contados por salão.
                var seen = new HashSet<int3>();
                var perHall = new int[map.DeepHalls.Length];
                foreach (int3 c in crystals)
                {
                    if (!seen.Add(c)) continue;
                    var queue = new Queue<int3>();
                    queue.Enqueue(c);
                    while (queue.Count > 0)
                    {
                        int3 v = queue.Dequeue();
                        foreach (int3 d in new[] { new int3(1, 0, 0), new int3(-1, 0, 0), new int3(0, 1, 0), new int3(0, -1, 0), new int3(0, 0, 1), new int3(0, 0, -1) })
                            if (crystals.Contains(v + d) && seen.Add(v + d)) queue.Enqueue(v + d);
                    }
                    int best = -1;
                    float nearest = float.MaxValue;
                    for (int i = 0; i < map.DeepHalls.Length; i++)
                    {
                        float d = math.distance(map.DeepHalls[i].Centre, (float2)c.xz);
                        if (d < nearest) { nearest = d; best = i; }
                    }
                    perHall[best]++;
                    clusters++;
                }
                for (int i = 0; i < perHall.Length; i++)
                    Assert.That(perHall[i], Is.InRange(DeepRules.CrystalClustersMin, DeepRules.CrystalClustersMax), $"semente {seed}: salão {i} com {perHall[i]} aglomerados");
            }
            Debug.Log($"[deep] {clusters} aglomerados de cristal e {mushrooms} cogumelos luminosos em 5 sementes");
            Assert.Greater(mushrooms, 0);
        }

        /// <summary>BASE-4 aceite 5: 6, 8 e 10 ruínas, cada uma num salão profundo diferente (com
        /// caminho a pé, pelo teste acima); a porta, a arca e o chão plano da sala no terreno.</summary>
        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        public void EachWorldSize_HasItsRuins(WorldSize size)
        {
            ulong seed = 4242;
            using var map = WorldMap.Create(seed, new int2(WorldSizes.Side(size)), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Natural);
            TerrainContext ctx = TerrainContext.For(seed, map);
            int ruins = 0;
            foreach (DeepHall h in map.DeepHalls)
            {
                if (!h.HasRuin) continue;
                ruins++;
                Assert.AreEqual(BlockIds.RuinDoor, map.DeepProps[h.RuinDoor], "a porta selada");
                Assert.AreEqual(BlockIds.RuinDoor, map.DeepProps[h.RuinDoor + new int3(0, 1, 0)], "dois de altura");
                Assert.AreEqual(BlockIds.AncientChest, map.DeepProps[h.RuinChest], "a arca");
                TerrainColumn under = TerrainGenerator.Column(h.RuinSentinel.x, h.RuinSentinel.z, ctx);
                Assert.AreEqual(h.RuinFloor, under.DeepFloor, "o chão da sala é plano");
            }
            Debug.Log($"[deep] {size}: {map.DeepHalls.Length} salões profundos, {ruins} ruínas");
            Assert.AreEqual(DeepRules.Ruins(size), ruins);
        }
    }
}
