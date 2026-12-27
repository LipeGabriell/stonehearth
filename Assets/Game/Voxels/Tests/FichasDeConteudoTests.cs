using System.Collections.Generic;
using Hearth.Sheets;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-6: as fichas de conteúdo (pensamentos...). O que elas dizem é conferido pelo retrato
    /// (CatalogosTests); aqui, os erros que o conferidor pega e a recarga com o jogo aberto.
    /// </summary>
    public class FichasDeConteudoTests
    {
        const string Corpo = "pensamentos/corpo.json", Comida = "itens/comida.json", Armas = "itens/armas.json";

        static List<(string File, string Text)> Jogo() => SheetLibrary.ReadFolder(SheetLibrary.Folder);

        static List<(string File, string Text)> Trocar(string file, string de, string para, out int linha)
        {
            List<(string File, string Text)> all = Jogo();
            int i = all.FindIndex(f => f.File == file);
            Assert.GreaterOrEqual(i, 0, file);
            string text = all[i].Text.Replace("\r\n", "\n");
            int at = text.IndexOf(de, System.StringComparison.Ordinal);
            Assert.GreaterOrEqual(at, 0, $"\"{de}\" em {file}");
            linha = 1;
            for (int k = 0; k < at; k++) if (text[k] == '\n') linha++;
            all[i] = (file, text.Substring(0, at) + para + text.Substring(at + de.Length));
            return all;
        }

        [TearDown]
        public void DeVoltaAoJogo() => SheetLibrary.Reload(out _);

        /// <summary>Arquivo, o que trocar, por quê, o id da mensagem, um pedaço dela.</summary>
        static readonly string[][] Erros =
        {
            new[] { Corpo, "\"id\": \"Hungry\"", "\"id\": \"Hungri\"", "Hungri", "o código não tem pensamento \"Hungri\". Você quis dizer \"Hungry\"?" },
            new[] { Corpo, "\"id\": \"Hungry\"", "\"id\": \"None\"", "None", "o código não tem pensamento \"None\"" },
            new[] { Corpo, "\"nome\": \"Com fome\", \"humor\": -10", "\"nome\": \"Com fome\"", "Hungry", "falta o campo obrigatório \"humor\"" },
            new[] { Corpo, "\"nome\": \"Com fome\", ", "", "Hungry", "falta o campo obrigatório \"nome\"" },
            new[] { Corpo, "\"icone\": \"Bread\"", "\"icone\": \"Breadd\"", "Hungry", "\"icone\" não conhece \"Breadd\". Você quis dizer \"Bread\"?" },
            new[] { Corpo, "\"icone\": \"Bread\"", "\"icone\": \"Bread\", \"cor\": \"mel\"", "Hungry", "\"cor\" não vale com um item no ícone" },
            new[] { Corpo, "\"cor\": \"azul-frio\"", "\"cor\": \"azul\"", "ColdOutside", "\"cor\" não conhece \"azul\"" },
            new[] { Armas, "\"id\": \"StarBlade\"", "\"id\": \"StarBlad\"", "StarBlad", "o código não tem item \"StarBlad\". Você quis dizer \"StarBlade\"?" },
            new[] { Armas, "\"cor\": \"AABEEC\"", "\"cor\": \"azul\"", "StarBlade", "\"cor\" espera seis dígitos RRGGBB, e há \"azul\"" },
            new[] { Armas, "\"plural\": \"lâminas estelares\",", "\"prural\": \"lâminas estelares\",", "StarBlade", "campo desconhecido \"prural\" em item. Você quis dizer \"plural\"?" },
            new[] { Armas, "\"plural\": \"lâminas estelares\",", "", "StarBlade", "falta o campo obrigatório \"plural\"" },
            new[] { Armas, "\"tipo\": \"ferramenta\", \"valor\": 260", "\"valor\": 260", "StarBlade", "falta o campo obrigatório \"tipo\"" },
            new[] { Armas, "\"tipo\": \"ferramenta\", \"valor\": 260", "\"tipo\": \"feramenta\", \"valor\": 260", "StarBlade", "\"tipo\" não conhece \"feramenta\". Você quis dizer \"ferramenta\"?" },
            new[] { Comida, "\"tipo\": \"comida\", \"valor\": 6", "\"tipo\": \"outro\", \"valor\": 6", "Bread", "o que se come é do tipo comida, e o tipo escrito é outro" },
            new[] { Comida, "\"mata_fome\": 0.7, ", "", "Bread", "falta o campo obrigatório \"comida.mata_fome\"" },
            new[] { Comida, "\"estraga\": 0.5, \"so_no_frio\"", "\"so_no_frio\"", "Milk", "\"so_no_frio\" só vale no que estraga" },
        };

        [Test]
        public void CadaErro_DizArquivoLinhaEId([ValueSource(nameof(Erros))] string[] e)
        {
            SheetReport report = SheetLibrary.Check(Trocar(e[0], e[1], e[2], out int linha), out _);
            Assert.IsFalse(report.Ok, "a ficha errada não pode entrar");
            foreach (SheetIssue i in report.Errors)
                if (i.Text.Contains(e[4]) && i.Id == e[3])
                {
                    Assert.AreEqual(e[0], i.File);
                    // A falta de um campo aponta a chave que abre a ficha (ou o objeto), que pode estar uma linha acima.
                    if (e[4].StartsWith("falta o campo")) Assert.That(i.Line, Is.InRange(linha - 1, linha), i.ToString());
                    else Assert.AreEqual(linha, i.Line, i.ToString());
                    return;
                }
            Assert.Fail($"esperava \"{e[4]}\" em {e[3]}, e veio:\n{report.Text()}");
        }

        [Test]
        public void NomeDoCodigoSemFicha_EhErro()
        {
            // O arquivo inteiro fora: cada nome que estava nele é cobrado.
            List<(string File, string Text)> files = Jogo();
            files.RemoveAll(f => f.File == Corpo);
            SheetReport report = SheetLibrary.Check(files, out _);
            StringAssert.Contains("pensamentos/, Hungry: falta a ficha de pensamento deste nome do código", report.Text());
        }

        [Test]
        public void AsFichasDeCadaArquivo_EstaoEmOrdemAlfabetica()
        {
            // Dois ramos que acrescentam fichas escrevem em pontos diferentes do arquivo.
            SheetReport report = SheetLibrary.Check(Jogo(), out SheetSet set);
            Assert.IsTrue(report.Ok, report.Text());
            foreach (SheetDomain d in SheetLibrary.Domains)
            {
                if (d.Name == "combate") continue;
                foreach (SheetKind k in d.Kinds)
                {
                    var last = new Dictionary<string, Sheet>();
                    foreach (Sheet s in set.All(k.Name)) // em ordem de id
                    {
                        if (last.TryGetValue(s.File, out Sheet before)) Assert.Greater(s.Line, before.Line, $"{s.File}: {s.Id} vem depois de {before.Id}");
                        last[s.File] = s;
                    }
                }
            }
        }

        [Test]
        public void MudarOHumorNaFicha_ERecarregar_MudaOJogoAberto()
        {
            Assert.AreEqual(-10, Thoughts.Value(ThoughtKind.Hungry));
            Assert.IsTrue(SheetLibrary.Use(Trocar(Corpo, "\"nome\": \"Com fome\", \"humor\": -10", "\"nome\": \"Morto de fome\", \"humor\": -12", out _), out SheetReport report), report.Text());
            Assert.AreEqual((-12, "Morto de fome"), ((int)Thoughts.Value(ThoughtKind.Hungry), Thoughts.Name(ThoughtKind.Hungry)));
            Assert.IsFalse(SheetLibrary.Use(Trocar(Corpo, "\"humor\": -10", "\"humor\": 500", out _), out _));
            Assert.AreEqual(-12, Thoughts.Value(ThoughtKind.Hungry), "com erro, fica o que estava");
        }

        [Test]
        public void MudarOPrecoNaFicha_ERecarregar_MudaOJogoAberto()
        {
            Assert.AreEqual(260, ItemCatalog.Value(Item.StarBlade));
            Assert.IsTrue(SheetLibrary.Use(Trocar(Armas, "\"valor\": 260", "\"valor\": 300", out _), out SheetReport report), report.Text());
            Assert.AreEqual(300, ItemCatalog.Value(Item.StarBlade));
        }

        [Test]
        public void OPensamentoNenhum_NaoDizNadaNemPesa()
        {
            Assert.AreEqual(("", "", 0, 0f), (Thoughts.Name(ThoughtKind.None), Thoughts.Comment(ThoughtKind.None), (int)Thoughts.Value(ThoughtKind.None), Thoughts.DurationDays(ThoughtKind.None)));
            // O decreto dura o que a ficha do pensamento diz que ele dura.
            Assert.AreEqual(GovernmentRules.DecreeDays, Thoughts.DurationDays(ThoughtKind.HardDecree));
            Assert.AreEqual(GovernmentRules.DecreeDays, Thoughts.DurationDays(ThoughtKind.RoyalFeast));
        }
    }
}
