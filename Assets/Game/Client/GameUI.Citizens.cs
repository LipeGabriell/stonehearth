using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// A janela Moradores (interface lote 4; pranchas moradores-lista, moradores-doentes,
    /// moradores-familias e moradores-trabalhos). Lista: busca, filtros com a contagem (doentes, sem cama,
    /// sem ofício, milícia, e o lugar quando há mais de um), por nome ou por família, em páginas do tamanho
    /// da janela. Trabalhos: o que cada um aceita, para marcar, com a linha que suspende para todos.
    /// </summary>
    public partial class GameUI
    {
        // The list's order lives here, not in the window: it is rebuilt every few refreshes.
        CitizenSortKey _citizenSort = CitizenSortKey.Name;
        bool _citizenDescending;
        string _citizenSearch = "";
        bool _typingCitizens;
        /// <summary>A página da lista, das famílias e dos trabalhos (volta à primeira quando a escolha muda).</summary>
        int _citizenPage, _familyPage, _jobsPage;

        enum CitizenView { Name, Trade, Family }
        CitizenView _citizenView;
        enum CitizenFilter { All, Ill, NoBed, NoTrade, Militia }
        CitizenFilter _citizenFilter;
        /// <summary>Só quem mora neste lugar (Null: todos).</summary>
        Entity _citizenPlace;

        void SortCitizensBy(CitizenSortKey key)
        {
            if (_citizenSort == key) _citizenDescending = !_citizenDescending;
            else { _citizenSort = key; _citizenDescending = false; }
            _citizenPage = 0;
            RenderWindow();
        }

        void CitizensWindow()
        {
            if (_windowTab != "Trabalhos") _windowTab = "Lista";
            _windowTitle.text = "Moradores · " + VillageName.Of(Em);
            if (_windowTab == "Trabalhos") JobsMatrix();
            else CitizenList();
        }

        // ------------------------------------------------------------------ quem

        /// <summary>The villagers (traders left out), in the list's order.</summary>
        List<CitizenRow> CitizenRows(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerStatus));
            using var all = q.ToEntityArray(Allocator.Temp);
            var rows = new List<CitizenRow>();
            foreach (Entity v in all)
            {
                Villager villager = em.GetComponentData<Villager>(v);
                if (villager.IsTrader) continue;
                VillagerStatus status = em.GetComponentData<VillagerStatus>(v);
                VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
                rows.Add(new CitizenRow
                {
                    Entity = v, Name = Lives.FullName(em, v), Profession = villager.Profession, Experience = villager.Experience,
                    Status = status.Text.ToString(), Stuck = status.IsProblem, Mood = needs.Mood, Health = needs.Health,
                });
            }
            if (_citizenView == CitizenView.Trade)
                rows.Sort((a, b) => a.Profession != b.Profession ? ((int)a.Profession).CompareTo((int)b.Profession) : CitizenSort.Compare(a, b, _citizenSort, _citizenDescending));
            else CitizenSort.Sort(rows, _citizenSort, _citizenDescending);
            return rows;
        }

        /// <summary>Quem tem cama (Villager.Id).</summary>
        static HashSet<int> WithBed(EntityManager em)
        {
            var ids = new HashSet<int>();
            using var q = em.CreateEntityQuery(typeof(BedOwner));
            using var beds = q.ToComponentDataArray<BedOwner>(Allocator.Temp);
            foreach (BedOwner b in beds) if (b.OwnerId != 0) ids.Add(b.OwnerId);
            return ids;
        }

        static bool Fits(EntityManager em, in CitizenRow r, CitizenFilter filter, HashSet<int> bedded) => filter switch
        {
            CitizenFilter.Ill => em.HasComponent<Illness>(r.Entity),
            CitizenFilter.NoBed => !bedded.Contains(em.GetComponentData<Villager>(r.Entity).Id),
            CitizenFilter.NoTrade => r.Profession == Profession.Worker && !em.HasComponent<Child>(r.Entity),
            CitizenFilter.Militia => Militia.Member(em, r.Entity),
            _ => true,
        };

        static bool Found(in CitizenRow r, string find)
        {
            bool Has(string text) => PtBr.CompareInfo.IndexOf(text, find, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
            return find.Length == 0 || Has(r.Name) || Has(Professions.Name(r.Profession));
        }

        /// <summary>A search box: a magnifier, the typed text, a grey hint while empty.</summary>
        static TypeBox SearchBox(string value, string hint, float width, System.Action<string> changed, float height = 34f)
        {
            TypeBox box = Cozy.Field(value ?? "", 30, changed);
            box.style.width = width;
            box.style.height = height;
            box.style.paddingLeft = 32;
            box.style.flexShrink = 0;
            VisualElement lens = Cozy.Icon("icons/lupa", Color.white, 16f);
            lens.style.position = Position.Absolute;
            lens.style.left = 9;
            lens.style.top = (height - 20f) * 0.5f;
            box.Add(lens);
            Label placeholder = Cozy.Txt(hint, 13f, Cozy.CremeSuave);
            placeholder.pickingMode = PickingMode.Ignore;
            placeholder.style.position = Position.Absolute;
            placeholder.style.left = 32;
            placeholder.style.top = (height - 20f) * 0.5f;
            placeholder.style.display = string.IsNullOrEmpty(value) ? DisplayStyle.Flex : DisplayStyle.None;
            box.Add(placeholder);
            box.RegisterCallback<FocusInEvent>(_ => placeholder.style.display = DisplayStyle.None);
            box.RegisterCallback<FocusOutEvent>(_ => placeholder.style.display = string.IsNullOrEmpty(box.value) ? DisplayStyle.Flex : DisplayStyle.None);
            return box;
        }

        // ------------------------------------------------------------------ o alto da janela

        /// <summary>Lista e Trabalhos à esquerda, o que é de cada uma à direita.</summary>
        VisualElement CitizenHead()
        {
            var bar = Cozy.Row(0);
            bar.style.marginBottom = 9;
            VisualElement list = Cozy.Filtro("Lista", _windowTab == "Lista", () => { _windowTab = "Lista"; RenderWindow(); }, tamanho: 16f);
            list.name = "moradores-aba-lista";
            bar.Add(list);
            VisualElement jobs = Cozy.Filtro("Trabalhos", _windowTab == "Trabalhos", () => { _windowTab = "Trabalhos"; RenderWindow(); }, tamanho: 16f);
            jobs.name = "moradores-aba-trabalhos";
            bar.Add(jobs);
            bar.Add(Cozy.Grow());
            Add(bar);
            return bar;
        }

        /// <summary>O pé das listas: quais estão à vista e as setas de página.</summary>
        VisualElement Pager(int first, int shown, int total, string many, int page, int pages, System.Action<int> go)
        {
            var foot = Cozy.Row(0);
            foot.name = "moradores-pe";
            foot.style.marginTop = 8;
            foot.style.marginBottom = 0;
            foot.style.height = 28;
            foot.Add(Cozy.Txt(total == 0 ? "" : shown == total ? $"{total} {many}" : $"{first + 1} a {first + shown} de {total} {many}", 15f, Cozy.CremeSuave));
            foot.Add(Cozy.Grow());
            if (pages > 1)
            {
                Button back = Cozy.BotaoGuia("", () => { go(page - 1); RenderWindow(); }, antes: Cozy.Sinal.Esquerda, altura: 28f, ligado: page > 0);
                back.name = "pagina-anterior";
                foot.Add(back);
                Label at = Cozy.Txt($"{page + 1} / {pages}", 15f);
                at.name = "pagina";
                at.style.minWidth = 62;
                at.style.unityTextAlign = TextAnchor.MiddleCenter;
                foot.Add(at);
                Button next = Cozy.BotaoGuia("", () => { go(page + 1); RenderWindow(); }, antes: Cozy.Sinal.Direita, altura: 28f, ligado: page < pages - 1);
                next.name = "pagina-seguinte";
                foot.Add(next);
            }
            return foot;
        }

        /// <summary>A altura do corpo sem abas de janela, menos o que já foi tomado.</summary>
        float CitizenHeight(float taken) => TownHeight(taken - 56f);

        static int Pages(int total, int perPage) => Mathf.Max(1, (total + perPage - 1) / perPage);

        // ------------------------------------------------------------------ Lista

        void CitizenList()
        {
            EntityManager em = Em;
            VisualElement bar = CitizenHead();
            TypeBox search = SearchBox(_citizenSearch, "Buscar morador", 220f, typed => { _citizenSearch = typed; _citizenPage = _familyPage = 0; _typingCitizens = true; RenderWindow(); }, 36f);
            search.name = "moradores-busca";
            search.style.backgroundColor = Cozy.PocoFundo;
            search.style.marginRight = 6;
            if (_typingCitizens) { _typingCitizens = false; search.schedule.Execute(() => search.Type()); }
            bar.Add(search);
            foreach ((CitizenView view, string label) in new[] { (CitizenView.Name, "Por nome"), (CitizenView.Trade, "Por ofício"), (CitizenView.Family, "Por família") })
            {
                CitizenView one = view;
                VisualElement f = Cozy.Filtro(label, _citizenView == view, () => { _citizenView = one; _citizenPage = _familyPage = 0; RenderWindow(); }, familia: Cozy.Familia.Moradores);
                f.name = "moradores-por-" + view;
                bar.Add(f);
            }
            bar[bar.childCount - 1].style.marginRight = 0;

            List<CitizenRow> everyone = CitizenRows(em);
            HashSet<int> bedded = WithBed(em);
            List<Entity> places = TownPlaces(em);
            if (_citizenPlace != Entity.Null && !places.Contains(_citizenPlace)) _citizenPlace = Entity.Null;
            string find = (_citizenSearch ?? "").Trim();
            everyone.RemoveAll(r => !Found(r, find) || _citizenPlace != Entity.Null && Settlements.HomeOf(em, r.Entity) != _citizenPlace);

            var filters = Cozy.Row(0);
            filters.name = "moradores-filtros";
            filters.style.marginBottom = 9;
            foreach ((CitizenFilter filter, string label) in new[] { (CitizenFilter.All, "Todos"), (CitizenFilter.Ill, "Doentes"), (CitizenFilter.NoBed, "Sem cama"), (CitizenFilter.NoTrade, "Sem ofício"), (CitizenFilter.Militia, "Milícia") })
            {
                CitizenFilter one = filter;
                int n = 0;
                foreach (CitizenRow r in everyone) if (Fits(em, r, filter, bedded)) n++;
                VisualElement f = Cozy.Filtro(label, _citizenFilter == filter, () => { _citizenFilter = one; _citizenPage = _familyPage = 0; RenderWindow(); }, n, Cozy.Familia.Moradores);
                f.name = "moradores-filtro-" + filter;
                filters.Add(f);
            }
            if (places.Count > 1)
            {
                filters.Add(Cozy.Grow());
                Button where = Cozy.BotaoGuia(_citizenPlace == Entity.Null ? "Todos os lugares" : Settlements.Name(em, _citizenPlace), () =>
                {
                    int at = _citizenPlace == Entity.Null ? 0 : places.IndexOf(_citizenPlace) + 1;
                    _citizenPlace = at < places.Count ? places[at] : Entity.Null;
                    _citizenPage = _familyPage = 0;
                    RenderWindow();
                }, antes: Cozy.Sinal.Direita, altura: 36f, tamanho: 15f);
                where.name = "moradores-lugar";
                where.tooltip = "Mostrar só quem mora em cada lugar";
                filters.Add(where);
            }
            Add(filters);

            everyone.RemoveAll(r => !Fits(em, r, _citizenFilter, bedded));
            if (_citizenView == CitizenView.Family) { FamilyGrid(em, everyone, bedded); return; }
            bool ill = _citizenFilter == CitizenFilter.Ill;
            float height = CitizenHeight(45f + 45f + 36f + 28f + 33f + (ill ? 66f : 0f));
            int per = Mathf.Max(3, Mathf.FloorToInt(height / RowHeight));
            int pages = Pages(everyone.Count, per);
            _citizenPage = Mathf.Clamp(_citizenPage, 0, pages - 1);

            VisualElement card = Cozy.Cartao(13f);
            card.name = "moradores-tabela";
            card.Add(CitizenHeader(ill));
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            int first = _citizenPage * per, shown = 0;
            for (int i = first; i < everyone.Count && shown < per; i++, shown++)
                card.Add(ill ? IllRow(em, everyone[i].Entity, now, i % 2 == 0) : CitizenRowView(em, everyone[i].Entity, now, i % 2 == 0));
            if (everyone.Count == 0)
            {
                Label none = Cozy.Txt(ill && find.Length == 0 ? "Ninguém doente." : "Ninguém encontrado.", 16f, Cozy.CremeSuave);
                none.name = "moradores-vazio";
                none.style.marginTop = none.style.marginBottom = 12;
                card.Add(none);
            }
            Add(card);
            if (ill) Add(InfirmaryBand(em));
            Add(Pager(first, shown, everyone.Count, everyone.Count == 1 ? "morador" : "moradores", _citizenPage, pages, p => _citizenPage = p));
        }

        const float RowHeight = 47f;
        // Nome, ofício (ou estado), agora (ou tratamento), vida/fome/sono, ânimo, botões.
        static readonly float[] CitizenColumns = { 2.35f, 1.55f, 2.3f, 0f, 1f, 0f };
        const float NeedsWidth = 112f, ActionsWidth = 126f;

        static VisualElement TableRow(bool odd, float height = RowHeight)
        {
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            row.style.height = height;
            row.style.flexShrink = 0;
            row.style.paddingLeft = row.style.paddingRight = 8;
            row.style.borderBottomWidth = 1;
            row.style.borderBottomColor = Cozy.Hex(0x654A36);
            if (odd) row.style.backgroundColor = Cozy.ZebraFundo;
            return row;
        }

        static VisualElement Column(VisualElement row, float share, float width, VisualElement content)
        {
            var cell = new VisualElement();
            cell.style.flexDirection = FlexDirection.Row;
            cell.style.alignItems = Align.Center;
            cell.style.marginRight = 10;
            if (share > 0f) { cell.style.flexGrow = share; cell.style.flexShrink = 1; cell.style.flexBasis = 0; cell.style.minWidth = 0; }
            else { cell.style.width = width; cell.style.flexShrink = 0; }
            if (content != null) cell.Add(content);
            row.Add(cell);
            return cell;
        }

        VisualElement CitizenHeader(bool ill)
        {
            var row = TableRow(false, 32f);
            row.style.backgroundColor = Cozy.ListaCabecalho;
            void Title(string label, int column, CitizenSortKey? key)
            {
                var one = Cozy.Row(0);
                one.style.marginBottom = 0;
                bool on = key.HasValue && _citizenSort == key.Value;
                one.Add(Cozy.Txt(label, 15f, on ? Cozy.Mel : Cozy.Hex(0xEECA92)));
                if (on)
                {
                    VisualElement arrow = Cozy.Simbolo(_citizenDescending ? Cozy.Sinal.Baixo : Cozy.Sinal.Cima, Cozy.Mel, 8f);
                    arrow.style.marginLeft = 7;
                    one.Add(arrow);
                }
                if (key.HasValue)
                {
                    CitizenSortKey k = key.Value;
                    one.name = "ordenar-" + k;
                    one.tooltip = "Ordenar por " + label.ToLowerInvariant();
                    one.pickingMode = PickingMode.Position;
                    one.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); SortCitizensBy(k); });
                }
                Column(row, CitizenColumns[column], column == 3 ? NeedsWidth : ActionsWidth, one);
            }
            Title("Nome", 0, CitizenSortKey.Name);
            Title(ill ? "Estado" : "Ofício", 1, ill ? (CitizenSortKey?)null : CitizenSortKey.Profession);
            Title(ill ? "Tratamento" : "Agora", 2, ill ? (CitizenSortKey?)null : CitizenSortKey.Status);
            var icons = Cozy.Row(0);
            icons.name = "ordenar-" + CitizenSortKey.Health;
            icons.style.marginBottom = 0;
            foreach ((string icon, string tip) in new[] { ("icons/heart", "Vida"), ("icons/apple", "Fome"), ("icons/lua", "Sono") })
            {
                var slot = new VisualElement();
                slot.style.width = 36;
                slot.style.alignItems = Align.Center;
                slot.Add(Cozy.Icon(icon, Cozy.Telha, 18f));
                slot.tooltip = tip;
                icons.Add(slot);
            }
            icons.pickingMode = PickingMode.Position;
            icons.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); SortCitizensBy(CitizenSortKey.Health); });
            Column(row, 0f, NeedsWidth, icons);
            Title("Ânimo", 4, CitizenSortKey.Mood);
            Column(row, 0f, ActionsWidth, null).style.marginRight = 0;
            return row;
        }

        /// <summary>O rosto e o nome: um clique leva a câmera até a pessoa.</summary>
        VisualElement CitizenName(EntityManager em, Entity v, in Villager villager)
        {
            Entity who = v;
            var name = Cozy.Row(0);
            name.style.marginBottom = 0;
            name.style.flexShrink = 1;
            name.style.minWidth = 0;
            VisualElement face = Portraits.Element(villager.VisualLook, villager.Profession, 38f);
            face.style.marginRight = 11;
            name.Add(face);
            Label n = Cozy.Curto(Cozy.Txt(Lives.FullName(em, v), 16f, v == ColonyRenderSystem.Selected ? Cozy.Mel : Cozy.Creme));
            name.Add(n);
            VillagerStats stats = villager.Stats;
            name.tooltip = $"{Traits.Name(villager.Trait)}: {Traits.Description(villager.Trait)}.\nMente {stats.Mind} · Corpo {stats.Body} · Espírito {stats.Spirit} · aptidão no ofício {Mathf.RoundToInt(stats.Aptitude(villager.Profession))}";
            name.pickingMode = PickingMode.Position;
            name.RegisterCallback<ClickEvent>(e =>
            {
                Focus(who);
                if (e.clickCount >= 2 && _followed != who) ToggleFollow(who);
            });
            return name;
        }

        static VisualElement TwoLines(string top, string under, Color? topColour = null)
        {
            var text = Cozy.Column();
            text.style.flexShrink = 1;
            text.style.minWidth = 0;
            text.Add(Cozy.Curto(Cozy.Txt(top, 16f, topColour ?? Cozy.Creme)));
            if (!string.IsNullOrEmpty(under)) text.Add(Cozy.Curto(Cozy.Txt(under, 13f, Cozy.CremeSuave)));
            return text;
        }

        /// <summary>O que a pessoa faz agora: um perigo de vida e um impedimento em terracota, com as horas que restam.</summary>
        static (string Text, string Tip, bool Bad) Doing(EntityManager em, Entity v, double now)
        {
            const double Hour = WorldTime.DayLength / 24.0;
            if (em.HasComponent<KnockedOut>(v))
                return ($"Ferido, {Mathf.Max(0, Mathf.CeilToInt((float)((em.GetComponentData<KnockedOut>(v).DiesAt - now) / Hour)))} h para o socorro", "Precisa ser socorrido antes que o prazo acabe.", true);
            if (em.HasComponent<Captive>(v))
                return ($"Com os orcs, {Mathf.Max(0, Mathf.CeilToInt((float)((em.GetComponentData<Captive>(v).KillAt - now) / Hour)))} h", "Pague o resgate ou envie lutadores em Defesa.", true);
            if (em.HasComponent<Child>(v)) return ("Criança, " + Mathf.FloorToInt(em.GetComponentData<Child>(v).AgeDays) + " dias", null, false);
            if (em.HasComponent<Away>(v)) return ("Em expedição", null, false);
            if (em.HasComponent<OnJourney>(v)) return (Capital(Travel.Status(em, v)), null, false);
            VillagerStatus status = em.GetComponentData<VillagerStatus>(v);
            string text = status.Text.ToString();
            return (text.Length > 0 ? Capital(text) : "Sem tarefa", status.IsProblem ? Capital(IdleReasons.Name(status.Shown)) : null, status.IsProblem);
        }

        static Color MoodText(MoodLevel level) => level >= MoodLevel.Content ? Cozy.Ganho : Cozy.Falta;

        VisualElement CitizenRowView(EntityManager em, Entity v, double now, bool odd)
        {
            Villager villager = em.GetComponentData<Villager>(v);
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            Entity who = v;
            VisualElement row = TableRow(odd);
            row.name = "morador-" + villager.Id;
            Column(row, CitizenColumns[0], 0f, CitizenName(em, v, villager));
            bool child = em.HasComponent<Child>(v);
            VisualElement trade = child ? TwoLines("Criança", null) : TwoLines(Professions.Name(villager.Profession), villager.Retired ? "Aposentadoria" : villager.Profession == Profession.Worker ? null : Capital(Professions.LevelName(villager.Experience)));
            int xp = villager.Experience;
            trade.tooltip = child ? null : TradeLevels.Next(xp) == 0 ? $"{xp} de experiência" : $"{xp} de experiência; {TradeLevels.Next(xp) - xp} para {TradeLevels.Name(Professions.Level(xp) + 1)}";
            trade.pickingMode = PickingMode.Position;
            Column(row, CitizenColumns[1], 0f, trade);
            (string doing, string why, bool bad) = Doing(em, v, now);
            Label status = Cozy.Curto(Cozy.Txt(doing, 16f, bad ? Cozy.Falta : Cozy.Creme));
            status.tooltip = why ?? doing;
            status.pickingMode = PickingMode.Position;
            Column(row, CitizenColumns[2], 0f, status);
            // Vida, fome e sono: três barras curtas (a que está baixa em terracota).
            var meters = Cozy.Row(0);
            meters.style.marginBottom = 0;
            foreach ((float value, Color color, string what) in new[] { (needs.Health, Cozy.Hex(0xA8CF6C), "Vida"), (needs.Food, Cozy.MedidaMel, "Fome"), (needs.Energy, Cozy.Ceu, "Sono") })
            {
                VisualElement m = Cozy.Medida(value, value < 0.25f ? Cozy.Falta : color, 8f);
                m.style.width = 28;
                m.style.marginLeft = m.style.marginRight = 4;
                m.tooltip = $"{what}: {Mathf.RoundToInt(value * 100f)}%";
                m.pickingMode = PickingMode.Position;
                meters.Add(m);
            }
            Column(row, 0f, NeedsWidth, meters);
            MoodLevel level = MoodLevels.Of(needs.Mood);
            Label mood = Cozy.Txt(MoodLevels.Name(level), 16f, MoodText(level));
            mood.tooltip = $"Ânimo {Mathf.RoundToInt(needs.Mood * 100f)}%";
            mood.pickingMode = PickingMode.Position;
            Column(row, CitizenColumns[4], 0f, mood);
            var actions = Cozy.Row(0);
            actions.style.marginBottom = 0;
            Button Act(string name, string tip, VisualElement icon, System.Action go)
            {
                Button b = Cozy.BotaoGuia("", go, altura: 36f);
                b.Add(icon);
                b.name = name + villager.Id;
                b.tooltip = tip;
                b.style.marginRight = 5;
                actions.Add(b);
                return b;
            }
            Act("morador-oficio-", "Trocar de ofício", Cozy.Icone("hammer", 24f), () => OpenTradeTree(who)).SetEnabled(!child);
            Act("morador-ver-", "Localizar na vila", Cozy.Icon("icons/olho", Color.white, 20f), () => { CloseWindow(); Focus(who); });
            Act("morador-ficha-", "Ficha", Cozy.Simbolo(Cozy.Sinal.Direita, Cozy.Creme, 14f), () => OpenSheet(who)).style.marginRight = 0;
            Column(row, 0f, ActionsWidth, actions).style.marginRight = 0;
            return row;
        }

        /// <summary>Um doente: a doença e o dia, o que já recebeu e o que falta, e a ficha.</summary>
        VisualElement IllRow(EntityManager em, Entity v, double now, bool odd)
        {
            Villager villager = em.GetComponentData<Villager>(v);
            Illness ill = em.GetComponentData<Illness>(v);
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            int today = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            Entity who = v;
            VisualElement row = TableRow(odd);
            row.name = "doente-" + villager.Id;
            Column(row, CitizenColumns[0], 0f, CitizenName(em, v, villager));
            string state = Colds.Name(ill.Kind) + (ill.StartedDay > 0 ? $" · dia {today - ill.StartedDay + 1}" : "");
            Column(row, CitizenColumns[1], 0f, Cozy.Txt(state, 16f, Cozy.Falta));
            string care;
            if (Colds.NeedsTreatment(ill.Kind))
            {
                int left = Colds.TreatmentsLeft(ill, InInfirmary(em, v));
                care = (ill.HalfTreatments > 0 ? $"{(ill.HalfTreatments / 2f).ToString("0.#", PtBr)} dada{(ill.HalfTreatments > 2 ? "s" : "")}, " : "") + (left == 1 ? "falta 1 dose" : $"faltam {left} doses")
                    + (ill.TreatedDay == today ? " · a de hoje feita" : "");
            }
            else care = $"Repouso, passa em {Mathf.Max(0f, (float)((ill.Until - now) / WorldTime.DayLength)).ToString("0.#", PtBr)} dias";
            Label c = Cozy.Curto(Cozy.Txt(Capital(care), 16f));
            c.tooltip = Capital(care);
            Column(row, CitizenColumns[2], 0f, c);
            VisualElement life = Cozy.Medida(needs.Health, needs.Health < 0.25f ? Cozy.Falta : Cozy.Hex(0xA8CF6C), 8f);
            life.style.width = 100;
            life.tooltip = $"Vida: {Mathf.RoundToInt(needs.Health * 100f)}%";
            life.pickingMode = PickingMode.Position;
            Column(row, 0f, NeedsWidth, life);
            MoodLevel level = MoodLevels.Of(needs.Mood);
            Column(row, CitizenColumns[4], 0f, Cozy.Txt(MoodLevels.Name(level), 16f, MoodText(level)));
            Button see = Cozy.BotaoGuia("Ver", () => { s_sheetTab = SheetNow; OpenSheet(who); }, altura: 34f, tamanho: 15f);
            see.name = "doente-ver-" + villager.Id;
            Column(row, 0f, ActionsWidth, see).style.marginRight = 0;
            return row;
        }

        /// <summary>O que há para cuidar deles: as camas da enfermaria, o chá e quem cura.</summary>
        VisualElement InfirmaryBand(EntityManager em)
        {
            int beds = 0, used = 0;
            using (var q = em.CreateEntityQuery(typeof(BedUse)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity b in all) if (Colds.IsInfirmary(em, b)) beds++;
            Entity healer = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerTask)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    if (InInfirmary(em, v)) used++;
                    Villager who = em.GetComponentData<Villager>(v);
                    if (healer == Entity.Null && who.Profession == Profession.Healer && !who.IsTrader && !who.Retired) healer = v;
                }
            VisualElement slab = Cozy.Placa(9f);
            slab.name = "enfermaria";
            slab.style.marginTop = 8;
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            void Part(VisualElement icon, string text, Color? colour = null)
            {
                icon.style.marginRight = 10;
                row.Add(icon);
                Label l = Cozy.Txt(text, 17f, colour ?? Cozy.Creme);
                l.style.marginRight = 34;
                row.Add(l);
            }
            Part(Cozy.ItemIcon(Item.Bed, 34f), beds == 0 ? "Sem enfermaria" : $"Enfermaria {used} / {beds}", beds == 0 ? Cozy.Falta : (Color?)null);
            row.Add(Cozy.Grow());
            int tea = Colony.Stock(em).Get(Item.HerbalTea);
            Part(Cozy.ItemIcon(Item.HerbalTea, 34f), tea == 1 ? "1 chá" : $"{tea} chás", tea == 0 ? Cozy.Falta : (Color?)null);
            if (healer != Entity.Null)
            {
                Villager who = em.GetComponentData<Villager>(healer);
                Part(Portraits.Element(who.VisualLook, who.Profession, 38f), Lives.FullName(em, healer));
            }
            else Part(Cozy.ProfessionIcon(Profession.Healer, 34f), "Sem curandeiro", Cozy.Falta);
            row[row.childCount - 1].style.marginRight = 0;
            slab.Add(row);
            return slab;
        }

        // ------------------------------------------------------------------ famílias

        /// <summary>Um quadro por família (quem não tem parente na lista vai em "Sozinhos"): os rostos abrem a
        /// ficha, e "Ver" a árvore da família.</summary>
        void FamilyGrid(EntityManager em, List<CitizenRow> rows, HashSet<int> bedded)
        {
            var families = new SortedDictionary<string, List<Entity>>(System.StringComparer.Create(PtBr, true));
            foreach (CitizenRow r in rows)
            {
                string surname = Lives.Surname(em, r.Entity);
                if (!families.TryGetValue(surname, out List<Entity> kin)) families[surname] = kin = new List<Entity>();
                kin.Add(r.Entity);
            }
            var cards = new List<(string Name, List<Entity> People, bool Alone)>();
            var alone = new List<Entity>();
            foreach (var pair in families)
                if (pair.Key.Length > 0 && pair.Value.Count > 1) cards.Add((pair.Key, pair.Value, false));
                else alone.AddRange(pair.Value);
            const int faces = 5;
            for (int i = 0; i < alone.Count; i += faces) cards.Add(("Sozinhos", alone.GetRange(i, Mathf.Min(faces, alone.Count - i)), true));

            const int per = 6;
            int pages = Pages(cards.Count, per);
            _familyPage = Mathf.Clamp(_familyPage, 0, pages - 1);
            var grid = Cozy.Row(0);
            grid.name = "familias";
            grid.style.marginBottom = 0;
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.alignItems = Align.Stretch;
            int first = _familyPage * per, shown = 0;
            float height = (CitizenHeight(45f + 45f + 36f) - 11f) / 2f;
            for (int i = first; i < cards.Count && shown < per; i++, shown++)
            {
                (string name, List<Entity> people, bool single) = cards[i];
                VisualElement card = FamilyCard(em, name, people, single, bedded, faces);
                card.style.width = Length.Percent(32.6f);
                card.style.minHeight = height;
                card.style.marginRight = shown % 3 == 2 ? new Length(0) : Length.Percent(1.1f);
                card.style.marginBottom = shown < 3 ? 11 : 0;
                grid.Add(card);
            }
            if (cards.Count == 0)
            {
                Label none = Cozy.Txt("Ninguém encontrado.", 16f, Cozy.CremeSuave);
                none.name = "moradores-vazio";
                grid.Add(none);
            }
            Add(grid);
            Add(Pager(first, shown, cards.Count, cards.Count == 1 ? "quadro" : "quadros", _familyPage, pages, p => _familyPage = p));
        }

        VisualElement FamilyCard(EntityManager em, string name, List<Entity> people, bool alone, HashSet<int> bedded, int most)
        {
            string house = null;
            int noBed = 0;
            foreach (Entity v in people)
            {
                int id = em.GetComponentData<Villager>(v).Id;
                if (!bedded.Contains(id)) noBed++;
                else if (!alone && string.IsNullOrEmpty(house)) house = HouseOf(em, id);
            }
            VisualElement card = Cozy.Quadro(name, Cozy.Familia.Moradores, alone ? null : house);
            card.name = "familia-" + name;
            var faces = Cozy.Row(0);
            faces.style.marginTop = 8;
            faces.style.marginBottom = 8;
            faces.style.justifyContent = Justify.Center;
            faces.style.alignItems = Align.FlexStart;
            for (int i = 0; i < people.Count && i < most; i++)
            {
                if (i == most - 1 && people.Count > most)
                {
                    Label more = Cozy.Txt($"+{people.Count - i}", 17f, Cozy.CremeSuave);
                    more.style.marginTop = 16;
                    more.style.marginLeft = 6;
                    faces.Add(more);
                    break;
                }
                Entity who = people[i];
                Villager person = em.GetComponentData<Villager>(who);
                var one = Cozy.Column();
                one.name = "familia-rosto-" + person.Id;
                one.style.width = 64;
                one.style.alignItems = Align.Center;
                VisualElement face = Portraits.Element(person.VisualLook, person.Profession, 50f);
                one.Add(face);
                Label n = Cozy.Curto(Cozy.Txt(person.Name.ToString(), 13f, Cozy.CremeSuave));
                n.style.maxWidth = 64;
                n.style.marginTop = 3;
                one.Add(n);
                one.tooltip = $"{Lives.FullName(em, who)}, {Professions.Name(person.Profession).ToLowerInvariant()}";
                one.pickingMode = PickingMode.Position;
                one.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("select", 0.3f); OpenSheet(who); });
                faces.Add(one);
            }
            card.Add(faces);
            card.Add(Cozy.Grow());
            var foot = Cozy.Row(0);
            foot.style.marginBottom = 0;
            foot.Add(Cozy.Txt(noBed > 0 ? $"{noBed} sem cama" : people.Count == 1 ? "1 morador" : $"{people.Count} moradores", 16f, noBed > 0 ? Cozy.Falta : Cozy.CremeSuave));
            foot.Add(Cozy.Grow());
            if (!alone)
            {
                Entity head = people[0];
                foreach (Entity v in people) if (!em.HasComponent<Child>(v)) { head = v; break; }
                Button see = Cozy.BotaoGuia("Ver", () => { s_sheetTab = SheetLife; OpenSheet(head); }, altura: 34f, tamanho: 15f);
                see.name = "familia-ver-" + name;
                see.tooltip = "A árvore da família";
                foot.Add(see);
            }
            card.Add(foot);
            return card;
        }

        /// <summary>The sheet of a villager with the trade tree open over it.</summary>
        void OpenTradeTree(Entity v)
        {
            if (!Em.Exists(v)) return;
            OpenSheet(v);
            _sheetOf = v;
            _jobGrid = true;
            _jobPick = Em.GetComponentData<Villager>(v).Profession;
            RenderWindow();
        }

        // ------------------------------------------------------------------ Trabalhos

        static string WorkColumnTip(WorkKind kind) => kind switch
        {
            WorkKind.Haul => "Leva coisas ao estoque e às obras",
            WorkKind.Build => "Ergue e desmancha obras",
            WorkKind.Mine => "Escava áreas marcadas; qualquer morador pode fazer esse trabalho",
            WorkKind.Chop => "Corta árvores marcadas; qualquer morador pode fazer esse trabalho",
            _ => "O trabalho do próprio ofício",
        };

        /// <summary>O que cada um aceita fazer: a linha "Toda a vila" suspende um trabalho sem mexer nas
        /// escolhas de cada um; o que o ofício não permite fica com o cadeado.</summary>
        void JobsMatrix()
        {
            EntityManager em = Em;
            ColonyRules rules = WorkRules.Rules(em);
            VisualElement bar = CitizenHead();
            List<CitizenRow> rows = CitizenRows(em);
            bar.Add(Cozy.Txt(rows.Count == 1 ? "1 morador" : $"{rows.Count} moradores", 15f, Cozy.CremeSuave));

            const float height = 40f;
            int per = Mathf.Max(3, Mathf.FloorToInt((CitizenHeight(45f + 36f + 28f + 33f) - 2f * height) / height));
            int pages = Pages(rows.Count, per);
            _jobsPage = Mathf.Clamp(_jobsPage, 0, pages - 1);
            VisualElement card = Cozy.Cartao(13f);
            card.name = "moradores-trabalhos";
            int columns = WorkRules.Count + 1; // e a milícia
            VisualElement Line(string first, VisualElement who, System.Func<int, VisualElement> cell, bool odd, float h)
            {
                VisualElement row = TableRow(odd, h);
                if (who == null)
                {
                    Label l = Cozy.Txt(first, 16f, Cozy.Mel);
                    Column(row, 2f, 0f, l);
                }
                else Column(row, 2f, 0f, who);
                for (int k = 0; k < columns; k++)
                {
                    VisualElement box = Column(row, 1f, 0f, cell(k));
                    box.style.justifyContent = Justify.Center;
                    if (k == columns - 1) box.style.marginRight = 0;
                }
                return row;
            }
            string Name(int k) => k < WorkRules.Count ? WorkRules.Name((WorkKind)k) : "Milícia";
            VisualElement head = Line("", null, k =>
            {
                bool off = k < WorkRules.Count && WorkRules.Suspended(rules, (WorkKind)k);
                Label l = Cozy.Txt(Name(k), 15f, off ? Cozy.Falta : Cozy.Hex(0xEECA92));
                l.tooltip = k < WorkRules.Count ? WorkColumnTip((WorkKind)k) + (off ? " (suspenso para todos)" : "") : "Pega a lança ou a funda quando a vila convoca";
                l.pickingMode = PickingMode.Position;
                return l;
            }, false, 32f);
            head.style.backgroundColor = Cozy.ListaCabecalho;
            card.Add(head);
            card.Add(Line("Toda a vila", null, k =>
            {
                if (k >= WorkRules.Count) return null;
                var kind = (WorkKind)k;
                bool off = WorkRules.Suspended(rules, kind);
                VisualElement box = Cozy.Caixa(!off, () => { WorkRules.SetSuspended(Em, kind, !off); RenderWindow(); _refresh = 0f; });
                box.name = "todos-" + kind;
                box.tooltip = (off ? "Suspenso para todos. Clique para ativar: " : "Ativo para a vila. Clique para suspender: ") + WorkRules.Name(kind).ToLowerInvariant() + ".";
                return box;
            }, false, height));

            var taking = new int[columns];
            var able = new int[columns];
            foreach (CitizenRow r in rows)
            {
                Villager villager = em.GetComponentData<Villager>(r.Entity);
                for (int k = 0; k < WorkRules.Count; k++)
                {
                    if (WorkRules.CannotBecause(villager, (WorkKind)k) != null) continue;
                    able[k]++;
                    if (WorkRules.Own(villager, (WorkKind)k)) taking[k]++;
                }
                if (!Militia.CanServe(em, r.Entity)) continue;
                able[columns - 1]++;
                if (Militia.Member(em, r.Entity)) taking[columns - 1]++;
            }
            int first = _jobsPage * per, shown = 0;
            for (int i = first; i < rows.Count && shown < per; i++, shown++)
            {
                Entity who = rows[i].Entity;
                Villager villager = em.GetComponentData<Villager>(who);
                string person = villager.Name.ToString();
                VisualElement row = Line(null, CitizenName(em, who, villager), k =>
                {
                    if (k >= WorkRules.Count)
                    {
                        string no = Militia.CannotServe(em, who);
                        if (no != null) return Locked(Capital(no) + ".");
                        bool on = Militia.Member(em, who);
                        VisualElement mark = Cozy.Caixa(on, () => { if (Em.Exists(who) && !Militia.Mark(Em, who, !on, out string why)) Say(why); RenderWindow(); });
                        mark.name = $"trabalho-Milicia-{villager.Id}";
                        mark.tooltip = $"{person}: {(on ? "na milícia" : "fora da milícia")}";
                        return mark;
                    }
                    var kind = (WorkKind)k;
                    string cannot = WorkRules.CannotBecause(villager, kind);
                    if (cannot != null) return Locked(cannot);
                    bool own = WorkRules.Own(villager, kind), suspended = WorkRules.Suspended(rules, kind);
                    VisualElement box = Cozy.Caixa(own, () =>
                    {
                        if (!Em.Exists(who)) return;
                        Villager changed = Em.GetComponentData<Villager>(who);
                        WorkRules.SetOwn(ref changed, kind, !WorkRules.Own(changed, kind));
                        Em.SetComponentData(who, changed);
                        RenderWindow();
                        _refresh = 0f;
                    });
                    if (suspended) box.style.opacity = 0.5f;
                    box.name = $"trabalho-{kind}-{villager.Id}";
                    box.tooltip = $"{person}, {WorkRules.Name(kind).ToLowerInvariant()}: {(own ? "aceita" : "não aceita")}" + (own && suspended ? ", suspenso para todos" : "");
                    return box;
                }, i % 2 == 0, height);
                card.Add(row);
            }
            card.Add(Line("Aceitam", null, k => Cozy.Txt($"{taking[k]} / {able[k]}", 16f), false, height));
            Add(card);

            VisualElement foot = Pager(first, shown, rows.Count, "moradores", _jobsPage, pages, p => _jobsPage = p);
            var legend = Cozy.Row(0);
            legend.style.marginBottom = 0;
            foreach ((VisualElement sign, string label) in new[] { (Cozy.Caixa(true, null, 22f), "Aceita"), (Cozy.Caixa(false, null, 22f), "Não aceita"), (Locked(null, 22f), "O ofício não permite") })
            {
                sign.style.marginRight = 7;
                legend.Add(sign);
                Label l = Cozy.Txt(label, 15f, Cozy.CremeSuave);
                l.style.marginRight = 20;
                legend.Add(l);
            }
            foot.Insert(0, legend);
            Add(foot);
        }

        /// <summary>Uma caixa que o ofício não deixa marcar.</summary>
        static VisualElement Locked(string why, float side = 28f)
        {
            VisualElement box = Cozy.Caixa(false, null, side);
            box.Add(Cozy.Icone("cadeado", side * 0.6f));
            box.style.opacity = 0.7f;
            box.tooltip = why;
            box.pickingMode = why != null ? PickingMode.Position : PickingMode.Ignore;
            return box;
        }
    }
}
