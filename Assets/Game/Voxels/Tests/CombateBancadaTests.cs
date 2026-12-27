using System.Collections.Generic;
using Hearth.Fighting;
using Hearth.Sheets;
using Hearth.Village;
using NUnit.Framework;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>BASE-5, fase 1, lote 4: o que se desenha no chão e o duelo da bancada. Os comandos, um por um,
    /// estão em DebugBenchTests.</summary>
    public class CombateBancadaTests
    {
        [OneTimeSetUp] public void Fichas() => Assert.IsTrue(SheetLibrary.Reload(out SheetReport r), r.Text());

        /// <summary>A área desenhada é a da conta: um passo para dentro da borda fere, um para fora não.</summary>
        [Test]
        public void ABordaDesenhada_EADaConta()
        {
            var pontos = new List<float3>();
            foreach (string golpe in new[] { "javali-rei.investida", "boneco.cone", "boneco.circulo", "boneco.linha", "boneco.pedra" })
            for (int giro = 0; giro < 8; giro++)
            {
                float a = giro * 0.8f;
                StrikeArea area = StrikeArea.Of(CombatSheets.Blob.Value.Strikes[CombatSheets.IndexOf(CombatSheets.Strike, golpe)], new float3(3.3f, 5f, -2.7f), new float2(math.sin(a), math.cos(a)));
                pontos.Clear();
                CombatOutline.Walk(area, 0.6f, pontos);
                Assert.Greater(pontos.Count, 8, golpe);
                // O meio da forma (no cone, no eixo): dali para a borda é dentro, para lá dela é fora.
                float3 meio = area.Kind == ShapeKind.Cone ? area.At + new float3(area.Dir.x, 0f, area.Dir.y) * area.Length * 0.6f : area.At;
                foreach (float3 p in pontos)
                {
                    float3 fora = math.normalize(p - meio) * 0.02f;
                    Assert.IsTrue(area.Contains(p - fora), $"{golpe}, giro {giro}: {p} por dentro");
                    Assert.IsFalse(area.Contains(p + fora), $"{golpe}, giro {giro}: {p} por fora");
                }
            }
        }

        /// <summary>Os tamanhos de grupo do jogo no duelo da bancada: termina, e o mesmo pedido dá a mesma resposta.</summary>
        [Test]
        public void ODuelo_ComGruposDeDez_TerminaEDaSempreOMesmo()
        {
            CombatBench.DuelResult a = CombatBench.Fight("guarda", 10, "javali-de-treino", 14, 2), b = CombatBench.Fight("guarda", 10, "javali-de-treino", 14, 2);
            Assert.AreEqual(2, a.WinsA + a.WinsB, "as duas lutas acabaram");
            Assert.AreEqual((a.WinsA, a.WinsB, a.Seconds, a.LifeLeft), (b.WinsA, b.WinsB, b.Seconds, b.LifeLeft));
            UnityEngine.Debug.Log($"[Duelo] 10 guardas contra 14 javalis: guardas {a.WinsA}, javalis {a.WinsB}, {a.Seconds:0.0} s, sobra {a.LifeLeft * 100f:0}%");
            CombatBench.DuelResult c = CombatBench.Fight("guarda", 1, "javali-de-treino", 1, 3);
            // Quem ganha e em quanto tempo sai da conta de cada um: a vida do outro dividida pelo que ele tira por segundo.
            using var r = new CombateTests.Ringue();
            CombatNumbers guarda = CombatVillagers.NumbersOf(r.Em, ColonySetup.SpawnVillager(r.Em, "guarda", int3.zero, Profession.Guard, 7));
            FighterBlob ficha = CombatSheets.Blob.Value.Fighters[CombatSheets.IndexOf(CombatSheets.Fighter, "javali-de-treino")];
            float cai = ficha.Health / CombatMath.PerSecond(guarda.PlainAttack, ficha.Defense), derruba = guarda.Points * 0.9f / CombatMath.PerSecond(ficha.Attack, guarda.PlainDefense);
            UnityEngine.Debug.Log($"[Duelo] um contra um: o javali cairia em {cai:0.0} s, o guarda em {derruba:0.0} s; deu {c.WinsA} a {c.WinsB} em {c.Seconds:0.0} s");
            Assert.AreEqual(cai < derruba ? 3 : 0, c.WinsA, "ganha quem a conta diz");
            Assert.That(c.Seconds, Is.InRange(math.min(cai, derruba), math.min(cai, derruba) + 3f), "a conta, mais a chegada");
        }
    }
}
