using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H3-3, o rumo e o governo da vila (partes "Rumo" e "Governo" da aba Geral da Cidade, GameUI.Town.cs):
    /// a postura e a ação dela (tributo, feira e revenda, treino), os cinco caminhos, e o governo: cada
    /// opção com o que dá e a ação que abre; em uso, a ação disponível ou em quanto tempo volta, o decreto,
    /// a promessa e o prazo, os contratos, os lotes do Conselho e a reforma com o custo.
    /// </summary>
    public partial class GameUI
    {
        void Say(string why)
        {
            if (why != null && ToolController.Instance != null) ToolController.Instance.Message = why + ".";
        }

        /// <summary>O que uma ação dá ou custa (ou, apagada, o motivo) e o botão dela à direita.</summary>
        VisualElement ActionRow(string label, string detail, string blocked, System.Action act, bool on = false)
        {
            var row = Cozy.Row(0);
            row.name = "acao-" + label;
            row.style.marginBottom = 0;
            row.style.paddingTop = row.style.paddingBottom = 6;
            row.style.borderBottomWidth = 1;
            row.style.borderBottomColor = Cozy.Linha;
            Label l = Cozy.Txt(Capital(detail), 15f, blocked == null ? Cozy.Creme : Cozy.CremeSuave, wrap: true);
            l.style.flexGrow = 1;
            l.style.flexShrink = 1;
            l.style.flexBasis = 0;
            l.style.marginRight = 12;
            row.Add(l);
            if (blocked != null)
            {
                Label why = Cozy.Txt(Capital(blocked), 15f, Cozy.Falta, wrap: true);
                why.style.maxWidth = Length.Percent(40);
                why.style.marginRight = 12;
                why.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(why);
            }
            Button b = Cozy.BotaoGuia(label, () => { act(); RenderWindow(); }, on ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 34f, tamanho: 15f, ligado: blocked == null);
            row.Add(b);
            return row;
        }

        // ------------------------------------------------------------------ postura e caminhos

        /// <summary>A ação da postura escolhida e os cinco caminhos.</summary>
        VisualElement RumoPanel(EntityManager em)
        {
            var box = Cozy.Column();
            TownStance stance = TownStances.Of(em);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            if (stance != TownStance.None)
            {
                VisualElement act = Section(TownStances.Name(stance));
                switch (stance)
                {
                    case TownStance.Peaceful:
                        act.Add(ActionRow("Tributo aos orcs",
                            $"{GovernmentRules.TributeFood} de comida de carroça · Alerta −{GovernmentRules.TributeAlert:0} · a cada {GovernmentRules.TributeEveryDays:0} dias",
                            StanceActions.CannotTribute(em, _tributeCamp), () =>
                            {
                                // EXTRA-2: pelo caminho traçado, se houver.
                                string why = null;
                                if (WithWay("tributo", () => StanceActions.SendTribute(Em, Carrier(), out why, _tributeCamp))) _wayDrafts.Remove("tributo");
                                else Say(why);
                            }));
                        TributeTargets(act, em);
                        if (OrcCamps.Of(em, _tributeCamp, out _, out OrcCamp camp) && camp.Built)
                            act.Add(WayButton("tributo", "acampamento orc", Carts.ParkingSpot(em), CampAssaults.Approach(em, camp), true, RenderWindow));
                        break;
                    case TownStance.Merchant:
                    {
                        ColonyGovernment g = Governance.Of(em);
                        string when = g.FairAt > 0 ? (now < g.FairAt ? $"feira em {Days(g.FairAt - now)}" : "feira hoje") : null;
                        act.Add(ActionRow("Marcar feira",
                            $"em {GovernmentRules.FairInDays:0} dias · as cordiais vêm · +{GovernmentRules.FairRelation:0.00} por vila · uma a cada {GovernmentRules.FairEveryDays:0} dias",
                            StanceActions.CannotFair(em), () => { if (!StanceActions.MarkFair(Em, out string why)) Say(why); }));
                        if (when != null) act.Add(Line("Feira", when, Cozy.Mel));
                        if (StanceActions.FairDay(em)) FairResale(em, act);
                        break;
                    }
                    case TownStance.Stronghold:
                    {
                        bool on = StanceActions.Training(em);
                        act.Add(ActionRow(on ? "Treino ligado" : "Treino desligado",
                            $"milícia e lutadores: {GovernmentRules.TrainHours:0} h por dia no suporte · {GovernmentRules.TrainFightSeconds:0} s de luta",
                            on ? null : StanceActions.CannotTrain(em), () => { if (!StanceActions.SetTraining(Em, !on, out string why)) Say(why); }, on));
                        break;
                    }
                }
                box.Add(act);
            }

            else if (TownStances.CanChoose(em))
            {
                VisualElement choose = Section("Postura da vila", "Escolha definitiva");
                choose.name = "escolher-postura";
                var options = Cozy.Row(0);
                options.style.marginBottom = 0;
                options.style.flexWrap = Wrap.Wrap;
                options.style.alignItems = Align.Stretch;
                for (int i = 1; i <= TownStances.Count; i++)
                {
                    var option = (TownStance)i;
                    options.Add(ChoiceCard(TownStances.Name(option), Capital(TownStances.Gain(option)), Capital(TownStances.Cost(option)), () => { TownStances.Choose(Em, option); RenderWindow(); }));
                }
                choose.Add(options);
                box.Add(choose);
            }
            if (box.childCount > 0) box[0].style.marginBottom = 11;

            ColonyPaths paths = TownPaths.Of(em);
            int chosen = math.countbits(paths.Chosen);
            VisualElement ways = Section("Caminhos", $"{chosen} de {GovernmentRules.MostPaths}");
            ways.name = "caminhos";
            var slabs = Cozy.Row(0);
            slabs.style.marginBottom = 0;
            slabs.style.flexWrap = Wrap.Wrap;
            slabs.style.alignItems = Align.Stretch;
            for (int p = 0; p < TownPaths.Count; p++)
            {
                var path = (TownPath)p;
                bool has = (paths.Chosen & (1 << p)) != 0, closed = !has && chosen >= GovernmentRules.MostPaths;
                VisualElement slab = Cozy.Placa(12f);
                slab.name = "caminho-" + path;
                slab.style.width = Length.Percent(32.4f);
                slab.style.marginRight = p % 3 == 2 ? 0 : Length.Percent(1.4f);
                slab.style.marginBottom = 9;
                if (has) Cozy.Border(slab, Cozy.Selecao, 3f);
                if (closed) slab.style.opacity = 0.6f;
                slab.Add(Cozy.Heading(TownPaths.Name(path), 18f));
                slab.Add(Cozy.Txt(TownPaths.Description(path), 15f, Cozy.Creme, wrap: true));
                slab.Add(Cozy.Grow());
                if (has || closed) { Label l = Cozy.Txt(has ? "Escolhido" : "Fora: a vila já tem os seus", 15f, has ? Cozy.Ganho : Cozy.CremeSuave, wrap: true); l.style.marginTop = 7; slab.Add(l); }
                else if (paths.Pending > 0)
                {
                    Button pick = Cozy.BotaoGuia("Escolher", () => { TownPaths.Choose(Em, path); RenderWindow(); }, Cozy.BotaoTipo.Escolhido, altura: 36f, tamanho: 15f);
                    pick.name = "escolher-" + path;
                    pick.style.alignSelf = Align.FlexStart;
                    pick.style.marginTop = 9;
                    slab.Add(pick);
                }
                slabs.Add(slab);
            }
            ways.Add(slabs);
            box.Add(ways);
            return box;
        }

        /// <summary>No dia da feira: comprar de um mascate e revender na hora a outro.</summary>
        void FairResale(EntityManager em, VisualElement into)
        {
            var present = new List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Town)))
            using (var towns = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in towns) if (Trade.TraderPresent(em, e)) present.Add(e);
            if (present.Count < 2) { into.Add(Line("Revenda", "dois mascates na feira", Cozy.CremeSuave)); return; }
            const int lot = 5;
            foreach (Entity from in present)
            foreach (Entity to in present)
            {
                if (from == to) continue;
                Town a = em.GetComponentData<Town>(from), b = em.GetComponentData<Town>(to);
                foreach (Item item in new[] { a.Produces1, a.Produces2 })
                {
                    StanceActions.ResellPrice(em, from, to, item, out int buy, out int sell);
                    Entity f = from, t = to;
                    Item i = item;
                    into.Add(ActionRow($"{ItemCatalog.Name(item)} · {a.Name} → {b.Name}",
                        $"{lot} por {buy * lot} · revende por {sell * lot} ({(sell - buy) * lot:+0;−0;0})", null,
                        () => { if (!StanceActions.Resell(Em, f, t, i, lot, out string why)) Say(why); }));
                }
            }
        }

        // ------------------------------------------------------------------ governo

        /// <summary>O governo: a escolha (na Cidade) ou o que está em uso.</summary>
        VisualElement GovernoPanel(EntityManager em)
        {
            TownGovernment government = TownGovernments.Of(em);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            if (government == TownGovernment.None)
            {
                VisualElement pick = Section("Governo", "Reforma só depois de 30 dias");
                var cards = Cozy.Row(0);
                cards.style.marginBottom = 0;
                cards.style.flexWrap = Wrap.Wrap;
                cards.style.alignItems = Align.Stretch;
                for (int i = 1; i <= TownGovernments.Count; i++)
                {
                    var option = (TownGovernment)i;
                    cards.Add(ChoiceCard(TownGovernments.Name(option), $"{TownGovernments.Effect(option)} {TownGovernments.Action(option)}: {TownGovernments.ActionDetail(option)}.",
                        null, () => { TownGovernments.Choose(Em, option); RenderWindow(); }));
                }
                pick.Add(cards);
                return pick;
            }

            ColonyGovernment g = Governance.Of(em);
            VisualElement box = Section($"Governo · {TownGovernments.Name(government)}", TownGovernments.Action(government));
            box.Add(Line("Efeito", TownGovernments.Effect(government)));
            box.Add(Line(TownGovernments.Action(government), TownGovernments.ActionDetail(government), Cozy.CremeSuave));
            Entity ruler = Governance.Ruler(em);
            string rulerProblem = Governance.RulerProblem(em);
            box.Add(Line("Governante", ruler != Entity.Null && em.Exists(ruler) ? em.GetComponentData<Hearth.Village.Villager>(ruler).Name.ToString() + (rulerProblem != null ? " · " + rulerProblem : "") : rulerProblem ?? "—",
                rulerProblem == null ? Cozy.Creme : Cozy.Telha));
            if (now < g.UnrestUntil) box.Add(Line("Tempos incertos", $"{Days(g.UnrestUntil - now)} · ânimo −{Mathf.Abs(GovernmentRules.UnrestMood)} · sem ação de governo", Cozy.Telha));

            switch (government)
            {
                case TownGovernment.Kingdom: Decrees(em, g, now, box); break;
                case TownGovernment.Republic: Assembly(em, g, now, box); break;
                case TownGovernment.Federation: ContractsBox(em, now, box); break;
                case TownGovernment.FrontierCouncil: CouncilLots(em, box); break;
            }
            // Contratos firmados seguem depois de uma reforma.
            if (government != TownGovernment.Federation && Contracts.Count(em) > 0) ContractsBox(em, now, box);

            // A reforma, com o custo.
            Label reform = Cozy.Txt($"Reforma: {GovernmentRules.ReformUnrestDays:0} dias de tempos incertos, com ânimo −{Mathf.Abs(GovernmentRules.UnrestMood)} e sem ação de governo", 15f, Cozy.CremeSuave, wrap: true);
            reform.style.marginTop = 10;
            box.Add(reform);
            for (int i = 1; i <= TownGovernments.Count; i++)
            {
                var to = (TownGovernment)i;
                if (to == government) continue;
                box.Add(ActionRow("Mudar para " + TownGovernments.Name(to), TownGovernments.Action(to), Governance.CannotReform(em, to),
                    () => { if (!Governance.Reform(Em, to, out string why)) Say(why); }));
            }
            return box;
        }

        void Decrees(EntityManager em, in ColonyGovernment g, double now, VisualElement box)
        {
            Decree active = Governance.ActiveDecree(g, now);
            if (active != Decree.None) box.Add(Line("Decreto em vigor", $"{Governance.DecreeName(active)} · {Days(g.DecreeUntil - now)}", Cozy.Mel));
            else if (g.DecreeEndedAt > 0 && now < g.DecreeEndedAt + GovernmentRules.DecreeGapDays * (double)WorldTime.DayLength)
                box.Add(Line("Próximo decreto", $"em {Days(g.DecreeEndedAt + GovernmentRules.DecreeGapDays * (double)WorldTime.DayLength - now)}", Cozy.CremeSuave));
            if (g.Pending != Decree.None)
            {
                box.Add(Line("Esperando a proclamação", Governance.DecreeName(g.Pending), Cozy.Mel));
                box.Add(ActionRow("Desistir", "o governante não vai ao estandarte", null, () => Governance.CancelOrder(Em)));
            }
            for (Decree d = Decree.WorkParty; d <= Decree.Feast; d++)
            {
                Decree chosen = d;
                box.Add(ActionRow(Governance.DecreeName(d), $"{Governance.DecreeGives(d)} · {Governance.DecreeCosts(d)} · {GovernmentRules.DecreeDays:0} dias",
                    Governance.CannotDecree(em, d), () => { if (!Governance.Order(Em, chosen, out string why)) Say(why); }));
            }
        }

        void Assembly(EntityManager em, in ColonyGovernment g, double now, VisualElement box)
        {
            if (g.AssemblyOn) box.Add(Line("Assembleia", "os adultos no estandarte", Cozy.Mel));
            else if (g.NextAssemblyAt > 0) box.Add(Line("Próxima assembleia", $"em {Days(g.NextAssemblyAt - now)} · meio-dia", Cozy.CremeSuave));
            if (g.Promise != Pledge.None)
                box.Add(Line($"Promessa · {Governance.PledgeName(g.Promise)}", $"{Governance.PledgeGoal(g.Promise)} · {Days(g.PromiseUntil - now)}", Cozy.Mel));
            else if (g.LastPromise != Pledge.None)
                box.Add(Line($"Última promessa · {Governance.PledgeName(g.LastPromise)}", g.LastKept ? $"cumprida · +{GovernmentRules.PromiseMood}" : $"quebrada · −{Mathf.Abs(GovernmentRules.BrokenPromiseMood)}", g.LastKept ? Cozy.Broto : Cozy.Telha));
            string action = Governance.ActionProblem(em);
            foreach (Pledge p in new[] { g.OfferA, g.OfferB })
            {
                if (p == Pledge.None || g.Promise != Pledge.None) continue;
                Pledge chosen = p;
                box.Add(ActionRow($"Prometer · {Governance.PledgeName(p)}",
                    $"{Governance.PledgeGoal(p)} em {GovernmentRules.PromiseDays:0} dias · cumprida +{GovernmentRules.PromiseMood}, não −{Mathf.Abs(GovernmentRules.BrokenPromiseMood)}, por {GovernmentRules.PromiseMoodDays:0} dias",
                    action, () => { if (!Governance.Promise(Em, chosen, out string why)) Say(why); }));
            }
            if (g.NextElectionAt > 0) box.Add(Line("Reeleição", $"em {Days(g.NextElectionAt - now)} · quem tem mais amigos", Cozy.CremeSuave));
        }

        void ContractsBox(EntityManager em, double now, VisualElement box)
        {
            foreach (TradeContract c in Contracts.All(em))
            {
                if (!em.Exists(c.Town) || !em.HasComponent<Town>(c.Town)) continue;
                Entity town = c.Town;
                string name = em.GetComponentData<Town>(town).Name.ToString();
                box.Add(Line($"Contrato · {name}", $"{c.Count} {ItemCatalog.Name(c.Item).ToLowerInvariant()} a {c.Price} · {c.Done}/{GovernmentRules.ContractDeliveries} · próxima em {Days(c.Due - now)}",
                    c.Due - now < WorldTime.DayLength ? Cozy.Telha : Cozy.Creme));
                box.Add(ActionRow(c.OnRoad ? "Entrega na estrada" : "Entregar", $"de carroça · +{c.Count * c.Price} moedas",
                    c.OnRoad ? "a carroça está na estrada" : Contracts.CannotDeliver(em, town), () => { if (!Contracts.Deliver(Em, town, out string why)) Say(why); }));
            }
            if (TownGovernments.Of(em) != TownGovernment.Federation) return;
            Entity carrier = Carrier();
            using var q = em.CreateEntityQuery(typeof(Town));
            using var towns = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in towns)
            {
                Town t = em.GetComponentData<Town>(e);
                if (!t.Known || Contracts.With(em, e, out _)) continue;
                Entity town = e;
                string no = Contracts.CannotPropose(em, town) ?? (carrier == Entity.Null ? "ninguém livre para levar" : null);
                int n = Contracts.AmountFor(t, (int)(now / WorldTime.DayLength));
                box.Add(ActionRow($"Contrato com {t.Name}", $"~{n} {ItemCatalog.Name(Contracts.ItemFor(t)).ToLowerInvariant()} a {Contracts.PriceFor(em, t, Contracts.ItemFor(t))} cada · por emissário", no,
                    () => { if (!Contracts.Propose(Em, town, Carrier(), out string why)) Say(why); }));
            }
        }

        /// <summary>Conselho de Fronteira: cada lote das cidades guarda planta de casa ou de oficina.</summary>
        void CouncilLots(EntityManager em, VisualElement box)
        {
            foreach (Entity post in Cities.All(em))
            {
                Entity place = em.GetComponentData<Outpost>(post).Place;
                if (place == Entity.Null) continue;
                foreach (Entity lot in Cities.Lots(em, place))
                {
                    CityLot l = em.GetComponentData<CityLot>(lot);
                    bool shop = l.Workshop;
                    Entity target = lot;
                    box.Add(ActionRow(shop ? "Lote de oficina" : "Lote de casa", $"{Outposts.Name(em, post)} · “{l.Blueprint}”", null,
                        () => Cities.SetLotWorkshop(Em, target, !shop), shop));
                }
            }
        }
    }
}
