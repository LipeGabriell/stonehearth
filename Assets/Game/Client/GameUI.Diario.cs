using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// O diário da vila (interface lote 3; pranchas diario-dias e diario-livro): "Dia a dia", um quadro por
    /// dia que abre e fecha, com quantas notícias de cada tipo, e o "Livro da vila", com o que ficou
    /// marcado, os que se foram e os números da vila. O diário guarda as últimas 40 linhas; o livro dos
    /// mortos guarda todos.
    /// </summary>
    public partial class GameUI
    {
        bool _diaryBook;
        /// <summary>O tipo escolhido no dia a dia e no livro (null: tudo).</summary>
        MessageKind? _diaryKind, _bookKind;
        /// <summary>Os dias abertos (true) ou fechados (false) à mão; o mais novo começa aberto.</summary>
        readonly Dictionary<int, bool> _diaryDays = new Dictionary<int, bool>();

        /// <summary>O ícone de um tipo de notícia nas telas do guia.</summary>
        static string DiaryIcon(MessageKind kind) => kind switch
        {
            MessageKind.Villager => "people",
            MessageKind.Work => "hammer",
            MessageKind.Trade => "coins",
            MessageKind.Danger => "aviso",
            MessageKind.Goal => "award",
            MessageKind.Decision => "book",
            _ => "notepad",
        };

        void DiaryTab()
        {
            _windowTabs.Clear();
            _windowTabs.Add(NamedTab("Dia a dia", !_diaryBook, "diario-dias", () => { _diaryBook = false; RenderWindow(); }));
            _windowTabs.Add(NamedTab("Livro da vila", _diaryBook, "diario-livro", () => { _diaryBook = true; RenderWindow(); }, last: true));
            if (_diaryBook) BookTab(); else DaysTab();
        }

        static VisualElement NamedTab(string label, bool on, string name, System.Action open, bool last = false, int count = -1)
        {
            VisualElement tab = Cozy.Aba(count > 0 ? $"{label} · {count}" : label, null, on, open);
            tab.name = name;
            tab.style.flexBasis = 0;
            tab.style.height = 42;
            if (last) tab.style.marginRight = 0;
            return tab;
        }

        VisualElement KindFilters(MessageKind? chosen, MessageKind[] kinds, System.Func<MessageKind, string> named, System.Action<MessageKind?> pick)
        {
            var row = Cozy.Row(0);
            row.name = "diario-filtros";
            row.style.marginBottom = 10;
            row.style.flexWrap = Wrap.Wrap;
            VisualElement all = Cozy.Filtro("Tudo", !chosen.HasValue, () => { pick(null); RenderWindow(); });
            all.name = "diario-tudo";
            row.Add(all);
            foreach (MessageKind k in kinds)
            {
                MessageKind kind = k;
                VisualElement f = Cozy.Filtro(named(k), chosen == k, () => { pick(kind); RenderWindow(); });
                f.name = "diario-" + k;
                row.Add(f);
            }
            return row;
        }

        // ------------------------------------------------------------------ dia a dia

        void DaysTab()
        {
            var kinds = new MessageKind[MessageKinds.Count];
            for (int k = 0; k < kinds.Length; k++) kinds[k] = (MessageKind)k;
            Add(KindFilters(_diaryKind, kinds, MessageKinds.Name, k => _diaryKind = k));

            DynamicBuffer<ColonyMessage> log = Em.GetBuffer<ColonyMessage>(Colony.Ensure(Em));
            var byDay = new SortedDictionary<int, List<ColonyMessage>>();
            foreach (ColonyMessage message in log)
            {
                if (_diaryKind.HasValue && message.Kind != _diaryKind.Value) continue;
                int day = new WorldTime { Seconds = message.Time }.Day;
                if (!byDay.TryGetValue(day, out List<ColonyMessage> entries)) byDay[day] = entries = new List<ColonyMessage>();
                entries.Add(message);
            }
            if (byDay.Count == 0)
            {
                VisualElement none = Cozy.Cartao(15f);
                none.name = "diario-vazio";
                none.Add(Cozy.Txt(log.Length == 0 ? "Nada ainda." : "Nada deste tipo.", 16f, Cozy.CremeSuave));
                Add(none);
                return;
            }
            var days = new List<int>(byDay.Keys);
            days.Reverse();
            foreach (int day in days)
            {
                bool open = _diaryDays.TryGetValue(day, out bool set) ? set : day == days[0];
                VisualElement card = DayCard(day, byDay[day], open);
                card.style.marginBottom = 10;
                Add(card);
            }
        }

        VisualElement DayCard(int day, List<ColonyMessage> entries, bool open)
        {
            string season = WorldTime.SeasonName(new WorldTime { Seconds = (day - 1) * WorldTime.DayLength }.Season);
            VisualElement card = Cozy.Quadro($"Dia {day} · {season}", Cozy.Familia.Diario);
            card.name = "dia-" + day;
            VisualElement head = card.Q("faixa");
            if (!open)
            {
                // Fechado, só o resumo, no fundo do cartão.
                head.style.backgroundColor = Color.clear;
                head.style.borderTopWidth = head.style.borderBottomWidth = 0;
                head.style.marginBottom = 0;
                card.style.paddingBottom = 2;
            }
            // Quantas de cada tipo, pelo ícone.
            var counts = new int[MessageKinds.Count];
            foreach (ColonyMessage m in entries) counts[(int)m.Kind]++;
            for (int k = 0; k < counts.Length; k++)
            {
                if (counts[k] == 0) continue;
                var one = Cozy.Row(0);
                one.style.marginBottom = 0;
                one.style.marginLeft = 13;
                one.tooltip = MessageKinds.Name((MessageKind)k);
                one.pickingMode = PickingMode.Position;
                one.Add(Cozy.Icone(DiaryIcon((MessageKind)k), 24f));
                Label n = Cozy.Txt(counts[k].ToString(), 15f, Cozy.FaixaNota);
                n.style.marginLeft = 5;
                one.Add(n);
                head.Add(one);
            }
            VisualElement arrow = Cozy.Simbolo(open ? Cozy.Sinal.Cima : Cozy.Sinal.Baixo, Cozy.Creme, 10f);
            arrow.style.marginLeft = 18;
            head.Add(arrow);
            head.pickingMode = PickingMode.Position;
            head.RegisterCallback<ClickEvent>(_ => { Sounds.Ui("click", 0.3f); _diaryDays[day] = !open; RenderWindow(); });
            if (!open) return card;
            for (int i = entries.Count - 1; i >= 0; i--) card.Add(MessageRow(entries[i], hour: true, last: i == 0));
            return card;
        }

        /// <summary>Uma notícia: a hora (ou o dia), o ícone do tipo, o texto inteiro e "Ver" quando tem lugar.</summary>
        VisualElement MessageRow(ColonyMessage message, bool hour, bool last)
        {
            var row = Cozy.Row(0);
            row.style.marginBottom = 0;
            row.style.minHeight = 42;
            row.style.paddingTop = row.style.paddingBottom = 4;
            if (!last)
            {
                row.style.borderBottomWidth = 1;
                row.style.borderBottomColor = Cozy.Linha;
            }
            var when = new WorldTime { Seconds = message.Time };
            int minute = (int)((when.Hour - (int)when.Hour) * 60f) / 10 * 10;
            Label time = Cozy.Txt(hour ? $"{(int)when.Hour:00}:{minute:00}" : $"Dia {when.Day}", 15f, Cozy.Rotulo);
            time.style.width = 62;
            time.style.flexShrink = 0;
            row.Add(time);
            row.Add(Cozy.Icone(DiaryIcon(message.Kind), 28f));
            Label text = Cozy.Txt(message.Text.ToString(), 16f, message.Kind == MessageKind.Danger ? Cozy.Falta : Cozy.Creme, wrap: true);
            text.style.marginLeft = 12;
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            row.Add(text);
            if (HasPlace(message))
            {
                Button see = Cozy.BotaoGuia("Ver", () => GoTo(message), altura: 32f, tamanho: 15f);
                see.style.marginLeft = 10;
                row.Add(see);
            }
            return row;
        }

        // ------------------------------------------------------------------ livro da vila

        void BookTab()
        {
            EntityManager em = Em;
            MessageKind[] marked = { MessageKind.Villager, MessageKind.Trade, MessageKind.Goal, MessageKind.Decision };
            Add(KindFilters(_bookKind, marked, k => k == MessageKind.Villager ? "Gente" : k == MessageKind.Trade ? "Vilas" : MessageKinds.Name(k), k => _bookKind = k));
            var columns = Cozy.Row(0);
            columns.style.marginBottom = 0;
            columns.style.alignItems = Align.FlexStart;

            VisualElement story = Cozy.Quadro("O que aconteceu", Cozy.Familia.Diario);
            story.name = "livro-aconteceu";
            story.style.flexGrow = 1.6f;
            story.style.flexShrink = 1;
            story.style.flexBasis = 0;
            story.style.minWidth = 0;
            story.style.marginRight = 12;
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(Colony.Ensure(em));
            int shown = 0;
            ScrollView list = InnerScroll("livro-lista");
            list.style.maxHeight = TownHeight(46f + 60f);
            for (int i = log.Length - 1; i >= 0; i--)
            {
                ColonyMessage m = log[i];
                if (_bookKind.HasValue ? m.Kind != _bookKind.Value : System.Array.IndexOf(marked, m.Kind) < 0) continue;
                list.Add(MessageRow(m, hour: false, last: false));
                shown++;
            }
            if (shown == 0) list.Add(Cozy.Txt("Nada ainda.", 16f, Cozy.CremeSuave));
            story.Add(list);
            columns.Add(story);

            var right = Cozy.Column();
            right.style.flexGrow = 1;
            right.style.flexShrink = 1;
            right.style.flexBasis = 0;
            right.style.minWidth = 0;
            DynamicBuffer<RecordEntry> gone = VillageRecord.Of(em);
            VisualElement dead = Cozy.Quadro("Os que se foram", Cozy.Familia.Diario, gone.Length > 0 ? gone.Length.ToString() : null);
            dead.name = "livro-mortos";
            dead.style.marginBottom = 11;
            ScrollView names = InnerScroll("livro-nomes");
            names.style.maxHeight = 172;
            for (int i = gone.Length - 1; i >= 0; i--)
            {
                RecordEntry e = gone[i];
                string surname = Lives.SurnameName(e.Surname);
                VisualElement face = Portraits.Element(e.Face, e.Profession, 40f);
                face.style.opacity = 0.75f;
                string name = e.Name + (surname.Length > 0 ? " " + surname : "");
                string cause = e.Cause.Length > 0 ? $"Dia {e.Day} · {e.Cause}" : $"Dia {e.Day}";
                VisualElement row = Cozy.Entrada(face, name, cause, null);
                row.tooltip = cause;
                names.Add(row);
            }
            if (gone.Length == 0) names.Add(Cozy.Txt("Ninguém.", 16f, Cozy.CremeSuave));
            dead.Add(names);
            right.Add(dead);

            VisualElement village = Cozy.Quadro("A vila", Cozy.Familia.Diario);
            village.name = "livro-vila";
            int people = 0, posts = 0, cities = 0, goals = 0;
            CountPeople(out people, out _);
            foreach (Entity post in Outposts.All(em))
            {
                if (Cities.IsCity(em, post)) cities++;
                else if (em.GetComponentData<Outpost>(post).Phase == OutpostPhase.Founded) posts++;
            }
            Entity colony = Colony.Ensure(em);
            ColonyMilestones reached = em.HasComponent<ColonyMilestones>(colony) ? em.GetComponentData<ColonyMilestones>(colony) : default;
            for (int g = 0; g < Milestones.All.Length; g++) if (reached.Has(g)) goals++;
            void Number(string icon, string label, int n) => village.Add(Cozy.Entrada(Cozy.Icone(icon, 30f), label, null, Cozy.Txt(n.ToString(), 17f), espaco: 3f));
            Number("sol", "Dias", em.GetComponentData<WorldTime>(colony).Day);
            Number("people", "Moradores", people);
            Number("award", "Metas cumpridas", goals);
            Number("tower", "Postos", posts);
            Number("flag", "Cidades fundadas", cities);
            right.Add(village);
            columns.Add(right);
            Add(columns);
        }
    }
}
