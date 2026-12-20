using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// Alquimia B (escolhida em 20/12): um cartão por poção, tudo à vista. Estoque, efeito,
    /// ingredientes pela regra de receita, quem usa (troca num clique), quantas guardar e Fazer.
    /// Substitui o painel provisório que ficava no cartão da receita.
    /// </summary>
    public partial class GameUI
    {
        void AlchemyWindow()
        {
            EntityManager em = Em;
            _windowTitle.text = "Alquimia";
            ColonyStock stock = Colony.Stock(em);
            var grid = Cozy.Row(0);
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.alignItems = Align.Stretch;
            foreach (Potion p in Alchemy.All)
            {
                Potion potion = p;
                Item item = Alchemy.ItemOf(potion);
                int recipe = Recipes.Making(item);
                VisualElement card = Cozy.Column();
                card.name = "potion-" + potion;
                card.style.width = Length.Percent(24);
                card.style.marginRight = Length.Percent(1);
                card.style.marginBottom = 10;
                card.style.paddingLeft = card.style.paddingRight = card.style.paddingTop = card.style.paddingBottom = 10;
                card.style.backgroundColor = Cozy.Fundo;
                Cozy.Border(card, Cozy.Moldura, 2f);

                var head = Cozy.Row(8);
                head.Add(Cozy.ItemIcon(item, 30f));
                Label name = Cozy.Txt(Alchemy.Name(potion), 14f, Cozy.Creme, wrap: true);
                name.style.flexGrow = 1;
                name.style.flexShrink = 1;
                head.Add(name);
                int have = stock.Get(item);
                head.Add(Cozy.Chip(have.ToString(), have > 0 ? Cozy.ChipKind.Plain : Cozy.ChipKind.Alarm));
                card.Add(head);

                Label effect = Cozy.Txt(Alchemy.Effect(potion), 12f, Cozy.Broto, wrap: true);
                effect.style.marginTop = 8;
                effect.style.alignSelf = Align.FlexStart;
                effect.style.paddingLeft = effect.style.paddingRight = 8;
                effect.style.paddingTop = effect.style.paddingBottom = 3;
                Cozy.Border(effect, Cozy.Moldura, 2f);
                card.Add(effect);

                var costs = Cozy.Row(8);
                costs.style.flexWrap = Wrap.Wrap;
                costs.style.marginTop = 8;
                if (recipe >= 0)
                {
                    RecipeDef def = Recipes.All[recipe];
                    costs.Add(Cozy.Ingredient(def.In1, def.N1, stock.Get(def.In1)));
                    if (def.N2 > 0) costs.Add(Cozy.Ingredient(def.In2, def.N2, stock.Get(def.In2)));
                    costs.Add(Cozy.Ingredient(Item.Flask, def.OutCount, stock.Get(Item.Flask)));
                }
                card.Add(costs);

                Button who = Cozy.Btn(Alchemy.RuleName(Alchemy.Rule(em, potion)) + " ▾", () => { Alchemy.NextRule(Em, potion); RenderWindow(); }, Cozy.BtnKind.Secondary, small: true);
                who.name = "potion-rule-" + potion;
                who.style.marginTop = 8;
                who.style.alignSelf = Align.FlexStart;
                who.style.backgroundColor = Cozy.Mel;
                who.style.color = Cozy.Tinta;
                who.SetEnabled(Alchemy.Options(potion).Length > 1);
                card.Add(who);

                var foot = Cozy.Row(4);
                foot.style.marginTop = 8;
                int reserve = Alchemy.Reserve(em, potion);
                Button less = Cozy.Button("−", () => { Alchemy.SetReserve(Em, potion, reserve - 1); RenderWindow(); }, null, 12f);
                Button more = Cozy.Button("+", () => { Alchemy.SetReserve(Em, potion, reserve + 1); RenderWindow(); }, null, 12f);
                foot.Add(less);
                foot.Add(Cozy.Txt($"guardar {reserve}", 11f, Cozy.CremeSuave));
                foot.Add(more);
                foot.Add(Cozy.Grow());
                if (recipe >= 0)
                {
                    int index = recipe;
                    Button make = Cozy.Btn("Fazer", () =>
                    {
                        ProductionApi.AddOrder(Em, index, OrderMode.Once, 1);
                        Sounds.Ui("confirm", 0.4f);
                        RenderWindow();
                    }, Cozy.BtnKind.Primary, small: true);
                    make.name = "potion-make-" + potion;
                    string missing = Recipes.Missing(em, index);
                    if (missing != null) make.tooltip = missing;
                    make.SetEnabled(Recipes.ForVillage(em, index));
                    foot.Add(make);
                }
                card.Add(foot);
                grid.Add(card);
            }
            Add(grid);
        }
    }
}
