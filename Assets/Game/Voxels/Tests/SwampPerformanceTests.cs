using System.Collections.Generic;
using Hearth.Village;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>H4-4: o custo do pântano. O sistema roda todo quadro (as criaturas com corpo perto de
    /// quem está no pântano); a mancha que muda de raio põe em dia os pedaços carregados (gera o pedaço
    /// de novo), poucos por quadro. Mede o quadro com quatro aldeões na mancha à noite (afogados de pé) e
    /// o pedaço posto em dia.</summary>
    public class SwampPerformanceTests
    {
        [Test]
        public void TheSwamp_AFrameWithPeopleInTheBlightAtNight_AndASubchunkBroughtUpToDate()
        {
            using var f = new SwampTests.Marsh("Desempenho do pântano");
            f.RunVillagers = false;
            float2 at = (float2)f.Site.Roots[0] + new float2(5f, 3f);
            f.Load(at, 40);
            for (int i = 0; i < 4; i++) f.Villager(f.Feet(at + new float2(i * 2f, 0f)));
            f.SetHour(f.Day + 1, 23f);
            var frames = new List<double>();
            for (int i = 0; i < 200; i++)
            {
                f.Tick();
                if (i >= 20) frames.Add(SwampSystem.LastMs);
            }
            frames.Sort();
            double median = frames[frames.Count / 2], worst = frames[frames.Count - 1];
            int bodies = f.Bodies(SwampCreatureKind.Drowned).Count + f.Bodies(SwampCreatureKind.Lizard).Count + f.Bodies(SwampCreatureKind.Frog).Count + f.Bodies(SwampCreatureKind.Spider).Count;
            // A mancha cresce 1: os pedaços carregados que mudaram de lado, postos em dia.
            SwampState s = Swamps.Of(f.Em);
            s.Radius += 1f;
            Swamps.Set(f.Em, s);
            int before = SwampSystem.SyncedSubchunks;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            f.System.SyncAll();
            double sync = clock.Elapsed.TotalMilliseconds;
            int synced = SwampSystem.SyncedSubchunks - before;
            Debug.Log($"[desempenho] pântano: quadro mediana {median:0.###} ms, pior {worst:0.###} ms, {bodies} criaturas; " +
                      $"a mancha +1: {sync:0.#} ms para pôr em dia {synced} pedaços carregados ({(synced > 0 ? sync / synced : 0):0.#} ms cada; {SwampRules.SyncPerFrame} por quadro no jogo)");
            Assert.Greater(bodies, 0, "criaturas de pé");
            Assert.Less(median, 2.0, "o quadro do pântano (mediana)");
        }
    }
}
