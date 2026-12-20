using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Moradores, doentes A e família A (escolhidos em 20/12): os filtros da lista (todos, doentes,
    /// sem cama, sem ofício, milícia, com quantos há em cada), a lista dos doentes com a doença, o
    /// dia e os tratamentos, e a visão por família com a casa.
    /// </summary>
    public partial class GameUI
    {
        static readonly string[] CitizenFilters = { "todos", "doentes", "sem cama", "sem ofício", "milícia" };
        int _citizenFilter;
        bool _citizenFamily;

        /// <summary>A lista de moradores num filtro, ou por família (também para as capturas).</summary>
        public void ShowCitizens(int filter, bool family)
        {
            _citizenFilter = filter;
            _citizenFamily = family;
            OpenWindow("moradores", "Lista");
        }

        static HashSet<int> BeddedIds(EntityManager em)
        {
            var bedded = new HashSet<int>();
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<BedOwner>(), ComponentType.ReadOnly<MechanicalPart>());
            using var beds = q.ToComponentDataArray<BedOwner>(Allocator.Temp);
            foreach (BedOwner b in beds) if (b.OwnerId != 0) bedded.Add(b.OwnerId);
            return bedded;
        }

        static bool CitizenPasses(EntityManager em, Entity v, int filter, HashSet<int> bedded) => filter switch
        {
            1 => Colds.IsSick(em, v),
            2 => !Families.IsChild(em, v) && !bedded.Contains(em.GetComponentData<Villager>(v).Id),
            3 => !Families.IsChild(em, v) && em.GetComponentData<Villager>(v).Profession == Profession.Worker,
            4 => Militia.Of(em, v).Marked,
            _ => true,
        };

        /// <summary>Os filtros com as contagens e a troca entre lista e família.</summary>
        void CitizenFilterBar(EntityManager em)
        {
            HashSet<int> bedded = BeddedIds(em);
            var counts = new int[CitizenFilters.Length];
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerStatus)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (em.GetComponentData<Villager>(v).IsTrader) continue;
                    for (int f = 0; f < counts.Length; f++) if (CitizenPasses(em, v, f, bedded)) counts[f]++;
                }
            var bar = Cozy.Row(6);
            bar.style.marginBottom = 10;
            for (int f = 0; f < CitizenFilters.Length; f++)
            {
                int filter = f;
                Button chip = Cozy.Btn($"{CitizenFilters[f]} · {counts[f]}", () => { _citizenFilter = filter; RenderWindow(); },
                    _citizenFilter == f && !_citizenFamily ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true);
                chip.name = "citizen-filter-" + f;
                bar.Add(chip);
            }
            bar.Add(Cozy.Grow());
            bar.Add(Cozy.Seg(new[] { "lista", "por família" }, _citizenFamily ? 1 : 0, i => { _citizenFamily = i == 1; RenderWindow(); }, small: true));
            Add(bar);
        }

        static VisualElement Portrait(EntityManager em, Entity v, float size = 40f)
        {
            var face = new VisualElement();
            face.style.width = face.style.height = size;
            face.style.flexShrink = 0;
            face.style.alignItems = Align.Center;
            face.style.justifyContent = Justify.Center;
            face.style.backgroundColor = Cozy.Ceu;
            Cozy.Border(face, Cozy.Moldura, 2f);
            face.Add(Cozy.ProfessionIcon(em.GetComponentData<Villager>(v).Profession, size * 0.65f));
            return face;
        }

        /// <summary>Os doentes: a doença e o dia, os tratamentos feitos e os que faltam, o ânimo;
        /// embaixo, a enfermaria, o chá e quem cura.</summary>
        void SickList(EntityManager em)
        {
            Entity colony = Colony.Ensure(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            VisualElement inset = Cozy.Inset();
            int n = 0;
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(Illness)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Villager who = em.GetComponentData<Villager>(v);
                    if (who.IsTrader) continue;
                    Illness ill = em.GetComponentData<Illness>(v);
                    VisualElement row = Cozy.ListRow(n++ == 0, 52f);
                    row.name = "sick-row";
                    row.style.paddingLeft = row.style.paddingRight = 10;
                    Entity one = v;
                    row.RegisterCallback<ClickEvent>(_ => { _sheetOf = ColonyRenderSystem.Selected = one; OpenWindow("ficha"); });
                    row.Add(Portrait(em, v));
                    var name = Cozy.Column();
                    name.style.width = 200;
                    name.style.marginLeft = 10;
                    name.Add(Cozy.Txt(Lives.FullName(em, v), 13f, Cozy.Creme));
                    name.Add(Cozy.Txt(Families.IsChild(em, v) ? "criança" : Professions.Name(who.Profession), 11f, Cozy.CremeSuave));
                    row.Add(name);
                    var chips = Cozy.Row(4);
                    chips.style.flexGrow = 1;
                    if (ill.Kind == IllnessKind.Fever)
                    {
                        chips.Add(Cozy.Chip("febre", Cozy.ChipKind.Alarm));
                        int done = ill.HalfTreatments / 2;
                        if (done > 0) chips.Add(Cozy.Chip($"{done} {(done == 1 ? "feito" : "feitos")}", Cozy.ChipKind.Good));
                        int left = Colds.TreatmentsLeft(ill, false);
                        chips.Add(Cozy.Chip(left == 1 ? "1 falta" : $"{left} faltam"));
                    }
                    else
                    {
                        int day = Mathf.Max(1, (int)((now - (ill.Until - Colds.Days * WorldTime.DayLength)) / WorldTime.DayLength) + 1);
                        chips.Add(Cozy.Chip($"resfriado · dia {day}", Cozy.ChipKind.Honey));
                        chips.Add(Cozy.Chip("repouso"));
                    }
                    row.Add(chips);
                    row.Add(Cozy.Chip(MoodLevels.Name(MoodLevels.Of(em.GetComponentData<VillagerNeeds>(v).Mood))));
                    inset.Add(row);
                }
            if (n == 0)
            {
                VisualElement empty = Cozy.ListRow(true);
                empty.Add(Cozy.Txt("Ninguém doente.", 13f, Cozy.CremeSuave));
                inset.Add(empty);
            }
            Add(inset);

            int infirmary = 0;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<BedUse>()))
            using (var uses = q.ToComponentDataArray<BedUse>(Allocator.Temp))
                foreach (BedUse u in uses) if (u.Infirmary) infirmary++;
            var foot = Cozy.Row(6);
            foot.style.marginTop = 12;
            foot.Add(Cozy.Chip($"enfermaria · {infirmary}", Cozy.ChipKind.Plain, "items/bed", Color.white));
            int tea = Colony.Stock(em).Get(Item.HerbalTea);
            foot.Add(tea > 0 ? Cozy.Chip($"chá · {tea}") : Cozy.Chip("sem chá no estoque", Cozy.ChipKind.Alarm));
            var healers = new List<string>();
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                foreach (Villager v in all) if (v.Profession == Profession.Healer && !v.IsTrader) healers.Add(v.Name.ToString());
            foot.Add(healers.Count > 0 ? Cozy.Chip("curandeiro · " + string.Join(", ", healers), Cozy.ChipKind.Plain, "items/bandage", Color.white)
                : Cozy.Chip("sem curandeiro", Cozy.ChipKind.Alarm));
            Add(foot);
        }

        /// <summary>Por família: um cartão por sobrenome com a casa e quem é; quem não tem os seus, em Sozinhos.</summary>
        void FamilyView(EntityManager em)
        {
            var bySurname = new SortedDictionary<string, List<Entity>>();
            var alone = new List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerStatus)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (em.GetComponentData<Villager>(v).IsTrader) continue;
                    string surname = Lives.Surname(em, v);
                    if (surname.Length == 0) { alone.Add(v); continue; }
                    if (!bySurname.TryGetValue(surname, out List<Entity> list)) bySurname[surname] = list = new List<Entity>();
                    list.Add(v);
                }
            foreach (var pair in new List<KeyValuePair<string, List<Entity>>>(bySurname))
                if (pair.Value.Count == 1) { alone.Add(pair.Value[0]); bySurname.Remove(pair.Key); }

            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.alignItems = Align.FlexStart;
            void Card(string title, string house, List<Entity> members)
            {
                VisualElement card = Cozy.Inset(10f);
                card.name = "family-card";
                card.style.width = Length.Percent(32);
                card.style.marginRight = Length.Percent(1);
                card.style.marginBottom = 10;
                var head = Cozy.Row(8);
                head.Add(Cozy.Txt(title, 14f, Cozy.Mel));
                head.Add(Cozy.Grow());
                head.Add(Cozy.Chip(house, Cozy.ChipKind.Plain, "icons/house", Cozy.CremeSuave));
                card.Add(head);
                var faces = Cozy.Row(8);
                faces.style.flexWrap = Wrap.Wrap;
                faces.style.marginTop = 8;
                foreach (Entity m in members)
                {
                    var col = Cozy.Column();
                    col.style.alignItems = Align.Center;
                    col.style.marginBottom = 4;
                    col.Add(Portrait(em, m));
                    col.Add(Cozy.Txt(em.GetComponentData<Villager>(m).Name.ToString(), 11f, Cozy.CremeSuave));
                    Entity one = m;
                    col.RegisterCallback<ClickEvent>(_ => { _sheetOf = ColonyRenderSystem.Selected = one; OpenWindow("ficha"); });
                    faces.Add(col);
                }
                card.Add(faces);
                grid.Add(card);
            }
            foreach (var pair in bySurname)
            {
                string house = null;
                foreach (Entity m in pair.Value) house ??= HouseOf(em, em.GetComponentData<Villager>(m).Id);
                Card(pair.Key, house ?? "sem casa", pair.Value);
            }
            if (alone.Count > 0)
            {
                int homeless = 0;
                foreach (Entity m in alone) if (HouseOf(em, em.GetComponentData<Villager>(m).Id) == null) homeless++;
                Card("Sozinhos", $"sem casa · {homeless}", alone);
            }
            Add(grid);
        }
    }
}
