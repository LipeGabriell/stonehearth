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
    /// The villagers' window, in two tabs. Lista: a search, the list flat or by trade, and one row
    /// each (portrait, name and trait, trade and level, what they do now as a tag, the mood as a
    /// tag, the sheet and the map at the end). Trabalhos: the work each one takes as a grid to
    /// tick (carrying, building, digging, their trade's own), a switch per column for the whole
    /// village, the cells a trade does not allow locked, and how many take each.
    /// </summary>
    public partial class GameUI
    {
        // The list's order lives here, not in the window: it is rebuilt every few refreshes.
        CitizenSortKey _citizenSort = CitizenSortKey.Name;
        bool _citizenDescending;
        bool _citizenGroup;
        string _citizenSearch = "";
        bool _typingCitizens;
        float _citizenTableX;

        void SortCitizensBy(CitizenSortKey key)
        {
            if (_citizenSort == key) _citizenDescending = !_citizenDescending;
            else { _citizenSort = key; _citizenDescending = false; }
            RenderWindow();
        }

        void CitizensWindow()
        {
            if (_windowTab != "Trabalhos") _windowTab = "Lista";
            Tabs(new[] { "Lista", "Trabalhos" });
            if (_windowTab == "Trabalhos") JobsMatrix();
            else CitizenList();
        }

        /// <summary>The villagers (traders left out), in the list's order.</summary>
        List<CitizenRow> CitizenRows(EntityManager em, bool filtered)
        {
            using var q = em.CreateEntityQuery(typeof(Villager), typeof(VillagerStatus));
            using var all = q.ToEntityArray(Allocator.Temp);
            var rows = new List<CitizenRow>();
            string find = (_citizenSearch ?? "").Trim();
            HashSet<int> bedded = filtered ? BeddedIds(em) : null;
            foreach (Entity v in all)
            {
                Villager villager = em.GetComponentData<Villager>(v);
                if (villager.IsTrader) continue;
                string name = villager.Name.ToString();
                if (filtered && !CitizenPasses(em, v, _citizenFilter, bedded)) continue;
                if (filtered && find.Length > 0 && name.IndexOf(find, System.StringComparison.CurrentCultureIgnoreCase) < 0
                    && Professions.Name(villager.Profession).IndexOf(find, System.StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                VillagerStatus status = em.GetComponentData<VillagerStatus>(v);
                rows.Add(new CitizenRow
                {
                    Entity = v, Name = name, Profession = villager.Profession, Experience = villager.Experience,
                    Status = status.Text.ToString(), Stuck = status.IsProblem, Mood = em.GetComponentData<VillagerNeeds>(v).Mood,
                    Health = em.GetComponentData<VillagerNeeds>(v).Health,
                });
            }
            if (_citizenGroup)
                rows.Sort((a, b) => a.Profession != b.Profession
                    ? ((int)a.Profession).CompareTo((int)b.Profession)
                    : CitizenSort.Compare(a, b, _citizenSort, _citizenDescending));
            else CitizenSort.Sort(rows, _citizenSort, _citizenDescending);
            return rows;
        }

        /// <summary>A search box: a magnifier, the typed text, a grey hint while empty.</summary>
        static TypeBox SearchBox(string value, string hint, float width, System.Action<string> changed)
        {
            TypeBox box = Cozy.Field(value ?? "", 30, changed);
            box.style.width = width;
            box.style.height = 34;
            box.style.paddingLeft = 32;
            box.style.flexShrink = 0;
            VisualElement lens = Cozy.Icon("icons/lupa", Color.white, 16f);
            lens.style.position = Position.Absolute;
            lens.style.left = 9;
            lens.style.top = 7;
            box.Add(lens);
            Label placeholder = Cozy.Txt(hint, 13f, Cozy.CremeSuave);
            placeholder.pickingMode = PickingMode.Ignore;
            placeholder.style.position = Position.Absolute;
            placeholder.style.left = 32;
            placeholder.style.top = 7;
            placeholder.style.display = string.IsNullOrEmpty(value) ? DisplayStyle.Flex : DisplayStyle.None;
            box.Add(placeholder);
            box.RegisterCallback<FocusInEvent>(_ => placeholder.style.display = DisplayStyle.None);
            box.RegisterCallback<FocusOutEvent>(_ => placeholder.style.display = string.IsNullOrEmpty(box.value) ? DisplayStyle.Flex : DisplayStyle.None);
            return box;
        }

        // ------------------------------------------------------------------ Lista

        const float ColFace = 40f, ColName = 170f, ColTrade = 160f, ColNeeds = 100f, ColStats = 98f, ColMood = 100f, ColActions = 122f;

        void CitizenList()
        {
            EntityManager em = Em;
            CitizenFilterBar(em);
            if (_citizenFamily) { FamilyView(em); return; }
            if (_citizenFilter == 1) { SickList(em); return; }
            List<CitizenRow> rows = CitizenRows(em, filtered: true);

            var bar = Cozy.Row(0);
            bar.style.marginBottom = 10;
            TypeBox search = SearchBox(_citizenSearch, "Buscar nome ou ofício", 240f, typed => { _citizenSearch = typed; _typingCitizens = true; RenderWindow(); });
            if (_typingCitizens) { _typingCitizens = false; search.schedule.Execute(() => search.Type()); }
            search.style.marginRight = 10;
            bar.Add(search);
            bar.Add(Cozy.Seg(new[] { "Todos juntos", "Por ofício" }, _citizenGroup ? 1 : 0, i => { _citizenGroup = i == 1; RenderWindow(); }, small: true));
            bar.Add(Cozy.Grow());
            int everyone = CitizenRows(em, filtered: false).Count;
            string count = rows.Count == everyone ? $"{everyone} {(everyone == 1 ? "morador" : "moradores")}" : $"{rows.Count} de {everyone} moradores";
            bar.Add(Cozy.Chip(count, Cozy.ChipKind.Plain, "icons/people"));
            Add(bar);

            VisualElement inset = Cozy.Inset();
            var head = Cozy.Row(0);
            head.style.marginBottom = 0;
            head.style.height = 36;
            head.style.backgroundColor = Cozy.Moldura;
            head.style.paddingLeft = head.style.paddingRight = 12;
            head.style.borderBottomWidth = 2;
            head.style.borderBottomColor = Cozy.Moldura;
            head.Add(Cell(Cozy.Space(1), ColFace));
            foreach ((string label, float width, CitizenSortKey key) in new[]
            {
                ("Nome", ColName, CitizenSortKey.Name), ("Ofício", ColTrade, CitizenSortKey.Profession),
                ("Vida · fome · sono", ColNeeds, CitizenSortKey.Health), ("Mente Corpo Esp.", ColStats, CitizenSortKey.Name),
                ("Atividade", -1f, CitizenSortKey.Status), ("Ânimo", ColMood, CitizenSortKey.Mood),
            })
            {
                if (width == ColStats || width == ColNeeds)
                {
                    // Icons for the attributes and the needs (names in the tooltips), lined up over their columns.
                    var icons = Cozy.Row(0);
                    (string icon, string tip)[] marks = width == ColStats
                        ? new[] { ("icons/book", "Mente"), ("items/hammer", "Corpo"), ("uiicons/estrela", "Espírito") }
                        : new[] { ("icons/heart", "Vida"), ("icons/apple", "Fome"), ("uiicons/vela", "Sono") };
                    foreach ((string icon, string tip) in marks)
                    {
                        var slot = new VisualElement();
                        slot.style.width = 32;
                        slot.style.alignItems = Align.Center;
                        VisualElement i = Cozy.Icon(icon, Cozy.CremeSuave, 15f);
                        i.style.marginRight = 0;
                        slot.Add(i);
                        slot.tooltip = tip;
                        icons.Add(slot);
                    }
                    if (width == ColNeeds)
                    {
                        CitizenSortKey needsKey = key;
                        icons.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); SortCitizensBy(needsKey); });
                    }
                    head.Add(Cell(icons, width));
                    continue;
                }
                CitizenSortKey k = key;
                bool on = _citizenSort == k;
                Label l = Cozy.Txt(label + (on ? (_citizenDescending ? " ▼" : " ▲") : ""), 12f, on ? Cozy.Mel : Cozy.CremeSuave);
                l.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); SortCitizensBy(k); });
                l.tooltip = "Ordenar por " + label.ToLowerInvariant();
                head.Add(Cell(l, width));
            }
            VisualElement actionsHead = Cell(Cozy.Txt("Ações", 12f, Cozy.CremeSuave), ColActions, centre: true);
            actionsHead.style.marginRight = 0;
            head.Add(actionsHead);
            inset.Add(head);

            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            for (int r = 0; r < rows.Count; r++)
            {
                if (_citizenGroup && (r == 0 || rows[r - 1].Profession != rows[r].Profession))
                {
                    Profession p = rows[r].Profession;
                    int groupCount = 0;
                    foreach (CitizenRow other in rows) if (other.Profession == p) groupCount++;
                    var group = Cozy.Row(0);
                    group.style.marginBottom = 0;
                    group.style.height = 30;
                    group.style.paddingLeft = 12;
                    group.style.backgroundColor = Cozy.Moldura;
                    VisualElement icon = Cozy.ProfessionIcon(p, 18f);
                    icon.style.marginRight = 8;
                    group.Add(icon);
                    group.Add(Cozy.Heading($"{Professions.Name(p)} · {groupCount}", 15f));
                    inset.Add(group);
                }
                inset.Add(CitizenRowView(em, rows[r].Entity, r == 0 || _citizenGroup && rows[r - 1].Profession != rows[r].Profession, now));
            }
            if (rows.Count == 0)
            {
                var empty = Cozy.ListRow(true);
                empty.Add(Cozy.Txt("Nenhum morador encontrado.", 13f, Cozy.CremeSuave));
                inset.Add(empty);
            }
            const float minCitizenWidth = ColFace + ColName + ColTrade + ColNeeds + ColStats + ColMood + ColActions + 215f;
            float lastX = _citizenTableX;
            var scroll = new ScrollView(ScrollViewMode.Horizontal);
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            Cozy.StyleScroll(scroll);
            scroll.style.alignSelf = Align.Stretch;
            scroll.contentContainer.style.minWidth = Length.Percent(100);
            inset.style.minWidth = minCitizenWidth;
            inset.style.flexGrow = 1;
            scroll.Add(inset);
            scroll.horizontalScroller.valueChanged += value => _citizenTableX = value;
            scroll.schedule.Execute(() => scroll.horizontalScroller.value = lastX);
            Add(scroll);
        }

        /// <summary>A fixed-width cell of a table row (a negative width takes what is left).</summary>
        static VisualElement Cell(VisualElement content, float width, bool centre = false)
        {
            var cell = new VisualElement();
            cell.style.flexDirection = FlexDirection.Row;
            cell.style.alignItems = Align.Center;
            if (centre) cell.style.justifyContent = Justify.Center;
            if (width > 0f) { cell.style.width = width; cell.style.flexShrink = 0; }
            else { cell.style.flexGrow = 1; cell.style.flexShrink = 1; cell.style.minWidth = 0; }
            cell.style.marginRight = 10;
            cell.Add(content);
            return cell;
        }

        /// <summary>What a villager is doing now as a tag: a danger to their life in alarm red
        /// with the hours left, a standstill in telha, the rest plain.</summary>
        static VisualElement StatusChip(EntityManager em, Entity v, double now)
        {
            const double Hour = WorldTime.DayLength / 24.0;
            if (em.HasComponent<KnockedOut>(v))
            {
                int hours = Mathf.Max(0, Mathf.CeilToInt((float)((em.GetComponentData<KnockedOut>(v).DiesAt - now) / Hour)));
                VisualElement chip = Cozy.Chip($"Ferido · {hours} h", Cozy.ChipKind.Alarm);
                chip.tooltip = "Precisa ser socorrido antes que o prazo acabe.";
                return chip;
            }
            if (em.HasComponent<Captive>(v))
            {
                int hours = Mathf.Max(0, Mathf.CeilToInt((float)((em.GetComponentData<Captive>(v).KillAt - now) / Hour)));
                VisualElement chip = Cozy.Chip($"Capturado · {hours} h", Cozy.ChipKind.Alarm);
                chip.tooltip = "Pague o resgate ou envie lutadores em Defesa.";
                return chip;
            }
            VillagerStatus status = em.GetComponentData<VillagerStatus>(v);
            VisualElement tag = Cozy.Chip(status.Text.ToString(), status.IsProblem ? Cozy.ChipKind.Bad : Cozy.ChipKind.Plain);
            if (status.IsProblem) tag.tooltip = Capital(IdleReasons.Name(status.Shown));
            return tag;
        }

        static Cozy.ChipKind MoodKind(MoodLevel level) =>
            level >= MoodLevel.Happy ? Cozy.ChipKind.Good : level == MoodLevel.Content ? Cozy.ChipKind.Info : Cozy.ChipKind.Bad;

        VisualElement CitizenRowView(EntityManager em, Entity v, bool first, double now)
        {
            Villager villager = em.GetComponentData<Villager>(v);
            Entity who = v;
            VisualElement row = Cozy.ListRow(first, 48f);
            row.style.position = Position.Relative;
            if (v == ColonyRenderSystem.Selected) Cozy.Brackets(row, 12f, 3f);

            VisualElement face = Portraits.Element(villager.VisualLook, villager.Profession, 36f);
            face.RegisterCallback<ClickEvent>(e =>
            {
                Focus(who);
                if (e.clickCount >= 2 && _followed != who) ToggleFollow(who);
            });
            face.tooltip = "Clique duas vezes para seguir.";
            row.Add(Cell(face, ColFace));

            var name = Cozy.Column();
            Label n = Cozy.Txt(Lives.FullName(em, v), 14f);
            name.Add(n);
            Label trait = Cozy.Txt(Traits.Name(villager.Trait), 12f, Cozy.CremeSuave);
            trait.tooltip = Capital(Traits.Description(villager.Trait)) + ".";
            trait.style.marginTop = 1;
            name.Add(trait);
            name.RegisterCallback<ClickEvent>(_ => Focus(who));
            row.Add(Cell(name, ColName));

            var trade = Cozy.Row(0);
            trade.style.marginBottom = 0;
            VisualElement icon = Cozy.ProfessionIcon(villager.Profession, 18f);
            trade.Add(icon);
            var tradeText = Cozy.Column();
            tradeText.Add(Cozy.Txt(Professions.Name(villager.Profession), 13f));
            tradeText.Add(Cozy.Txt(Professions.LevelName(villager.Experience), 12f, Cozy.CremeSuave));
            if (villager.Profession != Profession.Worker)
            {
                // The way to the next level.
                int xp = villager.Experience;
                float toNext = xp >= 600 ? 1f : xp >= 200 ? (xp - 200) / 400f : xp / 200f;
                VisualElement bar = Cozy.Meter(toNext, Cozy.Mel, 4f, 90f);
                bar.tooltip = xp >= 600 ? $"{xp} de experiência: especialista" : $"{xp} de experiência; {(xp >= 200 ? 600 : 200) - xp} para {(xp >= 200 ? "especialista" : "experiente")}";
                tradeText.Add(bar);
            }
            trade.Add(tradeText);
            row.Add(Cell(trade, ColTrade));

            // Health, food and rest: three short bars side by side, under their icons (the weakest in telha).
            VillagerNeeds needs = em.GetComponentData<VillagerNeeds>(v);
            var meters = Cozy.Row(0);
            foreach ((float value, Color color, string what) in new[] { (needs.Health, Cozy.Broto, "vida"), (needs.Food, Cozy.Mel, "fome"), (needs.Energy, Cozy.Ceu, "sono") })
            {
                var slot = new VisualElement();
                slot.style.width = 32;
                slot.style.alignItems = Align.Center;
                VisualElement m = Cozy.Meter(value, value < 0.25f ? Cozy.Telha : color, 6f, 26f);
                m.tooltip = $"{Capital(what)}: {Mathf.RoundToInt(value * 100f)}%";
                slot.Add(m);
                meters.Add(slot);
            }
            row.Add(Cell(meters, ColNeeds));

            // The three main attributes (the rest is on the sheet), each under its icon.
            VillagerStats stats = villager.Stats;
            var main = Cozy.Row(0);
            foreach (int value in new[] { stats.Mind, stats.Body, stats.Spirit })
            {
                Label l = Cozy.Txt(value.ToString(), 13f);
                l.style.width = 32;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                main.Add(l);
            }
            main.tooltip = $"Mente {stats.Mind} · Corpo {stats.Body} · Espírito {stats.Spirit}. Aptidão no ofício atual: {Mathf.RoundToInt(stats.Aptitude(villager.Profession))}.";
            row.Add(Cell(main, ColStats));

            row.Add(Cell(StatusChip(em, v, now), -1f));

            float mood = em.GetComponentData<VillagerNeeds>(v).Mood;
            MoodLevel level = MoodLevels.Of(mood);
            VisualElement moodChip = Cozy.Chip(MoodLevels.Name(level), MoodKind(level));
            moodChip.tooltip = $"Ânimo {Mathf.RoundToInt(mood * 100f)}%";
            row.Add(Cell(moodChip, ColMood));

            var actions = Cozy.Row(0);
            actions.style.marginBottom = 0;
            actions.style.justifyContent = Justify.FlexEnd;
            actions.style.flexGrow = 1;
            Button jobs = Cozy.Btn("Ofício", () => OpenTradeTree(who), Cozy.BtnKind.Secondary, small: true);
            jobs.tooltip = "Trocar de ofício";
            jobs.style.marginRight = 4;
            actions.Add(jobs);
            Button sheet = Cozy.Btn("", () => OpenSheet(who), Cozy.BtnKind.Secondary, "icons/ficha", small: true);
            sheet.tooltip = "Ficha";
            sheet.style.marginRight = 4;
            actions.Add(sheet);
            Button map = Cozy.Btn("", () => { CloseWindow(); Focus(who); }, Cozy.BtnKind.Secondary, "icons/olho", small: true);
            map.tooltip = "Localizar na vila";
            actions.Add(map);
            VisualElement last = Cell(actions, ColActions);
            last.style.marginRight = 0;
            row.Add(last);
            return row;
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

        const float MatrixColumn = 96f;

        static VisualElement WorkIcon(WorkKind kind, float size) => kind switch
        {
            WorkKind.Haul => Cozy.ItemIcon(Item.Crate, size),
            WorkKind.Build => Cozy.ItemIcon(Item.Hammer, size),
            WorkKind.Mine => Cozy.ItemIcon(Item.Pickaxe, size),
            WorkKind.Chop => Cozy.ItemIcon(Item.Axe, size),
            _ => Cozy.Icon("icons/estrela", Color.white, size),
        };

        static string WorkColumnTip(WorkKind kind) => kind switch
        {
            WorkKind.Haul => "Leva coisas ao estoque e às obras",
            WorkKind.Build => "Ergue e desmancha obras",
            WorkKind.Mine => "Escava áreas marcadas; qualquer morador pode fazer esse trabalho",
            WorkKind.Chop => "Corta árvores marcadas; qualquer morador pode fazer esse trabalho",
            _ => "O trabalho do próprio ofício",
        };

        enum WorkMark { Yes, No, Suspended, Locked }

        /// <summary>A box of the grid: broto with a check when taken (dimmer when the village has
        /// it suspended), empty when not, a lock when the trade does not allow it.</summary>
        static VisualElement MarkBox(WorkMark mark, float size = 30f)
        {
            var box = new VisualElement();
            box.style.width = box.style.height = size;
            box.style.alignItems = Align.Center;
            box.style.justifyContent = Justify.Center;
            switch (mark)
            {
                case WorkMark.Yes:
                    box.style.backgroundColor = Cozy.Broto;
                    Cozy.Border(box, Cozy.Moldura, 2f);
                    box.Add(Cozy.Icon("uiicons/check", Cozy.Tinta, size * 0.62f));
                    break;
                case WorkMark.Suspended:
                    box.style.backgroundColor = Cozy.Musgo;
                    Cozy.Border(box, Cozy.Moldura, 2f);
                    box.Add(Cozy.Icon("uiicons/check", Cozy.Tinta, size * 0.62f));
                    break;
                case WorkMark.Locked:
                    box.style.backgroundColor = Cozy.Barra;
                    Cozy.Border(box, Cozy.Moldura, 2f);
                    box.Add(Cozy.Icon("icons/cadeado", Color.white, size * 0.46f));
                    box.style.opacity = 0.6f;
                    break;
                default:
                    box.style.backgroundColor = Cozy.Barra;
                    Cozy.Border(box, new Color(Cozy.MadeiraClara.r, Cozy.MadeiraClara.g, Cozy.MadeiraClara.b, 0.6f), 2f);
                    break;
            }
            return box;
        }

        VisualElement MatrixRow(bool first)
        {
            VisualElement row = Cozy.ListRow(first, 44f);
            return row;
        }

        void JobsMatrix()
        {
            EntityManager em = Em;
            ColonyRules rules = WorkRules.Rules(em);
            List<CitizenRow> rows = CitizenRows(em, filtered: false);
            VisualElement inset = Cozy.Inset();

            // The columns: the kind of work's picture and name (in telha while suspended for all).
            var head = Cozy.Row(0);
            head.style.marginBottom = 0;
            head.style.paddingLeft = head.style.paddingRight = 12;
            head.style.paddingTop = 8;
            head.style.paddingBottom = 8;
            head.style.backgroundColor = Cozy.Moldura;
            head.Add(Cell(Cozy.Space(1), ColFace));
            head.Add(Cell(Cozy.Space(1), -1f));
            for (int k = 0; k < WorkRules.Count; k++)
            {
                var kind = (WorkKind)k;
                bool off = WorkRules.Suspended(rules, kind);
                var col = Cozy.Column();
                col.style.alignItems = Align.Center;
                VisualElement icon = WorkIcon(kind, 24f);
                icon.style.marginRight = 0;
                icon.style.marginBottom = 4;
                col.Add(icon);
                col.Add(Cozy.Txt(WorkRules.Name(kind), 12f, off ? Cozy.Telha : Cozy.Creme));
                col.tooltip = WorkColumnTip(kind) + (off ? " · suspenso para todos" : "");
                VisualElement cell = Cell(col, MatrixColumn, centre: true);
                cell.style.marginRight = 0;
                head.Add(cell);
            }
            inset.Add(head);

            // For everyone: a switch per column suspends the work without touching anyone's boxes.
            VisualElement all = MatrixRow(false);
            all.style.backgroundColor = new Color(Cozy.Mel.r, Cozy.Mel.g, Cozy.Mel.b, 0.08f);
            all.Add(Cell(Cozy.Space(1), ColFace));
            Label everyone = Cozy.Txt("Toda a vila", 14f);
            everyone.tooltip = "Suspenda ou retome um trabalho para toda a vila. As escolhas individuais são mantidas.";
            all.Add(Cell(everyone, -1f));
            for (int k = 0; k < WorkRules.Count; k++)
            {
                var kind = (WorkKind)k;
                bool off = WorkRules.Suspended(rules, kind);
                VisualElement sw = Cozy.Switch(!off, () => { WorkRules.SetSuspended(Em, kind, !off); RenderWindow(); _refresh = 0f; });
                sw.tooltip = (off ? "Suspenso para todos. Clique para ativar: " : "Ativo para a vila. Clique para suspender: ") + WorkRules.Name(kind).ToLowerInvariant() + ".";
                VisualElement cell = Cell(sw, MatrixColumn, centre: true);
                cell.style.marginRight = 0;
                all.Add(cell);
            }
            inset.Add(all);

            var taking = new int[WorkRules.Count];
            var able = new int[WorkRules.Count];
            foreach (CitizenRow r in rows)
            {
                Entity v = r.Entity;
                Villager villager = em.GetComponentData<Villager>(v);
                VisualElement row = MatrixRow(false);
                row.style.position = Position.Relative;
                if (v == ColonyRenderSystem.Selected) Cozy.Brackets(row, 12f, 3f);
                Entity who = v;
                VisualElement face = Portraits.Element(villager.VisualLook, villager.Profession, 32f);
                face.RegisterCallback<ClickEvent>(_ => Focus(who));
                row.Add(Cell(face, ColFace));
                var name = Cozy.Column();
                name.Add(Cozy.Txt(villager.Name.ToString(), 14f));
                var trade = Cozy.Row(0);
                trade.style.marginBottom = 0;
                trade.style.marginTop = 1;
                VisualElement ti = Cozy.ProfessionIcon(villager.Profession, 14f);
                ti.style.marginRight = 4;
                trade.Add(ti);
                trade.Add(Cozy.Txt(Professions.Name(villager.Profession), 12f, Cozy.CremeSuave));
                name.Add(trade);
                row.Add(Cell(name, -1f));
                for (int k = 0; k < WorkRules.Count; k++)
                {
                    var kind = (WorkKind)k;
                    string cannot = WorkRules.CannotBecause(villager, kind);
                    bool own = WorkRules.Own(villager, kind);
                    bool suspended = WorkRules.Suspended(rules, kind);
                    WorkMark mark = cannot != null ? WorkMark.Locked : !own ? WorkMark.No : suspended ? WorkMark.Suspended : WorkMark.Yes;
                    if (cannot == null) { able[k]++; if (own) taking[k]++; }
                    VisualElement box = MarkBox(mark);
                    string person = villager.Name.ToString();
                    box.tooltip = cannot ?? $"{person} · {WorkRules.Name(kind)}: {(own ? "aceita" : "não aceita")}" + (own && suspended ? ", suspenso para todos" : "");
                    if (cannot == null)
                        box.RegisterCallback<ClickEvent>(_ =>
                        {
                            if (!Em.Exists(who)) return;
                            Sounds.Ui("click", 0.3f);
                            Villager changed = Em.GetComponentData<Villager>(who);
                            WorkRules.SetOwn(ref changed, kind, !WorkRules.Own(changed, kind));
                            Em.SetComponentData(who, changed);
                            RenderWindow();
                            _refresh = 0f;
                        });
                    VisualElement cell = Cell(box, MatrixColumn, centre: true);
                    cell.style.marginRight = 0;
                    row.Add(cell);
                }
                inset.Add(row);
            }

            // How many take each kind of work, of those who may.
            VisualElement totals = MatrixRow(false);
            totals.style.minHeight = 34;
            totals.Add(Cell(Cozy.Space(1), ColFace));
            totals.Add(Cell(Cozy.Txt("Aceitam o trabalho", 13f, Cozy.CremeSuave), -1f));
            for (int k = 0; k < WorkRules.Count; k++)
            {
                VisualElement cell = Cell(Cozy.Txt($"{taking[k]}/{able[k]}", 14f), MatrixColumn, centre: true);
                cell.style.marginRight = 0;
                totals.Add(cell);
            }
            inset.Add(totals);
            Add(inset);

            // What the boxes mean.
            var legend = Cozy.Row(0);
            legend.style.marginTop = 10;
            legend.style.flexWrap = Wrap.Wrap;
            foreach ((WorkMark mark, string label) in new[] { (WorkMark.Yes, "aceita"), (WorkMark.No, "não aceita"), (WorkMark.Suspended, "suspenso"), (WorkMark.Locked, "o ofício não permite") })
            {
                VisualElement box = MarkBox(mark, 26f);
                box.style.marginRight = 6;
                legend.Add(box);
                Label l = Cozy.Txt(label, 13f);
                l.style.marginRight = 16;
                legend.Add(l);
            }
            Add(legend);
        }
    }
}
