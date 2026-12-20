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
    /// Derrota A (escolhida em 20/12): a janela do fim com o que a vila foi (dias, moradores, casas,
    /// ataques vencidos) e os saves dela para voltar; Carregar abre o escolhido, Menu volta ao menu.
    /// </summary>
    public partial class GameUI
    {
        string _defeatSave;

        void ShowDefeatCard()
        {
            EntityManager em = Em;
            _pause.Clear();
            _pause.style.display = DisplayStyle.Flex;

            var window = Cozy.Column();
            window.style.width = 720;
            window.style.maxWidth = Length.Percent(94);
            window.style.backgroundColor = Cozy.Madeira;
            Cozy.Border(window, Cozy.Moldura, 4f);
            var head = Cozy.Row(0);
            head.style.marginBottom = 0;
            head.style.minHeight = 48;
            head.style.alignItems = Align.Center;
            head.style.backgroundColor = Cozy.Hex(0x7A2A22);
            head.style.borderBottomWidth = 4;
            head.style.borderBottomColor = Cozy.Moldura;
            head.style.paddingLeft = 14;
            VisualElement flag = Cozy.Icon("icons/flag", Cozy.Creme, 24f);
            flag.style.marginRight = 8;
            head.Add(flag);
            head.Add(Cozy.Title("A vila caiu", 23f));
            window.Add(head);

            var body = Cozy.Column();
            body.style.paddingLeft = body.style.paddingRight = 16;
            body.style.paddingTop = 16;
            body.style.paddingBottom = 16;
            window.Add(body);

            // O que a vila foi.
            Entity colony = Colony.Ensure(em);
            TownScore score = TownScore.Compute(em);
            int won = 0;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<VillagerLife>()))
            using (var lives = q.ToComponentDataArray<VillagerLife>(Allocator.Temp))
                foreach (VillagerLife l in lives) won = math.max(won, l.RaidsWon);
            var numbers = Cozy.Row(0);
            numbers.style.justifyContent = Justify.Center;
            numbers.style.marginBottom = 16;
            void Number(string icon, int n, string word)
            {
                VisualElement box = Cozy.Inset();
                box.style.minWidth = 110;
                box.style.marginLeft = box.style.marginRight = 5;
                box.style.paddingTop = box.style.paddingBottom = 10;
                box.style.paddingLeft = box.style.paddingRight = 12;
                box.style.alignItems = Align.Center;
                box.Add(Cozy.Icon(icon, Cozy.Mel, 24f));
                box.Add(Cozy.Heading(n.ToString(), 22f, Cozy.Mel));
                box.Add(Cozy.Txt(word, 11f, Cozy.CremeSuave));
                numbers.Add(box);
            }
            int days = em.GetComponentData<WorldTime>(colony).Day;
            Number("icons/sol", days, days == 1 ? "dia" : "dias");
            Number("icons/people", score.People, score.People == 1 ? "morador" : "moradores");
            Number("icons/house", score.Houses, score.Houses == 1 ? "casa" : "casas");
            Number("icons/espadas", won, won == 1 ? "ataque vencido" : "ataques vencidos");
            body.Add(numbers);

            // Os saves desta vila, o mais novo primeiro.
            var saves = new List<SaveInfo>();
            foreach (SaveInfo s in SaveSlots.List(SaveSlots.Root))
                if (string.IsNullOrEmpty(GameBootstrap.CurrentName) || s.Village == GameBootstrap.CurrentName) saves.Add(s);
            saves.Sort((a, b) => b.Saved.CompareTo(a.Saved));
            if (_defeatSave == null || !saves.Exists(s => s.Folder == _defeatSave)) _defeatSave = saves.Count > 0 ? saves[0].Folder : null;
            VisualElement back = Cozy.Section("Voltar a", "icons/disquete");
            VisualElement list = Cozy.Inset();
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            Cozy.StyleScroll(scroll);
            scroll.style.maxHeight = 220;
            list.Add(scroll);
            SaveInfo? chosen = null;
            for (int i = 0; i < saves.Count; i++)
            {
                SaveInfo s = saves[i];
                bool on = s.Folder == _defeatSave;
                if (on) chosen = s;
                var row = Cozy.Row(0);
                row.style.marginBottom = 0;
                row.style.alignItems = Align.Center;
                row.style.paddingLeft = row.style.paddingRight = 10;
                row.style.paddingTop = row.style.paddingBottom = 8;
                if (i > 0) { row.style.borderTopWidth = 2; row.style.borderTopColor = Cozy.Divisor; }
                if (on) { row.style.backgroundColor = Cozy.Madeira; Cozy.Border(row, Cozy.Mel, 2f); }
                VisualElement icon = Cozy.Icon(s.Auto ? "icons/hourglass" : "icons/disquete", Cozy.Mel, 20f);
                icon.style.marginRight = 10;
                row.Add(icon);
                Label name = Cozy.Text(s.Auto ? "Salvo sozinho" : s.Name, 13f, on ? Cozy.Mel : Cozy.Creme, bold: true);
                name.style.flexGrow = 1;
                row.Add(name);
                row.Add(Cozy.Chip(s.Day > 0 ? $"dia {s.Day}" : "—"));
                row.pickingMode = PickingMode.Position;
                string folder = s.Folder;
                row.RegisterCallback<ClickEvent>(_ => { _defeatSave = folder; ShowDefeatCard(); });
                scroll.Add(row);
            }
            if (saves.Count == 0) scroll.Add(Cozy.Txt("nenhum save", 13f, Cozy.CremeSuave));
            back.Add(list);
            body.Add(back);

            var foot = Cozy.Row(0);
            foot.style.marginBottom = 0;
            foot.style.minHeight = 52;
            foot.style.alignItems = Align.Center;
            foot.style.paddingLeft = foot.style.paddingRight = 16;
            foot.style.borderTopWidth = 2;
            foot.style.borderTopColor = Cozy.Moldura;
            foot.style.backgroundColor = new Color(0.14f, 0.11f, 0.09f, 0.35f);
            foot.Add(Cozy.Btn("Menu", GameBootstrap.ReturnToMenu, Cozy.BtnKind.Secondary, "icons/porta_saida"));
            foot.Add(Cozy.Grow());
            if (chosen.HasValue)
            {
                string folder = chosen.Value.Folder;
                foot.Add(Cozy.Btn(chosen.Value.Day > 0 ? $"Carregar o do dia {chosen.Value.Day}" : "Carregar", () => GameBootstrap.LoadFromGame(folder), Cozy.BtnKind.Primary, "icons/disquete"));
            }
            window.Add(foot);
            _pause.Add(window);
        }
    }
}
