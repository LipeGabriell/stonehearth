using System.Collections;
using System.Collections.Generic;
using Hearth.Client;
using Hearth.Village;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-13: a aba Magias da ficha e os botões do cartão, no jogo de verdade.</summary>
    public class MagiasTelas : TelasBase
    {
        IEnumerator Open(Entity v)
        {
            GameUI.Instance.CloseWindow();
            GameUI.Instance.OpenSheet(v);
            Call("ShowSheetTab", "Magias");
            yield return Frames(6);
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Telas()
        {
            yield return StartVillage();
            Bench("vila aldeoes=6 comida=200");
            yield return Frames(20);
            var people = new List<Entity>();
            using (var q = _em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) if (!_em.GetComponentData<Hearth.Village.Villager>(e).IsTrader) people.Add(e);
            Bench("druida quem=1");
            Bench("mago quem=2");
            Entity druid = Entity.Null, mage = Entity.Null, plain = Entity.Null;
            foreach (Entity e in people) if (Druids.Is(_em, e)) druid = e; else if (FireMage.Is(_em, e)) mage = e; else plain = e;
            var wrong = new List<string>();

            // O Aprendiz: as que sabe com o modo e Usar, as outras apagadas com o nível.
            yield return Open(druid);
            yield return Shot("magias-druida-aprendiz-1600", wrong);
            Assert.IsNotNull(_root.Q("magia-usar-Grow"));
            Assert.IsNull(_root.Q("magia-usar-BearForm"), "o urso ainda não");
            StringAssert.Contains("especialista", TextOf("magia-nota-BearForm"));
            Assert.IsNull(_root.Q("sheet-tab-Ordens"), "as magias não estão mais em Ordens");
            yield return Open(mage);
            yield return Shot("magias-mago-aprendiz-1600", wrong);

            // O Mestre, nos três tamanhos.
            Trade(druid, Profession.Druid, TradeLevels.MasterAt);
            Trade(mage, Profession.FireMage, TradeLevels.MasterAt);
            double now = _em.GetComponentData<WorldTime>(Hearth.Voxels.Construction.Colony.Ensure(_em)).Seconds;
            Spells.SetRecharge(_em, mage, Spell.FireWall, now + 24.0);
            foreach ((int w, int h) in new[] { (1600, 900), (1280, 720), (1920, 1080) })
            {
                Screen(w, h);
                yield return Frames(6);
                yield return Open(druid);
                yield return Shot($"magias-druida-mestre-{w}", wrong, scrolls: h < 900);
                yield return Open(mage);
                yield return Shot($"magias-mago-mestre-{w}", wrong, scrolls: h < 900);
            }
            Screen(1600, 900);
            yield return Frames(6);
            StringAssert.Contains("Recarrega", TextOf("magia-nota-FireWall"));
            StringAssert.Contains("dragão", TextOf("magia-nota-CalmDragon"), "a especial diz o que falta");

            // Os modos e a reserva mudam pela tela.
            yield return Press("magia-Fireball-Off");
            Assert.AreEqual(SpellMode.Off, Spells.Mode(_em, mage, Spell.Fireball));
            Assert.IsFalse(_root.Q<Button>("magia-usar-Fireball").enabledSelf, "desativada, não se usa");
            yield return Press("magia-Fireball-Auto");
            Assert.AreEqual(SpellMode.Auto, Spells.Mode(_em, mage, Spell.Fireball));
            yield return Press("magias-reserva-mais");
            Assert.AreEqual(40f, Spells.Book(_em, mage).Reserve, 1e-3f);
            yield return Press("magias-reserva-menos");
            yield return Press("magias-reserva-menos");
            Assert.AreEqual(20f, Spells.Book(_em, mage).Reserve, 1e-3f);

            // Usar uma de alvo: a ficha fecha e a mira fica na mão; o cartão tem os botões.
            yield return Press("magia-usar-Fireball");
            Assert.IsFalse(GameUI.Instance.WindowOpen);
            Assert.IsTrue(GameUI.Instance.SpellArmed);
            yield return Capture("magias-mira-1600");
            Assert.IsNotNull(_root.Q("cartao-magia-Fireball"));
            Assert.IsTrue(GameUI.Instance.CancelSpell());
            Assert.IsFalse(GameUI.Instance.SpellArmed);

            // Quem não é dos dois ofícios não tem a aba.
            yield return Open(plain);
            Assert.IsNull(_root.Q("sheet-tab-Magias"));
            Assert.IsNull(_root.Q("ficha-magias"));
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }
    }
}
