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

        /// <summary>A fogueira da vila não se coloca (sobe por obra), o grupo Marcos saiu com o santuário, e o
        /// troféu da galhada está nos enfeites.</summary>
        [Test]
        public void TheVillageFireIsNotPlaced_TheLandmarksGroupIsGone_AndTheAntlerTrophyIsAnOrnament()
        {
            CollectionAssert.DoesNotContain(PlaceCatalog.Categories, "Marcos");
            Assert.IsFalse(InMenu().Contains(PartKind.VillageHearth));
            StringAssert.Contains("sobe de nível", PlaceCatalog.NotInMenu[PartKind.VillageHearth]);
            CollectionAssert.Contains(PlaceCatalog.All(PlaceCatalog.Ornaments), PartKind.AntlerTrophy);
            CollectionAssert.Contains(PlaceCatalog.All(PlaceCatalog.Furniture), PartKind.Bed);
            CollectionAssert.Contains(PlaceCatalog.All(PlaceCatalog.Engineering), PartKind.WaterWheel);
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

        // ------------------------------------------------------------------ como fazer

        /// <summary>Todo insumo que nenhuma receita faz diz de onde vem, e não manda ao mercado.</summary>
        [Test]
        public void EveryRawInput_SaysWhereItComesFrom()
        {
            foreach (RecipeDef r in Recipes.All)
                foreach (Item item in r.N2 > 0 ? new[] { r.In1, r.In2 } : new[] { r.In1 })
                {
                    if (Recipes.Making(item) >= 0) continue;
                    string hint = ItemSources.Hint(item);
                    Assert.IsNotNull(hint, $"{ItemCatalog.Name(item)} ({r.Name}): sem dica");
                    StringAssert.DoesNotContain("mercado", hint);
                }
        }

        /// <summary>
        /// A primeira ferramenta de cada ofício: todo estoque inicial tem a bancada e o serrote, e do
        /// carpinteiro saem, receita a receita, as ferramentas de todos os outros. Só o serrote pede quem
        /// já é do ofício: a dica diz isso, e não manda ao mercado (nenhum vizinho o vende).
        /// </summary>
        [Test]
        public void TheFirstToolOfEveryTrade_ComesFromTheStartingStock()
        {
            foreach (ColonySetup.StartKit kit in System.Enum.GetValues(typeof(ColonySetup.StartKit)))
            foreach (ColonySetup.Origin origin in System.Enum.GetValues(typeof(ColonySetup.Origin)))
            {
                var have = new HashSet<Item>();
                foreach ((Item item, int count) in ColonySetup.KitContents(kit, origin, out _)) if (count > 0) have.Add(item);
                Assert.IsTrue(have.Contains(Item.Workbench) && have.Contains(Item.Saw), $"{kit}: a bancada e o serrote");
                var trades = new HashSet<Profession> { Profession.Worker };
                for (bool more = true; more;)
                {
                    more = false;
                    for (int p = 1; p < Professions.Count; p++)
                    {
                        var trade = (Profession)p;
                        if (trades.Contains(trade) || !Professions.Tool(trade, out Item tool) || !have.Contains(tool)) continue;
                        more |= trades.Add(trade);
                    }
                    foreach (RecipeDef r in Recipes.All)
                        if (System.Array.TrueForAll(r.Locks, k => !RecipeLocks.Text(k).StartsWith("origem:") || RecipeLocks.Text(k) == "origem:" + origin) && trades.Contains(r.Profession)) more |= have.Add(r.Out);
                }
                for (int p = 1; p < Professions.Count; p++)
                    if (Professions.Tool((Profession)p, out Item tool))
                        Assert.IsTrue(trades.Contains((Profession)p), $"{kit}, {origin}: {Professions.Name((Profession)p)} (falta {ItemCatalog.Name(tool)})");
            }
            foreach (RecipeDef r in Recipes.All)
                if (Professions.Tool(r.Profession, out Item own) && own == r.Out) Assert.AreEqual(Item.Saw, r.Out, "só o serrote pede quem já é do ofício");
            foreach (TownKind k in System.Enum.GetValues(typeof(TownKind)))
            {
                TownKinds.Goods g = TownKinds.GoodsOf(k);
                Assert.IsFalse(g.P1 == Item.Saw || g.P2 == Item.Saw, "nenhum vizinho vende serrote");
            }
            Assert.IsNull(ItemSources.FirstTool(Item.Saw, 1), "no estoque: nada a dizer");
            StringAssert.Contains("só um carpinteiro faz outro", ItemSources.FirstTool(Item.Saw, 0));
        }
    }
}
