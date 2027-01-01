using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// O corredor de cenas roteirizadas da bancada (Tools/cenas/LEIA-ME.md): lê um ou mais
    /// arquivos .cena (HEARTH_SCENE, caminhos separados por ';'), abre o jogo como os testes de
    /// captura (Game, AutoStartSeed), roda as linhas (comandos da bancada, esperas, capturas,
    /// despejos) e grava tudo em HEARTH_CAPTURE_DIR/&lt;cena&gt;/: os PNG, os despejos, roteiro.log
    /// (cada linha e o que deu) e erros.txt (erros e exceções do log durante a cena).
    /// Explícito: rodado por <c>testar.ps1 -Grupo cena</c>.
    /// </summary>
    [Explicit("Cenas roteirizadas da bancada, para olhar.")]
    public class SceneScriptRunner
    {
        RenderTexture _scene, _ui;
        readonly List<string> _errors = new List<string>();
        /// <summary>A velocidade que o roteiro quer (a última que ele pôs; 1 no começo).</summary>
        float _speed = 1f;
        /// <summary>"pausa-de-perigo sim": deixa o cartão de perigo pausar o jogo, como para o jogador.</summary>
        bool _dangerPauses;
        Action<string> _note;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return Close();
            DebugBench.Enabled = false;
            DebugBench.HoldCameraHeight = false;
            DebugBench.OutputDir = null;
        }

        IEnumerator Close()
        {
            GameBootstrap.AutoStartSeed = null;
            GameBootstrap.AutoStartSize = null;
            GameBootstrap.AutoStartStyle = TerrainStyles.Natural;
            Sight.SeeAll = false;
            Time.captureFramerate = 0;
            Time.timeScale = 1f;
            if (_scene != null) { _scene.Release(); _scene = null; }
            if (_ui != null) { _ui.Release(); _ui = null; }
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        [UnityTest, Timeout(14400000)]
        public IEnumerator RunScenes()
        {
            string list = Environment.GetEnvironmentVariable("HEARTH_SCENE");
            Assert.IsFalse(string.IsNullOrEmpty(list), "HEARTH_SCENE com o caminho do roteiro (.cena)");
            string outRoot = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(outRoot)) outRoot = Application.temporaryCachePath;
            var summary = new StringBuilder();
            // Um erro do jogo no log não para as cenas: vai para o erros.txt de cada uma.
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += OnLog;
            try
            {
                foreach (string raw in list.Split(';'))
                {
                    string path = raw.Trim();
                    if (path.Length == 0) continue;
                    string name = Path.GetFileNameWithoutExtension(path);
                    var result = new SceneResult();
                    yield return RunOne(path, Path.Combine(outRoot, name), result);
                    summary.AppendLine($"{name}: {result.Lines} linhas, {result.Failed} recusadas, {result.Captures} capturas, {result.Errors} erros no log{(result.Aborted != null ? " — PAROU: " + result.Aborted : "")}");
                    yield return Close();
                }
            }
            finally { Application.logMessageReceived -= OnLog; }
            File.WriteAllText(Path.Combine(outRoot, "cenas-resumo.txt"), summary.ToString(), new UTF8Encoding(false));
            Debug.Log("[Cena] resumo\n" + summary);
        }

        void OnLog(string condition, string stack, LogType type)
        {
            if (type is LogType.Error or LogType.Exception or LogType.Assert)
                _errors.Add($"[{type}] {condition}\n{(stack ?? "").Trim()}");
        }

        class SceneResult
        {
            public int Lines, Failed, Captures, Errors;
            public string Aborted;
        }

        IEnumerator RunOne(string path, string outDir, SceneResult result)
        {
            Directory.CreateDirectory(outDir);
            var log = new StringBuilder();
            _errors.Clear();
            DebugBench.Enabled = true;
            DebugBench.OutputDir = outDir;
            _speed = 1f;
            _dangerPauses = false;
            DebugBench.LastSpot = null;
            DebugBench.HoldCameraHeight = true;
            string[] lines = File.ReadAllLines(path);
            bool started = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            void Note(string s) { log.AppendLine($"[{clock.Elapsed.TotalSeconds,6:0.0}s] {s}"); Debug.Log("[Cena] " + s); }
            _note = Note;
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                result.Lines++;
                string[] words = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                string head = DebugBench.Normalize(words[0]);
                if (head == "mundo")
                {
                    if (started) { Note($"{line} → ignorado (o mundo já foi aberto)"); continue; }
                    yield return OpenWorld(words, Note, result);
                    if (result.Aborted != null) break;
                    started = true;
                    continue;
                }
                if (!started)
                {
                    yield return OpenWorld(new[] { "mundo" }, Note, result);
                    if (result.Aborted != null) break;
                    started = true;
                }
                EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
                switch (head)
                {
                    case "esperar":
                        yield return Wait(em, words, Note);
                        continue;
                    case "capturar":
                        {
                            string file = words.Length > 1 ? words[1] : $"captura-{result.Captures + 1}.png";
                            if (!file.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) file += ".png";
                            bool ui = !Array.Exists(words, w => DebugBench.Normalize(w) == "ui=nao");
                            yield return Capture(Path.Combine(outDir, file), ui);
                            result.Captures++;
                            Note($"{line} → {file}");
                            continue;
                        }
                    case "filmar":
                        {
                            // filmar <nome> [segundos=20] [quadros=30] [ate=condição]: um JPG por quadro, no relógio do jogo (o vídeo sai liso, por mais que o quadro demore), só com os balões por cima.
                            string film = words.Length > 1 ? words[1] : "filme";
                            float seconds = 20f;
                            int fps = 30;
                            string stop = null;
                            foreach (string w in words)
                            {
                                string x = DebugBench.Normalize(w);
                                if (x.StartsWith("segundos=")) seconds = float.Parse(x.Substring(9), CultureInfo.InvariantCulture);
                                if (x.StartsWith("quadros=")) fps = int.Parse(x.Substring(8), CultureInfo.InvariantCulture);
                                if (x.StartsWith("ate=")) stop = x.Substring(4);
                            }
                            yield return Film(em, Path.Combine(outDir, film), seconds, fps, stop, Note);
                            result.Captures++;
                            continue;
                        }
                    case "medir":
                        yield return Measure(words, Path.Combine(outDir, "medidas.txt"), Note);
                        continue;
                    case "pausa-de-perigo":
                        _dangerPauses = words.Length > 1 && DebugBench.Normalize(words[1]) == "sim";
                        Note($"{line} → ok");
                        continue;
                    case "janela":
                        {
                            // Abre uma janela do jogo (como a barra): moradores, cidade, defesa, vizinhos, diario...; "fechar" fecha.
                            // janela <id> [aba=Nome]: o mesmo que o estandarte da barra (cidade, moradores, construir,
                            // colocar, colher, zonas, oficios, defesa, vizinhos, diario); "fechar" fecha.
                            string id = words.Length > 1 ? DebugBench.Normalize(words[1]) : "fechar";
                            if (id == "fechar") GameUI.Instance.CloseWindow();
                            else GameUI.Instance.SendMessage("OnCommand", id);
                            yield return null;
                            string tab = Array.Find(words, w => w.StartsWith("aba=", StringComparison.OrdinalIgnoreCase));
                            if (tab != null) { GameUI.Instance.SelectTab(tab.Substring(4).Replace('_', ' ')); yield return null; }
                            Note($"{line} → ok");
                            continue;
                        }
                    case "console":
                        // console [linha]: abre o console do F10 (e roda a linha nele), para a captura.
                        GameUI.Instance.SendMessage("ToggleBench");
                        if (words.Length > 1) GameUI.Instance.SendMessage("RunBench", line.Substring(words[0].Length).Trim());
                        yield return null;
                        Note($"{line} → ok");
                        continue;
                    case "painel-f9":
                        {
                            // painel-f9 <botão>: abre o painel F9 e aperta o botão com esse texto, como o jogador.
                            string wanted = line.Substring(words[0].Length).Trim();
                            GameUI.Instance.SendMessage("ToggleDev");
                            yield return null;
                            Button button = null;
                            GameUI.Instance.GetComponent<UIDocument>().rootVisualElement.Query<Button>().ForEach(b => { if (b.text == wanted) button = b; });
                            if (button != null)
                                using (var press = NavigationSubmitEvent.GetPooled()) { press.target = button; button.SendEvent(press); }
                            else result.Failed++;
                            yield return null;
                            GameUI.Instance.SendMessage("ToggleDev");
                            Note($"{line} → {(button != null ? "apertado" : "RECUSADO: não há esse botão")}; mundo de testes: {DebugBench.Marked(em)}");
                            continue;
                        }
                    case "clicar":
                        {
                            // clicar <nome>: aperta o primeiro botão da tela cujo nome começa assim (os alertas: alerta-botao-...).
                            string wanted = line.Substring(words[0].Length).Trim();
                            Button button = null;
                            GameUI.Instance.GetComponent<UIDocument>().rootVisualElement.Query<Button>().ForEach(b => { if (button == null && b.name != null && b.name.StartsWith(wanted)) button = b; });
                            if (button != null)
                                using (var press = NavigationSubmitEvent.GetPooled()) { press.target = button; button.SendEvent(press); }
                            else result.Failed++;
                            yield return null;
                            Note($"{line} → {(button != null ? $"apertado: {button.text}" : "RECUSADO: não há esse botão")}");
                            continue;
                        }
                    case "tela-mundos":
                        // A tela de mundos com um mundo limpo e um de testes de mentira, para ver a etiqueta.
                        GameUI.Instance.ShowWorlds(new List<GameUI.WorldSlot>
                        {
                            new GameUI.WorldSlot { Save = new SaveInfo { Name = "Vila limpa", Village = "Vila limpa", Day = 3, People = 6, Saved = DateTime.UtcNow } },
                            new GameUI.WorldSlot { Save = new SaveInfo { Name = "Vila testada", Village = "Vila testada", Day = 9, People = 12, Saved = DateTime.UtcNow, Test = true } },
                            default, default,
                        }, _ => { }, _ => { }, _ => { }, () => { });
                        yield return null;
                        Note($"{line} → ok");
                        continue;
                    case "ficha":
                        {
                            // A ficha de um aldeão: ficha [quem=N|Nome|perto].
                            var call = new BenchCall(em, new List<string>(words).GetRange(1, words.Length - 1), DebugBench.CameraFocusHook?.Invoke());
                            string text;
                            try
                            {
                                Entity v = call.Who("1")[0];
                                GameUI.Instance.OpenSheet(v);
                                ColonyRenderSystem.Selected = v;
                                text = em.GetComponentData<Villager>(v).Name.ToString();
                            }
                            catch (BenchError e) { text = "RECUSADO: " + e.Message; result.Failed++; }
                            yield return null;
                            Note($"{line} → {text}");
                            continue;
                        }
                }
                float3? here = DebugBench.CameraFocusHook?.Invoke();
                BenchResult r = DebugBench.Run(em, line, here);
                if (!r.Ok) result.Failed++;
                Note($"{line} → {(r.Ok ? "" : "RECUSADO: ")}{r.Text}");
                if (r.Error != null) Note("  exceção: " + r.Error);
                if (r.Ok && (head == "velocidade" || head == "pausar")) _speed = em.GetComponentData<ColonyClock>(Colony.Ensure(em)).TimeScale;
                yield return null;
            }
            result.Errors = _errors.Count;
            File.WriteAllText(Path.Combine(outDir, "roteiro.log"), log.ToString(), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(outDir, "erros.txt"), _errors.Count == 0 ? "(nenhum erro no log)\n" : string.Join("\n\n", _errors), new UTF8Encoding(false));
        }

        static readonly Dictionary<string, WorldSize> Sizes = new Dictionary<string, WorldSize>
        {
            { "pequeno", WorldSize.Small }, { "medio", WorldSize.Medium }, { "grande", WorldSize.Large },
        };

        IEnumerator OpenWorld(string[] words, Action<string> note, SceneResult result)
        {
            long seed = 12345;
            WorldSize size = WorldSize.Medium;
            byte style = TerrainStyles.Natural;
            foreach (string w in words)
            {
                int eq = w.IndexOf('=');
                if (eq < 0) continue;
                string key = DebugBench.Normalize(w.Substring(0, eq)), value = DebugBench.Normalize(w.Substring(eq + 1));
                if (key == "semente") seed = long.Parse(value, CultureInfo.InvariantCulture);
                else if (key == "tamanho" && Sizes.TryGetValue(value, out WorldSize s)) size = s;
                else if (key == "relevo") style = value switch { "patamares" => TerrainStyles.Terraces, "platos" or "planaltos" or "terras-altas" => TerrainStyles.Highlands, _ => TerrainStyles.Natural };
            }
            GameBootstrap.AutoStartSeed = seed;
            GameBootstrap.AutoStartSize = size;
            GameBootstrap.AutoStartStyle = style;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 20000 && !GameBootstrap.Playing; i++) yield return null;
            if (!GameBootstrap.Playing) { result.Aborted = "o jogo não começou"; note("mundo → o jogo não começou"); yield break; }
            Camera cam = Camera.main;
            // Em HDR, como a tela do jogo: num alvo de 8 bits os claros do fogo saíam cortados antes da curva do fim do quadro.
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            for (int i = 0; i < 30; i++) yield return null;
            note($"mundo semente={seed} tamanho={size} relevo={TerrainStyles.Name(style)} → aberto em {clock.Elapsed.TotalSeconds:0} s");
        }

        /// <summary>esperar 5s (tempo real) · esperar 120q (quadros) · esperar horas=2 (do jogo) ·
        /// esperar ate=combate [max=60s] · esperar carregar (até os pedaços pedidos chegarem).</summary>
        IEnumerator Wait(EntityManager em, string[] words, Action<string> note)
        {
            string arg = words.Length > 1 ? DebugBench.Normalize(words[1]) : "1s";
            float max = 120f;
            string until = null;
            double hours = -1;
            foreach (string w in words)
            {
                string n = DebugBench.Normalize(w);
                if (n.StartsWith("max=")) max = float.Parse(n.Substring(4).TrimEnd('s'), CultureInfo.InvariantCulture);
                if (n.StartsWith("ate=")) until = n.Substring(4);
                if (n.StartsWith("horas=")) hours = double.Parse(n.Substring(6), CultureInfo.InvariantCulture);
            }
            float start = Time.realtimeSinceStartup;
            if (until != null)
            {
                bool met = false;
                while (Time.realtimeSinceStartup - start < max)
                {
                    bool now;
                    try { now = DebugBench.Condition(em, until); }
                    catch (BenchError e) { note($"esperar ate={until} → {e.Message}"); yield break; }
                    if (now) { met = true; break; }
                    Frame(em);
                    yield return null;
                }
                note($"esperar ate={until} → {(met ? "sim" : "NÃO aconteceu")} em {Time.realtimeSinceStartup - start:0.0} s");
                yield break;
            }
            if (hours > 0)
            {
                double from = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                double to = from + hours * WorldTime.DayLength / 24.0;
                while (em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds < to && Time.realtimeSinceStartup - start < max) { Frame(em); yield return null; }
                note($"esperar horas={hours} → {Time.realtimeSinceStartup - start:0.0} s reais");
                yield break;
            }
            if (arg == "carregar")
            {
                for (int i = 0; i < 3000; i++)
                {
                    yield return null;
                    using var q = em.CreateEntityQuery(typeof(VoxelWorldState));
                    if (i > 30 && em.GetBuffer<SubchunkLoadRequest>(q.GetSingletonEntity()).Length == 0) break;
                }
                for (int i = 0; i < 60; i++) yield return null;
                note($"esperar carregar → {Time.realtimeSinceStartup - start:0.0} s");
                yield break;
            }
            if (arg.EndsWith("q"))
            {
                int frames = int.Parse(arg.TrimEnd('q'), CultureInfo.InvariantCulture);
                for (int i = 0; i < frames; i++) { Frame(em); yield return null; }
                note($"esperar {frames} quadros");
                yield break;
            }
            float seconds = float.Parse(arg.TrimEnd('s'), CultureInfo.InvariantCulture);
            while (Time.realtimeSinceStartup - start < seconds) { Frame(em); yield return null; }
            note($"esperar {seconds:0.#}s");
        }

        /// <summary>
        /// medir nome [quadros=240] [grande=5120x2880]: o custo do quadro na câmera de agora, em ms. O processador: o
        /// laço da câmera (URP) e os marcadores do jogo. A placa de vídeo: do começo da câmera até ela
        /// entregar o último pixel, no alvo da cena e num grande; a diferença, pelos pixels, dá o custo dela em 1080p.
        /// Com outros programas abertos, o mínimo e o p10 dizem mais que a mediana.
        /// </summary>
        IEnumerator Measure(string[] words, string file, Action<string> note)
        {
            string name = words.Length > 1 ? words[1] : "quadro";
            int frames = 240, bigW = 5120, bigH = 2880;
            foreach (string w in words)
            {
                if (w.StartsWith("quadros=")) frames = int.Parse(w.Substring(8), CultureInfo.InvariantCulture);
                if (w.StartsWith("grande=")) { string[] wh = w.Substring(7).Split('x'); bigW = int.Parse(wh[0]); bigH = int.Parse(wh[1]); }
            }
            int vsync = QualitySettings.vSyncCount, cap = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Camera main = Camera.main;
            var loop = new System.Diagnostics.Stopwatch();
            void Begin(UnityEngine.Rendering.ScriptableRenderContext context, Camera cam) { if (cam == main) loop.Restart(); }
            var little = new List<double>(); var big = new List<double>();
            RenderTexture measured = null;
            var pixel = new Texture2D(1, 1, TextureFormat.RGBAHalf, false);
            void End(UnityEngine.Rendering.ScriptableRenderContext context, Camera cam)
            {
                if (cam != main) return;
                if (measured != null)
                {
                    // Do começo da câmera até a placa entregar o último pixel dela.
                    context.Submit();
                    RenderTexture.active = measured;
                    pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                    RenderTexture.active = null;
                    (measured == _scene ? little : big).Add(loop.Elapsed.TotalMilliseconds);
                }
                loop.Stop();
            }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += Begin;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += End;
            var small = new List<double>(); var cpu = new List<double>();
            var own = new List<(string Name, Unity.Profiling.ProfilerRecorder Rec, List<double> Ms)>();
            foreach (string marker in new[] { "Aconchego.Luzes", "PresentationSystemGroup" })
                own.Add((marker, Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Scripts, marker, 1, Unity.Profiling.ProfilerRecorderOptions.Default | Unity.Profiling.ProfilerRecorderOptions.SumAllSamplesInFrame), new List<double>()));
            for (int i = 0; i < 40; i++) yield return null;
            for (int i = 0; i < frames; i++)
            {
                yield return null;
                small.Add(Time.unscaledDeltaTime * 1000.0);
                cpu.Add(loop.Elapsed.TotalMilliseconds);
                foreach (var m in own) if (m.Rec.Valid && m.Rec.LastValue > 0) m.Ms.Add(m.Rec.LastValue / 1e6);
            }
            var large = new RenderTexture(bigW, bigH, 24, RenderTextureFormat.ARGBHalf);
            main.targetTexture = large;
            for (int i = 0; i < 20; i++) yield return null;
            measured = large;
            yield return null;
            big.Clear();
            for (int i = 0; i < frames / 2; i++) yield return null;
            measured = _scene;
            main.targetTexture = _scene;
            yield return null;
            little.Clear();
            for (int i = 0; i < frames / 2; i++) yield return null;
            measured = null;
            UnityEngine.Object.Destroy(pixel);
            large.Release();
            UnityEngine.Object.Destroy(large);
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= Begin;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering -= End;
            static string Numbers(List<double> l)
            {
                if (l.Count == 0) return "sem dado";
                l.Sort();
                return FormattableString.Invariant($"{l[0]:0.000}/{l[l.Count / 10]:0.000}/{l[l.Count / 2]:0.000}");
            }
            string line = $"{name} (mínimo/p10/mediana, ms): câmera no processador {Numbers(cpu)}; quadro {Numbers(small)}; câmera até a placa acabar, a {_scene.width}x{_scene.height} {Numbers(little)} e a {bigW}x{bigH} {Numbers(big)}";
            foreach (var m in own) { line += $"; {m.Name} {Numbers(m.Ms)}"; m.Rec.Dispose(); }
            QualitySettings.vSyncCount = vsync;
            Application.targetFrameRate = cap;
            File.AppendAllText(file, line + "\n", new UTF8Encoding(false));
            note($"medir {line}");
        }

        /// <summary>Um quadro de espera: se um aviso de perigo pausou o jogo (e o roteiro não pediu
        /// essa pausa), anota o aviso, tira o cartão e volta à velocidade do roteiro.</summary>
        void Frame(EntityManager em)
        {
            if (_dangerPauses || _speed <= 0f || GameUI.Instance == null) return;
            var root = GameUI.Instance.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement;
            string text = null;
            root.Query<UnityEngine.UIElements.Label>().ForEach(l =>
            {
                if (text == null && l.text != null && l.text.StartsWith("PERIGO") && l.parent != null)
                {
                    var card = l.parent;
                    foreach (var child in card.Children())
                        if (child is UnityEngine.UIElements.Label t && t != l) { text = t.text; break; }
                    text ??= l.text;
                    card.RemoveFromHierarchy();
                }
            });
            if (text == null) return; // pausado por outra coisa (janela de pausa): não mexe
            GameUI.Instance.SendMessage("SetSpeed", _speed);
            _note?.Invoke($"  perigo (o jogo pausou; o corredor continuou): {text}");
        }

        IEnumerator Film(EntityManager em, string dir, float seconds, int fps, string stop, Action<string> note)
        {
            Directory.CreateDirectory(dir);
            VisualElement root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            GameUI.Instance.ShowHud(false);
            int before = Time.captureFramerate, n = 0, most = (int)(seconds * fps);
            Time.captureFramerate = fps;
            for (; n < most; n++)
            {
                Frame(em);
                yield return null;
                Texture2D scene = Read(_scene), ui = Read(_ui);
                Unity.Collections.NativeArray<Color32> a = scene.GetPixelData<Color32>(0), b = ui.GetPixelData<Color32>(0);
                for (int i = 0; i < a.Length; i++)
                {
                    Color32 over = b[i];
                    if (over.a == 0) continue;
                    a[i] = Color32.Lerp(a[i], new Color32(over.r, over.g, over.b, 255), over.a / 255f);
                }
                File.WriteAllBytes(Path.Combine(dir, $"{n:00000}.jpg"), scene.EncodeToJPG(90));
                UnityEngine.Object.Destroy(scene);
                UnityEngine.Object.Destroy(ui);
                if (stop != null && DebugBench.Condition(em, stop)) break;
            }
            Time.captureFramerate = before;
            GameUI.Instance.ShowHud(true);
            note($"filmar {Path.GetFileName(dir)} → {n} quadros a {fps} por segundo");
        }

        IEnumerator Capture(string path, bool withUi)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            for (int frame = 0; frame < 4; frame++) { Frame(em); yield return null; }
            Texture2D scene = Read(_scene);
            if (withUi)
            {
                Texture2D ui = Read(_ui);
                Color[] a = scene.GetPixels();
                Color[] b = ui.GetPixels();
                for (int i = 0; i < a.Length; i++)
                    a[i] = Color.Lerp(a[i], new Color(b[i].r, b[i].g, b[i].b, 1f), b[i].a);
                scene.SetPixels(a);
                scene.Apply();
                UnityEngine.Object.Destroy(ui);
            }
            File.WriteAllBytes(path, scene.EncodeToPNG());
            UnityEngine.Object.Destroy(scene);
        }

        static Texture2D Read(RenderTexture rt)
        {
            var previous = RenderTexture.active;
            RenderTexture eight = RenderTexture.GetTemporary(rt.width, rt.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            if (rt.format == RenderTextureFormat.ARGBHalf) { Graphics.Blit(rt, eight); rt = eight; }
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(eight);
            return t;
        }
    }
}
