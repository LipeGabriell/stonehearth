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
    /// Livro da vila A (escolhido em 20/12): o que aconteceu, dia a dia (as mortes do registro da
    /// vila e o que o diário guardou de gente, lutas e lugares), os que se foram e os números da vila.
    /// </summary>
    public partial class GameUI
    {
        static readonly string[] BookFilters = { "tudo", "gente", "lutas", "lugares" };
        int _bookFilter;

        public void OpenVillageBook() => OpenWindow("livro");

        struct BookLine
        {
            public int Day;
            public string Title, Detail, Icon;
            public int Kind; // 1 gente, 2 lutas, 3 lugares
        }

        void VillageBookWindow()
        {
            EntityManager em = Em;
            Entity colony = Colony.Ensure(em);
            _windowTitle.text = "Livro de " + Settlements.Name(em, colony);
            Dictionary<int, Entity> byId = Lives.ById(em);
            DynamicBuffer<RecordEntry> record = VillageRecord.Of(em);

            var lines = new List<BookLine>();
            foreach (RecordEntry r in record)
            {
                string name = r.Name.ToString();
                string surname = Lives.SurnameName(r.Surname);
                if (surname.Length > 0) name += " " + surname;
                string cause = r.Cause.ToString();
                var children = new List<string>();
                foreach (var pair in byId)
                {
                    VillagerLife life = Lives.Life(em, pair.Value);
                    if (life.ParentA == r.Id || life.ParentB == r.Id) children.Add(em.GetComponentData<Villager>(pair.Value).Name.ToString());
                }
                lines.Add(new BookLine
                {
                    Day = r.Day, Kind = 1, Icon = "icons/heart",
                    Title = "Morreu " + name + (cause.Length > 0 ? ", " + cause : ""),
                    Detail = children.Count > 0 ? "família de " + string.Join(", ", children) : Professions.Name(r.Profession),
                });
            }
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(colony);
            for (int i = 0; i < log.Length; i++)
            {
                ColonyMessage m = log[i];
                string text = m.Text.ToString();
                int kind = m.Kind == MessageKind.Villager ? 1 : m.Kind == MessageKind.Danger ? 2
                    : m.Kind == MessageKind.Goal || text.Contains("posto") || text.Contains("Posto") ? 3 : 0;
                if (kind == 0 || text.StartsWith("Morreu")) continue;
                lines.Add(new BookLine
                {
                    Day = new WorldTime { Seconds = m.Time }.Day, Kind = kind, Title = text,
                    Icon = kind == 1 ? "icons/person" : kind == 2 ? "icons/espadas" : "icons/flag",
                });
            }
            lines.Sort((a, b) => b.Day.CompareTo(a.Day));

            var columns = Cozy.Row(20);
            columns.style.alignItems = Align.FlexStart;
            var left = Cozy.Column();
            left.style.flexGrow = 1.5f;
            left.style.flexBasis = 0;
            var filters = Cozy.Row(6);
            filters.style.marginBottom = 10;
            for (int f = 0; f < BookFilters.Length; f++)
            {
                int filter = f;
                filters.Add(Cozy.Btn(BookFilters[f], () => { _bookFilter = filter; RenderWindow(); }, _bookFilter == f ? Cozy.BtnKind.Primary : Cozy.BtnKind.Secondary, small: true));
            }
            left.Add(filters);
            VisualElement pages = Cozy.Inset();
            int shown = 0;
            foreach (BookLine l in lines)
            {
                if (_bookFilter != 0 && l.Kind != _bookFilter) continue;
                if (shown >= 60) break;
                VisualElement row = Cozy.ListRow(shown++ == 0, 48f);
                row.style.paddingLeft = row.style.paddingRight = 10;
                VisualElement day = Cozy.Chip($"dia {l.Day}", Cozy.ChipKind.Info);
                day.style.width = 70;
                day.style.marginRight = 10;
                row.Add(day);
                VisualElement icon = Cozy.Icon(l.Icon, Cozy.Creme, 18f);
                icon.style.marginRight = 10;
                row.Add(icon);
                var text = Cozy.Column();
                text.style.flexShrink = 1;
                text.Add(Cozy.Txt(l.Title, 13f, Cozy.Creme, wrap: true));
                if (!string.IsNullOrEmpty(l.Detail)) text.Add(Cozy.Txt(l.Detail, 11f, Cozy.CremeSuave));
                row.Add(text);
                pages.Add(row);
            }
            if (shown == 0)
            {
                VisualElement empty = Cozy.ListRow(true);
                empty.Add(Cozy.Txt("Nada escrito ainda.", 13f, Cozy.CremeSuave));
                pages.Add(empty);
            }
            left.Add(pages);
            columns.Add(left);

            var right = Cozy.Column();
            right.style.flexGrow = 1;
            right.style.flexBasis = 0;
            VisualElement gone = Cozy.Section("Os que se foram", "icons/heart", extra: record.Length.ToString());
            var faces = Cozy.Row(10);
            faces.style.flexWrap = Wrap.Wrap;
            foreach (RecordEntry r in record)
            {
                var col = Cozy.Column();
                col.style.alignItems = Align.Center;
                col.style.marginBottom = 6;
                var face = new VisualElement();
                face.style.width = face.style.height = 40;
                face.style.alignItems = Align.Center;
                face.style.justifyContent = Justify.Center;
                face.style.backgroundColor = Cozy.Madeira;
                face.style.opacity = 0.7f;
                Cozy.Border(face, Cozy.Moldura, 2f);
                face.Add(Cozy.ProfessionIcon(r.Profession, 26f));
                col.Add(face);
                col.Add(Cozy.Txt(r.Name.ToString(), 11f, Cozy.CremeSuave));
                col.Add(Cozy.Txt($"dia {r.Day}", 11f, Cozy.CremeSuave));
                faces.Add(col);
            }
            gone.Add(faces);
            right.Add(gone);

            int born = 0, raids = 0;
            foreach (RecordEntry r in record) if (r.ParentA != 0 || r.ParentB != 0) born++;
            foreach (var pair in byId)
            {
                VillagerLife life = Lives.Life(em, pair.Value);
                if (life.ParentA != 0 || life.ParentB != 0) born++;
                raids = Mathf.Max(raids, life.RaidsWon);
            }
            int posts = 0;
            foreach (Entity post in Outposts.All(em))
                if (em.GetComponentData<Outpost>(post).Phase == OutpostPhase.Founded) posts++;
            VisualElement village = Cozy.Section("A vila", "icons/flag");
            village.style.marginTop = 16;
            void Number(string icon, string label, int value)
            {
                var line = Cozy.Row(8);
                line.style.height = 28;
                line.Add(Cozy.Icon(icon, Cozy.CremeSuave, 16f));
                line.Add(Cozy.Txt(label, 13f, Cozy.CremeSuave));
                line.Add(Cozy.Grow());
                line.Add(Cozy.Txt(value.ToString(), 15f, Cozy.Creme));
                village.Add(line);
            }
            Number("icons/hourglass", "Dias", em.GetComponentData<WorldTime>(colony).Day);
            Number("icons/person", "Nascidos", born);
            Number("icons/espadas", "Ataques vencidos", raids);
            Number("icons/flag", "Postos", posts);
            right.Add(village);
            columns.Add(right);
            Add(columns);
        }
    }
}
