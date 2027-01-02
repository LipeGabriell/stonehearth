using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>A janela aberta só é trocada quando mudou (GameUI.Refeita.cs, WindowLook.cs).</summary>
    public class WindowKeepTests : TelasBase
    {
        // ------------------------------------------------------------------ a impressão

        static VisualElement Sample(string text = "Pão", float width = 40f, Color? colour = null, float drawn = 3f, string tip = "dica", bool on = true)
        {
            Color ink = colour ?? Color.red;
            var box = new VisualElement();
            box.style.width = width;
            var label = new Label(text) { tooltip = tip };
            label.style.color = ink;
            box.Add(label);
            box.Add(Cozy.Simbolo(Cozy.Sinal.Certo, new Color(drawn * 0.1f, 0f, 0f), 16f)); // pintado pelo próprio código, sem nada no estilo
            var button = new Button(() => { }) { text = "ok" };
            button.SetEnabled(on);
            box.Add(button);
            return box;
        }

        [Test]
        public void TheSameTree_HasTheSameLook_AndAnyDifferenceShows()
        {
            ulong look = WindowLook.Of(Sample());
            Assert.AreEqual(look, WindowLook.Of(Sample()), "montada duas vezes");
            Assert.AreNotEqual(look, WindowLook.Of(Sample(text: "Pao")), "texto");
            Assert.AreNotEqual(look, WindowLook.Of(Sample(width: 41f)), "largura");
            Assert.AreNotEqual(look, WindowLook.Of(Sample(colour: new Color(1f, 0.01f, 0f))), "cor");
            Assert.AreNotEqual(look, WindowLook.Of(Sample(drawn: 4f)), "cor usada numa pintura");
            Assert.AreNotEqual(look, WindowLook.Of(Sample(tip: "outra")), "dica");
            Assert.AreNotEqual(look, WindowLook.Of(Sample(on: false)), "apagado");
            VisualElement more = Sample();
            more.Add(new VisualElement());
            Assert.AreNotEqual(look, WindowLook.Of(more), "um elemento a mais");
        }

        [Test]
        public void APaintingThatCannotBeRead_IsNeverTheSame()
        {
            VisualElement One()
            {
                System.Func<float> live = () => Time.time;
                var e = new VisualElement();
                e.generateVisualContent += ctx => ctx.painter2D.lineWidth = live();
                return e;
            }
            Assert.AreNotEqual(WindowLook.Of(One()), WindowLook.Of(One()));
        }

        /// <summary>Um estilo que a interface escreve e a impressão não lê deixaria a janela parada no valor antigo.</summary>
        [Test]
        public void EveryStyleTheInterfaceWrites_IsInTheLook()
        {
            string dir = Path.Combine(Application.dataPath, "Game/Client");
            string look = File.ReadAllText(Path.Combine(dir, "WindowLook.cs"));
            var known = new HashSet<string>();
            foreach (System.Reflection.PropertyInfo p in typeof(IStyle).GetProperties()) known.Add(p.Name);
            var missing = new SortedSet<string>();
            int seen = 0;
            foreach (string file in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\.style\.([a-zA-Z]+)\s*(=[^=]|\?\?=)"))
                {
                    string name = m.Groups[1].Value;
                    if (!known.Contains(name)) continue;
                    seen++;
                    if (!Regex.IsMatch(look, @"\bs\." + name + @"\b")) missing.Add(name);
                }
            Assert.Greater(seen, 1000, "os fontes foram lidos");
            Assert.IsEmpty(missing, "estilos que faltam em WindowLook.Style");
        }

        // ------------------------------------------------------------------ na vila

        static readonly (string Kind, string Tab)[] Windows =
        {
            ("moradores", "Lista"), ("moradores", "Trabalhos"), ("vila", ""), ("cidade", "Geral"), ("cidade", "Travando"), ("cidade", "Estoque"),
            ("cidade", "Metas"), ("cidade", "Diário"), ("cidade", "Vizinhos"), ("postos", ""), ("fogueira", ""), ("oficina", "Receitas"), ("ficha", ""),
        };

        /// <summary>A conferência inteira de uma vez (o jogo a espalha por alguns quadros).</summary>
        static void Refresh()
        {
            Call("RefreshWindow");
            Call("FinishDraft");
        }

        Entity Someone()
        {
            using var q = _em.CreateEntityQuery(typeof(Hearth.Village.Villager));
            using var all = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all) if (!_em.GetComponentData<Hearth.Village.Villager>(e).IsTrader) return e;
            return Entity.Null;
        }

        void Open(string kind, string tab)
        {
            if (kind == "ficha") GameUI.Instance.OpenSheet(Someone());
            else GameUI.Instance.OpenWindow(kind, tab);
        }

        /// <summary>O que se vê: o resultado final de cada elemento, no lugar dele.</summary>
        static string Seen(VisualElement root)
        {
            var text = new StringBuilder();
            void Walk(VisualElement e)
            {
                IResolvedStyle s = e.resolvedStyle;
                text.Append(e.GetType().Name).Append(' ').Append(e.name).Append(' ').Append(e is TextElement t ? t.text : "").Append(' ').Append(e.tooltip)
                    .Append(e.enabledInHierarchy).Append(e.worldBound).Append(s.backgroundColor).Append(s.color).Append(s.opacity).Append(s.display)
                    .Append(s.borderTopColor).Append(s.borderTopWidth).Append(s.backgroundImage.texture != null ? s.backgroundImage.texture.GetHashCode() : 0).Append('\n');
                for (int i = 0; i < e.hierarchy.childCount; i++) Walk(e.hierarchy[i]);
            }
            Walk(root);
            return text.ToString();
        }

        /// <summary>Em cada janela: com o jogo andando, o que ficou na tela é o que uma montagem nova mostraria.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator WhatStaysOnTheScreen_IsWhatANewOneWouldShow()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return StartVillage();
            var wrong = new List<string>();
            int kept = 0;
            foreach ((string kind, string tab) in Windows)
            {
                Open(kind, tab);
                Set("_windowAge", -100000); // quem refaz é o teste
                Call("SetSpeed", 1f);
                yield return Frames(20);
                for (int k = 0; k < 4; k++)
                {
                    Refresh();
                    yield return Frames(15);
                }
                Call("SetSpeed", 0f);
                yield return Frames(3);
                int before = GameUI.Instance.WindowKeeps;
                for (int k = 0; k < 3; k++) // o escrito muda, o escrito se repete, e aí fica
                {
                    Refresh();
                    yield return Frames(4);
                }
                VisualElement window = Get<VisualElement>("_window");
                string now = Seen(window);
                bool same = GameUI.Instance.WindowKeeps > before;
                if (same) kept++;
                Call("RenderWindow");
                yield return Frames(4);
                string anew = Seen(window);
                if (now != anew) wrong.Add($"{kind} {tab}: {FirstDifference(now, anew)}");
                Debug.Log($"[Janelas] {kind} {tab}: {(same ? "ficou" : "foi trocada")} com o jogo parado");
                Call("CloseWindow");
                yield return Frames(3);
            }
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
            Assert.GreaterOrEqual(kept, Windows.Length - 1, "com o jogo parado, a janela não se troca à toa");
        }

        static string FirstDifference(string a, string b)
        {
            string[] x = a.Split('\n'), y = b.Split('\n');
            for (int i = 0; i < math.min(x.Length, y.Length); i++) if (x[i] != y[i]) return $"na tela '{x[i]}', nova '{y[i]}'";
            return $"{x.Length} e {y.Length} elementos";
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator AChangeShows_AClickAndThePointerMakeItAnew()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return StartVillage();
            GameUI ui = GameUI.Instance;
            Entity who = Someone();
            Open("moradores", "Lista");
            Set("_windowAge", -100000);
            yield return Frames(6);
            Refresh();
            yield return Frames(3);
            VisualElement body = Get<VisualElement>("_windowBody"), first = body[0];
            Refresh();
            Assert.AreSame(first, body[0], "sem mudança, os mesmos elementos ficam");

            // Uma mudança no mundo aparece na próxima conferência.
            var person = _em.GetComponentData<Hearth.Village.Villager>(who);
            person.Name = "Zulmira";
            _em.SetComponentData(who, person);
            int swaps = ui.WindowSwaps;
            Refresh();
            Assert.AreEqual(swaps + 1, ui.WindowSwaps, "mudou: trocada");
            Assert.AreNotSame(first, body[0]);
            bool found = false;
            body.Query<TextElement>().ForEach(t => found |= t.text != null && t.text.Contains("Zulmira"));
            Assert.IsTrue(found, "o nome novo está na lista");
            yield return Frames(4);

            // Um clique dentro dela: a próxima conferência troca, mesmo sem mudança.
            VisualElement window = Get<VisualElement>("_window");
            Pointer(body, EventType.MouseDown, body.worldBound.center);
            Pointer(body, EventType.MouseUp, body.worldBound.center);
            swaps = ui.WindowSwaps;
            Refresh();
            Assert.AreEqual(swaps + 1, ui.WindowSwaps, "depois de um clique, trocada");
            yield return Frames(4);

            // No jogo, a mesma conferência anda sozinha, um pouco por quadro, e um clique no meio a descarta.
            int checks = ui.WindowSwaps + ui.WindowKeeps;
            Call("RefreshWindow");
            Assert.AreEqual(checks, ui.WindowSwaps + ui.WindowKeeps, "montada, ainda não comparada");
            for (int i = 0; i < 200 && ui.WindowSwaps + ui.WindowKeeps == checks; i++) yield return null;
            Assert.AreEqual(checks + 1, ui.WindowSwaps + ui.WindowKeeps, "comparada nos quadros seguintes");
            Call("RefreshWindow");
            Pointer(body, EventType.MouseDown, body.worldBound.center);
            Pointer(body, EventType.MouseUp, body.worldBound.center);
            yield return Frames(3);
            Assert.AreEqual(checks + 1, ui.WindowSwaps + ui.WindowKeeps, "a montagem de antes do clique não entra");
            Refresh();
            Assert.AreEqual(checks + 2, ui.WindowSwaps + ui.WindowKeeps);
            Refresh();

            // O mouse entra: o que ficou de antes é trocado, e parado em cima ela não passa de poucas conferências.
            Refresh();
            swaps = ui.WindowSwaps;
            using (var enter = PointerEnterEvent.GetPooled()) { enter.target = window; window.SendEvent(enter); }
            yield return Frames(4);
            Assert.Greater(ui.WindowSwaps, swaps, "o mouse entrou: botões novos");
            swaps = ui.WindowSwaps;
            for (int i = 0; i < 6 && ui.WindowSwaps == swaps; i++) Refresh();
            Assert.Greater(ui.WindowSwaps, swaps, "com o mouse em cima, não envelhece");

            // A rolagem fica onde estava, quer a janela fique, quer seja trocada.
            window.style.maxHeight = 320f;
            yield return Frames(4);
            var scroll = Get<ScrollView>("_windowBody");
            scroll.scrollOffset = new Vector2(0f, 60f);
            yield return Frames(4);
            Assert.AreEqual(60f, scroll.scrollOffset.y, 1f, "há o que rolar");
            swaps = ui.WindowSwaps;
            Set("_pointerInWindow", false);
            Refresh();
            yield return Frames(4);
            Assert.AreEqual(60f, scroll.scrollOffset.y, 1f, "a janela ficou");
            Assert.AreEqual(swaps, ui.WindowSwaps);
            Set("_windowLook", 0UL);
            Refresh();
            yield return Frames(4);
            Assert.AreEqual(60f, scroll.scrollOffset.y, 1f, "a janela foi trocada");
            Assert.AreEqual(swaps + 1, ui.WindowSwaps);

            // Montada fora da tela e posta nela, os botões funcionam.
            Open("cidade", "Geral");
            Set("_windowAge", -100000);
            yield return Frames(4);
            Set("_windowLook", 0UL);
            swaps = ui.WindowSwaps;
            Refresh();
            Assert.AreEqual(swaps + 1, ui.WindowSwaps);
            yield return Frames(4);
            yield return Press("cidade-aba-Metas");
            Assert.AreEqual("Metas", Get<string>("_windowTab"));
            Assert.IsTrue(ui.WindowOpen);
        }
    }
}
