using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>As garantias do mundo (BASE-4, 22/12): em qualquer semente, tamanho e relevo de jogo, todo
    /// objetivo do jogador é possível.</summary>
    public class WorldGuaranteesTests
    {
        const int Seeds = 40;

        static int SeedCount => int.TryParse(Environment.GetEnvironmentVariable("HEARTH_GUARANTEE_SEEDS"), out int n) ? n : Seeds;

        [Test]
        public void EveryGoal_CanBeCompleted_InEveryWorld(
            [Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size,
            [Values(TerrainStyles.Highlands, TerrainStyles.Natural)] byte style)
        {
            var missing = new Dictionary<WorldNeed, List<string>>();
            var impossible = new Dictionary<WorldGoal, int>();
            var least = new int[WorldGuarantees.Table.Length];
            Array.Fill(least, int.MaxValue);
            int planFailed = 0, retried = 0, incomplete = 0;
            double total = 0, slowest = 0, measured = 0;
            for (ulong seed = 1; seed <= (ulong)SeedCount; seed++)
            {
                using var map = WorldMap.Create(seed, new int2(WorldSizes.Side(size)), Allocator.TempJob, TerrainGenerator.CurrentVersion, style);
                total += WorldMapTimes.Last.Total;
                slowest = math.max(slowest, WorldMapTimes.Last.Total);
                if (map.PlanAttempts > 1) retried++;
                if (map.PlanFailures != 0) planFailed++;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                int[] found = WorldGuarantees.Measure(map, TerrainGenerator.SeedOffset(seed));
                measured += clock.Elapsed.TotalMilliseconds;
                for (int i = 0; i < found.Length; i++) least[i] = math.min(least[i], found[i]);
                var goals = new HashSet<WorldGoal>();
                foreach (WorldGuarantees.Line line in WorldGuarantees.Missing(found, size))
                {
                    if (!missing.TryGetValue(line.Need, out List<string> list)) missing[line.Need] = list = new List<string>();
                    list.Add($"{seed}:{found[(int)line.Need]}");
                    goals.Add(line.Goal);
                }
                foreach (WorldGoal g in goals) impossible[g] = impossible.TryGetValue(g, out int n) ? n + 1 : 1;
                if (goals.Count > 0) incomplete++;
            }
            string relief = style == TerrainStyles.Highlands ? "Platôs amplos" : "Natural";
            var report = new StringBuilder($"[Garantias] {size}, {relief}: {SeedCount} sementes, {incomplete} mundos incompletos; planta refeita em {retried}, falhou as tentativas em {planFailed}; "
                                           + $"mapa {total / SeedCount:F0} ms em média, {slowest:F0} o mais lento, conta {measured / SeedCount:F0} ms\n");
            foreach (WorldGoal g in WorldGuarantees.Goals)
                report.Append($"  {WorldGuarantees.Name(g)}: impossível em {(impossible.TryGetValue(g, out int n) ? n : 0)}\n");
            foreach (WorldGuarantees.Line line in WorldGuarantees.Table)
                report.Append($"    {line.Goal} · {line.Name}: mínimo {line.Least(size)}, menor visto {least[(int)line.Need]}"
                              + (missing.TryGetValue(line.Need, out List<string> seeds) ? $", FALTA em {seeds.Count}: {string.Join(" ", seeds)}\n" : "\n"));
            Debug.Log(report.ToString());
            Assert.AreEqual(0, incomplete, report.ToString());
        }
    }
}
