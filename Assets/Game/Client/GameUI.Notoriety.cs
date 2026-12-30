using Hearth.Village;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>EXTRA-11, 14: a notoriedade na faixa de Defesa. A barra com as seis fases, a fase de agora e de
    /// onde vem cada parte.</summary>
    public partial class GameUI
    {
        static readonly Color[] FaixasDaFama = { Cozy.Broto, Cozy.Musgo, Cozy.Ambar, Cozy.Mel, Cozy.Telha, Cozy.AlarmeVivo };

        void NotorietyRows(VisualElement panel, EntityManager em)
        {
            if (Defense.Rules(em).Difficulty == Difficulty.Peaceful) return;
            Notoriety n = Fame.Of(em);
            int phase = Mathf.Max(1, n.Phase);
            var box = Cozy.Column();
            box.name = "notoriety";
            box.style.marginTop = 8;
            var head = Cozy.Row(0);
            head.style.alignItems = Align.Center;
            head.Add(Cozy.Txt($"Notoriedade {n.Parts.Sum:0} · {NotorietyRules.Name(phase)}", 13f, Cozy.Creme));

            // As seis faixas, cada uma da largura dela; o que a vila já tem fica aceso.
            var bar = Cozy.Row(0);
            bar.style.height = 14;
            bar.style.flexGrow = 1;
            bar.style.marginLeft = bar.style.marginRight = 10;
            bar.style.backgroundColor = Cozy.BarraFundo;
            Cozy.Border(bar, Cozy.Contorno, 2f);
            for (int p = 1; p <= NotorietyRules.Phases; p++)
            {
                float from = NotorietyRules.StartOf(p), to = p < NotorietyRules.Phases ? NotorietyRules.StartOf(p + 1) : 100f;
                var part = new VisualElement { tooltip = $"{NotorietyRules.Name(p)}: {from:0} a {to:0}" };
                part.style.flexGrow = to - from;
                part.style.flexBasis = 0;
                part.style.height = Length.Percent(100f);
                part.style.borderRightWidth = p < NotorietyRules.Phases ? 2 : 0;
                part.style.borderRightColor = Cozy.MadeiraClara;
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.style.width = Length.Percent(Mathf.Clamp01((n.Parts.Sum - from) / (to - from)) * 100f);
                fill.style.height = Length.Percent(100f);
                fill.style.backgroundColor = FaixasDaFama[p - 1];
                part.Add(fill);
                bar.Add(part);
            }
            head.Add(bar);
            if (phase < NotorietyRules.Phases)
                head.Add(Cozy.Txt($"{NotorietyRules.Name(phase + 1)} com {NotorietyRules.StartOf(phase + 1):0}", 11f, Cozy.CremeSuave));
            box.Add(head);
            NotorietyParts s = n.Parts;
            Label parts = Cozy.Txt($"Gente {s.People:0.#} · Riqueza {s.Wealth:0.#} · Território {s.Land:0.#} · Força {s.Force:0.#} · Vitórias {s.Wins:0.#}", 11f, Cozy.CremeSuave, wrap: true);
            parts.style.marginTop = 2;
            box.Add(parts);
            panel.Add(box);
        }
    }
}
