using Hearth.Sheets;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    public partial class GameUI
    {
        /// <summary>No lugar do menu, quando uma ficha do jogo tem erro (BASE-5, 7.3): a lista, com arquivo e
        /// linha, para quem estava mexendo nelas consertar e tentar de novo.</summary>
        public void ShowSheetErrors(SheetReport report, System.Action retry, System.Action quit)
        {
            MenuBackdrop();
            var card = Cozy.Panel(new VisualElement(), 24f);
            card.style.width = 860;
            card.style.maxWidth = Length.Percent(94);
            card.style.maxHeight = Length.Percent(90);
            card.Add(Cozy.Title("Uma ficha do jogo tem erro", 30f));
            Label why = Cozy.Txt("O jogo não abre com uma ficha errada. Corrija o arquivo e tente de novo.", 15f, null, wrap: true);
            why.style.marginBottom = 12;
            card.Add(why);
            var list = new ScrollView(ScrollViewMode.Vertical);
            Cozy.StyleScroll(list);
            list.style.flexShrink = 1;
            foreach (SheetIssue i in report.Errors)
            {
                Label line = Cozy.Txt(i.ToString(), 14f, null, wrap: true);
                line.style.marginBottom = 8;
                list.Add(line);
            }
            card.Add(list);
            var row = Cozy.Row(8);
            row.style.marginTop = 14;
            Button again = Cozy.Button("Tentar de novo", retry, Cozy.Sage, 18f);
            again.style.flexGrow = 1;
            row.Add(again);
            row.Add(Cozy.Button("Sair", quit, Cozy.Barra, 18f));
            card.Add(row);
            _menu.Add(card);
        }
    }
}
