using Hearth.Village;
using Unity.Entities;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        VisualElement GovernmentPanel(EntityManager em)
        {
            ColonyPaths paths = TownPaths.Of(em);
            TownGovernment government = paths.Government;
            if (government != TownGovernment.None)
            {
                VisualElement chosen = Section("Governo regional", TownGovernments.Ambition(government));
                chosen.Add(Cozy.Heading(TownGovernments.Name(government), 15f));
                chosen.Add(Cozy.Txt(TownGovernments.Effect(government), 12f, Cozy.Creme, wrap: true));
                return chosen;
            }

            VisualElement section = Section("Governo regional", "Escolha definitiva");
            var cards = Cozy.Row(6);
            cards.style.flexWrap = Wrap.Wrap;
            cards.style.marginTop = 6;
            for (int i = 1; i <= TownGovernments.Count; i++)
            {
                var option = (TownGovernment)i;
                string title = $"{TownGovernments.Name(option)} · {TownGovernments.Ambition(option)}";
                VisualElement card = ChoiceCard(title, TownGovernments.Effect(option), null, () =>
                {
                    TownGovernments.Choose(Em, option);
                    RenderWindow();
                });
                if (TownGovernments.Aligns(option, paths.Stance))
                {
                    Cozy.Border(card, Cozy.Mel, 2f);
                    card.tooltip = $"Combina com a postura {TownStances.Name(paths.Stance).ToLowerInvariant()}.";
                }
                cards.Add(card);
            }
            section.Add(cards);
            return section;
        }
    }
}
