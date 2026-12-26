using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H4-4, provisório até as telas novas (Bruxa-A, Raiz-A, Ficha-Calor-A e Mapa-Ameacas-A estão com
    /// outra pessoa): uma faixa na ficha do aldeão, no jeito das faixas da floresta. O Miasma (só acima
    /// de 0), a máscara e o veneno; depois de achado o pântano, a bruxa (cada serviço com o preço e o que
    /// o aldeão leva), o corte das raízes e do coração (o primeiro pede confirmação, que diz o que se
    /// perde para sempre), os ninhos, e sangrar o salgueiro.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>O primeiro corte pedido, esperando o segundo clique (a confirmação).</summary>
        int _swampCutAsked = int.MinValue;

        VisualElement SheetSwamp(EntityManager em, Entity v)
        {
            if (!Swamps.Exists(em) || !Swamps.Has(em)) return null;
            SwampState s = Swamps.Of(em);
            float miasma = Swamps.MiasmaOf(em, v);
            bool child = em.HasComponent<Child>(v);
            if (!s.Found && miasma <= 0f) return null;
            var strip = Cozy.Row(4);
            strip.name = "sheet-swamp";
            strip.style.marginTop = 8;
            strip.style.flexWrap = Wrap.Wrap;
            strip.style.alignItems = Align.Center;
            // O Miasma (só acima de 0), a máscara, o colete, o veneno.
            if (miasma > 0f)
            {
                var chip = Cozy.Chip($"Miasma {miasma:0}", Swamps.Nauseous(miasma) || miasma >= SwampRules.MiasmaMax ? Cozy.ChipKind.Alarm : Cozy.ChipKind.Honey);
                chip.tooltip = $"dentro da mancha +{SwampRules.MiasmaInside:0}/h (máscara +{SwampRules.MiasmaMasked:0}, colete −25%), fora {SwampRules.MiasmaOutside:0}/h; " +
                               $"{SwampRules.NauseousFrom:0}: enjoado (humor {SwampRules.NauseousMood}, trabalho −20%); {SwampRules.MiasmaMax:0}: podridão";
                strip.Add(chip);
            }
            Equipment gear = em.HasComponent<Equipment>(v) ? em.GetComponentData<Equipment>(v) : default;
            if (gear.Mask) strip.Add(Cozy.Chip($"máscara · {gear.MaskLeft:0.#} dias", Cozy.ChipKind.Info));
            if (gear.ScaleVest) strip.Add(Cozy.Chip($"colete de escamas · +{SwampRules.ScaleVestDefense:0.##}", Cozy.ChipKind.Info));
            if (em.HasComponent<SpiderPoison>(v)) strip.Add(Cozy.Chip("envenenado", Cozy.ChipKind.Alarm));
            if (!s.Found || child) return strip;

            // A bruxa: o que oferece, o preço (dobrado com a mancha perto) e o que o aldeão leva.
            string witch = Swamps.WitchName(s.WitchLook);
            var name = Cozy.Chip(witch + (Swamps.Doubled(em) ? " · preços dobrados" : ""), Swamps.Doubled(em) ? Cozy.ChipKind.Bad : Cozy.ChipKind.Outline);
            name.tooltip = "Mora numa palafita na beira do pântano. Para negociar, um aldeão precisa ir até lá.";
            strip.Add(name);
            int essence = Colony.Stock(em).Get(Item.Essence);
            foreach (byte bit in Swamps.RecipeBits)
            {
                if ((s.Taught & bit) != 0) continue;
                WitchButton(strip, v, $"{Swamps.RecipeName(bit)} · {Swamps.Price(em, WitchService.TeachRecipe, WitchPay.Essence)} essências",
                    new WitchOrder { Service = WitchService.TeachRecipe, Pay = WitchPay.Essence, Arg = bit }, "ensina a receita (bancada de alquimia); leva as essências do estoque");
                WitchButton(strip, v, $"{Swamps.RecipeName(bit)} · {Swamps.Price(em, WitchService.TeachRecipe, WitchPay.Coins)} moedas",
                    new WitchOrder { Service = WitchService.TeachRecipe, Pay = WitchPay.Coins, Arg = bit }, "ensina a receita (bancada de alquimia)");
            }
            for (int i = 0; i < 3; i++)
            {
                if ((s.Shown & (1 << i)) != 0 || Swamps.RootCut(em, i)) continue;
                WitchButton(strip, v, $"Raiz {i + 1} no mapa · {Swamps.Price(em, WitchService.ShowRoot, WitchPay.Coins)} moedas",
                    new WitchOrder { Service = WitchService.ShowRoot, Pay = WitchPay.Coins, Arg = i }, $"ou {Swamps.Price(em, WitchService.ShowRoot, WitchPay.Essence)} essências");
            }
            WitchButton(strip, v, $"Antídoto ×2 · {2 * Swamps.Price(em, WitchService.BuyAntidote, WitchPay.Coins)} moedas",
                new WitchOrder { Service = WitchService.BuyAntidote, Pay = WitchPay.Coins, Arg = SwampRules.AntidotesPerDay }, $"até {SwampRules.AntidotesPerDay} por dia");
            if (essence > 0)
                WitchButton(strip, v, $"Vender {essence} essência{(essence == 1 ? "" : "s")} · {essence * SwampRules.EssenceBuys} moedas",
                    new WitchOrder { Service = WitchService.SellEssence, Pay = WitchPay.Coins, Arg = essence }, "leva a essência do estoque");
            if (s.HeartDead)
            {
                foreach (Item leftover in new[] { Item.ToxicFungus, Item.WitchWeed })
                {
                    int left = leftover == Item.ToxicFungus ? s.FungusStock : s.WeedStock;
                    if (left <= 0) continue;
                    Item which = leftover;
                    Button buy = Cozy.Btn($"{ItemCatalog.Name(leftover)} ×5 · {5 * ItemCatalog.Value(leftover)} moedas", () =>
                    {
                        if (!Swamps.BuyLeftover(Em, which, 5, out string why)) ColonyLog.Post(Em, $"Compra recusada: {why}.", MessageKind.Work, null, v);
                        RenderWindow();
                    }, Cozy.BtnKind.Secondary, small: true);
                    buy.tooltip = $"o estoque dela: {left}, sem repor";
                    strip.Add(buy);
                }
            }

            // Cortar: as raízes conhecidas, o núcleo aberto, os ninhos achados.
            if (!s.HeartDead)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (!Swamps.Known(em, i) || Swamps.RootCut(em, i)) continue;
                    CutButton(strip, v, i, $"Cortar a raiz {i + 1}", $"{SwampRules.RootSeconds:0} s de machado somados; afogados se levantam; rebrota em {SwampRules.RootRegrowDays:0} dias com o coração vivo");
                }
                if (Swamps.HeartOpen(em))
                    CutButton(strip, v, -1, "Abrir o coração", $"{SwampRules.HeartSeconds:0} s de machado; um afogado a cada {SwampRules.DrownedEverySeconds:0} s; a mancha encolhe {SwampRules.ShrinkPerDay} por dia");
            }
            foreach (SpiderNest n in SwampCreatures.Nests(em))
            {
                if (!n.Webbed || n.Destroyed || n.Ordered) continue;
                int id = n.Id;
                Button nest = Cozy.Btn($"Destruir ninho {id}", () =>
                {
                    DynamicBuffer<SpiderNest> all = SwampCreatures.Nests(Em);
                    for (int k = 0; k < all.Length; k++) if (all[k].Id == id) { SpiderNest x = all[k]; x.Ordered = true; all[k] = x; }
                    RenderWindow();
                }, Cozy.BtnKind.Secondary, small: true);
                nest.tooltip = $"{SwampCreatureRules.NestSeconds:0} s de machado; não repõe mais aranhas";
                strip.Add(nest);
            }
            Button resin = Cozy.Btn("Sangrar salgueiro", () =>
            {
                float3 at = Em.GetComponentData<VillagerBody>(v).Position;
                if (!Swamps.OrderResin(Em, at, out _, out string why)) ColonyLog.Post(Em, $"Resina recusada: {why}.", MessageKind.Work, null, v);
                RenderWindow();
            }, Cozy.BtnKind.Secondary, small: true);
            resin.tooltip = $"1 resina a cada {SwampRules.ResinEveryDays:0} dias por árvore, sem derrubar";
            strip.Add(resin);
            return strip;
        }

        void WitchButton(VisualElement strip, Entity v, string label, WitchOrder order, string tip)
        {
            string why = Swamps.CannotAsk(Em, order);
            Button b = Cozy.Btn(label, () =>
            {
                if (!Swamps.Order(Em, v, order, out string no)) ColonyLog.Post(Em, $"Visitar a bruxa recusado: {no}.", MessageKind.Work, null, v);
                RenderWindow();
            }, why == null ? Cozy.BtnKind.Secondary : Cozy.BtnKind.Ghost, small: true);
            b.tooltip = why ?? tip;
            strip.Add(b);
        }

        void CutButton(VisualElement strip, Entity v, int root, string label, string tip)
        {
            bool confirmed = Swamps.Of(Em).CutConfirmed;
            bool asked = _swampCutAsked == root;
            Button b = Cozy.Btn(!confirmed && asked ? "Confirmar: " + label.ToLowerInvariant() : label, () =>
            {
                if (!Swamps.Of(Em).CutConfirmed && _swampCutAsked != root) { _swampCutAsked = root; RenderWindow(); return; }
                _swampCutAsked = int.MinValue;
                if (!Swamps.OrderCut(Em, root, true, out string why)) ColonyLog.Post(Em, $"{label} recusado: {why}", MessageKind.Work, null, v);
                RenderWindow();
            }, !confirmed ? Cozy.BtnKind.Danger : Cozy.BtnKind.Secondary, small: true);
            b.tooltip = !confirmed ? Swamps.FirstCutWarning : tip;
            strip.Add(b);
            if (!confirmed && asked) strip.Add(Cozy.Txt(Swamps.FirstCutWarning, 12f, Cozy.Telha));
        }
    }
}
