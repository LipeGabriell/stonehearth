using System;
using System.Collections.Generic;
using System.IO;
using Hearth.Voxels.Geo;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>A geração nova (F1: só o mapa): o tempo de cada passo, o mundo coerente em muitas sementes e as pranchas
    /// ao lado da geração de hoje.</summary>
    public class GeoWorldTests
    {
        const int LongTest = 1800000;

        static int SeedCount => int.TryParse(Environment.GetEnvironmentVariable("HEARTH_GUARANTEE_SEEDS"), out int n) && n > 0 ? n : 8;

        /// <summary>F0: um passo inteiro (bacias, vazão, corte, deposição, encosta), em Burst.</summary>
        [Test, Timeout(LongTest)]
        public void OneStep_IsTimed([Values(192, 384, 768)] int size)
        {
            GeoPlan plan = GeoPlan.Draw(3, 3072f);
            var grid = new GeoGrid(size, 3072f / size, Allocator.TempJob);
            GeoWorld.StartForTests(plan, grid);
            for (int i = 0; i < 3; i++) grid.Step(plan.Seed, 1f, true).Complete(); // aquece o Burst
            var clock = System.Diagnostics.Stopwatch.StartNew();
            const int Steps = 10;
            for (int i = 0; i < Steps; i++) grid.Step(plan.Seed, 1f, true).Complete();
            Debug.Log($"[Geo] um passo em {size} x {size}: {clock.Elapsed.TotalMilliseconds / Steps:F1} ms");
            grid.Dispose();
        }

        [Test, Timeout(LongTest)]
        public void EveryWorld_MakesSense([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size)
        {
            var bad = new List<string>();
            var clock = new System.Diagnostics.Stopwatch();
            string times = "";
            for (ulong seed = 1; seed <= (ulong)SeedCount; seed++)
            {
                clock.Start();
                using GeoWorld w = GeoWorld.Make(seed, WorldSizes.Side(size), Allocator.TempJob);
                clock.Stop();
                times = w.Times;
                List<string> problems = GeoSense.Problems(w);
                if (problems.Count > 0) bad.Add($"{seed}: {string.Join("; ", problems)}");
            }
            Debug.Log($"[Geo] {size}: {clock.Elapsed.TotalMilliseconds / SeedCount:F0} ms por mundo ({times}); {bad.Count} de {SeedCount} com algo fora do lugar\n  " + string.Join("\n  ", bad));
            Assert.LessOrEqual(bad.Count * 10, SeedCount, "a escolha entre rascunhos (F4) só pode corrigir poucos: " + string.Join(" | ", bad));
        }

        /// <summary>Os mundos são diferentes entre si: no melhor giro e espelho, um par qualquer de sementes vizinhas ainda
        /// discorda. Com um esqueleto só (o tipo Costa em todas), a média era 0,63.</summary>
        [Test, Timeout(LongTest)]
        public void NeighbouringSeeds_MakeDifferentWorlds()
        {
            var worlds = new List<GeoWorld>();
            var types = new HashSet<GeoType>();
            for (ulong seed = 1; seed <= 16; seed++) worlds.Add(GeoWorld.Make(seed, WorldSizes.Side(WorldSize.Small), Allocator.Persistent));
            float sum = 0f, most = 0f;
            int pairs = 0;
            string who = "";
            for (int i = 0; i < worlds.Count; i++)
            {
                types.Add(worlds[i].Plan.Type);
                for (int j = i + 1; j < worlds.Count; j++, pairs++)
                {
                    float like = GeoSense.Likeness(worlds[i], worlds[j]);
                    sum += like;
                    if (like > most) { most = like; who = $"{i + 1} ({worlds[i].Plan.Type}) e {j + 1} ({worlds[j].Plan.Type})"; }
                }
            }
            foreach (GeoWorld w in worlds) w.Dispose();
            Debug.Log($"[Geo] semelhança: média {sum / pairs:F2}, maior {most:F2}, entre {who}");
            Assert.AreEqual((int)GeoType.Count, types.Count, "os oito tipos aparecem em dezesseis sementes seguidas");
            Assert.LessOrEqual(sum / pairs, 0.55f);
            Assert.LessOrEqual(most, 0.86f, who);
        }

        /// <summary>Já em blocos: nenhuma água vaza, nenhum rio sobe, e o mapa do jogo se abre com ele.</summary>
        [Test, Timeout(LongTest)]
        public void InBlocks_NoWaterLeaks([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size)
        {
            var bad = new List<string>();
            for (ulong seed = 1; seed <= 8; seed++)
            {
                using GeoWorld w = GeoWorld.Make(seed, WorldSizes.Side(size), Allocator.TempJob);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                using GeoBlocks blocks = GeoBlocks.Bake(w, Allocator.TempJob);
                double ms = clock.Elapsed.TotalMilliseconds;
                List<string> problems = GeoSense.Problems(blocks, out string counts);
                Debug.Log($"[Geo] {size} {seed} {w.Plan.Type}: blocos em {ms:F0} ms, {counts}; {GeoSense.Cradle(w)}");
                if (problems.Count > 0) bad.Add($"{seed}: {string.Join("; ", problems)}");
            }
            Assert.IsEmpty(bad);
        }

        /// <summary>O que todo mundo tem, depois do sorteio: a grande queda perto do berço com caminho até o pé dela, um platô
        /// no berço, subida a pé em todos, e um berço plano, com água e de duas a cinco passagens.</summary>
        [Test, Timeout(LongTest)]
        public void EveryWorld_HasItsFallItsPlateausAndAGoodHome([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size)
        {
            var bad = new List<string>();
            int seeds = size == WorldSize.Small ? 30 : size == WorldSize.Medium ? 20 : 10, all = 0, most = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (ulong seed = 1; seed <= (ulong)seeds; seed++)
            {
                using GeoWorld w = GeoDraft.Make(seed, WorldSizes.Side(size), Allocator.TempJob, out GeoBlocks blocks, out List<string> lacks, out int tries);
                Debug.Log($"[Geo] {size} {seed} {w.Plan.Type}, {tries} sorteio(s): {GeoSense.Cradle(w)}; {GeoSense.Measure(w, blocks)}");
                blocks.Dispose();
                all += tries;
                most = math.max(most, tries);
                if (lacks.Count > 0) bad.Add($"{seed}: {string.Join("; ", lacks)}");
            }
            Debug.Log($"[Geo] {size}: {clock.Elapsed.TotalSeconds / seeds:F1} s por mundo pronto, {all / (float)seeds:F2} sorteios em média, {most} no pior");
            Assert.IsEmpty(bad);
        }

        [Test]
        public void TheSameSeed_MakesTheSameWorld()
        {
            using GeoWorld a = GeoWorld.Make(9, WorldSizes.Side(WorldSize.Small), Allocator.TempJob), b = GeoWorld.Make(9, WorldSizes.Side(WorldSize.Small), Allocator.TempJob);
            for (int i = 0; i < a.Height.Length; i++)
                if (a.Height[i] != b.Height[i] || a.Water[i] != b.Water[i] || a.Biome[i] != b.Biome[i] || a.Place[i] != b.Place[i]) Assert.Fail($"célula {i} mudou");
        }

        /// <summary>Em cima a geração de hoje, embaixo a nova, da mesma semente.</summary>
        [Test, Timeout(LongTest)]
        public void Boards_TodayAndNew([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size, [Values(3ul, 10ul, 11ul, 42ul, 777ul, 12345ul)] ulong seed)
        {
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            int side = WorldBoard.Side, width = WorldBoard.Width;
            var picture = new Texture2D(width, side * 2 + 16, TextureFormat.RGBA32, false);
            using (var map = WorldMap.Create(seed, new int2(WorldSizes.Side(size)), Allocator.TempJob, TerrainGenerator.CurrentVersion, TerrainStyles.Highlands))
                picture.SetPixels32(0, side + 16, width, side, WorldBoard.Paint(map, TerrainContext.For(seed, map)));
            using (GeoWorld w = GeoWorld.Make(seed, WorldSizes.Side(size), Allocator.TempJob))
                picture.SetPixels32(0, 0, width, side, GeoBoard.Paint(w, side));
            string path = Path.Combine(dir, $"hoje-e-nova-{WorldSizes.Name(size)}-{seed}.png");
            File.WriteAllBytes(path, picture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(picture);
        }

        /// <summary>Medida: a memória que o mapa pronto ocupa e o tempo de fazê-lo, no relevo de hoje e na geração nova.</summary>
        [Test, Timeout(LongTest)]
        public void AWorld_TimeAndMemory([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size)
        {
            foreach (byte style in new[] { TerrainStyles.Highlands, TerrainStyles.Geo })
            {
                var side = new int2(WorldSizes.Side(size));
                long before = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                var map = WorldMap.Create(12, side, Allocator.Persistent, TerrainGenerator.CurrentVersion, style);
                long after = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                Debug.Log($"[Geo] {size}, {(style == TerrainStyles.Geo ? "geração nova" : "hoje")}: {(after - before) / (1024f * 1024f):F1} MB; {WorldMapTimes.Last}");
                map.Dispose();
            }
        }

        /// <summary>Seis sementes por prancha: em cada linha, o relevo, os biomas e o berço já em blocos.</summary>
        [Test, Timeout(LongTest)]
        public void Board_SixWorlds([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size)
        {
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            const int Side = 600, Gap = 8, Rows = 6;
            var picture = new Texture2D(Side * 3 + Gap * 2, (Side + Gap) * Rows - Gap, TextureFormat.RGBA32, false);
            const int Relief = 0, Biomes = 4, Wide = GeoBoard.Panels * Side + (GeoBoard.Panels - 1) * GeoBoard.Gap;
            var strip = new Color32[Side * Side];
            var strip2 = new Color32[Side * Side];
            for (int row = 0; row < Rows; row++)
            {
                int y = (Rows - 1 - row) * (Side + Gap);
                using GeoWorld w = GeoWorld.Make((ulong)(9 + row), WorldSizes.Side(size), Allocator.TempJob);
                using GeoBlocks blocks = GeoBlocks.Bake(w, Allocator.TempJob);
                Color32[] maps = GeoBoard.Paint(w, Side);
                for (int line = 0; line < Side; line++)
                {
                    System.Array.Copy(maps, line * Wide + Relief * (Side + GeoBoard.Gap), strip, line * Side, Side);
                    System.Array.Copy(maps, line * Wide + Biomes * (Side + GeoBoard.Gap), strip2, line * Side, Side);
                }
                picture.SetPixels32(0, y, Side, Side, strip);
                picture.SetPixels32(Side + Gap, y, Side, Side, strip2);
                picture.SetPixels32((Side + Gap) * 2, y, Side, Side, GeoBlockBoard.Paint(blocks, (int2)w.Plan.Cradle - Side / 2, Side));
                Debug.Log($"[Geo] prancha {size}, linha {row + 1}: semente {9 + row}, {w.Plan.Type}");
            }
            File.WriteAllBytes(Path.Combine(dir, $"seis-{WorldSizes.Name(size)}.png"), picture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(picture);
        }
    }
}
