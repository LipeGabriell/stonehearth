using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>I-005: os seis espaços e a escolha do jogador (Loadout.cs).</summary>
    public partial class VillagerTests
    {
        Entity Guarda(int3 at)
        {
            Entity v = Villager(at);
            Villager who = _em.GetComponentData<Villager>(v);
            who.Profession = Profession.Guard;
            _em.SetComponentData(v, who);
            return v;
        }

        Worn Veste(Entity v) => Worn.Of(_em, v);
        bool Usa(Entity v, GearSlot s, Item item) => Loadout.In(Veste(v), s, out Item on) && on == item;

        /// <summary>De toda combinação possível, pôr uma peça deixa uma só no espaço, e devolve exatamente o que saiu.</summary>
        [Test]
        public void Equip_EveryItem_FillsItsSlotAlone_AndGivesBackWhatWasThere()
        {
            foreach (Profession trade in new[] { Profession.Guard, Profession.Archer, Profession.Farmer })
                foreach (GearSlot slot in Loadout.Slots)
                    foreach (Item first in Loadout.ItemsOf(slot))
                        foreach (Item second in Loadout.ItemsOf(slot))
                        {
                            bool weapon = slot == GearSlot.Weapon;
                            bool bow = first is Item.Bow or Item.Longbow or Item.Crossbow, bow2 = second is Item.Bow or Item.Longbow or Item.Crossbow;
                            if (weapon && (trade == Profession.Farmer || bow != (trade == Profession.Archer) || bow2 != bow)) continue;
                            var w = new Worn { Trade = trade, Pieces = new List<Piece>() };
                            Loadout.Put(ref w, first, default);
                            Assert.IsTrue(Loadout.In(w, slot, out Item on) && on == first, $"{trade}: {first} no lugar");
                            Piece made = Pieces.Made(Smith(), second, CraftQuality.Rare);
                            List<Item> off = Loadout.Put(ref w, second, made);
                            CollectionAssert.AreEqual(new[] { first }, off, $"{trade}: sai {first}, entra {second}");
                            Assert.IsTrue(Loadout.In(w, slot, out on) && on == second);
                            Assert.AreEqual(CraftQuality.Rare, Loadout.RecordOf(w, second).Quality);
                            foreach (GearSlot other in Loadout.Slots)
                                if (other != slot && !(other == GearSlot.Weapon && trade != Profession.Farmer)) Assert.IsFalse(Loadout.In(w, other, out _), $"{second} não enche {other}");
                        }
        }

        /// <summary>O jogador escolhe a peça incomum de um estoque com três: é ela que vai, e a de antes volta com o autor dela.</summary>
        [Test]
        public void Equip_TheChosenPiece_IsTheOneTaken_AndTheOldOneGoesBackWithItsMaker()
        {
            Entity v = Guarda(new int3(26, Floor, 24));
            Entity village = Settlements.Village(_em);
            Stock(Item.Sword, 3);
            Pieces.Add(_em, village, Pieces.Made(Smith(), Item.Sword, CraftQuality.Epic));
            Pieces.Add(_em, village, Pieces.Made(Smith(), Item.Sword, CraftQuality.Uncommon));
            Piece want = Pieces.Of(_em, village).Find(p => p.Quality == CraftQuality.Uncommon);
            Assert.IsTrue(Loadout.Choose(_em, v, Item.Sword, want, out string why), why);
            for (int i = 0; i < 900 && !Loadout.Wears(Veste(v), Item.Sword, want); i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(Loadout.Wears(Veste(v), Item.Sword, want), "a incomum, não a melhor");
            Assert.AreEqual(1, Pieces.Count(_em, village, Item.Sword), "a épica ficou no estoque");
            Assert.AreEqual(1, Around(Item.WoodenSword), "a de madeira voltou");

            // Agora a comum, sem autor: a incomum volta com o registro.
            Assert.IsTrue(Loadout.Choose(_em, v, Item.Sword, default, out why), why);
            for (int i = 0; i < 900 && !Loadout.Wears(Veste(v), Item.Sword, default); i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(Loadout.Wears(Veste(v), Item.Sword, default), "a comum");
            Assert.AreEqual(2, Pieces.Count(_em, village, Item.Sword), "as duas com autor no estoque");
            Assert.AreEqual(2, Around(Item.Sword), "nenhuma some, nenhuma sobra");
            Assert.AreEqual(1, Around(Item.WoodenSword));
            Assert.AreEqual(0, Pieces.Reconcile(_em), "os registros batem com as peças");
        }

        /// <summary>Fixado pelo jogador, o automático não troca; devolvido ao automático, troca.</summary>
        [Test]
        public void Equip_AFixedSlot_IsNotChangedByItself_UntilItIsFreed()
        {
            Entity v = Guarda(new int3(26, Floor, 24));
            Assert.IsTrue(Loadout.Choose(_em, v, Item.WoodenSword, default, out string why), why);
            Assert.IsTrue(Loadout.ChooseBare(_em, v, GearSlot.Head));
            Assert.IsFalse(Loadout.ChooseBare(_em, v, GearSlot.Weapon), "a arma se troca, não se tira");
            Stock(Item.Sword, 1);
            Stock(Item.Helmet, 1);
            for (int i = 0; i < 500; i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(Usa(v, GearSlot.Weapon, Item.WoodenSword), "ficou com a escolhida");
            Assert.IsFalse(Loadout.In(Veste(v), GearSlot.Head, out _), "e de cabeça descoberta");
            Loadout.Free(_em, v, GearSlot.Weapon);
            Loadout.Free(_em, v, GearSlot.Head);
            for (int i = 0; i < 900 && !(Usa(v, GearSlot.Weapon, Item.Sword) && Usa(v, GearSlot.Head, Item.Helmet)); i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(Usa(v, GearSlot.Weapon, Item.Sword) && Usa(v, GearSlot.Head, Item.Helmet), "no automático, pega as melhores");
        }

        /// <summary>X-010: quem pega a lâmina devolve a espada que tinha, e ao deixar o ofício não sobra nenhuma.</summary>
        [Test]
        public void Equip_ABetterBlade_ReturnsTheOldOne_AndLeavingTheTradeLeavesNoSpare()
        {
            Entity v = Guarda(new int3(26, Floor, 24));
            Stock(Item.BlackSword, 1);
            for (int i = 0; i < 900 && !Usa(v, GearSlot.Weapon, Item.BlackSword); i++) { FeedAndRest(v); Tick(); }
            Assert.IsTrue(Usa(v, GearSlot.Weapon, Item.BlackSword));
            Assert.AreEqual(1, Around(Item.WoodenSword), "a de madeira voltou ao estoque");
            _em.SetComponentData(v, new ProfessionRequest { Pending = true, Wanted = Profession.Farmer });
            Stock(Item.Hoe, 1);
            for (int i = 0; i < 1200 && _em.GetComponentData<Villager>(v).Profession != Profession.Farmer; i++) { FeedAndRest(v); Tick(); }
            for (int i = 0; i < 200; i++) { FeedAndRest(v); Tick(); }
            Assert.AreEqual(Profession.Farmer, _em.GetComponentData<Villager>(v).Profession);
            Assert.AreEqual(1, Around(Item.BlackSword), "a de aço negro ficou para outro");
            Assert.AreEqual(1, Around(Item.WoodenSword), "só a que ele já tinha devolvido");
        }

        [Test]
        public void Equip_TheRules_OfWhoMayUseWhat_AndOneLegendaryEach()
        {
            Entity guard = Guarda(new int3(26, Floor, 24)), farmer = Villager(new int3(28, Floor, 24));
            Villager f = _em.GetComponentData<Villager>(farmer);
            f.Profession = Profession.Farmer;
            _em.SetComponentData(farmer, f);
            Assert.IsFalse(Loadout.Choose(_em, farmer, Item.Sword, default, out string why), "fazendeiro com espada");
            StringAssert.Contains("Guarda", why);
            Assert.IsFalse(Loadout.Choose(_em, farmer, Item.ScaleArmor, default, out _));
            Assert.IsTrue(Loadout.Choose(_em, farmer, Item.FurCoat, default, out _));
            Assert.IsFalse(Loadout.Choose(_em, guard, Item.Longbow, default, out _));
            Piece legend = Pieces.Made(Smith(), Item.Helmet, CraftQuality.Legendary), other = Pieces.Made(Smith(), Item.Vest, CraftQuality.Legendary);
            _em.AddComponentData(guard, new Equipment { Helmet = true });
            Pieces.Add(_em, guard, legend);
            Assert.IsFalse(Loadout.Choose(_em, guard, Item.Vest, other, out why), "a segunda lendária");
            StringAssert.Contains("lendária", why);
            Assert.IsTrue(Loadout.Choose(_em, guard, Item.Helmet, legend, out _), "a mesma, no mesmo espaço");
        }

        /// <summary>A tela mostra a conta da luta: o ataque e a defesa da comparação são os que o combate usa.</summary>
        [Test]
        public void Equip_TheComparison_ShowsTheNumbersTheFightUses()
        {
            Entity v = Guarda(new int3(26, Floor, 24));
            _em.AddComponentData(v, new Equipment { Helmet = true, Vest = true });
            Pieces.Add(_em, v, Pieces.Made(Smith(), Item.Vest, CraftQuality.Rare));
            Villager who = _em.GetComponentData<Villager>(v);
            who.IronSword = true;
            _em.SetComponentData(v, who);
            Pieces.Add(_em, v, Pieces.Made(Smith(), Item.Sword, CraftQuality.Epic));
            Equipment gear = _em.GetComponentData<Equipment>(v);
            float attack = Combat.Armed(_em, v, Profession.Guard, true) * Pieces.GearFactor(_em, v, weapon: true);
            float defence = Combat.Defense(Profession.Guard, gear) * Pieces.GearFactor(_em, v, weapon: false);
            Assert.AreEqual(attack, Loadout.Traits(Veste(v), GearSlot.Weapon)[0].Value, 1e-4f);
            Assert.AreEqual(defence, Loadout.Traits(Veste(v), GearSlot.Body)[0].Value, 1e-4f);
            // Experimentar não mexe em quem está vestido.
            Worn w = Veste(v);
            Loadout.Put(ref w, Item.StarBlade, default);
            Assert.IsTrue(Usa(v, GearSlot.Weapon, Item.Sword));
            Assert.AreEqual(WorldEventRules.StarBladeAttack, Loadout.Traits(w, GearSlot.Weapon)[0].Value, 1e-4f, "a estelar comum, sem a qualidade da espada que saiu");
        }

        [System.Serializable] class PicksBox { public List<PiecesSave.PickDto> picks; }

        [Test]
        public void Equip_TheChoice_SurvivesASave()
        {
            Entity v = Guarda(new int3(26, Floor, 24));
            Piece epic = Pieces.Made(Smith(), Item.Helmet, CraftQuality.Epic);
            Stock(Item.Helmet, 1);
            Pieces.Add(_em, Settlements.Village(_em), epic);
            Assert.IsTrue(Loadout.Choose(_em, v, Item.Helmet, epic, out string why), why);
            Assert.IsTrue(Loadout.ChooseBare(_em, v, GearSlot.Body));
            string json = UnityEngine.JsonUtility.ToJson(new PicksBox { picks = PiecesSave.CapturePicks(_em, v) });
            _em.RemoveComponent<GearPick>(v);
            PiecesSave.RestorePicks(_em, v, UnityEngine.JsonUtility.FromJson<PicksBox>(json).picks);
            Assert.IsTrue(Loadout.PickOf(_em, v, GearSlot.Head, out GearPick head) && head.Item == Item.Helmet && head.Record.SameAs(epic) && !head.Done);
            Assert.IsTrue(Loadout.PickOf(_em, v, GearSlot.Body, out GearPick body) && body.Bare);
        }
    }
}
