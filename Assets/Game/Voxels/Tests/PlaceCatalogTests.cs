using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// A varredura de acesso: toda peça e todo bloco com custo tem de estar num menu do jogo (o menu
    /// desenha de <see cref="PlaceCatalog"/>), ou numa lista de exceções com o porquê. É o que impede
    /// uma receita nova de ficar sem botão.
    /// </summary>
    public class PlaceCatalogTests
    {
        static HashSet<PartKind> InMenu()
        {
            var kinds = new HashSet<PartKind>();
            for (int c = 0; c < PlaceCatalog.Categories.Length; c++)
                foreach (PartKind k in PlaceCatalog.All(c)) Assert.IsTrue(kinds.Add(k), $"{k} aparece em dois grupos do Colocar");
            return kinds;
        }

        [Test]
        public void EveryPart_IsInThePlaceMenu_OrSaysWhyNot()
        {
            HashSet<PartKind> menu = InMenu();
            var lost = new List<string>();
            foreach (PartKind kind in System.Enum.GetValues(typeof(PartKind)))
            {
                bool excused = PlaceCatalog.NotInMenu.TryGetValue(kind, out string why);
                Assert.IsFalse(excused && menu.Contains(kind), $"{kind} está no menu e também nas exceções");
                if (excused) Assert.IsNotEmpty(why, $"{kind}: exceção sem motivo");
                if (!excused && !menu.Contains(kind))
                    lost.Add($"{kind} ({PartCatalog.Name(kind)}, custa {ItemCatalog.CountName(ObjectCosts.For(kind).Cost1, ObjectCosts.For(kind).Need1)})");
            }
            Assert.IsEmpty(lost, "peças que nenhum menu coloca: " + string.Join("; ", lost));
        }

        /// <summary>Todo móvel que uma receita faz é o custo de alguma peça do menu.</summary>
        [Test]
        public void EveryPieceARecipeMakes_CanBePlaced()
        {
            var used = new HashSet<Item>();
            foreach (PartKind k in InMenu())
            {
                ObjectBuild b = ObjectCosts.For(k);
                used.Add(b.Cost1);
                if (b.Need2 > 0) used.Add(b.Cost2);
            }
            foreach (RecipeDef r in Recipes.All)
                if (ItemCatalog.IsFurniture(r.Out)) Assert.IsTrue(used.Contains(r.Out), $"{r.Name}: se faz e nenhuma peça do menu a usa");
        }

        [Test]
        public void EveryBlockWithACost_IsAMaterialOfTheBuildMenu_OrSaysWhyNot()
        {
            var offered = new HashSet<ushort>();
            foreach (var list in new[] { PlaceCatalog.Walls, PlaceCatalog.Floors, PlaceCatalog.Covers, PlaceCatalog.Blocks })
                foreach (var m in list)
                {
                    offered.Add(m.block);
                    if (m.block != 0 && m.block != BlockIds.Air) Assert.IsTrue(Colony.CostOf(m.block, out _), $"{m.name}: material sem custo");
                }
            var lost = new List<string>();
            for (int b = 1; b <= 1024; b++)
            {
                if (!Colony.CostOf((ushort)b, out Item item)) continue;
                bool excused = PlaceCatalog.NotAMaterial.TryGetValue((ushort)b, out string why);
                Assert.IsFalse(excused && offered.Contains((ushort)b), $"bloco {b}: no menu e nas exceções");
                if (excused) Assert.IsNotEmpty(why, $"bloco {b}: exceção sem motivo");
                if (!excused && !offered.Contains((ushort)b)) lost.Add($"bloco {b} (custa {ItemCatalog.Name(item)})");
            }
            Assert.IsEmpty(lost, "blocos com custo que nenhuma ferramenta põe: " + string.Join("; ", lost));
        }

        /// <summary>H4-5 e H4-6: obsidiana e madeira ancestral entre as paredes, os pisos e os blocos; e o
        /// estilo de peça que custa madeira ancestral tem a escolha no menu.</summary>
        [Test]
        public void ObsidianAndAncientWood_AreOffered_WhereverTheyCost()
        {
            foreach (ushort b in new[] { BlockIds.Obsidian, BlockIds.AncientPlanks })
                foreach (var list in new[] { PlaceCatalog.Walls, PlaceCatalog.Floors, PlaceCatalog.Blocks })
                    Assert.IsTrue(System.Array.Exists(list, m => m.block == b), $"bloco {b}");
            foreach (PartKind kind in System.Enum.GetValues(typeof(PartKind)))
                for (int style = 0; style < 256; style++)
                {
                    ObjectBuild b = ObjectCosts.For(kind, (byte)style);
                    if (b.Cost1 == Item.AncientLog || (b.Need2 > 0 && b.Cost2 == Item.AncientLog))
                        Assert.IsTrue(PlaceCatalog.AncientChoice(kind), $"{kind}, estilo {style}");
                }
            Assert.AreEqual(Item.AncientLog, ObjectCosts.For(PartKind.Gate, PartStyles.Ancient(0)).Cost1);
        }
    }
}
