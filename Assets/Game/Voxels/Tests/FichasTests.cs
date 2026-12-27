using System.Collections.Generic;
using System.IO;
using Hearth.Fighting;
using Hearth.Sheets;
using NUnit.Framework;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-5, fase 1, lote 1: as fichas do jogo carregam sem erro, e cada jeito de errar uma ficha vira
    /// uma mensagem com arquivo, linha e id. Os erros são feitos em cópias das fichas de verdade, na memória.
    /// </summary>
    public class FichasTests
    {
        const string Rei = "combate/bancada/javali-rei.json", Boneco = "combate/bancada/boneco.json", Lados = "combate/lados.json";

        static List<(string File, string Text)> Jogo() => SheetLibrary.ReadFolder(SheetLibrary.Folder);

        /// <summary>As fichas do jogo com um trecho trocado num arquivo; devolve a linha do trecho.</summary>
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

        static SheetReport Conferir(List<(string File, string Text)> files) => SheetLibrary.Check(files, out _);

        [TearDown]
        public void DeVoltaAoJogo() => SheetLibrary.Reload(out _);

        [Test]
        public void AsFichasDoJogo_EntramSemErro_EOLeiaMeEstaEmDia()
        {
            Assert.IsTrue(SheetLibrary.Reload(out SheetReport report), report.Text());
            UnityEngine.Debug.Log("[Fichas] " + report.Text());
            Assert.IsEmpty(report.Warnings, report.Text());
            foreach (SheetDomain d in SheetLibrary.Domains)
            {
                string novo = SheetReadme.Write(d), path = Path.Combine(SheetLibrary.Folder, d.Name, "LEIA-ME.md");
                string velho = File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : "";
                if (velho == novo) continue;
                string pasta = System.Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR") ?? Path.GetTempPath();
                File.WriteAllText(Path.Combine(pasta, $"LEIA-ME-{d.Name}.md"), novo);
                Assert.Fail($"{path} não está em dia com os desenhos; o texto novo está em {pasta}");
            }
        }

        /// <summary>Cada erro: arquivo, o que trocar, por quê, o id que a mensagem cita, um pedaço dela.</summary>
        static readonly string[][] Erros =
        {
            new[] { Rei, "\"recarga\": 12", "\"recarda\": 12", "javali-rei.investida", "campo desconhecido \"recarda\" em golpe. Você quis dizer \"recarga\"?" },
            new[] { Rei, "\"vida\": 160, ", "", "javali-rei", "falta o campo obrigatório \"vida\"" },
            new[] { Rei, "\"comprimento\": 10, ", "", "javali-rei.investida", "falta o campo obrigatório \"forma.comprimento\"" },
            new[] { Rei, "\"javali-rei.presas\", \"javali-rei.investida\"", "\"javali-rei.presa\", \"javali-rei.investida\"", "javali-rei", "não existe golpe \"javali-rei.presa\". Você quis dizer \"javali-rei.presas\"?" },
            new[] { Rei, "\"estado\": \"atordoado\"", "\"estado\": \"tonto-demais\"", "javali-rei.investida", "não existe estado \"tonto-demais\"" },
            new[] { Rei, "\"ficha\": \"javali-de-treino\"", "\"ficha\": \"javali-de-musga\"", "javali-rei.chamado", "não existe lutador \"javali-de-musga\". Você quis dizer \"javali-de-musgo\"?" },
            new[] { Rei, "\"ficha\": \"javali-de-treino\"", "\"ficha\": \"javali-rei\"", "javali-rei", "a invocação volta a ele mesmo" },
            new[] { Rei, "\"raio\": 6, \"teto\": 2", "\"raio\": 6", "javali-rei.chamado", "falta o campo obrigatório \"efeitos.teto\"" },
            new[] { Rei, "\"item\": \"Meat\"", "\"item\": \"Meet\"", "javali-rei", "não conhece \"Meet\". Você quis dizer \"Meat\"?" },
            new[] { Rei, "\"lado\": \"feras\"", "\"lado\": \"fera\"", "javali-rei", "não existe lado \"fera\". Você quis dizer \"feras\"?" },
            new[] { Rei, "\"cerebro\": \"territorio\"", "\"cerebro\": \"teritorio\"", "javali-rei", "Você quis dizer \"territorio\"?" },
            new[] { Rei, "\"tipo\": \"linha\"", "\"tipo\": \"lina\"", "javali-rei.investida", "\"forma.tipo\" não conhece \"lina\". Você quis dizer \"linha\"?" },
            new[] { Rei, "\"defesa\": 2,", "\"defesa\": -2,", "javali-rei", "\"defesa\" é -2, e o menor valor é 0" },
            new[] { Rei, "\"defesa\": 2,", "\"defesa\": NaN,", "", "NaN e infinito não são números de ficha" },
            new[] { Rei, "\"defesa\": 2,", "\"defesa\": \"dois\",", "javali-rei", "\"defesa\" espera um número, e há o texto \"dois\"" },
            new[] { Rei, "\"segundos\": 1.5", "\"segundos\": 0", "javali-rei.investida", "\"aviso.segundos\" é 0, e tem de ser maior que 0" },
            new[] { Rei, "\"recarga\": 1.5,", "", "javali-rei.presas", "sem recarga, o golpe sairia a cada quadro" },
            new[] { Rei, "\"n\": 2, ", "\"n\": 2.5, ", "javali-rei.chamado", "espera um número inteiro" },
            new[] { Rei, "\"id\": \"javali-rei\"", "\"id\": \"Javali-Rei\"", "Javali-Rei", "use só letras minúsculas sem acento" },
            new[] { Rei, "\"id\": \"javali-rei\"", "\"id\": \"javalí-rei\"", "javalí-rei", "use só letras minúsculas sem acento" },
            new[] { Rei, "\"id\": \"javali-rei\"", "\"id\": \"boneco\"", "boneco", "já existe lutador com este id" },
            new[] { Rei, "\"vida\": 160,", "\"vida\": 160, \"vida\": 170,", "", "o campo \"vida\" aparece duas vezes" },
            new[] { Rei, "\"vida\": 160,", "\"vida\": 160 ", "", "falta uma vírgula" },
            new[] { Rei, "\"peso\": 1.5 }", "\"peso\": 1.5, }", "", "sobrou uma vírgula antes de fechar" },
            new[] { Rei, "\"vida\": 160,", "\"vida\": 160, // muita", "", "JSON não tem comentário" },
            new[] { Rei, "\"modelo\": \"javali-de-musgo\"", "\"herdado\": { \"defesa_do_alvo\": 1 }", "javali-rei", "ficha nova não pode ter o bloco \"herdado\"" },
            new[] { Rei, "\"natureza\": \"vivo\"", "\"base\": \"nao-existe\"", "javali-rei", "a base \"nao-existe\" não existe" },
            new[] { Rei, "\"natureza\": \"vivo\"", "\"base\": \"javali-rei\"", "javali-rei", "a herança anda em círculo" },
            new[] { Lados, "\"orcs\": \"ataca\"", "\"orcs\": \"atacar\"", "vila", "\"trata.orcs\" não conhece \"atacar\". Você quis dizer \"ataca\"?" },
            new[] { Lados, "\"orcs\": \"ataca\"", "\"orks\": \"ataca\"", "vila", "não existe lado \"orks\". Você quis dizer \"orcs\"?" },
        };

        [Test]
        public void CadaErro_DizArquivoLinhaEId([ValueSource(nameof(Erros))] string[] e)
        {
            SheetReport report = Conferir(Trocar(e[0], e[1], e[2], out int linha));
            Assert.IsFalse(report.Ok, "a ficha errada não pode entrar");
            string todos = report.Text();
            UnityEngine.Debug.Log("[Conferidor] " + todos);
            foreach (SheetIssue i in report.Errors)
                if (i.Text.Contains(e[4]) && i.Id == e[3])
                {
                    Assert.AreEqual(e[0], i.File);
                    // A falta de um campo aponta a chave que abre a ficha, que pode estar acima do trecho.
                    if (e[4].StartsWith("falta o campo")) Assert.That(i.Line, Is.InRange(1, linha + 1), i.ToString());
                    else if (!e[4].StartsWith("falta uma") && !e[4].StartsWith("a invocação") && !e[4].StartsWith("sem recarga")) Assert.AreEqual(linha, i.Line, i.ToString());
                    StringAssert.StartsWith(e[0] + ", linha ", i.ToString());
                    return;
                }
            Assert.Fail($"esperava \"{e[4]}\" em {e[3]}, e veio:\n{todos}");
        }

        [Test]
        public void VariosErros_SaemDeUmaVez()
        {
            List<(string File, string Text)> files = Trocar(Rei, "\"defesa\": 2,", "\"defesa\": -2, \"forsa\": 3,", out _);
            int i = files.FindIndex(f => f.File == Boneco);
            files[i] = (Boneco, files[i].Text.Replace("\"raio\": 6 }", "\"raio\": 0 }"));
            SheetReport report = Conferir(files);
            Assert.AreEqual(3, report.Errors.Count, report.Text());
            StringAssert.Contains("3 erros:", report.Text());
        }

        [Test]
        public void Avisos_NaoImpedem_EDizemOQue()
        {
            SheetReport Um(string de, string para) => Conferir(Trocar(Rei, de, para, out _));
            SheetReport r = Um("\"vida\": 160", "\"vida\": 5000");
            Assert.IsTrue(r.Ok);
            StringAssert.Contains("vida 5000, fora de 1 a 2000", r.Text());
            StringAssert.Contains("ataque 30, acima de 20", Um("\"ataque\": 4", "\"ataque\": 30").Text());
            StringAssert.Contains("tira", Um("\"peso\": 1.5", "\"peso\": 9").Text(), "golpe forte sem aviso");
            StringAssert.Contains("nenhum lutador, camada ou fase usa este golpe", Um("\"golpes\": [\"javali-rei.presas\", ", "\"golpes\": [").Text());
            StringAssert.Contains("não há som \"nao-existe\"", Um("\"som\": \"mine\"", "\"som\": \"nao-existe\"").Text());
            StringAssert.Contains("menos que o raio do corpo", Um("\"alcance\": 2.6", "\"alcance\": 0.5").Text());
        }

        [Test]
        public void Heranca_TrocaSoOEscrito_EGuardaDeOndeVeio()
        {
            List<(string File, string Text)> files = Jogo();
            files.Add(("combate/bancada/filhote.json", "[\n{ \"id\": \"filhote\", \"base\": \"javali-de-treino\", \"nome\": \"Filhote\", \"vida\": 9,\n  \"corpo\": { \"passo\": 4 } },\n{ \"id\": \"filhote-bravo\", \"base\": \"filhote\", \"ataque\": 5 }\n]"));
            SheetReport report = SheetLibrary.Check(files, out SheetSet set);
            Assert.IsTrue(report.Ok, report.Text());
            SheetView v = set.Find(CombatSheets.Fighter, "filhote-bravo").View;
            Assert.AreEqual("Filhote", v.Str("nome"));
            Assert.AreEqual(9f, v.Num("vida"), "da base do meio");
            Assert.AreEqual(5f, v.Num("ataque"), "dela");
            Assert.AreEqual(1f, v.Num("defesa"), "da base de baixo");
            Assert.AreEqual(4f, v.Sub("corpo").Num("passo"));
            Assert.AreEqual(0.4f, v.Sub("corpo").Num("raio"), 1e-6f, "o objeto junta campo a campo");
            Assert.AreEqual("combate/bancada/javali-de-treino.json", v.Node.Get("defesa").File);
            Assert.AreEqual(("combate/bancada/filhote.json", 2), (v.Node.Get("vida").File, v.Node.Get("vida").Line));
            Assert.AreEqual("filhote", set.Find(CombatSheets.Fighter, "filhote-bravo").Base.Id);
            Assert.AreEqual(1, new List<string>(v.Strs("golpes")).Count, "usa o golpe da base, sem repetir a definição");
            // Três níveis não.
            files.Add(("combate/bancada/neto.json", "[{ \"id\": \"neto\", \"base\": \"filhote-bravo\", \"vida\": 3 }]"));
            StringAssert.Contains("são 3 níveis de herança", Conferir(files).Text());
        }

        [Test]
        public void OsIndices_NaoDependemDaOrdemDosArquivos_EOTextoVoltaDoIndice()
        {
            List<(string File, string Text)> files = Jogo();
            SheetLibrary.Check(files, out SheetSet a);
            files.Reverse();
            SheetLibrary.Check(files, out SheetSet b);
            foreach (string kind in new[] { CombatSheets.Fighter, CombatSheets.Strike, CombatSheets.State, CombatSheets.Side })
            {
                CollectionAssert.AreEqual(a.Ids(kind), b.Ids(kind), kind);
                foreach (Sheet s in a.All(kind)) { Assert.AreEqual(s.Id, b.IdOf(kind, s.Index)); Assert.AreEqual(s.Index, b.IndexOf(kind, s.Id)); }
            }
            Assert.AreEqual(SheetIds.None, a.IndexOf(CombatSheets.Fighter, "nao-existe"));
            Assert.AreEqual("", a.IdOf(CombatSheets.Fighter, SheetIds.None));
            foreach (string bom in new[] { "rubro", "rubro.mergulho", "elemental-de-gelo", "a1" }) Assert.IsNull(SheetIds.Problem(bom), bom);
            foreach (string ruim in new[] { "", "Rubro", "dragão", "a b", "-a", "a-", "a..b", "a_b" }) Assert.IsNotNull(SheetIds.Problem(ruim), ruim);
        }

        [Test]
        public void RecarregarComErro_MantemAsFichasEmUso_ESemErroTroca()
        {
            Assert.IsTrue(SheetLibrary.Reload(out _));
            int version = CombatSheets.Version;
            ushort rei = CombatSheets.IndexOf(CombatSheets.Fighter, "javali-rei");
            Assert.IsFalse(SheetLibrary.Use(Trocar(Rei, "\"vida\": 160", "\"vida\": \"muita\"", out _), out SheetReport report));
            Assert.AreEqual(1, report.Errors.Count);
            Assert.AreEqual(version, CombatSheets.Version, "nada trocou");
            Assert.AreEqual(160f, CombatSheets.Blob.Value.Fighters[rei].Health);
            Assert.IsTrue(SheetLibrary.Use(Trocar(Rei, "\"largura\": 2", "\"largura\": 6", out _), out report), report.Text());
            Assert.Greater(CombatSheets.Version, version);
            Assert.AreEqual(6f, CombatSheets.Blob.Value.Strikes[CombatSheets.IndexOf(CombatSheets.Strike, "javali-rei.investida")].Width);
        }

        [Test]
        public void OBlob_TemOsNumerosDaFicha_EATabelaDeLadosAceitaACaca()
        {
            Assert.IsTrue(SheetLibrary.Reload(out _));
            ref CombatBlob db = ref CombatSheets.Blob.Value;
            FighterBlob rei = db.Fighters[CombatSheets.IndexOf(CombatSheets.Fighter, "javali-rei")];
            Assert.AreEqual((160f, 4f, 2f, 0.8f, 2.6f), (rei.Health, rei.Attack, rei.Defense, rei.Radius, rei.Pace));
            Assert.AreEqual((14f, 30f, BrainKind.Territory), (rei.TerritoryRadius, rei.ChaseTo, rei.Brain));
            Assert.AreEqual((2, 1, 2), ((int)rei.Strikes.Count, (int)rei.Phases.Count, (int)rei.Drops.Count));
            Assert.AreEqual(-1f, rei.Inherited.TargetDefense, "ficha nova não herda esquisitice");
            StrikeBlob investida = db.Strikes[db.StrikeLists[rei.Strikes.Start + 1]];
            Assert.AreEqual((3f, 10f, 1.5f, 12f), (investida.From, investida.To, investida.Warn, investida.Cooldown));
            Assert.AreEqual((ShapeKind.Line, ShapeCentre.Self, 10f, 2f, 9f), (investida.Shape, investida.Centre, investida.Length, investida.Width, investida.Advance));
            Assert.AreEqual(CombatSheets.IndexOf(CombatSheets.State, "atordoado"), investida.BumpState);
            Assert.AreEqual((EffectKind.Damage, 3f, 0.1f), (db.Effects[investida.Effects.Start].Kind, db.Effects[investida.Effects.Start].Weight, db.Effects[investida.Effects.Start].FallsAt));
            Assert.AreEqual((EffectKind.Push, 3f), (db.Effects[investida.Effects.Start + 1].Kind, db.Effects[investida.Effects.Start + 1].Blocks));
            Assert.AreEqual(0.5f, db.Phases[rei.Phases.Start].HealthAt);
            Assert.AreEqual((ushort)Hearth.Voxels.Construction.Item.Meat, db.Drops[rei.Drops.Start].Item);

            byte Lado(string id) => (byte)CombatSheets.IndexOf(CombatSheets.Side, id);
            Assert.IsTrue(db.Hostile(Lado("vila"), Lado("feras")) && db.Hostile(Lado("feras"), Lado("vila")));
            Assert.IsFalse(db.Hostile(Lado("feras"), Lado("orcs")), "hoje as criaturas se ignoram");
            Assert.IsFalse(db.Hostile(Lado("floresta"), Lado("vila")), "revida contra revida: ninguém começa");
            Assert.IsFalse(db.Hostile(Lado("orcs"), Lado("orcs")), "ninguém contra o próprio lado");
            Assert.IsTrue(db.Hostile(Lado("vizinhos"), Lado("feras")), "quem revida entra na luta de quem ataca");
            // A caça por fome já é uma resposta da tabela, sem ninguém que a use.
            foreach (SheetNode trata in new[] { SheetLibrary.Current.Find(CombatSheets.Side, "feras").Full.Get("trata") })
                foreach (KeyValuePair<string, SheetNode> p in trata.Fields) Assert.AreNotEqual("caca", p.Value.Text);
            Assert.IsTrue(SheetLibrary.Use(Trocar(Lados, "{ \"id\": \"feras\", \"nome\": \"Feras\",\n    \"trata\": {", "{ \"id\": \"feras\", \"nome\": \"Feras\",\n    \"trata\": { \"presas\": \"caca\",", out _), out SheetReport report), report.Text());
            Assert.AreEqual(SideAnswer.Hunts, CombatSheets.Blob.Value.Answer(Lado("feras"), Lado("presas")));
            Assert.IsFalse(CombatSheets.Blob.Value.Hostile(Lado("feras"), Lado("presas")), "caçar não é brigar: quem tem fome decide");
        }
    }
}
