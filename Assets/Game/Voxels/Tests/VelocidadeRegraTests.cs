using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>A velocidade do jogo tem uma fonte só (ColonyClock.TimeScale, por GameSpeed), e o tempo do
    /// quadro, que já vem na velocidade, não é multiplicado de novo. (No jogo de verdade: VelocidadeTests.)</summary>
    public class VelocidadeRegraTests
    {
        [Test]
        public void OTempoDoQuadro_JaVemNaVelocidade_EOPassoFixoDosTestes_EMultiplicado()
        {
            const float quadro = 0.05f, passo = 1f / 30f;
            foreach (float escala in new[] { 0.5f, 1f, 2f, 3f })
            {
                Assert.AreEqual(quadro, new ColonyClock { TimeScale = escala }.DeltaTime(quadro), "o do quadro passa como veio");
                Assert.AreEqual(passo * escala, new ColonyClock { FixedDeltaTime = passo, TimeScale = escala }.DeltaTime(quadro), 1e-7f);
            }
            Assert.AreEqual(0f, new ColonyClock { TimeScale = 0f }.DeltaTime(quadro), "a pausa já vale no quadro em que é pedida");
            Assert.AreEqual(0f, new ColonyClock { FixedDeltaTime = passo, TimeScale = 0f }.DeltaTime(quadro));
        }

        [Test]
        public void ORelogioDoUnity_SegueODaColonia()
        {
            float antes = Time.timeScale;
            var world = new Unity.Entities.World("Velocidade");
            try
            {
                EntityManager em = world.EntityManager;
                GameSpeed.Set(em, 3f);
                Assert.AreEqual(3f, Time.timeScale);
                Assert.AreEqual(3f, em.GetComponentData<ColonyClock>(Colony.Ensure(em)).TimeScale);
                GameSpeed.Set(em, -1f);
                Assert.AreEqual(0f, Time.timeScale, "nunca abaixo da pausa");
                // Quem mexe no relógio da colônia direto (um save aberto em 2×) também leva o do Unity.
                Colony.SetClock(em, new ColonyClock { TimeScale = 2f });
                GameSpeedSystem system = world.CreateSystemManaged<GameSpeedSystem>();
                system.Update();
                Assert.AreEqual(2f, Time.timeScale);
                world.DestroySystemManaged(system);
                Assert.AreEqual(1f, Time.timeScale, "sem o mundo, o tempo normal");
            }
            finally
            {
                world.Dispose();
                Time.timeScale = antes;
            }
        }

        /// <summary>O defeito de 22/12 (2× andava 4×) nasceu de dois lugares escrevendo a velocidade e de um
        /// tempo já multiplicado sendo multiplicado outra vez: que não volte por outro caminho.</summary>
        [Test]
        public void SoGameSpeedEscreveAVelocidadeDoUnity_ESoORelogioMultiplica()
        {
            var escreve = new Regex(@"\bTime\.timeScale\s*[-+*/]?=(?!=)");
            var multiplica = new Regex(@"\*\s*[\w.<>()]*\bTimeScale\b|\bTimeScale\s*\*|\*\s*Time\.timeScale\b|Time\.timeScale\s*\*");
            var erros = new StringBuilder();
            foreach (string pasta in new[] { "Client", "Voxels" })
                foreach (string arquivo in Directory.GetFiles(Path.Combine(Application.dataPath, "Game", pasta), "*.cs", SearchOption.AllDirectories))
                {
                    string caminho = arquivo.Replace('\\', '/');
                    if (caminho.Contains("/Tests/")) continue;
                    string nome = Path.GetFileName(arquivo);
                    string[] linhas = File.ReadAllLines(arquivo);
                    for (int i = 0; i < linhas.Length; i++)
                    {
                        string linha = linhas[i];
                        int comentario = linha.IndexOf("//", System.StringComparison.Ordinal);
                        if (comentario >= 0) linha = linha.Substring(0, comentario);
                        if (escreve.IsMatch(linha) && nome != "GameSpeed.cs") erros.AppendLine($"{nome}:{i + 1} escreve Time.timeScale");
                        if (multiplica.IsMatch(linha) && nome != "Colony.cs") erros.AppendLine($"{nome}:{i + 1} multiplica pela velocidade");
                    }
                }
            Assert.AreEqual("", erros.ToString());
        }
    }
}
