using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A janela Cidade (interface lote 3; pranchas cidade-geral, cidade-estoque, cidade-travando e
    /// prefeito): o cabeçalho com o lugar, as abas, e na Geral o lugar escolhido (a vila, um posto ou uma
    /// cidade) e, na vila, as partes: resumo, rumo, tesouro e regras, governo e postos. O estoque mostra
    /// cada lugar no seu quadro; as metas, o caminho de títulos ao lado da lista. Vizinhos e Diário têm
    /// janela própria (GameUI.Vizinhos.cs, GameUI.Diario.cs); o Mapa fica em GameUI.Hud.cs.
    /// </summary>
    public partial class GameUI
    {
        /// <summary>O lugar escolhido na Geral (Null: o da câmera).</summary>
        Entity _townPlace;

        enum TownPart { Summary, Path, Treasury, Government, Posts }
        TownPart _townPart;

        /// <summary>Um quadro da janela, na cor da família dela.</summary>
        VisualElement Section(string title, string note = null)
        {
            bool side = note == null || note.Length <= 34;
            VisualElement card = Cozy.Quadro(title, WindowFamily() ?? Cozy.Familia.Cidade, side ? note : null);
            if (!side) card.Add(Cozy.Txt(note, 14f, Cozy.CremeSuave, wrap: true));
            return card;
        }

        /// <summary>Uma linha de um quadro: o nome à esquerda, o valor à direita.</summary>
        static VisualElement Line(string label, string value, Color? valueColour = null, string icon = null)
        {
            var right = new VisualElement();
            right.style.flexShrink = 1;
            right.style.maxWidth = Length.Percent(74);
            Label v = Cozy.Txt(Capital(value), 16f, valueColour ?? Cozy.Creme, wrap: true);
            v.style.unityTextAlign = TextAnchor.MiddleRight;
            right.Add(v);
            VisualElement line = Cozy.Entrada(icon != null ? Cozy.IconeOu(icon, Color.white, 30f) : null, label, null, right, espaco: 3f);
            right.style.flexShrink = 1;
            return line;
        }

        /// <summary>A altura livre do corpo da janela com abas, menos o que já foi tomado.</summary>
        float TownHeight(float taken = 0f)
        {
            float h = _hud.layout.height;
            if (float.IsNaN(h) || h <= 0f) h = 900f;
            return Mathf.Max(260f, h - TopoLivre - BaseLivre - 14f - 70f - 56f - 32f - taken);
        }

        static void Share(VisualElement e, float grow = 1f, float right = 0f)
        {
            e.style.flexGrow = grow;
            e.style.flexShrink = 1;
            e.style.flexBasis = 0;
            e.style.minWidth = 0;
            e.style.marginRight = right;
        }

        // ------------------------------------------------------------------ a janela

        void ResetTownWindow()
        {
            _townPlace = Entity.Null;
            _townPart = TownPart.Summary;
            _townTrading = _townAnimals = false;
        }

        /// <summary>O lugar que a janela mostra: o escolhido nela, senão o da câmera.</summary>
        Entity TownPlace()
        {
            if (_townPlace != Entity.Null && Em.Exists(_townPlace)) return _townPlace;
            return Settlements.Watched(Em);
        }

        void TownWindow()
        {
            EntityManager em = Em;
            string village = VillageName.Of(em);
            _windowTitle.text = _windowTab switch
            {
                "Vizinhos" => "Vizinhos",
                "Diário" => "Diário de " + village,
                "Geral" => "Cidade · " + Settlements.Name(em, TownPlace()),
                _ => "Cidade · " + village,
            };
            if (_windowTab != "Travando") _stuckFresh = false; // back on the tab: worked out again at once
            string[] tabs = { "Geral", "Travando", "Estoque", "Metas", "Diário", "Vizinhos", "Mapa" };
            for (int i = 0; i < tabs.Length; i++)
            {
                string key = tabs[i];
                _windowTabs.Add(NamedTab(key, _windowTab == key, "cidade-aba-" + key, () => { _windowTab = key; RenderWindow(); }, last: i == tabs.Length - 1, count: key == "Travando" ? _bottlenecks.Count : -1));
            }
            switch (_windowTab)
            {
                case "Travando": StuckTab(); break;
                case "Estoque": StockTab(); break;
                case "Metas": GoalsTab(); break;
                case "Diário": DiaryTab(); break;
                case "Vizinhos": TownsTab(); break;
                case "Mapa": MapTab(); break;
                default: OverviewTab(); break;
            }
        }

        /// <summary>A vila e os postos e cidades de pé, na ordem.</summary>
        static List<Entity> TownPlaces(EntityManager em)
        {
            var places = new List<Entity> { Settlements.Village(em) };
            foreach (Entity post in Outposts.All(em))
            {
                Outpost p = em.GetComponentData<Outpost>(post);
                if (p.Phase == OutpostPhase.Founded && p.Place != Entity.Null && em.Exists(p.Place)) places.Add(p.Place);
            }
            return places;
        }

        // ------------------------------------------------------------------ geral

        void OverviewTab()
        {
            EntityManager em = Em;
            Entity village = Settlements.Village(em);
            Entity place = TownPlace();
            List<Entity> places = TownPlaces(em);
            if (!places.Contains(place)) place = village;

            var top = Cozy.Row(0);
            top.name = "cidade-lugares";
            top.style.marginBottom = 9;
            top.style.flexWrap = Wrap.Wrap;
            foreach (Entity e in places)
            {
                Entity one = e;
                VisualElement f = Cozy.Filtro(Settlements.Name(em, e), e == place, () => { _townPlace = one; RenderWindow(); }, familia: Cozy.Familia.Cidade);
                f.name = "lugar-" + e.Index;
                top.Add(f);
            }
            top.Add(Cozy.Grow());
            Add(top);
            if (place != village) { PlaceOverview(place); return; }

            bool city = TownRanks.Of(em).Rank >= TownRanks.City;
            if (_townPart == TownPart.Government && !city) _townPart = TownPart.Summary;
            void Part(TownPart part, string label)
            {
                VisualElement f = Cozy.Filtro(label, _townPart == part, () => { _townPart = part; RenderWindow(); });
                f.name = "cidade-parte-" + part;
                top.Add(f);
            }
            Part(TownPart.Summary, "Resumo");
            Part(TownPart.Path, "Rumo");
            Part(TownPart.Treasury, "Tesouro e regras");
            if (city) Part(TownPart.Government, "Governo"); // H3-3: o governo vem na Cidade
            Part(TownPart.Posts, "Postos");
            top[top.childCount - 1].style.marginRight = 0;

            switch (_townPart)
            {
                case TownPart.Path: Add(RumoPanel(em)); break;
                case TownPart.Treasury: TreasuryPart(em); break;
                case TownPart.Government: Add(GovernmentPanel(em)); break;
                case TownPart.Posts: PostsPart(em, places); break;
                default: SummaryPart(em, places); break;
            }
        }

        /// <summary>Um cartão com o nome, a barra até o próximo título e os números do lugar.</summary>
        static VisualElement StatusCard(VisualElement title, params VisualElement[] numbers)
        {
            VisualElement card = Cozy.Cartao(13f);
            card.name = "cidade-estado";
            card.style.marginBottom = 11;
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            title.style.flexGrow = 2;
            title.style.flexBasis = 0;
            row.Add(title);
            foreach (VisualElement n in numbers) row.Add(n);
            card.Add(row);
            return card;
        }

        static VisualElement MoodNumber(int people, float mood)
        {
            MoodLevel level = MoodLevels.Of(mood);
            return Cozy.Numero(Cozy.Icon(MoodIcon(level), MoodColor(level), 38f), people > 0 ? MoodLevels.Name(level) : "Ninguém", "Ânimo");
        }

        void SummaryPart(EntityManager em, List<Entity> places)
        {
            Entity colony = Colony.Ensure(em);
            CountPeople(out int people, out float mood);
            TownScore score = TownScore.Compute(em);
            ColonyRank rank = TownRanks.Of(em);

            var title = Cozy.Column();
            title.Add(Cozy.Heading($"{TownRanks.Names[rank.Rank]} · {score.Total.ToString("N0", PtBr)} pontos", 22f));
            if (rank.Rank < TownRanks.Top)
            {
                VisualElement bar = Cozy.Medida(TownRanks.Progress(rank.Rank, score.Total), Cozy.MedidaMel);
                bar.style.marginTop = bar.style.marginBottom = 5;
                title.Add(bar);
                string landmark = TownRanks.NeedsLandmark(rank.Rank + 1) ? $" e {TownRanks.Landmark(rank.Rank + 1)}" : "";
                string next = $"{TownRanks.Names[rank.Rank + 1]} aos {TownRanks.From[rank.Rank + 1].ToString("N0", PtBr)} pontos{landmark}";
                if (rank.Rank + 1 == TownRanks.RegionalCenter && TownRanks.RegionalRequirement(em) is string regional) next += " · " + regional;
                title.Add(Cozy.Txt(next, 14f, Cozy.CremeSuave, wrap: true));
            }
            Add(StatusCard(title,
                Cozy.Numero(Cozy.Icone("people", 40f), people.ToString(), "Moradores"),
                MoodNumber(people, mood),
                Cozy.Numero(Cozy.Icone("bread", 40f), Colony.Stock(em).Food.ToString(), "Comida"),
                Cozy.Numero(Cozy.Icone("coins", 40f), em.GetComponentData<Treasury>(colony).Coins.ToString(), "Moedas")));

            // Uma escolha esperando vem antes de tudo.
            bool pathWaits = TownPaths.Of(em).Pending > 0, stanceWaits = TownStances.Of(em) == TownStance.None && TownStances.CanChoose(em);
            if (pathWaits || stanceWaits)
            {
                VisualElement call = Cozy.Placa(4f);
                call.name = "rumo-espera";
                call.style.marginBottom = 8;
                var row = Cozy.Row(0);
                row.style.marginBottom = 0;
                row.Add(Cozy.Icone("flag", 30f));
                Label l = Cozy.Txt(pathWaits ? "Escolha um rumo para a vila" : "Escolha a postura da vila", 17f, Cozy.Mel);
                l.style.marginLeft = 11;
                l.style.flexGrow = 1;
                row.Add(l);
                Button go = Cozy.BotaoGuia("Escolher", () => { _townPart = TownPart.Path; RenderWindow(); }, Cozy.BotaoTipo.Escolhido, altura: 34f, tamanho: 15f);
                go.name = "rumo-escolher";
                row.Add(go);
                call.Add(row);
                Add(call);
            }

            var columns = Cozy.Row(0);
            columns.style.marginBottom = 0;
            columns.style.alignItems = Align.Stretch;
            VisualElement points = Section("Pontuação", $"{score.Total.ToString("N0", PtBr)} pontos");
            bool tight = pathWaits || stanceWaits; // com a escolha à espera, as linhas se apertam e a janela não rola
            void Point(string icon, string label, int n)
            {
                VisualElement line = Cozy.Entrada(Cozy.IconeOu(icon, Color.white, tight ? 26f : 32f), label, null, Cozy.Txt(n.ToString("N0", PtBr), 17f), espaco: tight ? 0f : 3f);
                if (tight) line.style.minHeight = 28;
                points.Add(line);
            }
            Point("icones/people", "Moradores", score.FromPeople);
            Point("icones/house", "Casas prontas", score.FromHouses);
            Point("icons/pouch", "Estoque", score.FromStock);
            Point("icones/award", "Metas", score.FromGoals);
            Point("icones/heart", "Ânimo", score.FromMood);
            Point("icones/flag", "Praça", score.FromMonuments);
            if (score.Relics > 0) Point("icons/estrela", "Relíquias", score.FromRelics);
            Share(points, right: 11f);
            columns.Add(points);
            VisualElement arrive = NewcomersCard(em);
            Share(arrive, right: 11f);
            columns.Add(arrive);
            VisualElement works = WorksCard(em, places);
            Share(works);
            columns.Add(works);
            Add(columns);
        }

        /// <summary>O que falta para gente nova vir morar.</summary>
        VisualElement NewcomersCard(EntityManager em)
        {
            ImmigrationCheck check = ImmigrationCheck.Of(em);
            VisualElement card = Section("Novos moradores");
            card.name = "novos-moradores";
            void Need(VisualElement icon, string label, string value, bool ok) => card.Add(Cozy.Entrada(icon, label, null, Cozy.Txt(value, 17f, ok ? Cozy.Ganho : Cozy.Falta), espaco: 3f));
            Need(Cozy.Icone("bread", 32f), "Comida", $"{check.Food} / {check.FoodNeeded}", check.FoodOk);
            MoodLevel level = MoodLevels.Of(check.Mood);
            Need(Cozy.Icon(MoodIcon(level), MoodColor(level), 30f), "Ânimo", $"{Mathf.RoundToInt(check.Mood * 100f)}% / {Mathf.RoundToInt(check.MoodNeeded * 100f)}%", check.MoodOk);
            Need(Cozy.Icone("people", 32f), "Moradores", $"{check.AtHome} / {ImmigrationCheck.MostPeople}", check.RoomOk);
            if (!check.BannerOk) Need(Cozy.Icone("flag", 32f), "Estandarte", "Fora do lugar", false); // H1-4
            VisualElement slab = Cozy.Placa();
            slab.style.marginTop = 10;
            if (check.All) slab.Add(Cozy.Txt("Alguém pode chegar", 17f, Cozy.Ganho));
            else if (!check.FoodOk)
            {
                slab.Add(Cozy.Txt($"Falta {check.FoodNeeded - check.Food} de comida", 17f, Cozy.Falta));
                Button food = Cozy.BotaoGuia("Ver estoque", () => SelectTab("Estoque"), altura: 34f, tamanho: 15f);
                food.style.alignSelf = Align.FlexStart;
                food.style.marginTop = 8;
                slab.Add(food);
            }
            else if (!check.MoodOk)
            {
                slab.Add(Cozy.Txt("Ânimo baixo", 17f, Cozy.Falta));
                Button folk = Cozy.BotaoGuia("Ver moradores", () => OpenWindow("moradores", "Lista"), altura: 34f, tamanho: 15f);
                folk.style.alignSelf = Align.FlexStart;
                folk.style.marginTop = 8;
                slab.Add(folk);
            }
            else slab.Add(Cozy.Txt(!check.RoomOk ? "A vila está cheia" : "O estandarte está fora do lugar", 17f, Cozy.Falta));
            card.Add(slab);
            return card;
        }

        static string SiteName(EntityManager em, Entity e, in ConstructionSite s) =>
            em.HasComponent<BuildingSpec>(e) ? $"Casa {em.GetComponentData<BuildingSpec>(e).Room.Size.x} × {em.GetComponentData<BuildingSpec>(e).Room.Size.y}" : s.Refund ? "Desmonte" : "Construção";

        /// <summary>As obras de pé (um clique abre), os pedidos de produção e as cidades.</summary>
        VisualElement WorksCard(EntityManager em, List<Entity> places)
        {
            var sites = new List<(Entity Site, ConstructionSite State)>();
            int digs = 0;
            using (var q = em.CreateEntityQuery(typeof(ConstructionSite)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    ConstructionSite s = em.GetComponentData<ConstructionSite>(e);
                    if (s.Status == SiteStatus.Complete) continue;
                    if (s.Mining) digs++;
                    else sites.Add((e, s));
                }
            VisualElement card = Section("Obras", sites.Count == 0 ? null : $"{sites.Count} em andamento");
            card.name = "cidade-obras";
            ScrollView list = InnerScroll("cidade-obras-lista");
            list.style.maxHeight = 150;
            list.style.flexGrow = 0;
            foreach ((Entity e, ConstructionSite s) in sites)
            {
                Entity site = e;
                float done = s.Total > 0 ? 1f - s.Remaining / (float)s.Total : 1f;
                bool stopped = s.Status == SiteStatus.Blocked;
                string why = stopped ? Capital(ConstructionSite.ReasonText(s.Reason)) : null;
                Label state = s.Paused ? Cozy.Txt("Pausada", 16f, Cozy.CremeSuave) : s.Draft ? Cozy.Txt("Planta", 16f, Cozy.CremeSuave) : stopped ? Cozy.Txt("Parada", 16f, Cozy.Falta) : Cozy.Txt($"{Mathf.RoundToInt(done * 100f)}%", 16f);
                VisualElement line = Cozy.Entrada(Cozy.Icone("house", 32f), SiteName(em, e, s), why, state, espaco: 3f);
                line.style.borderBottomWidth = 0;
                line.tooltip = Capital(s.Describe());
                line.pickingMode = PickingMode.Position;
                line.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); OpenSite(site); });
                list.Add(line);
                VisualElement bar = Cozy.Medida(done, stopped ? Cozy.MedidaMel : Cozy.Hex(0xA8CF6C));
                bar.style.marginBottom = 6;
                list.Add(bar);
            }
            card.Add(list);
            if (sites.Count == 0) card.Add(Cozy.Txt("Nenhuma obra.", 16f, Cozy.CremeSuave));
            if (digs > 0) card.Add(Line("Escavações", digs.ToString(), icon: "icones/ore"));
            int open = 0;
            using (var q = em.CreateEntityQuery(typeof(ProductionOrder)))
            using (var orders = q.ToComponentDataArray<ProductionOrder>(Allocator.Temp))
                foreach (ProductionOrder o in orders) if (!o.Finished) open++;
            VisualElement orderLine = Cozy.Entrada(Cozy.Icone("hammer", 32f), "Pedidos de produção", null, open > 0
                ? Cozy.BotaoGuia($"Ver {open}", () => { _ordersBlocked = false; _craftFilter = null; _stationFilter = null; OpenWindow("oficina", "Pedidos"); }, altura: 32f, tamanho: 15f)
                : Cozy.Txt("0", 17f), espaco: 3f);
            card.Add(orderLine);
            for (int i = 1; i < places.Count; i++)
            {
                Entity place = places[i];
                Entity post = Outposts.OfPlace(em, place);
                Entity mayor = post != Entity.Null && Cities.IsCity(em, post) ? Cities.Mayor(em, post) : Entity.Null;
                string note = post != Entity.Null && Cities.IsCity(em, post) ? mayor != Entity.Null ? "Prefeitura · " + Lives.FullName(em, mayor) : "Sem prefeito" : "Posto";
                card.Add(Cozy.Entrada(Cozy.Icone("tower", 32f), Settlements.Name(em, place), note,
                    Cozy.BotaoGuia("Ver", () => { _townPlace = place; RenderWindow(); }, altura: 32f, tamanho: 15f), espaco: 3f));
            }
            return card;
        }

        /// <summary>Um posto ou uma cidade: os números de lá e a ficha dela (a prefeitura, a diretriz, os
        /// lotes; num posto, o que falta para a carta de cidade).</summary>
        void PlaceOverview(Entity place)
        {
            EntityManager em = Em;
            CountPeople(out int people, out float mood, place);
            Entity post = Outposts.OfPlace(em, place);
            bool city = post != Entity.Null && Cities.IsCity(em, post);
            var title = Cozy.Column();
            title.Add(Cozy.Heading(Settlements.Name(em, place), 22f));
            title.Add(Cozy.Txt((city ? "Cidade de " : "Posto de ") + VillageName.Of(em), 15f, Cozy.CremeSuave));
            var numbers = new List<VisualElement>
            {
                Cozy.Numero(Cozy.Icone("people", 40f), people.ToString(), "Moradores"),
                MoodNumber(people, mood),
                Cozy.Numero(Cozy.Icone("bread", 40f), Settlements.Stock(em, place).Food.ToString(), "Comida"),
            };
            if (city) numbers.Add(Cozy.Numero(Cozy.Icone("coins", 40f), Cities.Get(em, post).Coffer.ToString(), "Cofre"));
            Add(StatusCard(title, numbers.ToArray()));
            if (post != Entity.Null)
            {
                _outpostSelected = post;
                CityStrip(post);
            }
            var actions = Cozy.Row(0);
            actions.style.marginTop = 11;
            actions.style.marginBottom = 0;
            if (post != Entity.Null)
            {
                actions.Add(Cozy.BotaoGuia("Ir até lá", () => ShowOutpostLocation(Em.GetComponentData<Outpost>(post).Site), altura: 38f));
                actions.Add(Cozy.Space(8));
                actions.Add(Cozy.BotaoGuia("Abrir em Postos", () => { _outpostSelected = post; OpenWindow("postos"); }, altura: 38f));
            }
            Add(actions);
        }

        /// <summary>Os postos e as cidades, e o que cada uma soma à capital.</summary>
        void PostsPart(EntityManager em, List<Entity> places)
        {
            VisualElement card = Section(Cities.IsCapital(em) ? "Capital e postos" : "Postos avançados", $"{Outposts.StandingCount(em)} de {TownPaths.MostOutposts(em)}");
            for (int i = 1; i < places.Count; i++)
            {
                Entity place = places[i];
                Entity post = Outposts.OfPlace(em, place);
                CountPeople(out int people, out _, place);
                bool city = post != Entity.Null && Cities.IsCity(em, post);
                int share = city ? Cities.Share(em, post) : 0;
                var right = Cozy.Row(0);
                right.style.marginBottom = 0;
                if (share > 0)
                {
                    Label s = Cozy.Txt($"+{share} pontos", 16f, Cozy.Ganho);
                    s.style.marginRight = 12;
                    right.Add(s);
                }
                right.Add(Cozy.BotaoGuia("Ver", () => { _townPlace = place; RenderWindow(); }, altura: 34f, tamanho: 15f));
                card.Add(Cozy.Entrada(Cozy.Icone(city ? "flag" : "tower", 34f), Settlements.Name(em, place), $"{(city ? "Cidade" : "Posto")} · {people} {(people == 1 ? "morador" : "moradores")}", right));
            }
            if (places.Count == 1) card.Add(Cozy.Txt("Nenhum posto.", 16f, Cozy.CremeSuave));
            Button open = Cozy.BotaoGuia("Abrir Postos", () => OpenWindow("postos"), Cozy.BotaoTipo.Escolhido, altura: 38f);
            open.name = "abrir-postos";
            open.style.alignSelf = Align.FlexEnd;
            open.style.marginTop = 10;
            card.Add(open);
            Add(card);
        }

        // ------------------------------------------------------------------ tesouro e regras

        void TreasuryPart(EntityManager em)
        {
            int coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
            var columns = Cozy.Row(0);
            columns.style.marginBottom = 0;
            columns.style.alignItems = Align.FlexStart;
            VisualElement spend = Section("Tesouro", $"{coins} moedas");
            Share(spend, right: 11f);
            bool festival = Spending.FestivalOn(em);
            Button party = Cozy.BotaoGuia(festival ? "Em festa" : "Organizar", () =>
            {
                if (!Spending.HoldFestival(Em, out string why)) Say("Não deu para fazer a festa: " + why);
                RenderWindow();
            }, festival ? Cozy.BotaoTipo.Escolhido : Cozy.BotaoTipo.Normal, altura: 34f, tamanho: 15f, ligado: !festival);
            party.name = "festa";
            spend.Add(Cozy.Entrada(Cozy.Icone("heart", 34f), "Festa da colheita", $"{Spending.FestivalPrice(em)} moedas e {Spending.FestivalFood} de comida · ânimo +{Spending.FestivalMood(em)} por um dia", party));
            spend.Add(Cozy.Entrada(Cozy.Icone("people", 34f), "Chamar um mestre", $"{Spending.MasterCoins} moedas · ensina em dobro por um dia", null));
            var masters = Cozy.Row(0);
            masters.style.flexWrap = Wrap.Wrap;
            masters.style.marginTop = 7;
            masters.style.marginBottom = 0;
            for (int p = 1; p < Professions.Count; p++)
            {
                Profession trade = (Profession)p;
                if (!Professions.Selectable(trade) || !Deeds.Known(em, trade)) continue;
                VisualElement master = Cozy.Tile(50f, 48f, () =>
                {
                    if (!Spending.InviteMaster(Em, trade, out string why)) Say("Não deu para chamar o mestre: " + why);
                    RenderWindow();
                }, fill: Cozy.CelulaFundo);
                master.name = "mestre-" + trade;
                master.style.marginRight = master.style.marginBottom = 5;
                VisualElement pic = Cozy.ProfessionIcon(trade, 30f);
                pic.pickingMode = PickingMode.Ignore;
                pic.style.marginRight = 0;
                master.Add(pic);
                master.tooltip = $"Mestre {Professions.Name(trade).ToLowerInvariant()}";
                masters.Add(master);
            }
            if (masters.childCount == 0) masters.Add(Cozy.Txt("Nenhum ofício ainda.", 15f, Cozy.CremeSuave));
            spend.Add(masters);
            if (Expedition.CanSend(em))
            {
                Button send = Cozy.BotaoGuia("Preparar", () => { _expeditionPeople.Clear(); _expeditionItems.Clear(); OpenWindow("expedicao"); }, altura: 34f, tamanho: 15f);
                spend.Add(Cozy.Entrada(Cozy.Icone("flag", 34f), "Fundar outra vila", "Até 3 moradores e 10 itens; a nova vila fica num jogo salvo à parte", send));
            }
            columns.Add(spend);

            VisualElement rules = Section("Regras");
            Share(rules);
            rules.Add(PolicyRow());
            var trap = Cozy.Row(0);
            trap.style.marginBottom = 0;
            CatchPolicy current = TrapperRules.Of(em);
            foreach ((string label, CatchPolicy policy, string tip) in new[]
            {
                ("Soltar", CatchPolicy.Release, "O bicho é solto sem se machucar."),
                ("Carne", CatchPolicy.Meat, "O bicho vira carne para a cozinha."),
            })
            {
                CatchPolicy chosen = policy;
                VisualElement b = Cozy.Filtro(label, current == policy, () => { TrapperRules.Set(Em, chosen); RenderWindow(); }, familia: Cozy.Familia.Cidade, altura: 32f);
                b.name = "cacador-" + policy;
                b.tooltip = tip;
                trap.Add(b);
            }
            rules.Add(Cozy.Entrada(null, "Bicho na armadilha", null, trap));
            columns.Add(rules);
            Add(columns);
        }

        /// <summary>A card to choose: its name, what it gives (and costs), and the button.</summary>
        static VisualElement ChoiceCard(string name, string gain, string cost, System.Action choose)
        {
            VisualElement card = Cozy.Placa(12f);
            card.style.flexGrow = 1;
            card.style.flexBasis = 0;
            card.style.minWidth = 200;
            card.style.marginRight = 9;
            card.style.marginBottom = 9;
            card.Add(Cozy.Heading(name, 18f));
            card.Add(Cozy.Txt(gain, 15f, Cozy.Ganho, wrap: true));
            if (cost != null) card.Add(Cozy.Txt(cost, 15f, Cozy.Falta, wrap: true));
            card.Add(Cozy.Grow()); // os cartões de uma linha têm a mesma altura, com o botão embaixo
            Button pick = Cozy.BotaoGuia("Escolher", choose, Cozy.BotaoTipo.Escolhido, altura: 36f, tamanho: 15f);
            pick.name = "escolher-" + name;
            pick.style.alignSelf = Align.FlexStart;
            pick.style.marginTop = 9;
            card.Add(pick);
            return card;
        }

        // ------------------------------------------------------------------ estoque

        /// <summary>0: tudo; depois, os tipos de ItemKinds na ordem (os mesmos da janela do armazém).</summary>
        int _stockCat;
        string _stockSearch = "";

        static bool InStockCat(Item item, int cat) => cat == 0 || (int)ItemKinds.Of(item) == cat - 1;

        /// <summary>O estoque por lugar: um quadro para cada, com quanto há de cada item; um clique fixa o
        /// item ao lado do relógio.</summary>
        void StockTab()
        {
            EntityManager em = Em;
            List<Entity> places = TownPlaces(em);
            var stocks = new List<ColonyStock>();
            foreach (Entity place in places) stocks.Add(Settlements.Stock(em, place));

            var filters = Cozy.Row(0);
            filters.name = "estoque-filtros";
            filters.style.flexWrap = Wrap.Wrap;
            filters.style.marginBottom = 4;
            var search = SearchBox(_stockSearch, "Buscar item", 190f, null, 34f);
            search.name = "estoque-busca";
            search.style.backgroundColor = Cozy.PocoFundo;
            search.style.marginRight = 6;
            search.style.marginBottom = 5;
            filters.Add(search);
            for (int c = 0; c <= ItemKinds.All.Length; c++)
            {
                int cat = c, n = 0;
                for (int i = 0; i < ColonyStock.ItemCount; i++)
                    if (stocks.Exists(s => s.Get((Item)i) > 0) && InStockCat((Item)i, c)) n++;
                VisualElement f = Cozy.Filtro(c == 0 ? "Tudo" : ItemKinds.Name(ItemKinds.All[c - 1]), c == _stockCat, () => { _stockCat = cat; RenderWindow(); }, n, Cozy.Familia.Cidade, 34f, 14f);
                f.name = "estoque-tipo-" + c;
                f.style.marginBottom = 5;
                if (n == 0 && c != _stockCat) f.style.opacity = 0.6f;
                filters.Add(f);
            }
            Add(filters);

            var cards = Cozy.Row(0);
            cards.style.marginBottom = 0;
            cards.style.flexWrap = Wrap.Wrap;
            cards.style.alignItems = Align.FlexStart;
            Add(cards);
            float height = TownHeight(78f + 46f + 72f);
            void Fill()
            {
                cards.Clear();
                for (int i = 0; i < places.Count; i++)
                {
                    VisualElement card = StockCard(em, places[i], stocks[i], alone: places.Count == 1, height);
                    card.style.width = places.Count == 1 ? Length.Percent(100) : Length.Percent(49.5f);
                    card.style.marginRight = places.Count > 1 && i % 2 == 0 ? Length.Percent(1) : new Length(0);
                    card.style.marginBottom = 10;
                    cards.Add(card);
                }
            }
            Fill();
            search.Changed += v => { _stockSearch = v ?? ""; Fill(); };

            var foot = Cozy.Row(0);
            foot.style.marginBottom = 0;
            foot.Add(Cozy.Txt("Clique em um item para fixá-lo ao lado do relógio.", 15f, Cozy.CremeSuave));
            foot.Add(Cozy.Grow());
            Entity pile = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp)) if (piles.Length > 0) pile = piles[0];
            Button stores = Cozy.BotaoGuia("Ver armazém", () => { if (Em.Exists(pile)) OpenStorage(pile); }, altura: 36f, ligado: pile != Entity.Null);
            stores.name = "ver-armazem";
            foot.Add(stores);
            Add(foot);
        }

        /// <summary>O estoque de um lugar, no tipo desse item: a aba Estoque com o quadro dele à vista.</summary>
        void OpenStock(Entity place, Item item)
        {
            _stockCat = (int)ItemKinds.Of(item) + 1;
            _stockSearch = "";
            SelectTab("Estoque");
            _windowBody.schedule.Execute(() =>
            {
                VisualElement card = _windowBody.Q("estoque-" + place.Index);
                if (card != null) _windowBody.ScrollTo(card);
            }).ExecuteLater(60);
        }

        VisualElement StockCard(EntityManager em, Entity place, ColonyStock stock, bool alone, float height)
        {
            // As pilhas do lugar: quantas há, e se um item ainda cabe.
            var slots = new List<DynamicBuffer<StockpileSlot>>();
            int used = 0, all = 0;
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in Settlements.PilesOf(em, piles, place)) slots.Add(em.GetBuffer<StockpileSlot>(p, true));
            foreach (DynamicBuffer<StockpileSlot> s in slots)
                for (int i = 0; i < s.Length; i++) { all++; if (s[i].Count > 0) used++; }
            VisualElement card = Section(Settlements.Name(em, place), $"{used} de {all} pilhas");
            card.name = "estoque-" + place.Index;
            ScrollView list = InnerScroll("estoque-lista-" + place.Index);
            list.style.maxHeight = height;
            list.contentContainer.style.flexDirection = FlexDirection.Row;
            list.contentContainer.style.flexWrap = Wrap.Wrap;
            card.Add(list);
            var shown = new List<Item>();
            int most = 1;
            for (int i = 0; i < ColonyStock.ItemCount; i++)
            {
                var item = (Item)i;
                int n = stock.Get(item);
                if (n <= 0 && !(_pins.Contains(item) && place == Settlements.Village(em))) continue;
                if (_stockSearch.Length > 0 ? ItemCatalog.Name(item).IndexOf(_stockSearch, System.StringComparison.OrdinalIgnoreCase) < 0 : !InStockCat(item, _stockCat)) continue;
                shown.Add(item);
                most = Mathf.Max(most, n);
            }
            // As marcas de cada item (H3-5 B), pelo movimento dos últimos dias.
            Dictionary<Item, FlowSummary> flow = StockFlows.Summaries(em, place);
            var loose = new HashSet<Item>();
            var map = new SettlementMap();
            map.Refresh(em);
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var all2 = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in all2) if (!loose.Contains(g.Item) && map.Of(g.Cell) == place) loose.Add(g.Item);
            float hour = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Hour;
            foreach (Item item in shown)
            {
                int n = stock.Get(item), space = 0;
                foreach (DynamicBuffer<StockpileSlot> s in slots) space += StockpileOps.Space(s, item);
                bool full = n > 0 && space == 0, pinned = _pins.Contains(item);
                Item toPin = item;
                var row = Cozy.Row(0);
                row.name = "estoque-item-" + item;
                row.style.marginBottom = 0;
                row.style.height = 40;
                row.style.width = Length.Percent(alone ? 50 : 100);
                row.style.paddingLeft = 4;
                row.style.paddingRight = alone ? 18 : 4;
                Color rest = pinned ? Cozy.CelulaEscolhida : Color.clear;
                row.style.backgroundColor = rest;
                VisualElement icon = Cozy.ItemIcon(item, 32f);
                icon.style.marginRight = 9;
                row.Add(icon);
                Label name = Cozy.Curto(Cozy.Txt(ItemCatalog.Name(item), 16f));
                name.style.width = 172;
                name.style.flexShrink = 0;
                row.Add(name);
                VisualElement bar = Cozy.Medida(n / (float)most, full ? Cozy.Hex(0xE8704C) : Cozy.MedidaMel);
                bar.style.flexGrow = 1;
                bar.style.flexShrink = 1;
                bar.style.minWidth = 30;
                row.Add(bar);
                Label count = Cozy.Txt(n.ToString(), 17f, n > 0 ? Cozy.Creme : Cozy.Falta);
                count.style.width = 50;
                count.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(count);
                flow.TryGetValue(item, out FlowSummary moves);
                StockMark marks = StockFlows.Marks(moves, n, space == 0 && loose.Contains(item), hour);
                Label note = Cozy.Txt(marks != StockMark.None ? StockFlows.MarkName(marks) : full ? "Cheio" : "", 15f,
                    (marks & (StockMark.NoRoom | StockMark.RunningOut)) != 0 || full ? Cozy.Falta : Cozy.CremeSuave);
                note.name = "estoque-marca";
                note.style.width = 112;
                note.style.marginLeft = 8;
                row.Add(note);
                string tool = ToolNote(item);
                string lasts = moves.UsedPerDay > 0f ? $"\nGasto por dia: {moves.UsedPerDay.ToString("0.#", PtBr)}, dura {Bottlenecks.Days(moves.Lasts(n))}" : "";
                if ((marks & StockMark.Stuck) != 0) lasts += $"\nNenhuma saída há {moves.StillDays} dias";
                row.tooltip = $"{ItemCatalog.Name(item)}: {n}" + (full ? ", sem lugar para mais" : "") + lasts + (tool.Length > 0 ? "\n" + Capital(tool) : "") + PiecesNote(em, place, item)
                    + (pinned ? "\nFixado ao lado do relógio: clique para tirar" : "");
                row.pickingMode = PickingMode.Position;
                row.RegisterCallback<PointerEnterEvent>(_ => row.style.backgroundColor = Cozy.ZebraFundo);
                row.RegisterCallback<PointerLeaveEvent>(_ => row.style.backgroundColor = rest);
                row.RegisterCallback<ClickEvent>(_ => TogglePin(toPin));
                list.Add(row);
            }
            if (shown.Count == 0) list.Add(Cozy.Txt(_stockSearch.Length > 0 ? "Nenhum item encontrado" : _stockCat == 0 ? "Vazio" : "Nada deste tipo", 16f, Cozy.CremeSuave));
            return card;
        }

        // ------------------------------------------------------------------ metas

        /// <summary>O caminho de títulos à esquerda; as metas (as abertas primeiro) e os guias à direita.</summary>
        void GoalsTab()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            var columns = Cozy.Row(0);
            columns.style.marginBottom = 0;
            columns.style.alignItems = Align.FlexStart;

            ColonyRank rank = TownRanks.Of(em);
            int points = TownScore.Compute(em).Total;
            VisualElement titles = Section("Crescimento da vila", $"{points.ToString("N0", PtBr)} pontos");
            titles.name = "metas-titulos";
            Share(titles, 0.9f, 11f);
            for (int i = 0; i <= TownRanks.Top; i++)
            {
                bool reached = i <= rank.Rank, next = i == rank.Rank + 1;
                VisualElement node = Cozy.Placa(9f);
                node.style.marginTop = i == 0 ? 0 : 7;
                if (next) Cozy.Border(node, Cozy.Selecao, 3f);
                node.style.opacity = reached || next ? 1f : 0.7f;
                var head = Cozy.Row(0);
                head.style.marginBottom = 0;
                Label name = Cozy.Heading(TownRanks.Names[i], 18f, reached ? Cozy.Ganho : next ? Cozy.Mel : Cozy.Creme);
                name.style.flexGrow = 1;
                head.Add(name);
                if (reached) head.Add(Cozy.Simbolo(Cozy.Sinal.Certo, Cozy.Ganho, 16f));
                else head.Add(Cozy.Txt($"{TownRanks.From[i].ToString("N0", PtBr)} pontos", 15f, next ? Cozy.Creme : Cozy.CremeSuave));
                node.Add(head);
                if (i > 0 && !reached)
                {
                    string want = $"+{TownRanks.Reward[i]} moedas" + (TownRanks.NeedsLandmark(i) ? $" · pede {TownRanks.Landmark(i)}" : "")
                        + (i == TownStances.FromRank ? " · abre a postura da vila" : "") + (i == TownRanks.City ? " · abre o governo" : "")
                        + (i == TownRanks.RegionalCenter ? $" · pede {TownRanks.RegionalSatellites} cidades ligadas e governo regional" : "");
                    node.Add(Cozy.Txt(want, 14f, Cozy.CremeSuave, wrap: true));
                }
                if (next)
                {
                    VisualElement bar = Cozy.Medida(TownRanks.Progress(rank.Rank, points), Cozy.MedidaMel);
                    bar.style.marginTop = 6;
                    node.Add(bar);
                }
                titles.Add(node);
            }
            columns.Add(titles);

            var right = Cozy.Column();
            Share(right);
            ColonyMilestones reachedGoals = em.HasComponent<ColonyMilestones>(colony) ? em.GetComponentData<ColonyMilestones>(colony) : default;
            int done = 0;
            for (int g = 0; g < Milestones.All.Length; g++) if (reachedGoals.Has(g)) done++;
            VisualElement goals = Section("Metas", $"{done} de {Milestones.All.Length}");
            goals.name = "metas-lista";
            ScrollView list = InnerScroll("metas-rolagem");
            list.style.maxHeight = TownHeight(62f + 122f);
            for (int pass = 0; pass < 2; pass++)
                for (int g = 0; g < Milestones.All.Length; g++)
                {
                    bool ok = reachedGoals.Has(g);
                    if (ok != (pass == 1)) continue;
                    Milestones.Goal goal = Milestones.All[g];
                    bool secret = goal.Hidden && !ok;
                    VisualElement line = Cozy.Entrada(Cozy.Caixa(ok, null), secret ? "Meta escondida" : goal.Name, ok || secret ? null : goal.Hint,
                        Cozy.Txt($"+{goal.Reward} moedas", 15f, ok ? Cozy.CremeSuave : Cozy.Mel), espaco: 4f);
                    line.Query<Label>().ForEach(l => l.style.whiteSpace = WhiteSpace.Normal); // a dica inteira
                    line.style.opacity = ok ? 0.75f : 1f;
                    list.Add(line);
                }
            goals.Add(list);
            goals.style.marginBottom = 11;
            right.Add(goals);

            GuideState seen = Guides.Of(em);
            VisualElement guides = Section("Guias");
            var chips = Cozy.Row(0);
            chips.style.flexWrap = Wrap.Wrap;
            chips.style.marginBottom = 0;
            for (int g = 0; g < Guides.All.Length; g++)
            {
                if ((seen.Shown & (1 << g)) == 0) continue;
                VisualElement chip = Cozy.Filtro(Guides.All[g].Title, false, null, altura: 30f, tamanho: 14f);
                chip.style.marginBottom = 5;
                chip.tooltip = Guides.All[g].Text;
                chips.Add(chip);
            }
            if (chips.childCount == 0) chips.Add(Cozy.Txt("Nenhum ainda.", 15f, Cozy.CremeSuave));
            guides.Add(chips);
            if (seen.TutorialDismissed)
            {
                Button again = Cozy.BotaoGuia("Mostrar o tutorial de novo", () => { GuideState s = Guides.Of(Em); s.TutorialDismissed = false; Guides.Set(Em, s); _tutorialShown = -2; RenderWindow(); }, altura: 34f, tamanho: 15f);
                again.style.alignSelf = Align.FlexStart;
                again.style.marginTop = 6;
                guides.Add(again);
            }
            right.Add(guides);
            columns.Add(right);
            Add(columns);
        }
    }
}
