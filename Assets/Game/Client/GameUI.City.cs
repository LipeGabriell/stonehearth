using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// H3-1, a carta e a cidade (prancha prefeito), na aba Geral da Cidade com o lugar escolhido e embaixo
    /// da ficha do posto na janela Postos: num posto, os requisitos da carta com o que falta e "Conceder
    /// carta"; numa cidade, quem tem a prefeitura, a diretriz, o produto, ligada ou o motivo, o cofre, os
    /// lotes e as últimas decisões.
    /// </summary>
    public partial class GameUI
    {
        bool _cityPickMayor, _cityPickProduct, _cityPickBlueprint;

        static string DirectiveName(CityDirective d) => d switch
        {
            CityDirective.Grow => "Crescer",
            CityDirective.Produce => "Produzir",
            CityDirective.Defend => "Defender",
            _ => "Manter",
        };

        /// <summary>O que a diretriz dá, numa linha (a dica do botão).</summary>
        static string DirectiveGives(CityDirective d) => d switch
        {
            CityDirective.Grow => "Quem chega: Fazendeiro, depois Trabalhador · uma casa a mais, enquanto houver lote",
            CityDirective.Produce => "Quem chega: o ofício da oficina vazia · o produto da cidade sempre na fila",
            CityDirective.Defend => $"Quem chega: Guarda, até 1 a cada {CityRules.ResidentsPerGuard} · lança e funda até 1 por miliciano",
            _ => "Quem chega: Trabalhador · nada mais",
        };

        /// <summary>Na janela Postos, embaixo das colunas do posto escolhido: a carta ou a cidade.</summary>
        void CityStrip(Entity post)
        {
            EntityManager em = Em;
            if (!em.Exists(post) || !em.HasComponent<Outpost>(post)) return;
            Outpost p = em.GetComponentData<Outpost>(post);
            if (Cities.IsCity(em, post)) CitySheet(post, p);
            else if (p.Phase == OutpostPhase.Founded) CharterSheet(post);
        }

        // ------------------------------------------------------------------ a carta

        void CharterSheet(Entity post)
        {
            EntityManager em = Em;
            VisualElement card = Cozy.Quadro("Carta de cidade", Cozy.Familia.Cidade);
            card.name = "carta";
            card.style.marginTop = _windowKind == "postos" ? 14 : 0;
            foreach (Cities.Requirement r in Cities.Requirements(em, post))
                card.Add(Cozy.Entrada(Cozy.Caixa(r.Ok, null), r.Label, null, Cozy.Txt(Capital(r.Have), 16f, r.Ok ? Cozy.Ganho : Cozy.Falta), espaco: 3f));
            string blocked = Cities.CharterBlocked(em, post);
            Button grant = Cozy.BotaoGuia("Conceder carta", () => { _cityPickMayor = !_cityPickMayor; RenderWindow(); },
                Cozy.BotaoTipo.Escolhido, altura: 38f, ligado: blocked == null);
            grant.name = "conceder-carta";
            grant.style.alignSelf = Align.FlexEnd;
            grant.style.marginTop = 10;
            grant.tooltip = blocked ?? $"Até {CityRules.MostResidents} moradores, com gente nova chegando; quem tem a prefeitura administra.";
            card.Add(grant);
            if (blocked == null && _cityPickMayor) card.Add(MayorPicker(post, grant: true));
            Add(card);
        }

        /// <summary>Os adultos que podem ter a prefeitura, com a Mente (3 decisões com Mente 5 ou mais).</summary>
        VisualElement MayorPicker(Entity post, bool grant)
        {
            EntityManager em = Em;
            var pick = Cozy.Column();
            pick.name = "prefeitos";
            pick.style.marginTop = 6;
            var people = new List<Entity>();
            foreach (Entity v in Cities.Adults(em, post)) if (Cities.MayorBlocked(em, post, v) == null) people.Add(v);
            people.Sort((a, b) => em.GetComponentData<Villager>(b).Stats.Mind.CompareTo(em.GetComponentData<Villager>(a).Stats.Mind));
            foreach (Entity v in people)
            {
                Villager villager = em.GetComponentData<Villager>(v);
                int decisions = villager.Stats.Mind >= CityRules.SharpMind ? CityRules.SharpDecisions : CityRules.Decisions;
                Entity who = v;
                Button choose = Cozy.BotaoGuia("Escolher", () =>
                {
                    string why;
                    bool ok = grant ? Cities.Grant(Em, post, who, out why) : Cities.SetMayor(Em, post, who, out why);
                    _outpostNotice = ok ? null : why;
                    _cityPickMayor = false;
                    RenderWindow();
                }, altura: 34f, tamanho: 15f);
                choose.name = "prefeito-" + villager.Id;
                pick.Add(Cozy.Entrada(Portraits.Element(villager.VisualLook, villager.Profession, 38f), Lives.FullName(em, v), $"Mente {villager.Stats.Mind} · {decisions} decisões por dia", choose,
                    villager.Stats.Mind >= CityRules.SharpMind ? Cozy.Ganho : (Color?)null, 4f));
            }
            if (people.Count == 0) pick.Add(Cozy.Txt("Nenhum adulto mora lá.", 16f, Cozy.CremeSuave));
            return pick;
        }

        // ------------------------------------------------------------------ a ficha da cidade (prancha prefeito)

        void CitySheet(Entity post, in Outpost p)
        {
            EntityManager em = Em;
            City c = Cities.Get(em, post);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            bool linked = Cities.Linked(em, post, now, out string unlinked);
            var columns = Cozy.Row(0);
            columns.name = "cidade-ficha";
            columns.style.marginBottom = 0;
            columns.style.marginTop = _windowKind == "postos" ? 14 : 0;
            columns.style.alignItems = Align.FlexStart;
            VisualElement left = Cozy.Column(), right = Cozy.Column();
            Share(left, right: 12f);
            Share(right);
            columns.Add(left);
            columns.Add(right);

            // A prefeitura, o estado da cidade.
            VisualElement hall = Cozy.Cartao(13f);
            Entity mayor = Cities.Mayor(em, post);
            Button swap = Cozy.BotaoGuia("Trocar", () => { _cityPickMayor = !_cityPickMayor; RenderWindow(); }, _cityPickMayor ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 36f);
            swap.name = "trocar-prefeito";
            if (mayor != Entity.Null)
            {
                Villager who = em.GetComponentData<Villager>(mayor);
                hall.Add(Cozy.Entrada(Portraits.Element(who.VisualLook, who.Profession, 42f), Lives.FullName(em, mayor), $"Prefeitura · Mente {who.Stats.Mind} · {Cities.MostDecisions(em, post, mayor)} decisões por dia", swap));
            }
            else hall.Add(Cozy.Entrada(Cozy.Icon("icons/crown", Cozy.Mel, 34f), "Sem prefeito", "Ninguém decide pela cidade", swap, Cozy.Falta));
            if (_cityPickMayor) hall.Add(MayorPicker(post, grant: false));
            VisualElement state = Cozy.Placa(8f);
            state.style.marginTop = 9;
            state.Add(Cozy.Txt(linked ? $"Ligada · +{Cities.Share(em, post)} pontos à capital" : "Desligada: " + unlinked, 16f, linked ? Cozy.Ganho : Cozy.Falta, wrap: true));
            state.Add(Cozy.Txt($"{c.Coffer} moedas no cofre" + (c.TaxInCart > 0 ? $", {c.TaxInCart} na carroça" : ""), 15f, Cozy.Creme));
            string dispatch = Cities.DispatchProblem(em, post);
            if (dispatch != null) state.Add(Cozy.Txt(Capital(dispatch), 15f, Cozy.Falta, wrap: true));
            hall.Add(state);
            hall.style.marginBottom = 11;
            left.Add(hall);

            // A diretriz, com o que cada uma faz, e o produto da cidade.
            VisualElement order = Cozy.Cartao(13f);
            var directives = Cozy.Row(0);
            directives.name = "diretrizes";
            directives.style.marginBottom = 7;
            foreach (CityDirective d in new[] { CityDirective.Grow, CityDirective.Produce, CityDirective.Defend, CityDirective.Keep })
            {
                CityDirective chosen = d;
                VisualElement b = Cozy.Aba(DirectiveName(d), null, c.Directive == d, () => { Cities.SetDirective(Em, post, chosen); RenderWindow(); });
                b.name = "diretriz-" + d;
                b.style.flexBasis = 0;
                b.style.height = 38;
                b.tooltip = DirectiveGives(d);
                if (d == CityDirective.Keep) b.style.marginRight = 0;
                directives.Add(b);
            }
            order.Add(directives);
            order.Add(Cozy.Txt(DirectiveGives(c.Directive), 15f, Cozy.CremeSuave, wrap: true));
            bool made = c.Product >= 0 && c.Product < Recipes.All.Length;
            Button product = Cozy.BotaoGuia(made ? Recipes.All[c.Product].Name : "Nenhum", () => { _cityPickProduct = !_cityPickProduct; RenderWindow(); }, depois: _cityPickProduct ? Cozy.Sinal.Cima : Cozy.Sinal.Baixo, altura: 34f, tamanho: 15f);
            product.name = "produto-cidade";
            order.Add(Cozy.Entrada(made ? Cozy.ItemIcon(Recipes.All[c.Product].Out, 32f) : Cozy.Icone("hammer", 32f), "Produto da cidade", null, product));
            if (_cityPickProduct) order.Add(ProductPicker(post, p.Place));
            left.Add(order);

            // As últimas decisões.
            VisualElement deeds = Cozy.Quadro("Decisões da prefeitura", Cozy.Familia.Cidade);
            deeds.name = "decisoes";
            deeds.style.marginBottom = 11;
            DynamicBuffer<CityDecision> decided = em.GetBuffer<CityDecision>(post, true);
            int today = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            for (int k = decided.Length - 1; k >= 0; k--)
            {
                CityDecision d = decided[k];
                string day = d.Day == today ? "Hoje" : d.Day == today - 1 ? "Ontem" : "Dia " + d.Day;
                VisualElement line = Cozy.Entrada(null, d.Text.ToString(), null, Cozy.Txt(day, 15f, Cozy.CremeSuave), espaco: 2f);
                line.Query<Label>().ForEach(l => l.style.whiteSpace = WhiteSpace.Normal);
                deeds.Add(line);
            }
            if (decided.Length == 0) deeds.Add(Cozy.Txt("Nenhuma ainda.", 16f, Cozy.CremeSuave));
            right.Add(deeds);

            // Os lotes: livres, em obra, sem planta; marcar e tirar.
            List<Entity> lots = Cities.Lots(em, p.Place);
            int free = 0;
            foreach (Entity lot in lots) if (Cities.Free(em, lot, now)) free++;
            VisualElement plots = Cozy.Quadro("Lotes", Cozy.Familia.Cidade, $"{free} livres de {lots.Count}");
            plots.name = "lotes";
            string lotProblem = Cities.LotProblem(em, post);
            if (lotProblem != null) plots.Add(Cozy.Txt(Capital(lotProblem), 15f, Cozy.Falta, wrap: true));
            foreach (Entity lot in lots)
            {
                CityLot l = em.GetComponentData<CityLot>(lot);
                string word = l.Missing ? "Sem planta" : em.GetBuffer<CityLotSite>(lot).Length > 0 ? "Em obra"
                    : l.NoReplanUntil > now ? $"Espera {math.ceil((float)((l.NoReplanUntil - now) / WorldTime.DayLength)):0} dias" : "Livre";
                int3 at = l.At;
                Entity gone = lot;
                var buttons = Cozy.Row(0);
                buttons.style.marginBottom = 0;
                buttons.Add(Cozy.BotaoGuia("Ver", () => ShowOutpostLocation(at), altura: 32f, tamanho: 14f));
                buttons.Add(Cozy.Space(6));
                buttons.Add(Cozy.BotaoGuia("Tirar", () => { Cities.RemoveLot(Em, gone); RenderWindow(); }, altura: 32f, tamanho: 14f));
                plots.Add(Cozy.Entrada(Cozy.Icone("house", 30f), l.Blueprint.ToString(), word, buttons, l.Missing ? Cozy.Falta : (Color?)null, 3f));
            }
            Button mark = Cozy.BotaoGuia("Marcar lote", () => { _cityPickBlueprint = !_cityPickBlueprint; RenderWindow(); }, Cozy.BotaoTipo.Escolhido, altura: 36f);
            mark.name = "marcar-lote";
            mark.style.alignSelf = Align.FlexEnd;
            mark.style.marginTop = 8;
            plots.Add(mark);
            if (_cityPickBlueprint) plots.Add(BlueprintPicker());
            right.Add(plots);
            Add(columns);
        }

        /// <summary>As receitas das oficinas prontas da cidade.</summary>
        VisualElement ProductPicker(Entity post, Entity place)
        {
            EntityManager em = Em;
            var pick = Cozy.Column();
            pick.style.marginTop = 6;
            var map = new SettlementMap();
            map.Refresh(em);
            List<Hearth.Voxels.Mechanics.PartKind> stations = Cities.Stations(em, place, map);
            var row = Cozy.Row(6);
            row.style.flexWrap = Wrap.Wrap;
            row.Add(Cozy.BotaoGuia("Nenhum", () => { Cities.SetProduct(Em, post, -1); _cityPickProduct = false; RenderWindow(); }, altura: 32f, tamanho: 14f));
            for (int i = 0; i < Recipes.All.Length; i++)
            {
                if (!stations.Contains(Recipes.All[i].Station)) continue;
                int recipe = i;
                row.Add(Cozy.BotaoGuia(Recipes.All[i].Name, () => { Cities.SetProduct(Em, post, recipe); _cityPickProduct = false; RenderWindow(); }, altura: 32f, tamanho: 14f));
            }
            pick.Add(row);
            if (stations.Count == 0) pick.Add(Cozy.Txt("Nenhuma oficina pronta na cidade.", 15f, Cozy.CremeSuave));
            return pick;
        }

        /// <summary>As plantas salvas: a escolhida vai para o cursor da zona Lote.</summary>
        VisualElement BlueprintPicker()
        {
            var pick = Cozy.Column();
            pick.style.marginTop = 6;
            var row = Cozy.Row(6);
            row.style.flexWrap = Wrap.Wrap;
            foreach ((string _, Blueprint bp) in Blueprints.List())
            {
                Blueprint chosen = bp;
                row.Add(Cozy.BotaoGuia(bp.name, () =>
                {
                    _cityPickBlueprint = false;
                    ToolController.Instance?.BeginLot(chosen);
                    CloseWindow();
                }, altura: 32f, tamanho: 14f));
            }
            pick.Add(row);
            if (row.childCount == 0) pick.Add(Cozy.Txt("Nenhuma planta salva.", 15f, Cozy.CremeSuave));
            return pick;
        }
    }
}
