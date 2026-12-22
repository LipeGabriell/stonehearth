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
    /// H3-1, PROVISÓRIO até o Felipe escolher os mockups (Carta-A, Cidade-A/B, Lote-A, Capital-A):
    /// embaixo da ficha do posto na janela Postos, os requisitos da carta com o que falta e
    /// "Conceder carta" com a escolha do prefeito; numa cidade, o prefeito, a diretriz, o produto,
    /// ligada ou o motivo, o cofre, os lotes e as últimas decisões. Linhas e botões do jeito das
    /// outras janelas, sem desenho próprio.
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
            var section = Cozy.Section("Carta de cidade", "icons/award");
            section.style.marginTop = 14;
            var list = Cozy.Inset();
            int i = 0;
            foreach (Cities.Requirement r in Cities.Requirements(em, post))
            {
                var row = Cozy.ListRow(i++ == 0, 30);
                row.Add(Cozy.Icon(r.Ok ? "icons/check" : "icons/x", r.Ok ? Cozy.Sage : Cozy.Terracotta, 14f));
                row.Add(Cozy.Space(8));
                row.Add(Cozy.Txt(r.Label, 13f, r.Ok ? Cozy.Creme : Cozy.Terracotta));
                row.Add(Cozy.Grow());
                row.Add(Cozy.Txt(r.Have, 12f, r.Ok ? Cozy.CremeSuave : Cozy.Terracotta));
                list.Add(row);
            }
            section.Add(list);
            string blocked = Cities.CharterBlocked(em, post);
            Button grant = Cozy.Btn("Conceder carta", () => { _cityPickMayor = !_cityPickMayor; RenderWindow(); },
                _cityPickMayor ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, "icons/award");
            grant.style.alignSelf = Align.FlexStart;
            grant.style.marginTop = 8;
            grant.SetEnabled(blocked == null);
            if (blocked != null) { grant.style.opacity = 0.5f; grant.tooltip = blocked; }
            else grant.tooltip = $"Até {CityRules.MostResidents} moradores · imigrantes · o prefeito administra";
            section.Add(grant);
            if (blocked == null && _cityPickMayor) section.Add(MayorPicker(post, grant: true));
            Add(section);
        }

        /// <summary>Os adultos que podem ser prefeito, com a Mente (3 decisões com Mente 5 ou mais).</summary>
        VisualElement MayorPicker(Entity post, bool grant)
        {
            EntityManager em = Em;
            var pick = Cozy.Inset();
            pick.style.marginTop = 6;
            var people = new List<Entity>();
            foreach (Entity v in Cities.Adults(em, post)) if (Cities.MayorBlocked(em, post, v) == null) people.Add(v);
            people.Sort((a, b) => em.GetComponentData<Villager>(b).Stats.Mind.CompareTo(em.GetComponentData<Villager>(a).Stats.Mind));
            foreach (Entity v in people)
            {
                Villager villager = em.GetComponentData<Villager>(v);
                var row = Cozy.ListRow(pick.childCount == 0, 40);
                row.Add(Portraits.Element(villager.VisualLook, villager.Profession, 24f));
                row.Add(Cozy.Space(10));
                row.Add(Cozy.Txt(villager.Name.ToString(), 13f));
                row.Add(Cozy.Grow());
                int decisions = villager.Stats.Mind >= CityRules.SharpMind ? CityRules.SharpDecisions : CityRules.Decisions;
                row.Add(Cozy.Chip($"Mente {villager.Stats.Mind} · {decisions} decisões", villager.Stats.Mind >= CityRules.SharpMind ? Cozy.ChipKind.Good : Cozy.ChipKind.Plain));
                row.Add(Cozy.Space(8));
                Entity who = v;
                row.Add(Cozy.Btn("Prefeito", () =>
                {
                    string why;
                    bool ok = grant ? Cities.Grant(Em, post, who, out why) : Cities.SetMayor(Em, post, who, out why);
                    _outpostNotice = ok ? null : why;
                    _cityPickMayor = false;
                    RenderWindow();
                }, Cozy.BtnKind.Primary, small: true));
                pick.Add(row);
            }
            if (people.Count == 0) pick.Add(Cozy.Txt("Nenhum adulto mora lá.", 12f, Cozy.CremeSuave));
            return pick;
        }

        // ------------------------------------------------------------------ a ficha da cidade

        void CitySheet(Entity post, in Outpost p)
        {
            EntityManager em = Em;
            City c = Cities.Get(em, post);
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            bool linked = Cities.Linked(em, post, now, out string unlinked);
            var section = Cozy.Section("Cidade", "icons/church", extra: linked ? $"+{Cities.Share(em, post)} pontos à capital" : null);
            section.style.marginTop = 14;

            var state = Cozy.Row(8);
            state.Add(linked ? Cozy.Chip("ligada", Cozy.ChipKind.Good) : Cozy.Chip("desligada: " + unlinked, Cozy.ChipKind.Alarm));
            state.Add(Cozy.Chip($"cofre {c.Coffer}" + (c.TaxInCart > 0 ? $" · {c.TaxInCart} na carroça" : ""), Cozy.ChipKind.Honey, "icons/coins"));
            string dispatch = Cities.DispatchProblem(em, post);
            if (dispatch != null) state.Add(Cozy.Chip(dispatch, Cozy.ChipKind.Alarm));
            string lotProblem = Cities.LotProblem(em, post);
            if (lotProblem != null) state.Add(Cozy.Chip(lotProblem, Cozy.ChipKind.Bad));
            section.Add(state);

            // O prefeito, com a Mente e o botão de trocar.
            var mayorRow = Cozy.Row(8);
            mayorRow.style.marginTop = 8;
            mayorRow.Add(Cozy.Txt("Prefeito", 13f, Cozy.CremeSuave));
            Entity mayor = Cities.Mayor(em, post);
            if (mayor != Entity.Null)
            {
                Villager who = em.GetComponentData<Villager>(mayor);
                mayorRow.Add(Portraits.Element(who.VisualLook, who.Profession, 24f));
                mayorRow.Add(Cozy.Txt(who.Name.ToString(), 14f));
                int decisions = Cities.MostDecisions(em, post, mayor);
                mayorRow.Add(Cozy.Chip($"Mente {who.Stats.Mind} · {decisions} decisões", Cozy.ChipKind.Plain));
            }
            else mayorRow.Add(Cozy.Chip("ninguém", Cozy.ChipKind.Alarm));
            mayorRow.Add(Cozy.Grow());
            mayorRow.Add(Cozy.Btn("Trocar", () => { _cityPickMayor = !_cityPickMayor; RenderWindow(); }, _cityPickMayor ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true));
            section.Add(mayorRow);
            if (_cityPickMayor) section.Add(MayorPicker(post, grant: false));

            // A diretriz, com o que cada uma faz.
            var directives = Cozy.Row(6);
            directives.style.marginTop = 8;
            directives.Add(Cozy.Txt("Diretriz", 13f, Cozy.CremeSuave));
            foreach (CityDirective d in new[] { CityDirective.Grow, CityDirective.Produce, CityDirective.Defend, CityDirective.Keep })
            {
                CityDirective chosen = d;
                Button b = Cozy.Btn(DirectiveName(d), () => { Cities.SetDirective(Em, post, chosen); RenderWindow(); },
                    c.Directive == d ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true);
                b.tooltip = DirectiveGives(d);
                directives.Add(b);
            }
            section.Add(directives);
            section.Add(Cozy.Txt(DirectiveGives(c.Directive), 12f, Cozy.CremeSuave, wrap: true));

            // O produto da cidade (uma receita das oficinas dela).
            var product = Cozy.Row(8);
            product.style.marginTop = 8;
            product.Add(Cozy.Txt("Produto", 13f, Cozy.CremeSuave));
            product.Add(Cozy.Txt(c.Product >= 0 && c.Product < Recipes.All.Length ? Recipes.All[c.Product].Name : "nenhum", 13f));
            product.Add(Cozy.Grow());
            product.Add(Cozy.Btn("Mudar", () => { _cityPickProduct = !_cityPickProduct; RenderWindow(); }, _cityPickProduct ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true));
            section.Add(product);
            if (_cityPickProduct) section.Add(ProductPicker(post, p.Place));

            // Os lotes: livres, em obra, sem planta; marcar e tirar.
            List<Entity> lots = Cities.Lots(em, p.Place);
            int free = 0;
            foreach (Entity lot in lots) if (Cities.Free(em, lot, now)) free++;
            var lotHead = Cozy.Row(8);
            lotHead.style.marginTop = 8;
            lotHead.Add(Cozy.Txt("Lotes", 13f, Cozy.CremeSuave));
            lotHead.Add(Cozy.Chip($"{free} livres de {lots.Count}", free > 0 ? Cozy.ChipKind.Good : Cozy.ChipKind.Plain));
            lotHead.Add(Cozy.Grow());
            lotHead.Add(Cozy.Btn("Marcar lote", () => { _cityPickBlueprint = !_cityPickBlueprint; RenderWindow(); }, _cityPickBlueprint ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, "icons/notepad", small: true));
            section.Add(lotHead);
            if (_cityPickBlueprint) section.Add(BlueprintPicker());
            if (lots.Count > 0)
            {
                var list = Cozy.Inset();
                foreach (Entity lot in lots)
                {
                    CityLot l = em.GetComponentData<CityLot>(lot);
                    var row = Cozy.ListRow(list.childCount == 0, 32);
                    row.Add(Cozy.Txt(l.Blueprint.ToString(), 13f));
                    row.Add(Cozy.Grow());
                    string word = l.Missing ? "sem planta" : em.GetBuffer<CityLotSite>(lot).Length > 0 ? "em obra"
                        : l.NoReplanUntil > now ? $"espera {math.ceil((float)((l.NoReplanUntil - now) / WorldTime.DayLength)):0} d" : "livre";
                    row.Add(Cozy.Chip(word, l.Missing ? Cozy.ChipKind.Bad : Cozy.ChipKind.Plain));
                    row.Add(Cozy.Space(6));
                    int3 at = l.At;
                    row.Add(Cozy.Btn("Ver", () => ShowOutpostLocation(at), Cozy.BtnKind.Ghost, small: true));
                    Entity gone = lot;
                    row.Add(Cozy.Btn("Tirar", () => { Cities.RemoveLot(Em, gone); RenderWindow(); }, Cozy.BtnKind.Ghost, small: true));
                    list.Add(row);
                }
                section.Add(list);
            }

            // As últimas decisões do prefeito.
            DynamicBuffer<CityDecision> decided = em.GetBuffer<CityDecision>(post, true);
            if (decided.Length > 0)
            {
                section.Add(Cozy.SectionHead("Decisões", "icons/notepad"));
                var list = Cozy.Inset();
                for (int k = decided.Length - 1; k >= 0; k--)
                {
                    CityDecision d = decided[k];
                    var row = Cozy.ListRow(list.childCount == 0, 26);
                    int hour = (int)d.Hour, minute = (int)((d.Hour - hour) * 60f);
                    row.Add(Cozy.Txt($"dia {d.Day} · {hour:00}:{minute:00}", 12f, Cozy.CremeSuave));
                    row.Add(Cozy.Space(10));
                    row.Add(Cozy.Txt(d.Text.ToString(), 13f));
                    list.Add(row);
                }
                section.Add(list);
            }
            Add(section);
        }

        /// <summary>As receitas das oficinas prontas da cidade.</summary>
        VisualElement ProductPicker(Entity post, Entity place)
        {
            EntityManager em = Em;
            var pick = Cozy.Inset();
            pick.style.marginTop = 6;
            var map = new SettlementMap();
            map.Refresh(em);
            List<Hearth.Voxels.Mechanics.PartKind> stations = Cities.Stations(em, place, map);
            var row = Cozy.Row(6);
            row.style.flexWrap = Wrap.Wrap;
            row.Add(Cozy.Btn("nenhum", () => { Cities.SetProduct(Em, post, -1); _cityPickProduct = false; RenderWindow(); }, Cozy.BtnKind.Ghost, small: true));
            for (int i = 0; i < Recipes.All.Length; i++)
            {
                if (!stations.Contains(Recipes.All[i].Station)) continue;
                int recipe = i;
                row.Add(Cozy.Btn(Recipes.All[i].Name, () => { Cities.SetProduct(Em, post, recipe); _cityPickProduct = false; RenderWindow(); }, Cozy.BtnKind.Secondary, small: true));
            }
            pick.Add(row);
            if (stations.Count == 0) pick.Add(Cozy.Txt("Nenhuma oficina pronta na cidade.", 12f, Cozy.CremeSuave));
            return pick;
        }

        /// <summary>As plantas salvas: a escolhida vai para o cursor da zona Lote.</summary>
        VisualElement BlueprintPicker()
        {
            var pick = Cozy.Inset();
            pick.style.marginTop = 6;
            var row = Cozy.Row(6);
            row.style.flexWrap = Wrap.Wrap;
            foreach ((string _, Blueprint bp) in Blueprints.List())
            {
                Blueprint chosen = bp;
                row.Add(Cozy.Btn(bp.name, () =>
                {
                    _cityPickBlueprint = false;
                    ToolController.Instance?.BeginLot(chosen);
                    CloseWindow();
                }, Cozy.BtnKind.Secondary, "icons/notepad", small: true));
            }
            pick.Add(row);
            if (row.childCount == 0) pick.Add(Cozy.Txt("Nenhuma planta salva.", 12f, Cozy.CremeSuave));
            return pick;
        }

        /// <summary>No painel da vila: "Capital" e os pontos que vêm de cada cidade ligada.</summary>
        void CapitalLine(VisualElement panel)
        {
            EntityManager em = Em;
            if (!Cities.IsCapital(em)) return;
            var row = Cozy.Row(6);
            row.style.marginTop = 6;
            row.Add(Cozy.Chip("Capital", Cozy.ChipKind.Honey, "icons/church"));
            foreach (Entity post in Cities.All(em))
            {
                int share = Cities.Share(em, post);
                if (share > 0) row.Add(Cozy.Chip($"{Outposts.Name(em, post)} +{share}", Cozy.ChipKind.Good));
            }
            panel.Add(row);
        }
    }
}
