using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Hearth.Client
{
    /// <summary>
    /// O console da bancada de depuração (F10, só com <see cref="DebugBench.Enabled"/>): campo com
    /// autocompletar (Tab), histórico (setas), a ajuda de cada comando e uma paleta com os mais usados.
    /// "aqui" é o ponto sob o cursor quando o console abriu (F10 de novo com o cursor noutro lugar o
    /// troca). Não é tela de jogo: direto, no tema. Fechado, não existe (nada roda por quadro).
    /// </summary>
    public partial class GameUI
    {
        VisualElement _bench;
        Label _benchOut, _benchHint, _benchHere;
        ScrollView _benchScroll;
        TypeBox _benchBox;
        float3? _benchAt;
        readonly List<string> _benchHistory = new List<string>();
        readonly List<string> _benchLog = new List<string>();
        int _benchCursor;

        /// <summary>Liga os ganchos da bancada à câmera e à tela (barato: só delegados; nada por quadro).</summary>
        public static void InstallBench(CameraRig rig)
        {
            DebugBench.ReadCommandLine();
            if (GameSettings.Bench) DebugBench.Enabled = true;
            DebugBench.CameraHook = (at, yaw, pitch, dist) =>
            {
                if (rig == null) return;
                rig.Follow = null;
                rig.HoldHeight = DebugBench.HoldCameraHeight;
                rig.JumpTo(new Vector3(at.x + 0.5f, at.y, at.z + 0.5f));
                rig.SetView(float.IsNaN(yaw) ? rig.Yaw : yaw, float.IsNaN(pitch) ? rig.Pitch : pitch, float.IsNaN(dist) ? rig.Distance : dist);
            };
            DebugBench.FollowHook = at => { if (rig != null) rig.Follow = at == null ? null : () => { float3? p = at(); return p.HasValue ? (Vector3?)(Vector3)p.Value : null; }; };
            DebugBench.CameraFocusHook = () => rig != null ? (float3?)(float3)rig.Focus : null;
            DebugBench.AfterSkyHook = () => { DayNight.Snap(); WindSystem.Snap = true; };
            DebugBench.SelectedHook = () => ColonyRenderSystem.Selected;
            DebugBench.SeeAllHook = on => Sight.SeeAll = on;
        }

        /// <summary>F10: abre (com o "aqui" sob o cursor) ou fecha o console.</summary>
        void ToggleBench()
        {
            if (!DebugBench.Enabled) return;
            float3? at = CursorCell();
            if (_bench != null)
            {
                // F10 com o cursor noutro ponto do mundo: troca o "aqui"; sobre o console, fecha.
                if (at.HasValue && (!_benchAt.HasValue || math.distance(at.Value, _benchAt.Value) > 0.5f)) { _benchAt = at; ShowHere(); return; }
                _bench.RemoveFromHierarchy(); _bench = null; return;
            }
            _benchAt = at;
            BuildBench();
        }

        static float3? CursorCell()
        {
            Camera cam = Camera.main;
            Mouse m = Mouse.current;
            if (cam == null || m == null) return null;
            Ray ray = cam.ScreenPointToRay(m.position.ReadValue());
            if (!VoxelRaycast.Cast(Em, ray.origin, ray.direction, 400f, out VoxelHit hit)) return null;
            int3 cell = hit.Voxel + hit.Normal;
            return new float3(cell.x, cell.y, cell.z);
        }

        void ShowHere() => _benchHere.text = _benchAt.HasValue ? $"aqui: {(int)_benchAt.Value.x},{(int)_benchAt.Value.y},{(int)_benchAt.Value.z}" : "aqui: onde a câmera olha";

        void BuildBench()
        {
            _bench = Cozy.Panel(new VisualElement(), 10f);
            _bench.name = "bancada";
            _bench.style.position = Position.Absolute;
            _bench.style.left = 12;
            _bench.style.top = TopoLivre + 8;
            _bench.style.width = 620;
            _bench.pickingMode = PickingMode.Position;

            var head = Cozy.Row(8);
            head.style.alignItems = Align.Center;
            head.Add(Cozy.Heading("Bancada de testes (F10)", 15f, Cozy.Mel));
            head.Add(Cozy.Grow());
            _benchHere = Cozy.Txt("", 12f, Cozy.CremeSuave);
            head.Add(_benchHere);
            _bench.Add(head);
            ShowHere();

            // A paleta: os mais usados, no "aqui".
            var palette = Cozy.Row(4);
            palette.style.flexWrap = Wrap.Wrap;
            palette.style.marginTop = 6;
            foreach ((string label, string line) in new[]
            {
                ("lobo aqui", "criar tipo=lobo"), ("orc aqui", "criar tipo=orc"), ("6 orcs atacam", "orcs atacar n=6"),
                ("troll aqui", "criar tipo=troll"), ("salamandra", "criar tipo=salamandra"), ("aranha", "criar tipo=aranha"),
                ("noite", "noite"), ("manhã", "manha"), ("pausa", "pausar"), ("3×", "velocidade x=3"),
                ("+20 pão", "dar item=Bread n=20"), ("+20 tora", "dar item=Log n=20"), ("encher", "encher"), ("curar", "curar"),
                ("revelar", "revelar"), ("estado", "estado"), ("remover aqui", "remover raio=15"),
            })
            {
                string l = line;
                Button b = Cozy.Btn(label, () => RunBench(l), Cozy.BtnKind.Secondary, small: true);
                b.style.marginBottom = 3;
                palette.Add(b);
            }
            _bench.Add(palette);

            _benchScroll = new ScrollView();
            _benchScroll.style.height = 190;
            _benchScroll.style.marginTop = 6;
            _benchScroll.style.backgroundColor = Cozy.Fundo;
            Cozy.StyleScroll(_benchScroll);
            _benchOut = Cozy.Txt("", 12f, Cozy.Creme, wrap: true);
            _benchOut.style.whiteSpace = WhiteSpace.Normal;
            _benchOut.style.paddingLeft = _benchOut.style.paddingRight = 6;
            _benchScroll.Add(_benchOut);
            _bench.Add(_benchScroll);

            _benchBox = Cozy.Field("", 240, typed => ShowHints(typed));
            _benchBox.style.marginTop = 6;
            _bench.Add(_benchBox);
            _benchHint = Cozy.Txt("Tab completa · ↑↓ histórico · Enter roda · ajuda <comando>", 11f, Cozy.CremeSuave, wrap: true);
            _benchHint.style.marginTop = 3;
            _bench.Add(_benchHint);
            // Antes da caixa (TrickleDown no pai): Enter roda sem tirar o teclado, Tab completa, setas no histórico.
            _bench.RegisterCallback<KeyDownEvent>(OnBenchKey, TrickleDown.TrickleDown);

            if (_benchLog.Count == 0) _benchLog.Add("Digite ajuda. Os comandos marcam este mundo como \"mundo de testes\".");
            _benchOut.text = string.Join("\n", _benchLog);
            _root.Add(_bench);
            _benchBox.schedule.Execute(() => _benchBox.Type());
        }

        void OnBenchKey(KeyDownEvent e)
        {
            if (TypeBox.Focused != _benchBox) return;
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                string line = _benchBox.value.Trim();
                _benchBox.value = "";
                if (line.Length > 0) RunBench(line);
                e.StopPropagation();
            }
            else if (e.keyCode == KeyCode.Tab)
            {
                List<string> found = DebugBench.Complete(_benchBox.value);
                if (found.Count > 0) _benchBox.value = found[0] + (found[0].EndsWith("=") ? "" : " ");
                ShowHints(_benchBox.value);
                e.StopPropagation();
            }
            else if (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.DownArrow)
            {
                if (_benchHistory.Count == 0) return;
                _benchCursor = math.clamp(_benchCursor + (e.keyCode == KeyCode.UpArrow ? -1 : 1), 0, _benchHistory.Count);
                _benchBox.value = _benchCursor < _benchHistory.Count ? _benchHistory[_benchCursor] : "";
                e.StopPropagation();
            }
            else if (e.keyCode == KeyCode.F10) { _bench.RemoveFromHierarchy(); _bench = null; e.StopPropagation(); }
        }

        void ShowHints(string typed)
        {
            if (_benchHint == null) return;
            if (string.IsNullOrWhiteSpace(typed)) { _benchHint.text = "Tab completa · ↑↓ histórico · Enter roda · ajuda <comando>"; return; }
            string[] words = typed.Trim().Split(' ');
            BenchCommand c = DebugBench.Find(words.Length >= 2 ? words[0] + " " + words[1] : words[0]) ?? DebugBench.Find(words[0]);
            if (c != null) { _benchHint.text = $"{c.Name} {c.Usage} — {c.Help}"; return; }
            List<string> found = DebugBench.Complete(typed);
            _benchHint.text = found.Count == 0 ? "(nenhum comando)" : string.Join("  ", found.Count > 14 ? found.GetRange(0, 14) : found);
        }

        void RunBench(string line)
        {
            _benchHistory.Add(line);
            _benchCursor = _benchHistory.Count;
            BenchResult r = DebugBench.Run(Em, line, _benchAt);
            if (r.Error != null) Debug.LogException(r.Error);
            _benchLog.Add("> " + line);
            _benchLog.Add((r.Ok ? "" : "ERRO: ") + r.Text);
            while (_benchLog.Count > 80) _benchLog.RemoveAt(0);
            if (_benchOut == null) return;
            _benchOut.text = string.Join("\n", _benchLog);
            _benchScroll.schedule.Execute(() => _benchScroll.scrollOffset = new Vector2(0, float.MaxValue));
            if (_benchBox != null) _benchBox.schedule.Execute(() => _benchBox.Type());
        }
    }
}
