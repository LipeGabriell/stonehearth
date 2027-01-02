using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Quanto custa deixar cada janela aberta numa vila de sessenta pessoas: o tempo de refazê-la, quanto isso pesa no
    /// quadro seguinte (medir e pintar de novo) e quantas vezes ela foi refeita para mostrar exatamente a mesma coisa.
    /// </summary>
    [Category("Slow")]
    public class WindowCostTests : TelasBase
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator OpenWindows_WhatEachCosts()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return StartVillage();
            int3 banner = Object.FindAnyObjectByType<GameBootstrap>().Banner;
            GameSettings.VSync = false;
            GameSettings.FrameCap = 0;
            var reader = VoxelReader.Create(_em);
            int people = 0;
            Entity one = Entity.Null;
            for (int i = 0; people < 56 && i < 900; i++)
            {
                int2 spot = banner.xz + new int2(i % 30 - 15, i / 30 - 15);
                if (!Nav.TryStandNear(ref reader, spot, banner.y, 4, out int3 at)) continue;
                one = ColonySetup.SpawnVillager(_em, "Gente " + people, at, (Profession)(1 + people % 9), (uint)(30 + people));
                reader = VoxelReader.Create(_em);
                people++;
            }
            Colony.SetClock(_em, new ColonyClock { TimeScale = 1f });
            yield return Frames(120);

            var text = new StringBuilder();
            text.AppendLine($"[Janelas] {people} pessoas a mais; código {Optimization()}");
            yield return Baseline(text, "sem janela");
            // Uma mata inteira marcada para cortar: as marcas de tarefa no máximo.
            Entity colony = Colony.Ensure(_em);
            var orders = _em.GetBuffer<HarvestOrder>(colony);
            for (int i = 0; i < 200; i++) orders.Add(new HarvestOrder { Kind = HarvestKind.Bush, Voxel = banner + new int3(i % 20 * 2 - 20, 40, i / 20 * 3 - 12) });
            yield return Frames(30);
            yield return Baseline(text, $"com {GameUI.Instance.TaskMarksShown} marcas");
            GameUI.Instance.RenderTo(_ui);
            yield return Save("janelas-marcas.png");
            _em.GetBuffer<HarvestOrder>(colony).Clear();
            yield return Frames(10);
            yield return Baseline(text, "sem janela");
            foreach ((string kind, string tab) in new[]
            {
                ("moradores", "Lista"), ("moradores", "Trabalhos"), ("vila", ""), ("cidade", "Geral"), ("cidade", "Travando"), ("cidade", "Estoque"), ("cidade", "Metas"),
                ("cidade", "Diário"), ("cidade", "Vizinhos"), ("cidade", "Mapa"), ("postos", ""), ("fogueira", ""), ("ficha", ""),
            })
            {
                // HEARTH_JANELAS="Mapa;Lista" mede só estas (a aba, ou a janela que não tem abas).
                string only = System.Environment.GetEnvironmentVariable("HEARTH_JANELAS");
                if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(';'), tab.Length > 0 ? tab : kind) < 0) continue;
                if (kind == "ficha") GameUI.Instance.OpenSheet(one);
                else GameUI.Instance.OpenWindow(kind, tab);
                yield return Frames(20);
                yield return Watch(text, kind + " " + tab);
                Call("CloseWindow");
                yield return Frames(5);
            }
            File.WriteAllText(Path.Combine(Dir(), "janelas.txt"), text.ToString());
            foreach (string line in text.ToString().Split('\n')) if (line.Trim().Length > 0) Debug.Log(line.Trim());
        }

        static string Optimization()
        {
#if UNITY_EDITOR
            return UnityEditor.Compilation.CompilationPipeline.codeOptimization.ToString();
#else
            return "do jogo montado";
#endif
        }

        static string Dir()
        {
            string dir = System.Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            return dir;
        }

        double _quiet;

        IEnumerator Baseline(StringBuilder text, string what)
        {
            var frames = new List<double>();
            using var marks = ProfilerRecorder.StartNew(new ProfilerCategory("Scripts"), "GameUI.TaskMarks", 1);
            using var garbage = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            double spent = 0, junk = 0;
            for (int i = 0; i < 200; i++)
            {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000.0);
                spent += marks.LastValue / 1e6;
                junk += garbage.LastValue / 1024.0;
            }
            frames.Sort();
            _quiet = frames[100];
            text.AppendLine($"[Janelas] {what}: quadro {_quiet:0.0} ms (95% {frames[190]:0.0}); marcas {spent / 200:0.000} ms; lixo {junk / 200:0.0} KB");
        }

        IEnumerator Save(string name)
        {
            yield return null; // (sem tela, o fim do quadro nunca é avisado)
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _ui;
            var t = new Texture2D(_ui.width, _ui.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, _ui.width, _ui.height), 0, 0);
            t.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(Dir(), name), t.EncodeToPNG());
            Object.Destroy(t);
        }

        /// <summary>Como o jogo faz, uma vez a cada 1,2 s: ora trocada sempre e na hora (como era), ora montada fora da tela
        /// e trocada só se mudou. Em blocos alternados na mesma rodada, para o que mais pesar no computador pesar igual
        /// nos dois. Conta o quadro mais caro de cada vez (é ele que se sente) e a soma; vale a mediana.</summary>
        IEnumerator Watch(StringBuilder text, string name)
        {
            var body = Get<VisualElement>("_window");
            int swaps = 0, elements = 0, checks = 0;
            List<double>[] worst = { new List<double>(), new List<double>() }, total = { new List<double>(), new List<double>() };
            // Medido dentro do Unity: o tempo do quadro varia demais para mostrar isso.
            var inside = new List<ProfilerRecorder> { new ProfilerRecorder(new ProfilerCategory("Scripts"), "GameUI.Window", 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame) };
            foreach (string marker in new[] { "UIElements.UpdateStyle", "UIElements.UpdateLayout", "UIElements.UpdateRenderData" })
                inside.Add(new ProfilerRecorder(marker, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame));
            foreach (ProfilerRecorder r in inside) r.Start();
            double Inside()
            {
                double sum = 0;
                foreach (ProfilerRecorder r in inside) sum += r.LastValue / 1e6;
                return sum;
            }
            // O que a tela custa sem ninguém refazer a janela.
            Set("_windowAge", -100000); // quem refaz é o teste
            var still = new List<double>();
            for (int i = 0; i < 60; i++) { yield return null; still.Add(Inside()); }
            double rest = Middle(still);
            for (int block = 0; block < 4; block++)
            {
                int way = block % 2;
                for (int k = way == 0 ? 0 : -2; k < 5; k++) // as duas primeiras do jeito novo aprendem o que está na tela
                {
                    int before = GameUI.Instance.WindowSwaps;
                    Call(way == 0 ? "RenderWindow" : "RefreshWindow");
                    double most = 0, sum = 0;
                    for (int f = 0; f < 16; f++)
                    {
                        yield return null;
                        double spent = math.max(0, Inside() - rest);
                        most = math.max(most, spent);
                        sum += spent;
                    }
                    if (k >= 0)
                    {
                        worst[way].Add(most);
                        total[way].Add(sum);
                        if (way == 1) { swaps += GameUI.Instance.WindowSwaps - before; checks++; }
                    }
                    for (float t = 0f; t < 0.8f; t += Time.unscaledDeltaTime) yield return null;
                }
            }
            Look(body, out elements);
            foreach (ProfilerRecorder r in inside) r.Dispose();
            text.AppendLine($"[Janelas] {name,-22} {elements,5} elementos; quadro mais caro: era {Middle(worst[0]),5:0.0} ms, agora {Middle(worst[1]),5:0.0} ms; "
                            + $"soma: era {Middle(total[0]),5:0.0} ms, agora {Middle(total[1]),5:0.0} ms; trocada {swaps} de {checks}");
        }

        static double Middle(List<double> all)
        {
            all.Sort();
            return (all[(all.Count - 1) / 2] + all[all.Count / 2]) * 0.5;
        }

        static string Look(VisualElement root, out int count)
        {
            var text = new StringBuilder();
            int n = 0;
            void Walk(VisualElement e)
            {
                n++;
                text.Append(e.GetType().Name).Append(e.childCount);
                if (e is TextElement t) text.Append(t.text);
                text.Append(e.resolvedStyle.backgroundColor).Append(e.resolvedStyle.color).Append(e.resolvedStyle.width);
                for (int i = 0; i < e.hierarchy.childCount; i++) Walk(e.hierarchy[i]);
            }
            Walk(root);
            count = n;
            return text.ToString();
        }
    }
}
