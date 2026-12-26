using System.Collections;
using System.Collections.Generic;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Interface lote 4, a janela Moradores (pranchas moradores-lista, moradores-doentes, moradores-familias
    /// e moradores-trabalhos) no jogo de verdade, com 4, 20 e 100 pessoas: as capturas, sem texto cortado
    /// nem sobreposto, e o que os filtros, as páginas e as caixas fazem.
    /// </summary>
    public class MoradoresTelas : TelasBase
    {
        List<Entity> People()
        {
            using var q = _em.CreateEntityQuery(typeof(Hearth.Village.Villager));
            using var all = q.ToEntityArray(Allocator.Temp);
            var list = new List<Entity>();
            foreach (Entity e in all) if (!_em.GetComponentData<Hearth.Village.Villager>(e).IsTrader) list.Add(e);
            return list;
        }

        IEnumerator Open(string tab)
        {
            GameUI.Instance.CloseWindow();
            GameUI.Instance.OpenWindow("moradores", tab);
            yield return Frames(6);
        }

        IEnumerator All(string size, List<string> wrong)
        {
            yield return Open("Lista");
            yield return Press("moradores-por-Name");
            yield return Shot($"moradores-lista-{size}", wrong);
            yield return Press("moradores-por-Family");
            yield return Shot($"moradores-familias-{size}", wrong);
            yield return Press("moradores-por-Name");
            yield return Open("Trabalhos");
            yield return Shot($"moradores-trabalhos-{size}", wrong);
        }

        static int NumberIn(string text)
        {
            var digits = new System.Text.StringBuilder();
            foreach (char c in text) if (char.IsDigit(c)) digits.Append(c);
            return digits.Length > 0 ? int.Parse(digits.ToString()) : 0;
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator Telas()
        {
            yield return StartVillage();
            var wrong = new List<string>();
            yield return All("4-1600", wrong);

            // Vinte: ofícios e níveis variados, famílias, crianças, doentes, milícia, um ferido, uma aposentada.
            Bench("vila aldeoes=20 comida=200");
            yield return Frames(20);
            List<Entity> people = People();
            Assert.AreEqual(20, people.Count);
            Profession[] trades = { Profession.Weaver, Profession.Farmer, Profession.Carpenter, Profession.Guard, Profession.Smith, Profession.Mason, Profession.Healer, Profession.Cook, Profession.Worker };
            for (int i = 0; i < people.Count; i++)
            {
                Trade(people[i], trades[i % trades.Length], i * 190);
                VillagerLife life = Lives.Life(_em, people[i]);
                life.Surname = (ushort)(1 + (i < 15 ? i / 3 : i));
                if (_em.HasComponent<VillagerLife>(people[i])) _em.SetComponentData(people[i], life); else _em.AddComponentData(people[i], life);
            }
            Bench("crianca quem=3 idade=4");
            Bench("adoecer quem=1 tipo=febre");
            Bench("adoecer quem=2 tipo=resfriado");
            Bench("ferir quem=5");
            Bench("idoso quem=6");
            Bench("milicia n=5");
            Bench("dar item=HerbalTea n=12");
            yield return Frames(20);
            foreach ((int w, int h) in new[] { (1600, 900), (1280, 720), (1920, 1080) })
            {
                Screen(w, h);
                yield return Frames(6);
                yield return All("20-" + w, wrong);
                yield return Open("Lista");
                yield return Press("moradores-filtro-Ill");
                yield return Shot($"moradores-doentes-{w}", wrong);
                Assert.IsNotNull(_root.Q("enfermaria"), "as camas, o chá e quem cura");
                yield return Press("moradores-filtro-All");
            }
            Screen(1600, 900);
            yield return Frames(6);

            // Cada filtro mostra quem diz, e a busca acha pelo nome e pelo ofício.
            yield return Open("Lista");
            foreach (string f in new[] { "NoBed", "NoTrade", "Militia" })
            {
                int says = NumberIn(TextOf("moradores-filtro-" + f));
                yield return Press("moradores-filtro-" + f);
                int rows = _root.Query<VisualElement>().Where(e => e.name != null && e.name.StartsWith("morador-ver-")).ToList().Count;
                Assert.AreEqual(math.min(says, rows), rows, f);
                if (says <= 6) Assert.AreEqual(says, rows, "o filtro " + f + " mostra quantos diz");
            }
            yield return Shot("moradores-milicia-1600", wrong);
            yield return Press("moradores-filtro-All");
            Set("_citizenSearch", "ferreiro");
            Call("RenderWindow");
            yield return Frames(5);
            Assert.AreEqual(2, _root.Query<VisualElement>().Where(e => e.name != null && e.name.StartsWith("morador-ver-")).ToList().Count, "os dois ferreiros");
            Set("_citizenSearch", "zzz");
            Call("RenderWindow");
            yield return Shot("moradores-busca-vazia-1600", wrong);
            Assert.IsNotNull(_root.Q("moradores-vazio"));
            Set("_citizenSearch", "");
            Call("RenderWindow");
            yield return Frames(5);

            // As páginas: a escolha fica quando a janela se refaz.
            yield return Press("pagina-seguinte");
            Assert.AreEqual("2 / 3", TextOf("pagina"));
            for (int i = 0; i < 3; i++) { Call("RenderWindow"); yield return null; }
            yield return Frames(4);
            Assert.AreEqual("2 / 3", TextOf("pagina"), "a página não se perde");
            yield return Press("ordenar-" + CitizenSortKey.Mood);
            Assert.AreEqual("1 / 3", TextOf("pagina"), "outra ordem começa do começo");

            // Trabalhos: marcar de um, suspender para todos, a milícia.
            yield return Open("Trabalhos");
            Entity first = Entity.Null;
            foreach (Entity v in people) if (_em.Exists(v) && _root.Q($"trabalho-{WorkKind.Haul}-{IdOf(v)}") != null) { first = v; break; }
            Assert.AreNotEqual(Entity.Null, first);
            bool before = WorkRules.Own(_em.GetComponentData<Hearth.Village.Villager>(first), WorkKind.Haul);
            yield return Press($"trabalho-{WorkKind.Haul}-{IdOf(first)}");
            Assert.AreNotEqual(before, WorkRules.Own(_em.GetComponentData<Hearth.Village.Villager>(first), WorkKind.Haul), "a caixa marca e desmarca");
            yield return Press("todos-" + WorkKind.Build);
            Assert.IsTrue(WorkRules.Suspended(WorkRules.Rules(_em), WorkKind.Build), "suspenso para todos");
            yield return Shot("moradores-trabalhos-suspenso-1600", wrong);
            yield return Press("todos-" + WorkKind.Build);
            Assert.IsFalse(WorkRules.Suspended(WorkRules.Rules(_em), WorkKind.Build));
            VisualElement militia = null;
            Entity soldier = Entity.Null;
            foreach (Entity v in people)
                if (_em.Exists(v) && _root.Q($"trabalho-Milicia-{IdOf(v)}") is VisualElement box) { militia = box; soldier = v; break; }
            Assert.IsNotNull(militia, "a coluna da milícia");
            bool served = Militia.Member(_em, soldier);
            yield return Press(militia.name);
            Assert.AreNotEqual(served, Militia.Member(_em, soldier), "entra e sai da milícia");

            // Cem.
            Bench("vila aldeoes=100 comida=900");
            yield return Frames(30);
            yield return All("100-1600", wrong);
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
        }
    }
}
