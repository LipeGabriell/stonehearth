using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>As regras novas de BASE-6 (seção 6): cada uma num lugar só, e as varreduras que não deixam faltar nada.</summary>
    public class ErrosDeConteudoRegrasTests
    {
        [Test]
        public void E9_EveryItem_HasAKind_AndOthersKeepsTheLeast()
        {
            var wrong = new List<string>();
            var others = new List<Item>();
            foreach (Item item in System.Enum.GetValues(typeof(Item)))
            {
                if (!ItemKinds.TryOf(item, out ItemKind kind)) { wrong.Add($"{item}: sem tipo"); continue; }
                if (kind == ItemKind.Other) others.Add(item);
                ItemKind? must = ItemCatalog.IsFood(item) ? ItemKind.Food : ItemCatalog.IsFurniture(item) ? ItemKind.Furniture
                    : CraftQualities.IsArmor(item) || item == Item.Shield ? ItemKind.Clothing
                    : CraftQualities.IsWeapon(item) || CraftQualities.IsTool(item) ? ItemKind.Tool
                    : CraftQualities.IsPotion(item) ? ItemKind.Potion
                    : ItemCatalog.IsOre(item) || item.ToString().EndsWith("Bar") ? ItemKind.Stone : (ItemKind?)null;
                if (must.HasValue && kind != must) wrong.Add($"{ItemCatalog.Name(item)}: {ItemKinds.Name(kind)}, devia ser {ItemKinds.Name(must.Value)}");
            }
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
            CollectionAssert.AreEquivalent(new[] { Item.Relic, Item.Tablet, Item.Jewel, Item.WhiteAntler }, others, "Outros fica com o mínimo");
            Assert.AreEqual(ItemKind.Stone, ItemKinds.Of(Item.Clay), "o barro");
            Assert.AreEqual(ItemKind.Stone, ItemKinds.Of(Item.ClayBrick));
            var names = new HashSet<string>();
            foreach (ItemKind k in ItemKinds.All) Assert.IsTrue(names.Add(ItemKinds.Name(k)), "cada grupo com o seu nome");
        }

        [Test]
        public void E2_TheBodyGarments_AreTheArmourItems_LessTheHelmetAndTheMask()
        {
            foreach (Item item in System.Enum.GetValues(typeof(Item)))
                Assert.AreEqual(CraftQualities.IsArmor(item) && item != Item.Helmet && item != Item.HerbMask, BodyClothing.Is(item), item.ToString());
            Assert.Greater(BodyClothing.Worth(Item.FurCoat, BodyDanger.Cold, true), BodyClothing.Worth(Item.ScaleArmor, BodyDanger.Cold, true));
            Assert.Greater(BodyClothing.Worth(Item.ScaleArmor, BodyDanger.Fight, true), BodyClothing.Worth(Item.ScaleVest, BodyDanger.Fight, true));
            Assert.Greater(BodyClothing.Worth(Item.SalamanderSuit, BodyDanger.Heat, false), BodyClothing.Worth(Item.ScaleArmor, BodyDanger.Heat, false));
            Assert.Greater(BodyClothing.Worth(Item.ScaleVest, BodyDanger.Blight, false), 0f);
        }

        [Test]
        public void E4_EachIllness_HasItsNameItsTermAndItsLoss()
        {
            Assert.AreEqual("Podridão", Colds.Name(IllnessKind.Rot));
            Assert.AreEqual("Febre", Colds.Name(IllnessKind.Fever));
            Assert.AreEqual("Resfriado", Colds.Name(IllnessKind.Cold));
            Assert.IsTrue(Colds.NeedsTreatment(IllnessKind.Rot) && Colds.NeedsTreatment(IllnessKind.Fever), "de cama, sem prazo");
            Assert.IsFalse(Colds.NeedsTreatment(IllnessKind.Cold), "o resfriado passa sozinho");
            Assert.AreEqual(SwampRules.RotLossPerDay, Colds.LossPerDay(IllnessKind.Rot));
            Assert.AreEqual(IllnessRules.UntreatedLossPerDay, Colds.LossPerDay(IllnessKind.Fever));
            Assert.AreEqual(5, Colds.Fever(5).StartedDay, "o dia em que começou vem da doença, não do diário");
            foreach (IllnessKind k in System.Enum.GetValues(typeof(IllnessKind)))
                Assert.IsNotEmpty(Thoughts.Name(Colds.ThoughtOf(k)));
        }

        [Test]
        public void TheDiary_KeepsCountingPastItsFortyLines_AndTheSoundComesFromACue()
        {
            using var world = new World("Diário");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            int before = ColonyLog.Posted;
            for (int i = 0; i < 100; i++) ColonyLog.Post(em, "Linha " + i);
            Assert.AreEqual(ColonyLog.Capacity, em.GetBuffer<ColonyMessage>(colony).Length, "o diário guarda as últimas");
            Assert.AreEqual(100, ColonyLog.Posted - before, "e a tela sabe que chegaram cem");
            ColonyLog.Post(em, "Uma frase qualquer.", MessageKind.Goal, cue: MessageCue.GoalMet);
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(colony);
            Assert.AreEqual(MessageCue.GoalMet, log[log.Length - 1].Cue);
        }

        [Test]
        public void E13_ThePotionList_IsTheWholeEnum()
        {
            var all = new HashSet<Potion>(Alchemy.All);
            foreach (Potion p in System.Enum.GetValues(typeof(Potion))) Assert.IsTrue(all.Contains(p), $"{p} fora de Alchemy.All");
            Assert.AreEqual(all.Count, AlchemyRules.Count);
        }

        [Test]
        public void E14_TheRawOnes_ComeLast()
        {
            int raw = 0;
            for (int i = 0; i < ItemCatalog.Foods.Length; i++)
            {
                if (ItemCatalog.IsRaw(ItemCatalog.Foods[i])) raw++;
                else Assert.AreEqual(0, raw, $"{ItemCatalog.Foods[i]} vem depois de um cru");
            }
            Assert.AreEqual(2, raw);
            foreach (Item item in System.Enum.GetValues(typeof(Item)))
                Assert.AreEqual(ItemCatalog.IsFood(item), System.Array.IndexOf(ItemCatalog.Foods, item) >= 0, $"{item}: vale como comida e ninguém come");
        }
    }
}
