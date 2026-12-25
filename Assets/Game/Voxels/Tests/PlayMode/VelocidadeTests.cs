using System.Collections;
using System.Reflection;
using System.Text;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// As velocidades do jogo de verdade: em N segundos reais, tudo o que é tempo de jogo (calendário,
    /// aldeões, água, lava, animações e efeitos) anda exatamente N × velocidade, e na pausa nada anda.
    /// O quadro é fixo (captureDeltaTime), então a conta não depende da carga da máquina.
    /// </summary>
    public class VelocidadeTests
    {
        const float Quadro = 1f / 30f;
        /// <summary>Segundos reais medidos em cada velocidade.</summary>
        const float SegundosReais = 8f;
        /// <summary>Folga em segundos de jogo: o quadro em que a velocidade troca e o passo inteiro da água e da lava.</summary>
        const float Folga = 0.35f, FolgaDaLava = 1.1f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.captureDeltaTime = 0f;
            GameBootstrap.AutoStartSeed = null;
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
            Time.timeScale = 1f;
        }

        struct Relogios
        {
            public double Real, Unity, Ecs, Calendario, Agua, Lava;

            public static Relogios Ler(EntityManager em)
            {
                Entity colony = Colony.Ensure(em);
                using var agua = em.CreateEntityQuery(typeof(WaterState));
                using var lava = em.CreateEntityQuery(typeof(LavaState));
                return new Relogios
                {
                    Real = Time.frameCount * (double)Quadro,
                    Unity = Time.timeAsDouble,
                    Ecs = em.World.Time.ElapsedTime,
                    Calendario = em.GetComponentData<WorldTime>(colony).Seconds / em.GetComponentData<ColonyClock>(colony).EffectiveCalendarRate,
                    Agua = agua.GetSingleton<WaterState>().Step / (double)WaterSettings.Default.StepsPerSecond,
                    Lava = lava.GetSingleton<LavaState>().Step / (double)LavaSettings.Default.StepsPerSecond,
                };
            }
        }

        static void Velocidade(float escala) =>
            typeof(GameUI).GetMethod("SetSpeed", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(GameUI.Instance, new object[] { escala });

        [UnityTest, Timeout(900000)]
        public IEnumerator EmCadaVelocidade_TudoAndaExatamenteAEscala_EAPausaCongela()
        {
            LogAssert.ignoreFailingMessages = true;
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "o jogo começou");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            for (int i = 0; i < 30; i++) yield return null;
            Time.captureDeltaTime = Quadro;
            var linhas = new StringBuilder();
            var erros = new StringBuilder();
            foreach (float escala in new[] { 1f, 0.5f, 2f, 3f, 0f, 1f })
            {
                Velocidade(escala);
                for (int i = 0; i < 5; i++) yield return null;
                Relogios antes = Relogios.Ler(em);
                int quadros = Mathf.RoundToInt(SegundosReais / Quadro);
                for (int i = 0; i < quadros; i++) yield return null;
                Relogios depois = Relogios.Ler(em);
                double real = depois.Real - antes.Real, esperado = real * escala;
                linhas.AppendLine($"[Velocidade] {escala}×: em {real:0.00} s reais, Unity {depois.Unity - antes.Unity:0.00} s, ECS {depois.Ecs - antes.Ecs:0.00} s, "
                                  + $"calendário {depois.Calendario - antes.Calendario:0.00} s, água {depois.Agua - antes.Agua:0.00} s, lava {depois.Lava - antes.Lava:0.00} s (esperado {esperado:0.00} s)");
                void Conferir(string nome, double passou, float folga)
                {
                    if (System.Math.Abs(passou - esperado) > (escala == 0f ? 1e-6 : folga))
                        erros.AppendLine($"{escala}×: {nome} andou {passou:0.00} s de jogo; devia andar {esperado:0.00}");
                }
                Conferir("o relógio do Unity (animações e efeitos)", depois.Unity - antes.Unity, Folga);
                Conferir("o relógio do ECS", depois.Ecs - antes.Ecs, Folga);
                Conferir("o calendário", depois.Calendario - antes.Calendario, Folga);
                Conferir("a água", depois.Agua - antes.Agua, Folga);
                Conferir("a lava", depois.Lava - antes.Lava, FolgaDaLava);
            }
            Debug.Log(linhas.ToString());
            Assert.AreEqual("", erros.ToString(), linhas.ToString());
        }
    }
}
