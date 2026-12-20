using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H2-6, Milícia B (escolhida em 20/12): uma janela por assentamento com cada pessoa, a marca
    /// de milícia como chave, a arma ou "sem arma", a contagem e Convocar ou Dispensar.
    /// </summary>
    public partial class GameUI
    {
        Entity _militiaPlace;

        public void OpenMilitia(Entity place)
        {
            _militiaPlace = place;
            OpenWindow("milicia");
        }

        void MilitiaWindow()
        {
            EntityManager em = Em;
            WindowIcon("icons/people");
            Entity place = _militiaPlace;
            if (place == Entity.Null || !em.Exists(place)) place = _militiaPlace = Settlements.Village(em);
            _windowTitle.text = $"Milícia · {Settlements.Name(em, place)}";
            Militia.Tally t = Militia.Count(em, place);
            VisualElement armed = t.Called ? Cozy.Chip($"{t.Armed} armados" + (t.Arming > 0 ? $" · {t.Arming} indo" : ""), Cozy.ChipKind.Good, "icons/sword", Cozy.Broto) : null;
            VisualElement unarmed = t.Called && t.Unarmed > 0 ? Cozy.Chip($"{t.Unarmed} sem arma", Cozy.ChipKind.Alarm) : null;
            Add(ChipLine(Cozy.Chip($"{t.Marked} {(t.Marked == 1 ? "marcado" : "marcados")}", Cozy.ChipKind.Plain, "icons/people", Cozy.Mel), armed, unarmed,
                Cozy.Chip($"suporte · {t.Spears} {(t.Spears == 1 ? "lança" : "lanças")} · {t.Slings} {(t.Slings == 1 ? "funda" : "fundas")}", Cozy.ChipKind.Plain, "icons/tower", Cozy.Mel)));

            // Cada pessoa que mora ali e pode servir (ou já marcada), mais corajosa primeiro.
            var people = new List<Entity>();
            Entity village = Settlements.Village(em);
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<Villager>()))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    Entity home = Settlements.HomeOf(em, v);
                    if (home != place && !(home == Entity.Null && place == village)) continue;
                    if (!Militia.CanServe(em, v)) continue; // quem já luta pelo ofício não entra
                    people.Add(v);
                }
            people.Sort((a, b) => em.GetComponentData<Villager>(b).Stats.Courage.CompareTo(em.GetComponentData<Villager>(a).Stats.Courage));
            VisualElement list = Cozy.Inset();
            for (int i = 0; i < people.Count; i++)
            {
                Entity v = people[i];
                Villager who = em.GetComponentData<Villager>(v);
                Militiaman m = Militia.Of(em, v);
                string cannot = Militia.CannotServe(em, v);
                var row = Cozy.Row(0);
                row.style.marginBottom = 0;
                row.style.alignItems = Align.Center;
                row.style.paddingLeft = row.style.paddingRight = 10;
                row.style.paddingTop = row.style.paddingBottom = 6;
                if (i > 0)
                {
                    row.style.borderTopWidth = 2;
                    row.style.borderTopColor = Cozy.Divisor;
                }
                var face = new VisualElement();
                face.style.width = face.style.height = 30;
                face.style.marginRight = 10;
                face.style.alignItems = Align.Center;
                face.style.justifyContent = Justify.Center;
                face.style.backgroundColor = Cozy.Madeira;
                Cozy.Border(face, Cozy.Moldura, 2f);
                face.Add(Cozy.ProfessionIcon(who.Profession, 24f));
                row.Add(face);
                var text = Cozy.Column();
                text.style.flexGrow = 1;
                text.Add(Cozy.Text(who.Name.ToString(), 13f, Cozy.Creme, bold: true));
                text.Add(Cozy.Txt($"{Professions.Name(who.Profession)} · Coragem {who.Stats.Courage}", 11f, Cozy.CremeSuave));
                row.Add(text);
                VisualElement weapon = !m.Marked ? Cozy.Chip("—")
                    : m.Weapon != MilitiaWeapon.None ? Cozy.Chip(m.Weapon == MilitiaWeapon.Spear ? "lança" : "funda", Cozy.ChipKind.Good, m.Weapon == MilitiaWeapon.Spear ? "icons/sword" : "icons/arrow_rotate", Cozy.Broto)
                    : t.Called ? Cozy.Chip("sem arma", Cozy.ChipKind.Alarm)
                    : Cozy.Chip(Militia.Prefers(who) == MilitiaWeapon.Spear ? "lança" : "funda", Cozy.ChipKind.Plain, Militia.Prefers(who) == MilitiaWeapon.Spear ? "icons/sword" : "icons/arrow_rotate", Cozy.Mel);
                weapon.style.marginRight = 10;
                row.Add(weapon);
                Entity self = v;
                VisualElement key = Cozy.Switch(m.Marked, () =>
                {
                    if (!Militia.Mark(Em, self, !Militia.Of(Em, self).Marked, out string why) && ToolController.Instance != null) ToolController.Instance.Message = "Não pode: " + why + ".";
                    RenderWindow();
                }, cannot == null);
                if (cannot != null) key.tooltip = Capital(cannot);
                row.Add(key);
                list.Add(row);
            }
            if (people.Count == 0) list.Add(Cozy.Txt("ninguém", 13f, Cozy.CremeSuave));
            Add(list);

            // O rodapé: o custo da vigília longa, e Convocar ou Dispensar.
            string vigil = $"Vigília longa · ânimo {MilitiaRules.LongVigilMood}".Replace("-", "−");
            if (t.Called) vigil = $"{Militia.HoursCalled(em, place).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))} h · " + vigil;
            VisualElement cost = Cozy.Chip(vigil, t.Called && Militia.HoursCalled(em, place) >= MilitiaRules.VigilHours ? Cozy.ChipKind.Alarm : Cozy.ChipKind.Plain);
            cost.tooltip = $"Quem fica convocado mais de {MilitiaRules.VigilHours:0} h";
            Foot(cost);
            Foot(Cozy.Grow());
            Entity target = place;
            if (t.Called)
                Foot(Cozy.Btn("Dispensar", () => { Militia.Dismiss(Em, target); RenderWindow(); }, Cozy.BtnKind.Secondary, "icons/house"));
            else
            {
                string why = Militia.CannotCall(em, place);
                Button call = Cozy.Btn($"Convocar · {t.Marked}", () =>
                {
                    if (!Militia.Call(Em, target, out string reason) && ToolController.Instance != null) ToolController.Instance.Message = "Não deu: " + reason + ".";
                    RenderWindow();
                }, Cozy.BtnKind.Alarm, "icons/sino", iconTint: Cozy.Creme);
                call.SetEnabled(why == null);
                if (why != null) call.tooltip = Capital(why);
                Foot(call);
            }
        }
    }
}
