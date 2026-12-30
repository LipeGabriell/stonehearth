using System.Collections.Generic;
using Hearth.Sheets;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-6, 4.6: o retrato dos animais. Os números e nomes que estavam em listas no código em 26/12, copiados à
    /// mão, comparados com as fichas. Quem mudar um valor na ficha de propósito muda aqui a linha dele.
    /// </summary>
    public class AnimaisTests
    {
        [TearDown]
        public void DeVoltaAoJogo() => SheetLibrary.Reload(out _);

        /// <summary>galinha, ovelha, gado, cabra.</summary>
        static readonly AnimalKind[] Todos = { AnimalKind.Hen, AnimalKind.Sheep, AnimalKind.Cattle, AnimalKind.Goat };

        static void Iguais<T>(string what, System.Func<AnimalKind, T> now, params T[] before)
        {
            for (int i = 0; i < Todos.Length; i++) Assert.AreEqual(before[i], now(Todos[i]), $"{what}, {Todos[i]}");
        }

        [Test]
        public void OsNumerosDaCriacao_SaoOsDeAntes()
        {
            Assert.AreEqual(Todos.Length, System.Enum.GetValues(typeof(AnimalKind)).Length);
            Iguais("dias por cria", HerdRules.DaysPerYoung, 4, 6, 10, 6);
            Iguais("dias até crescer", HerdRules.DaysToGrow, 3, 5, 8, 5);
            Iguais("células por cabeça", HerdRules.CellsPerHead, 4, 8, 12, 8);
            Iguais("menor lado", HerdRules.SmallestSide, 2, 2, 4, 2);
            Iguais("compra", HerdRules.BuyPrice, 15, 40, 120, 40);
            Iguais("venda", HerdRules.SellPrice, 6, 18, 54, 18);
            Iguais("abate", HerdRules.Slaughter, new int2(1, 0), new int2(3, 0), new int2(4, 2), new int2(3, 0));
            Iguais("células de pasto", HerdRules.GrazeCells, 0, 1, 2, 1);
            Iguais("grão por dia", HerdRules.GrainPerDay, 1, 1, 2, 1);
            Iguais("capim do frio", k => HerdRules.Grazes(k, BlockIds.ColdGrass), false, false, false, true);
            Iguais("capim", k => HerdRules.Grazes(k, BlockIds.Grass) && HerdRules.Grazes(k, BlockIds.GrassDark) && !HerdRules.Grazes(k, BlockIds.Dirt), true, true, true, true);
            Iguais("vida", k => AnimalSheets.Of(k).Health, 0f, 0f, HerdRules.OxHealth, 0f);
            Iguais("pelagens", HerdRules.Coats, 0, 0, 3, 0);
            Iguais("choco", k => AnimalSheets.Of(k).NeedsBrood, true, false, false, false);
            Iguais("macho que trabalha", k => AnimalSheets.Of(k).MaleWorks, false, false, true, false);
            Iguais("o que dá", k => AnimalSheets.Of(k).Yield, AnimalYield.Lays, AnimalYield.Fleece, AnimalYield.Milk, AnimalYield.None);
            Iguais("ligada", k => AnimalSheets.Of(k).On, true, true, true, false);
            Iguais("quem cuida", k => AnimalSheets.Of(k).Keeper, Profession.Farmer, Profession.Shepherd, Profession.Shepherd, Profession.Shepherd);
            Assert.AreEqual(Item.Egg, AnimalSheets.Of(AnimalKind.Hen).Product);
            Assert.AreEqual(Item.Wool, AnimalSheets.Of(AnimalKind.Sheep).Product);
            Assert.AreEqual(Item.Milk, AnimalSheets.Of(AnimalKind.Cattle).Product);
        }

        [Test]
        public void OsNomesEDesenhosDaCriacao_SaoOsDeAntes()
        {
            Iguais("cercado", k => AnimalSheets.Of(k).PenName, "Galinheiro", "Pasto", "Pasto de gado", "Pasto de cabras");
            Iguais("fêmea", k => AnimalSheets.Of(k).Female.Name, "Galinha", "Ovelha", "Vaca", "Cabra");
            Iguais("macho", k => AnimalSheets.Of(k).Male.Name, "Galo", "Carneiro", "Boi", "Bode");
            Iguais("filhote", k => AnimalSheets.Of(k).Young.Name, "Pinto", "Cordeiro", "Bezerro", "Cabrito");
            Iguais("um", k => AnimalSheets.Of(k).Noun.Count(1), "1 galinha", "1 ovelha", "1 bovino", "1 cabra");
            Iguais("vários", k => AnimalSheets.Of(k).Noun.Count(3), "3 galinhas", "3 ovelhas", "3 bovinos", "3 cabras");
            Iguais("fêmeas", k => AnimalSheets.Of(k).Female.Count(2), "2 galinhas", "2 fêmeas", "2 vacas", "2 fêmeas");
            Iguais("machos", k => AnimalSheets.Of(k).Male.Count(1), "1 galo", "1 macho", "1 boi", "1 macho");
            Iguais("a doença", k => AnimalSheets.Of(k).Noun.AtStart, "Uma galinha", "Uma ovelha", "Uma cabeça de gado", "Uma cabra");
            Iguais("o modelo", k => AnimalSheets.Of(k).Model, "animals/chicken", "animals/sheep", "animals/sheep", "animals/sheep");
            Iguais("a escala", k => AnimalSheets.Of(k).Scale, 0.5f, 1f, 1.6f, 1f);
            Iguais("o ícone", k => AnimalSheets.Of(k).Icon, "icons/galinha", "icons/ovelha", "icons/ovelha", "icons/ovelha");
        }

        static string Linha(PetSpecies s) => System.FormattableString.Invariant(
            $"{s.Id}|{s.Name}|{s.OneOf}|{s.On}|{s.From}|{s.Variant}|{s.AnyVariant}|{s.Food}|{s.EatEveryDays}|{s.Speed}|{s.Gap}|{s.PlayMood}|{s.SleepBonus}|{s.MourningCutDays}|{s.AdoptSeconds}|{s.AdoptChance}|{s.AdoptTries}|{s.Adopter}|{s.AdopterLevel}|{s.PerOwner}|{s.Flees}|{s.Prey}|{s.Fights}|{s.JoinsHunt}|{s.EatsKill}|{s.Art}");

        [Test]
        public void OsMascotes_SaoOsDeAntes()
        {
            string[] before =
            {
                "Rabbit|coelho|um coelho|True|Rabbit|0|False|Vegetal|2|2.6|1.5|6|0.1|1|10|0.5|3|AnyAdult|0|1|True|True|False|False|False|rabbit",
                "SnowHare|lebre-das-neves|uma lebre-das-neves|True|Rabbit|1|False|Vegetal|2|2.8|1.5|6|0.1|1|10|0.4|3|AnyAdult|0|1|True|True|False|False|False|rabbit",
                "Wolf|lobo|um lobo|True|Wolf|0|True|Meat|1|3|2|6|0.1|1|6|1|1|Trapper|2|3|False|False|True|True|True|wolf",
                "Fox|raposa|uma raposa|False|Rabbit|255|False|Meat|2|3|1.5|6|0.1|1|10|0.35|3|AnyAdult|0|1|True|True|False|False|False|fox",
                "WildCat|gato-do-mato|um gato-do-mato|False|Rabbit|255|False|Meat|2|2.8|1.5|6|0.1|1|10|0.3|3|AnyAdult|0|1|True|True|False|False|False|wildcat",
            };
            var now = new List<string>();
            foreach (PetSpecies s in PetRules.Species) now.Add(Linha(s));
            CollectionAssert.AreEqual(before, now);
        }

        /// <summary>Tirar uma ficha, ou errar um campo, diz o arquivo e o id; e a ficha mudada muda o jogo.</summary>
        [Test]
        public void FichaFaltando_OuErrada_NaoEntra_EMudarAFicha_MudaOJogo()
        {
            const string file = "animais/criacao.json";
            List<(string File, string Text)> With(string from, string to)
            {
                List<(string File, string Text)> all = SheetLibrary.ReadFolder(SheetLibrary.Folder);
                int i = all.FindIndex(f => f.File == file);
                Assert.IsTrue(all[i].Text.Contains(from), from);
                all[i] = (file, all[i].Text.Replace(from, to));
                return all;
            }
            Assert.IsFalse(SheetLibrary.Use(With("\"id\": \"Sheep\"", "\"id\": \"Shep\""), out SheetReport report));
            StringAssert.Contains("Você quis dizer \"Sheep\"?", report.Text());
            string goat = SheetLibrary.ReadFolder(SheetLibrary.Folder).Find(f => f.File == file).Text;
            goat = goat.Substring(goat.IndexOf("{ \"id\": \"Goat\"", System.StringComparison.Ordinal));
            goat = goat.Substring(0, goat.IndexOf("{ \"id\": \"Hen\"", System.StringComparison.Ordinal));
            Assert.IsFalse(SheetLibrary.Use(With(goat, ""), out report));
            StringAssert.Contains("Goat: falta a ficha de animal de criação", report.Text());
            Assert.IsFalse(SheetLibrary.Use(With("\"celulas\": 12, ", ""), out report));
            StringAssert.Contains("cercado.celulas", report.Text());
            Assert.AreEqual(120, HerdRules.BuyPrice(AnimalKind.Cattle), "com erro, ficam as que estavam");
            Assert.IsTrue(SheetLibrary.Use(With("\"compra\": 120", "\"compra\": 90"), out report), report.Text());
            Assert.AreEqual(90, HerdRules.BuyPrice(AnimalKind.Cattle));
        }
    }
}
