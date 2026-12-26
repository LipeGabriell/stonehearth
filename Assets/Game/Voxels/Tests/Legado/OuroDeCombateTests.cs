using System;
using System.IO;
using Hearth.Village;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Folha = Hearth.Voxels.Tests.OuroDeCombate.Folha;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-5, fase 0: o jogo repete as 13 lutas gravadas em Tests/Ouro (mesmos eventos, na mesma ordem,
    /// com até 1 passo de diferença no tempo e 0,5% na vida). É o que prova que uma migração para as
    /// fichas não mudou a luta. Para gravar de novo (só na fase 7, com as correções aprovadas): apague o
    /// arquivo e rode o grupo. A cena roda três vezes, tem de sair idêntica, e o arquivo novo fica na
    /// pasta de capturas da rodada, para copiar à mão.
    /// </summary>
    public class OuroDeCombateTests
    {
        static readonly int[] Cenas = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Range(0, CenasDeOuro.Todas.Length));

        [Test]
        public void ACena_RepeteOOuro([ValueSource(nameof(Cenas))] int i)
        {
            (string nome, Func<Folha> rodar) = CenasDeOuro.Todas[i];
            Folha ouro = OuroDeCombate.Ler(nome);
            var relogio = System.Diagnostics.Stopwatch.StartNew();
            Folha agora = rodar();
            UnityEngine.Debug.Log($"[Ouro] {nome}: {agora.passos} passos, {agora.eventos.Count} eventos, {relogio.Elapsed.TotalSeconds:0.0} s");
            string pasta = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(pasta)) pasta = Path.GetTempPath();
            if (ouro != null)
            {
                // O de agora fica sempre na pasta da rodada: se falhar, é com ele que se compara.
                File.WriteAllText(Path.Combine(pasta, nome + ".agora.json"), OuroDeCombate.Escrever(agora));
                string diferenca = OuroDeCombate.Comparar(ouro, agora);
                Assert.IsNull(diferenca, diferenca);
                return;
            }
            string primeira = OuroDeCombate.Escrever(agora);
            for (int k = 2; k <= 3; k++)
            {
                Folha outra = rodar();
                string igual = OuroDeCombate.Comparar(agora, outra, passos: 0, vida: 1e-6f);
                Assert.IsNull(igual, $"a rodada {k} saiu diferente: {igual}");
                Assert.AreEqual(primeira, OuroDeCombate.Escrever(outra), $"{nome}: a rodada {k} tem o mesmo texto");
            }
            File.WriteAllText(Path.Combine(pasta, nome + ".json"), primeira);
            Assert.Fail($"{nome}: sem ouro. As três rodadas saíram iguais; o arquivo está em {pasta}");
        }

        [Test]
        public void AComparacao_PegaGolpeQueSomeQueAtrasaEQueMuda()
        {
            Folha Uma(int de, float quanto, bool dois = true)
            {
                var f = new Folha { cena = "x" };
                f.eventos.Add(new OuroDeCombate.Evento { de = 10, ate = 10, quem = "guarda", que = "ferido", quanto = 0.1f });
                if (dois) f.eventos.Add(new OuroDeCombate.Evento { de = de, ate = de, quem = "guarda", que = "ferido", quanto = quanto });
                f.vidas.Add(new OuroDeCombate.Vida { quem = "guarda", vida = 0.8f });
                return f;
            }
            Folha ouro = Uma(20, 0.1f);
            Assert.IsNull(OuroDeCombate.Comparar(ouro, Uma(21, 0.104f)), "um passo e menos de 0,5% passam");
            StringAssert.Contains("evento 1", OuroDeCombate.Comparar(ouro, Uma(22, 0.1f)), "dois passos não");
            StringAssert.Contains("evento 1", OuroDeCombate.Comparar(ouro, Uma(20, 0.11f)), "1% não");
            StringAssert.Contains("2 eventos no ouro, 1 agora", OuroDeCombate.Comparar(ouro, Uma(20, 0.1f, dois: false)));
            Folha morto = Uma(20, 0.1f);
            morto.vidas[0].vida = 0.7f;
            StringAssert.Contains("vida final de guarda", OuroDeCombate.Comparar(ouro, morto));
        }
    }

    /// <summary>
    /// O tempo da luta de hoje (BASE-5, fase 0), para comparar com a das fichas: guardas e orcs
    /// encostados, todos lutando, nos tamanhos de grupo do jogo (10 contra 14, 30 contra 40) e no teto
    /// da meta (100 contra 40). Mede o RaidSystem inteiro, com os orcs parados no golpe.
    /// </summary>
    [Category("Stress")]
    public class LutaDeHojePerformanceTests
    {
        [TestCase(10, 14)]
        [TestCase(30, 40)]
        [TestCase(100, 40)]
        public void OrcsContraGuardas(int guardas, int orcs)
        {
            using var a = new ArenaDeCombate($"Tempo{guardas}x{orcs}", 1f / 60f);
            EntityManager em = a.Em;
            Defense.SetRules(em, new DefenseRules { Difficulty = Difficulty.Peaceful });
            RaidSystem raids = a.Luta<RaidSystem>();
            // Fileiras alternadas: cada guarda tem um orc a menos de 1,7.
            for (int i = 0; i < guardas; i++)
                a.Gente("G" + i, new int3(17 + i % 30, ArenaDeCombate.Floor, 17 + 3 * (i / 30)), LegacyCombat.Person.Of(i % 4 == 3 ? LegacyCombat.Trade.Archer : LegacyCombat.Trade.Guard));
            for (int i = 0; i < orcs; i++) raids.Spawn(new int3(17 + i % 30, ArenaDeCombate.Floor, 18 + 3 * (i / 30)), RaiderKind.Raider);
            void Curar()
            {
                using (var q = em.CreateEntityQuery(typeof(VillagerNeeds)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity v in all) { VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v); n.Health = 1f; em.SetComponentData(v, n); }
                using (var q = em.CreateEntityQuery(typeof(Raider)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity e in all) { Raider r = em.GetComponentData<Raider>(e); r.Health = r.MaxHealth; em.SetComponentData(e, r); }
            }
            for (int i = 0; i < 60; i++) { a.Passo(); if (i % 10 == 0) Curar(); }
            const int Quadros = 400;
            var ms = new double[Quadros];
            var relogio = new System.Diagnostics.Stopwatch();
            UnityEngine.Profiling.Recorder alocacoes = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            alocacoes.FilterToCurrentThread();
            alocacoes.enabled = true;
            long antes = GC.GetTotalMemory(false);
            for (int i = 0; i < Quadros; i++)
            {
                if (i % 10 == 0) { alocacoes.enabled = false; Curar(); alocacoes.enabled = true; }
                relogio.Restart();
                raids.Update();
                relogio.Stop();
                ms[i] = relogio.Elapsed.TotalMilliseconds;
            }
            alocacoes.enabled = false;
            int n = alocacoes.sampleBlockCount;
            Array.Sort(ms);
            double soma = 0;
            foreach (double m in ms) soma += m;
            int restam = BenchCall.All<Raider>(em).Count; // quem não tem guarda à mão sai andando, e um ou outro foge
            Assert.Greater(restam, orcs / 2, "a luta continua até o fim da medida");
            UnityEngine.Debug.Log($"[LutaDeHoje] {guardas} guardas e arqueiros contra {orcs} orcs ({restam} no fim), RaidSystem na thread principal: média {soma / Quadros:0.000} ms, mediana {ms[Quadros / 2]:0.000}, p99 {ms[Quadros * 99 / 100]:0.000}; alocações no último trecho {n}; memória gerenciada +{(GC.GetTotalMemory(false) - antes) / 1024} KB em {Quadros} quadros");
        }
    }
}
