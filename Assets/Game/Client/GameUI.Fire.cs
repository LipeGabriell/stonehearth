using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// EXTRA-10: a ficha da fogueira da vila (um clique nela): o nível de hoje e o que ele dá, os
    /// quatro níveis em fila, o próximo com a conta contra o estoque e o título que libera, a obra
    /// em curso, e mudar a fogueira de lugar.
    /// </summary>
    public partial class GameUI
    {
        public void OpenFire() => OpenWindow("fogueira");

        void FireWindow()
        {
            EntityManager em = Em;
            VillageFire fire = VillageFires.Of(em);
            ObjectIdentity(FireRules.Name(fire.Level), SheetIcon("icons/campfire"), $"Nível {fire.Level} de {FireRules.Top}");
            _windowTitle.text = "Fogueira da vila";
            WindowIcon("icons/campfire");

            // Os quatro níveis em fila: os alcançados acesos, o próximo com borda.
            var steps = Cozy.Row(0);
            steps.style.marginBottom = 10;
            steps.style.alignItems = Align.Stretch;
            for (int i = FireRules.First; i <= FireRules.Top; i++)
            {
                bool reached = i <= fire.Level, next = i == fire.Level + 1;
                var step = Cozy.Column();
                step.style.flexGrow = 1;
                step.style.flexBasis = 0;
                step.style.alignItems = Align.Center;
                step.style.paddingTop = step.style.paddingBottom = 6;
                step.style.marginRight = i < FireRules.Top ? 6 : 0;
                step.style.backgroundColor = Cozy.Fundo;
                Cozy.Border(step, next ? Cozy.Mel : Cozy.Moldura, 2f);
                step.style.opacity = reached || next ? 1f : 0.55f;
                step.Add(Cozy.Icon("icons/campfire", reached ? Cozy.Mel : Cozy.CremeSuave, 20f));
                Label name = Cozy.Txt(FireRules.Name(i), 11f, reached ? Cozy.Creme : Cozy.CremeSuave, wrap: true);
                name.style.unityTextAlign = TextAnchor.MiddleCenter;
                step.Add(name);
                steps.Add(step);
            }
            Add(steps);
            Add(Cozy.Txt(VillageFires.Gives(fire.Level) + ".", 13f, Cozy.Creme, wrap: true));

            if (fire.Level < FireRules.Top)
            {
                int level = fire.Level + 1;
                FireBill bill = FireRules.Bill(level);
                VisualElement section = Cozy.Section(FireRules.Name(level), "icons/hammer", Cozy.Mel, $"nível {level}");
                section.style.marginTop = 12;
                section.Add(Cozy.Txt(VillageFires.Gives(level) + ".", 12f, Cozy.CremeSuave, wrap: true));
                bool regional = level == TownRanks.RegionalCenter;
                Label frees = Cozy.Txt($"Libera o título de {VillageFires.Frees(level)}" + (regional ? $", junto com {TownRanks.RegionalSatellites} cidades ligadas." : "."), 13f, Cozy.Mel, wrap: true);
                frees.style.marginTop = 6;
                frees.style.marginBottom = 4;
                section.Add(frees);
                ColonyStock stock = Colony.Stock(em);
                var waiting = new List<string>();
                for (int i = 0; i < FireRules.Materials; i++)
                {
                    int need = bill.NeedAt(i);
                    if (need <= 0) continue;
                    Item item = bill.ItemAt(i);
                    int have = stock.Get(item), left = fire.Building ? need - fire.Have(i) : need;
                    if (left > have) waiting.Add(ItemCatalog.CountName(item, left - have));
                    var row = Cozy.Row(6);
                    row.style.alignItems = Align.Center;
                    row.style.marginTop = 4;
                    row.Add(Cozy.ItemIcon(item, 22f));
                    Label what = Cozy.Txt(ItemCatalog.CountName(item, need), 13f, Cozy.Creme);
                    what.style.flexGrow = 1;
                    row.Add(what);
                    row.Add(Cozy.Txt(fire.Building ? $"entregue {fire.Have(i)} de {need} · estoque {have}" : $"estoque {have}", 12f, left <= 0 || have >= left ? Cozy.Broto : Cozy.Telha));
                    section.Add(row);
                }
                if (fire.Building)
                {
                    bool ready = VillageFires.AllDelivered(fire);
                    VisualElement bar = Cozy.Bar(Cozy.Sage, 380f);
                    Cozy.Fill(bar, FireProgress(fire, bill));
                    bar.style.marginTop = 8;
                    section.Add(bar);
                    Label state = Cozy.Txt(ready ? "Tudo entregue. Falta alguém trabalhar no lugar."
                        : waiting.Count > 0 ? "A obra espera " + string.Join(", ", waiting) + "." : "Os aldeões estão trazendo o material.", 12f, waiting.Count > 0 ? Cozy.Telha : Cozy.CremeSuave, wrap: true);
                    state.style.marginTop = 6;
                    section.Add(state);
                }
                Add(section);
            }

            var actions = Cozy.Row(0);
            actions.style.flexWrap = Wrap.Wrap;
            actions.style.justifyContent = Justify.FlexEnd;
            actions.style.marginTop = 10;
            string problem = VillageFires.Problem(em);
            if (fire.Level < FireRules.Top && !fire.Building && problem != null)
            {
                Label why = Cozy.Txt(Capital(problem) + ".", 12f, Cozy.Telha, wrap: true);
                why.style.marginTop = 8;
                Add(why);
            }
            Button move = Cozy.Btn("Mover", () => { CloseWindow(); ToolController.Instance?.SetTool(Tool.MoveCampfire); }, Cozy.BtnKind.Secondary);
            move.style.marginRight = 8;
            actions.Add(move);
            if (fire.Building)
            {
                Button stop = Cozy.Btn("Desistir da obra", () => { VillageFires.Cancel(Em); RenderWindow(); }, Cozy.BtnKind.Secondary);
                stop.tooltip = "O que já foi entregue fica no chão ao lado.";
                actions.Add(stop);
            }
            else if (fire.Level < FireRules.Top)
            {
                Button build = Cozy.Btn("Melhorar", () =>
                {
                    if (!VillageFires.Begin(Em, out string why) && ToolController.Instance != null) ToolController.Instance.Message = Capital(why) + ".";
                    RenderWindow();
                }, Cozy.BtnKind.Primary, "icons/hammer");
                build.SetEnabled(problem == null);
                if (problem != null) build.style.opacity = 0.5f;
                actions.Add(build);
            }
            Add(actions);
        }

        /// <summary>Metade da barra é o material entregue, a outra metade o trabalho no lugar.</summary>
        static float FireProgress(in VillageFire fire, in FireBill bill)
        {
            int need = 0, have = 0;
            for (int i = 0; i < FireRules.Materials; i++) { need += bill.NeedAt(i); have += Mathf.Min(fire.Have(i), bill.NeedAt(i)); }
            return 0.5f * (need > 0 ? have / (float)need : 1f) + 0.5f * Mathf.Clamp01(fire.Done);
        }
    }
}
