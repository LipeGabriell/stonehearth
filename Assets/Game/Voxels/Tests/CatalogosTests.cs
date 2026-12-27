using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-6, F2: o que os catálogos respondem hoje é o que respondiam antes das fichas
    /// (Tests/Ouro/catalogos.json: nomes, preços, cargas, humores, receitas...). Nome novo passa sem mexer
    /// no arquivo. Mudou um número ou um texto de propósito: rode o teste, confira a lista de diferenças e
    /// copie o retrato novo, que fica na pasta de capturas da rodada, por cima do guardado.
    /// </summary>
    public class CatalogosTests
    {
        static string Pasta => Path.Combine(UnityEngine.Application.dataPath, "Game", "Voxels", "Tests", "Ouro");

        [Test]
        public void OsCatalogos_RespondemComoNoRetrato()
        {
            SortedDictionary<string, List<(string Nome, string Valor)>> agora = RetratoDosCatalogos.Tirar();
            string pasta = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(pasta)) pasta = Path.GetTempPath();
            string novo = Path.Combine(pasta, "catalogos.json");
            File.WriteAllText(novo, RetratoDosCatalogos.Escrever(agora));
            string guardado = Path.Combine(Pasta, "catalogos.json");
            Assert.IsTrue(File.Exists(guardado), $"sem retrato; o de agora está em {novo}");
            List<string> mudou = RetratoDosCatalogos.Comparar(File.ReadAllText(guardado), agora);
            Assert.IsEmpty(mudou, $"{mudou.Count} catálogos mudaram (o retrato de agora está em {novo}):\n{string.Join("\n", mudou)}");
        }

        [Test]
        public void AComparacao_PegaOQueMudaEOQueSome_EDeixaPassarONovo()
        {
            SortedDictionary<string, List<(string Nome, string Valor)>> Um(params (string, string)[] l) =>
                new SortedDictionary<string, List<(string Nome, string Valor)>> { ["Coisa.Nome"] = new List<(string, string)>(l) };
            string antes = RetratoDosCatalogos.Escrever(Um(("A", "dois \"nomes\""), ("B", ""), ("C", "")));
            Assert.IsEmpty(RetratoDosCatalogos.Comparar(antes, Um(("A", "dois \"nomes\""), ("B", ""), ("C", ""), ("D", "novo"))));
            StringAssert.Contains("B era \"\" e é \"x\"", RetratoDosCatalogos.Comparar(antes, Um(("A", "dois \"nomes\""), ("B", "x"), ("C", "")))[0]);
            StringAssert.Contains("C sumiu", RetratoDosCatalogos.Comparar(antes, Um(("A", "dois \"nomes\""), ("B", "")))[0]);
            StringAssert.Contains("a função sumiu", RetratoDosCatalogos.Comparar(antes, new SortedDictionary<string, List<(string Nome, string Valor)>>())[0]);
        }
    }
}
