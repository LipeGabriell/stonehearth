using System.Collections.Generic;
using Hearth.Sheets;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-6: as fichas de conteúdo (pensamentos...). O que elas dizem é conferido pelo retrato
    /// (CatalogosTests); aqui, os erros que o conferidor pega e a recarga com o jogo aberto.
    /// </summary>
    public class FichasDeConteudoTests
    {
        const string Corpo = "pensamentos/corpo.json", Comida = "itens/comida.json", Armas = "itens/armas.json", Ferreiro = "receitas/ferreiro.json", Alquimista = "receitas/alquimista.json";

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
            new[] { Ferreiro, "\"IronBar\": 3, \"Log\": 1", "\"IronBarr\": 3, \"Log\": 1", "espada-de-ferro", "\"usa\" não conhece \"IronBarr\". Você quis dizer \"IronBar\"?" },
            new[] { Ferreiro, "\"IronBar\": 3, \"Log\": 1", "\"IronBar\": 3, \"Log\": 1, \"Coal\": 1", "espada-de-ferro", "\"usa\" tem 3 materiais, e uma receita pede um ou dois" },
            new[] { Ferreiro, "\"IronBar\": 3, \"Log\": 1", "\"IronBar\": 2.5, \"Log\": 1", "espada-de-ferro", "\"IronBar\" espera um número inteiro" },
            new[] { Ferreiro, "\"IronBar\": 3, \"Log\": 1", "\"IronBar\": 0, \"Log\": 1", "espada-de-ferro", "\"usa.IronBar\" é 0, e o menor valor é 1" },
            new[] { Ferreiro, "\"IronBar\": 3, \"Log\": 1", "\"IronBar\": 3, \"Relic\": 1", "espada-de-ferro", "nenhuma receita faz Relic, e a ficha dele não diz de onde vem" },
            new[] { Ferreiro, "\"faz\": { \"Sword\": 1 }", "\"faz\": { \"Sword\": 1, \"Axe\": 1 }", "espada-de-ferro", "\"faz\" tem 2 itens, e uma receita faz um" },
            new[] { Alquimista, "\"bruxa:Antidote\"", "\"bruxo:Antidote\"", "antidoto", "\"liberada_por\": não conhece \"bruxo\"" },
            new[] { Alquimista, "\"bruxa:Antidote\"", "\"bruxa:Sword\"", "antidoto", "\"bruxa:\" espera um destes: Antidote, RepellentIncense, BladePoison, BloodTonic" },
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
        public void UmaReceitaNova_VaiParaOFim_EQuemJaTinhaNumeroFicaComEle()
        {
            int espada = Recipes.IndexOf("espada-de-ferro"), quantas = Recipes.All.Length;
            Assert.GreaterOrEqual(espada, 0);
            Assert.AreEqual(-1, Recipes.IndexOf("nao-existe"));
            try
            {
                // A espada muda de tempo e vai para o começo da lista; entra uma receita nova, sem ordem. Um
                // pedido aberto cita a receita pelo número: ele não pode passar a ser outra.
                List<(string File, string Text)> files = Trocar(Ferreiro, "{ \"id\": \"espada-de-ferro\"", "{ \"id\": \"adaga\", \"nome\": \"Adaga\", \"oficio\": \"Smith\", \"oficina\": \"Anvil\", \"usa\": { \"IronBar\": 1 }, \"faz\": { \"Sword\": 1 }, \"segundos\": 9 },\n  { \"id\": \"espada-de-ferro\"", out _);
                int i = files.FindIndex(f => f.File == Ferreiro), at = files[i].Text.IndexOf("\"id\": \"espada-de-ferro\""), ordem = files[i].Text.IndexOf("\"ordem\": ", at);
                files[i] = (Ferreiro, files[i].Text.Substring(0, ordem) + "\"ordem\": 0" + files[i].Text.Substring(files[i].Text.IndexOf(',', ordem)));
                Assert.IsTrue(SheetLibrary.Use(files, out SheetReport report), report.Text());
                Assert.AreEqual(espada, Recipes.IndexOf("espada-de-ferro"));
                Assert.AreEqual(quantas, Recipes.IndexOf("adaga"), "a nova vai para o fim");
                Assert.AreEqual((9f, 1, Item.Log, 0), (Recipes.All[quantas].Seconds, Recipes.All[quantas].N1, Recipes.All[quantas].In2, Recipes.All[quantas].N2));
                // A ficha que sai com o jogo aberto deixa a receita no lugar até ele abrir de novo.
                Assert.IsTrue(SheetLibrary.Reload(out report), report.Text());
                Assert.AreEqual(quantas, Recipes.IndexOf("adaga"));
                StringAssert.Contains("A receita adaga não tem mais ficha", report.Text());
            }
            finally { RecipeSheets.Forget(); SheetLibrary.Reload(out _); }
            Assert.AreEqual(quantas, Recipes.All.Length);
            Assert.AreEqual(espada, Recipes.IndexOf("espada-de-ferro"));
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

    /// <summary>BASE-6, I3: o que cada tranca de receita diz ao jogador, com ela fechada e aberta, igual a antes das fichas.</summary>
    public class ReceitasTrancadasTests
    {
        [Test]
        public void CadaReceitaTrancada_DizOMesmoMotivoDeAntes()
        {
            using var world = new World("Receitas");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            var fechadas = new Dictionary<string, int>();
            for (int tabuas = 0; tabuas <= 6; tabuas += 6)
            {
                if (tabuas > 0) { DeepFinds f = DeepKnowledge.Of(em); f.TabletsIn = (byte)tabuas; DeepKnowledge.Set(em, f); }
                for (int i = 0; i < Recipes.All.Length; i++)
                {
                    RecipeDef r = Recipes.All[i];
                    var pede = new List<string>();
                    foreach (RecipeLock k in r.Locks) pede.Add(RecipeLocks.Text(k));
                    string tabua = pede.Find(k => k.StartsWith("tabua:"));
                    string porque = tabuas == 0 && tabua != null ? $"pede a {DeepKnowledge.Name(SheetNames<Knowledge>.Of(tabua.Substring(6))).ToLowerInvariant()}, de uma ruína"
                        : pede.Exists(k => k.StartsWith("espirito:")) ? "o espírito da floresta ainda não a ensinou"
                        : pede.Exists(k => k.StartsWith("bruxa:")) ? "só a bruxa do brejo ensina esta receita"
                        : pede.Contains("meteoros") ? "só depois de uma chuva de meteoros"
                        : pede.Exists(k => k.StartsWith("origem:") && k != "origem:" + ColonyOrigin.Of(em)) ? "é uma receita de outra origem" : null;
                    Assert.AreEqual(porque == null, Recipes.ForVillage(em, i), r.Id);
                    if (porque == null) StringAssert.StartsWith("precisa de um", Recipes.Missing(em, i), $"{r.Id}: só falta quem a faça");
                    else { Assert.AreEqual(porque, Recipes.Missing(em, i), r.Id); fechadas[porque] = fechadas.TryGetValue(porque, out int n) ? n + 1 : 1; }
                }
            }
            Assert.GreaterOrEqual(fechadas.Count, 9, "todas as trancas apareceram: " + string.Join("; ", fechadas.Keys));
        }
    }
}
