using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// O mundo faz sentido (26/12): as vizinhanças proibidas e a água, medidas nas sementes do teste de garantias, e
    /// as pranchas para olhar. Por enquanto só conta, com a geração de hoje: a geração nova é que vai ter de zerar.
    /// </summary>
    public class WorldSenseTests
    {
        const int LongTest = 1800000;

        /// <summary>HEARTH_GUARANTEE_SEEDS muda (a contagem inteira usa as 40 das garantias).</summary>
        static int SeedCount => int.TryParse(Environment.GetEnvironmentVariable("HEARTH_GUARANTEE_SEEDS"), out int n) && n > 0 ? n : 8;

        [Test, Timeout(LongTest)]
        public void Neighbours_AndWater_AreCounted(
            [Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size,
            [Values(TerrainStyles.Highlands, TerrainStyles.Natural)] byte style)
        {
            var bad = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            int broken = 0;
            var times = new WorldMapTimes();
            double measured = 0;
            for (ulong seed = 1; seed <= (ulong)SeedCount; seed++)
            {
                using var map = WorldMap.Create(seed, new int2(WorldSizes.Side(size)), Allocator.TempJob, TerrainGenerator.CurrentVersion, style);
                WorldMapTimes t = WorldMapTimes.Last;
                times.Plan += t.Plan; times.Erosion += t.Erosion; times.Check += t.Check; times.Rivers += t.Rivers; times.Lakes += t.Lakes;
                times.Caves += t.Caves; times.Forest += t.Forest; times.Guarantees += t.Guarantees; times.Total += t.Total; times.Attempts += t.Attempts;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                WorldSense.Report report = WorldSense.Measure(map, TerrainGenerator.SeedOffset(seed));
                measured += clock.Elapsed.TotalMilliseconds;
                bool wrong = false;
                void Lacks(string what, int value)
                {
                    wrong = true;
                    if (!bad.TryGetValue(what, out List<string> list)) bad[what] = list = new List<string>();
                    list.Add($"{seed}:{value}");
                }
                for (int i = 0; i < WorldSense.Rules.Length; i++)
                    if (report.Breaks(i)) Lacks($"{WorldSense.Rules[i].Name} (blocos; mínimo {WorldSense.Rules[i].Least(size)})", report.Nearest[i]);
                for (int k = 0; k < (int)Nonsense.Count; k++)
                    if (report.Breaks((Nonsense)k)) Lacks(WorldSense.Name((Nonsense)k), report.Found[k]);
                if (wrong) broken++;
                Assert.AreEqual(WorldSense.Rules.Length, report.Nearest.Length);
            }
            var text = new StringBuilder($"[Sentido] {size}, {(style == TerrainStyles.Highlands ? "Platôs amplos" : "Natural")}: {broken} de {SeedCount} mundos com algo fora do lugar; medida {measured / SeedCount:F0} ms\n");
            float n = SeedCount;
            text.Append($"  tempos (média, ms): planta {times.Plan / n:F0}, relevo e erosão {times.Erosion / n:F0}, conferência {times.Check / n:F0}, rios {times.Rivers / n:F0}, "
                        + $"lagos {times.Lakes / n:F0}, cavernas {times.Caves / n:F0}, floresta e pântano {times.Forest / n:F0}, garantias {times.Guarantees / n:F0}, total {times.Total / n:F0}; {times.Attempts / n:F2} tentativas\n");
            foreach (KeyValuePair<string, List<string>> b in bad) text.Append($"  {b.Key} em {b.Value.Count}: {string.Join(" ", b.Value)}\n");
            Debug.Log(text.ToString());
        }

        /// <summary>Uma prancha por semente (relevo, água, temperatura, umidade e biomas), em HEARTH_CAPTURE_DIR.</summary>
        [TestCase(WorldSize.Small)]
        [TestCase(WorldSize.Medium)]
        [TestCase(WorldSize.Large)]
        public void Boards_ForTheEye(WorldSize size)
        {
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            foreach (ulong seed in new ulong[] { 3, 777, 12345 })
            {
                using var map = WorldMap.Create(seed, new int2(WorldSizes.Side(size)), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Highlands);
                var picture = new Texture2D(WorldBoard.Width, WorldBoard.Side, TextureFormat.RGBA32, false);
                picture.SetPixels32(WorldBoard.Paint(map, TerrainContext.For(seed, map)));
                string path = Path.Combine(dir, $"prancha-{WorldSizes.Name(size)}-{seed}.png");
                File.WriteAllBytes(path, picture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(picture);
                Debug.Log($"[Sentido] {path}: {string.Join("; ", WorldSense.Measure(map, TerrainGenerator.SeedOffset(seed)).Problems())}");
            }
        }

        /// <summary>A conta da distância acha o par mais perto (o mapa inteiro à força, num mundo pequeno).</summary>
        [Test]
        public void TheNearestPair_IsTheNearestPair()
        {
            using var map = WorldMap.Create(3, new int2(WorldSizes.Side(WorldSize.Small)), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Highlands);
            TerrainContext ctx = TerrainContext.For(3, map);
            WorldSense.Report report = WorldSense.Measure(map, ctx.SeedOffset);
            using NativeArray<TerrainColumn> grid = TerrainPreview.ComputeColumns(ctx, new int2(WorldSense.Step / 2), map.Size, WorldSense.Step, Allocator.TempJob);
            var desert = new List<int2>();
            var swamp = new List<int2>();
            for (int i = 0; i < grid.Length; i++)
            {
                if (grid[i].Biome == Biome.Desert && !grid[i].HasWater && grid[i].Volcano == 0) desert.Add(map.CellOfIndex(i));
                if (grid[i].Swamp != SwampGround.None) swamp.Add(map.CellOfIndex(i));
            }
            float best = float.MaxValue;
            foreach (int2 a in desert) foreach (int2 b in swamp) best = math.min(best, math.distancesq((float2)a, (float2)b));
            int rule = Array.FindIndex(WorldSense.Rules, r => r.A == LandKind.Swamp && r.B == LandKind.Desert);
            Assert.AreEqual((int)math.round(math.sqrt(best) * WorldSense.Step), report.Nearest[rule]);
        }
    }
}
