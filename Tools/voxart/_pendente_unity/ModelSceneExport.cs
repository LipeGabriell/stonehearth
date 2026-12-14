#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hearth.Voxels;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

namespace Hearth.Client
{
    /// <summary>
    /// Editing a model where it stands (the editor's Play mode only): point at any piece of voxel
    /// art in the game (a door in its wall, a chair, a villager's hat, a tool in a hand) and press
    /// F9 (Shift+F9 takes twice as much around it). The model goes into a MagicaVoxel scene,
    /// Tools/voxart/cenas/&lt;group&gt;/&lt;name&gt;.vox, upright and editable, with the world around it
    /// as it is now: the blocks, the other objects and the villagers, resampled to the model's own
    /// voxels. Other copies of the same model standing the same way come in as instances, so they
    /// change with it as you paint.
    ///
    /// While the game runs it watches the scenes it wrote: when MagicaVoxel saves one, it runs
    /// Tools/voxart/voxedit.py voltar (only the model goes back, its pivot and colours kept) and
    /// re-imports the model, so the game shows the edit at once. See Tools/voxart/README.md.
    /// </summary>
    public class ModelSceneExport : MonoBehaviour
    {
        public const Key ExportKey = Key.F9;
        public const int Radius = 8;                 // blocks around the model, each way

        static readonly string[] Layers =
        {
            "MODELO (edite este)", "objetos e aldeoes do jogo", "blocos do mundo", "copias do modelo (mudam junto)",
        };
        const int LModel = 0, LObjects = 1, LBlocks = 2, LCopies = 3;
        const byte Pivot = (byte)VoxMesher.PivotIndex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Application.isBatchMode) return; // tests and captures: no keys, no watching
            var go = new GameObject("ModelSceneExport (editor)") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<ModelSceneExport>();
        }

        // ------------------------------------------------------------------ the key and the loop

        string _message;
        float _messageUntil;
        bool _busy;

        class Watched
        {
            public string Model, Scene;
            public DateTime Stamp;
            public System.Diagnostics.Process Running;
            public StringBuilder Output;
        }
        readonly List<Watched> _watched = new List<Watched>();
        float _nextCheck;

        void Say(string text, float seconds = 10f)
        {
            _message = text;
            _messageUntil = Time.realtimeSinceStartup + seconds;
            Debug.Log("[Modelos] " + text);
        }

        void Update()
        {
            Keyboard k = Keyboard.current;
            if (k != null && k[ExportKey].wasPressedThisFrame && !_busy && !ClipProbe.Recording)
                StartCoroutine(ExportUnderMouse(k.shiftKey.isPressed ? Radius * 2 : Radius));
            if (Time.realtimeSinceStartup >= _nextCheck)
            {
                _nextCheck = Time.realtimeSinceStartup + 0.5f;
                CheckScenes();
            }
        }

        IEnumerator ExportUnderMouse(int radius)
        {
            _busy = true;
            try
            {
                // Exactly one whole frame of what VoxArt draws.
                yield return new WaitForEndOfFrame();
                ClipProbe.Frame.Clear();
                ClipProbe.Recording = true;
                yield return new WaitForEndOfFrame();
                ClipProbe.Recording = false;
                var frame = new List<ClipProbe.Instance>(ClipProbe.Frame);
                ClipProbe.Frame.Clear();

                Camera cam = Camera.main;
                World world = World.DefaultGameObjectInjectionWorld;
                if (cam == null || world == null || Mouse.current == null) { Say("Sem câmera ou mundo: abra o jogo primeiro."); yield break; }
                Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
                int hit = Pick(ray, frame);
                if (hit < 0)
                {
                    Say($"Aponte o mouse para um modelo (móvel, porta, item, aldeão, árvore...) e aperte {ExportKey}.");
                    yield break;
                }
                string path = frame[hit].Path;
                string scene = SceneFile(path);
                string kept = KeepPrevious(scene);
                Export(frame[hit], frame, world.EntityManager, scene, radius);
                Watch(path, scene);
                GUIUtility.systemCopyBuffer = scene;
                Say($"{path}: cena salva em {Shown(scene)} (caminho copiado)." + (kept != null ? " A cena anterior ficou em cenas/_anteriores." : "")
                    + "\nEdite o objeto MODELO no MagicaVoxel e salve (Ctrl+S): o jogo pega a mudança sozinho.", 14f);
                OpenInMagicaVoxel(scene);
            }
            finally
            {
                ClipProbe.Recording = false;
                _busy = false;
            }
        }

        void OnGUI()
        {
            if (_message == null || Time.realtimeSinceStartup > _messageUntil) return;
            var style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, wordWrap = true, fontSize = 14, padding = new RectOffset(12, 12, 8, 8) };
            style.normal.textColor = new Color32(0xFB, 0xF6, 0xEC, 0xFF);
            float w = Mathf.Min(720f, Screen.width - 40f);
            float h = style.CalcHeight(new GUIContent(_message), w);
            GUI.color = new Color32(0x3A, 0x2C, 0x20, 0xF0);
            GUI.Box(new Rect(20f, 20f, w, h), GUIContent.none);
            GUI.color = Color.white;
            GUI.Label(new Rect(20f, 20f, w, h), _message, style);
        }

        // ------------------------------------------------------------------ files

        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        static string VoxArtTools => Path.Combine(ProjectRoot, "Tools", "voxart");
        public static string SceneFile(string path) => Path.Combine(VoxArtTools, "cenas", path.Replace('/', Path.DirectorySeparatorChar) + ".vox");
        static string ModelFile(string path) => Path.Combine(Application.dataPath, "Game", "Client", "Resources", "Vox", path.Replace('/', Path.DirectorySeparatorChar) + ".vox");
        static string Shown(string file) => file.StartsWith(ProjectRoot) ? file.Substring(ProjectRoot.Length + 1).Replace('\\', '/') : file;

        /// <summary>An older scene of the same model is moved aside, never overwritten.</summary>
        static string KeepPrevious(string scene)
        {
            if (!File.Exists(scene)) return null;
            string rel = scene.Substring(Path.Combine(VoxArtTools, "cenas").Length + 1);
            string kept = Path.Combine(VoxArtTools, "cenas", "_anteriores",
                Path.ChangeExtension(rel, null) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".vox");
            Directory.CreateDirectory(Path.GetDirectoryName(kept));
            File.Move(scene, kept);
            string side = Path.ChangeExtension(scene, ".json");
            if (File.Exists(side)) File.Delete(side);
            return kept;
        }

        static void OpenInMagicaVoxel(string scene)
        {
            string cfg = Path.Combine(VoxArtTools, "magicavoxel.txt");
            if (!File.Exists(cfg)) return;
            string exe = File.ReadAllText(cfg).Trim().Trim('"');
            if (!File.Exists(exe)) return;
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "\"" + scene + "\"")
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(exe),
                });
            }
            catch (Exception e) { Debug.LogWarning("[Modelos] Não abri o MagicaVoxel: " + e.Message); }
        }

        // ------------------------------------------------------------------ watching the scenes

        void Watch(string model, string scene)
        {
            _watched.RemoveAll(w => w.Scene == scene);
            _watched.Add(new Watched { Model = model, Scene = scene, Stamp = File.GetLastWriteTimeUtc(scene) });
        }

        void CheckScenes()
        {
            foreach (Watched w in _watched)
            {
                if (w.Running != null)
                {
                    if (!w.Running.HasExited) continue;
                    int code = w.Running.ExitCode;
                    w.Running.Dispose();
                    w.Running = null;
                    string text = w.Output.ToString().Trim();
                    if (code == 0)
                    {
                        UnityEditor.AssetDatabase.ImportAsset("Assets/Game/Client/Resources/Vox/" + w.Model + ".vox", UnityEditor.ImportAssetOptions.ForceUpdate);
                        Say(text.Length > 0 ? text : $"{w.Model}: voltou para o jogo.", 8f);
                    }
                    else Say($"{w.Model}: não voltou.\n{text}", 14f);
                    continue;
                }
                if (!File.Exists(w.Scene)) continue;
                DateTime stamp = File.GetLastWriteTimeUtc(w.Scene);
                if (stamp == w.Stamp || (DateTime.UtcNow - stamp).TotalSeconds < 0.3) continue; // still being written
                w.Stamp = stamp;
                TakeBack(w);
            }
        }

        static void TakeBack(Watched w)
        {
            var info = new System.Diagnostics.ProcessStartInfo("python",
                $"\"{Path.Combine(VoxArtTools, "voxedit.py")}\" voltar {w.Model}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = ProjectRoot,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            w.Output = new StringBuilder();
            try
            {
                var p = new System.Diagnostics.Process { StartInfo = info };
                StringBuilder output = w.Output;
                p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                w.Running = p;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Modelos] Não consegui rodar o python ({e.Message}). Rode à mão: python Tools/voxart/voxedit.py voltar {w.Model}");
            }
        }

        // ------------------------------------------------------------------ models

        class Model
        {
            public Dictionary<Vector3Int, byte> Cells; // game axes, the pivot's own voxel filled as the game fills it
            public Vector3Int Pivot;
            public Vector3Int Min, Max;
        }

        static readonly Dictionary<string, Model> s_models = new Dictionary<string, Model>();

        static Model Load(string path)
        {
            string file = ModelFile(path);
            if (!File.Exists(file)) return null;
            VoxMesher.Voxels v = VoxMesher.Read(File.ReadAllBytes(file));
            var m = new Model { Cells = v.Cells, Pivot = Vector3Int.RoundToInt(v.Pivot) };
            m.Min = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
            m.Max = -m.Min;
            foreach (Vector3Int c in m.Cells.Keys) { m.Min = Vector3Int.Min(m.Min, c); m.Max = Vector3Int.Max(m.Max, c); }
            return m;
        }

        static Model Cached(string path)
        {
            if (!s_models.TryGetValue(path, out Model m)) s_models[path] = m = Load(path);
            return m;
        }

        /// <summary>The drawn model a ray meets first (its index in the frame), or -1.</summary>
        static int Pick(Ray ray, List<ClipProbe.Instance> frame)
        {
            s_models.Clear(); // the files may have changed since the last time
            int best = -1;
            float bestT = float.MaxValue;
            for (int i = 0; i < frame.Count; i++)
            {
                Model m = Cached(frame[i].Path);
                if (m == null || m.Cells.Count == 0) continue;
                Matrix4x4 inv = frame[i].Matrix.inverse;
                Vector3 o = inv.MultiplyPoint3x4(ray.origin) / VoxMesher.VoxelSize + (Vector3)m.Pivot;
                Vector3 d = inv.MultiplyVector(ray.direction) / VoxMesher.VoxelSize;
                if (!Slab(o, d, (Vector3)m.Min - Vector3.one * 0.5f, (Vector3)m.Max + Vector3.one * 0.5f, out float enter) || enter > bestT) continue;
                foreach (Vector3Int c in m.Cells.Keys)
                    if (Slab(o, d, c - Vector3.one * 0.5f, c + Vector3.one * 0.5f, out float t) && t < bestT)
                    {
                        bestT = t;
                        best = i;
                    }
            }
            return best;
        }

        static bool Slab(Vector3 o, Vector3 d, Vector3 min, Vector3 max, out float enter)
        {
            float t0 = 0f, t1 = float.MaxValue;
            enter = 0f;
            for (int a = 0; a < 3; a++)
            {
                if (Mathf.Abs(d[a]) < 1e-9f)
                {
                    if (o[a] < min[a] || o[a] > max[a]) return false;
                    continue;
                }
                float n = (min[a] - o[a]) / d[a], f = (max[a] - o[a]) / d[a];
                if (n > f) (n, f) = (f, n);
                t0 = Mathf.Max(t0, n);
                t1 = Mathf.Min(t1, f);
                if (t0 > t1) return false;
            }
            enter = t0;
            return true;
        }

        // ------------------------------------------------------------------ the scene

        /// <summary>The model's frame: its turn snapped to quarter turns, and one scene voxel's size in blocks.</summary>
        struct Frame
        {
            public Vector3 Origin;
            public Matrix4x4 Turn, Back;
            public float Unit;
            public Vector3 Pivot;

            public static Frame Of(Matrix4x4 m, Vector3Int pivot)
            {
                var cols = new[] { (Vector3)m.GetColumn(0), (Vector3)m.GetColumn(1), (Vector3)m.GetColumn(2) };
                float scale = (cols[0].magnitude + cols[1].magnitude + cols[2].magnitude) / 3f;
                var turn = Matrix4x4.identity;
                var used = new bool[3];
                var order = new List<int> { 0, 1, 2 };
                order.Sort((a, b) => Dominance(cols[b]).CompareTo(Dominance(cols[a])));
                foreach (int i in order)
                {
                    Vector3 n = cols[i].normalized;
                    int axis = -1;
                    for (int j = 0; j < 3; j++)
                        if (!used[j] && (axis < 0 || Mathf.Abs(n[j]) > Mathf.Abs(n[axis]))) axis = j;
                    used[axis] = true;
                    Vector4 col = Vector4.zero;
                    col[axis] = n[axis] < 0f ? -1f : 1f;
                    turn.SetColumn(i, col);
                }
                return new Frame { Origin = m.GetColumn(3), Turn = turn, Back = turn.transpose, Unit = VoxMesher.VoxelSize * scale, Pivot = pivot };
            }

            static float Dominance(Vector3 v)
            {
                Vector3 n = v.normalized;
                return Mathf.Max(Mathf.Abs(n.x), Mathf.Max(Mathf.Abs(n.y), Mathf.Abs(n.z)));
            }

            public Vector3 World(Vector3 cell) => Origin + Turn.MultiplyVector((cell - Pivot) * Unit);
            public Vector3 Cell(Vector3 world) => Pivot + Back.MultiplyVector(world - Origin) / Unit;
        }

        class SceneObject
        {
            public string Name;
            public int Layer;
            public Dictionary<Vector3Int, byte> Cells = new Dictionary<Vector3Int, byte>(); // game axes
            public List<Vector3Int> Copies = new List<Vector3Int>();
        }

        /// <summary>
        /// Write the scene of one drawn model with the world around it (radius blocks each way,
        /// a little less below), and the note voxedit.py reads beside it. Returns the scene's path.
        /// </summary>
        public static string Export(ClipProbe.Instance target, IReadOnlyList<ClipProbe.Instance> frame, EntityManager em, string file, int radius = Radius)
        {
            s_models.Clear();
            Model model = Cached(target.Path) ?? throw new FileNotFoundException("Modelo sem arquivo .vox", target.Path);
            Frame f = Frame.Of(target.Matrix, model.Pivot);

            var palette = GamePalette(out int firstFree);
            var refs = new Dictionary<Color32, byte>();
            byte RefColour(Color32 c)
            {
                c.a = 255;
                if (refs.TryGetValue(c, out byte i)) return i;
                int next = 254 - refs.Count;
                if (next < firstFree)
                {   // out of free entries: the nearest colour already given out
                    byte best = 0; int bd = int.MaxValue;
                    foreach (var pair in refs)
                    {
                        int d = Sq(pair.Key.r - c.r) + Sq(pair.Key.g - c.g) + Sq(pair.Key.b - c.b);
                        if (d < bd) { bd = d; best = pair.Value; }
                    }
                    return best;
                }
                palette[next] = c;
                refs[c] = (byte)next;
                return (byte)next;
            }

            var modelObj = new SceneObject { Name = "MODELO " + target.Path, Layer = LModel };
            foreach (var pair in model.Cells) modelObj.Cells[pair.Key] = pair.Value;
            modelObj.Cells[model.Pivot] = Pivot;
            var objects = new SceneObject { Name = "objetos e aldeoes", Layer = LObjects };
            var blocks = new SceneObject { Name = "blocos do mundo", Layer = LBlocks };

            // The region, in blocks: around the model, and all of it.
            Vector3 lo = f.World((Vector3)model.Min - Vector3.one * 0.5f), hi = lo;
            for (int k = 0; k < 8; k++)
            {
                Vector3 corner = new Vector3((k & 1) == 0 ? model.Min.x - 0.5f : model.Max.x + 0.5f,
                    (k & 2) == 0 ? model.Min.y - 0.5f : model.Max.y + 0.5f, (k & 4) == 0 ? model.Min.z - 0.5f : model.Max.z + 0.5f);
                Vector3 w = f.World(corner);
                lo = Vector3.Min(lo, w); hi = Vector3.Max(hi, w);
            }
            // Never more than about 220 scene voxels a side (a tree's voxel is a block; a hen's half a voxel).
            float reach = Mathf.Min(radius, 110f * f.Unit);
            int3 b0 = (int3)math.floor((float3)(lo - new Vector3(reach, Mathf.Min(4f, reach), reach)));
            int3 b1 = (int3)math.ceil((float3)(hi + new Vector3(reach, Mathf.Min(10f, reach * 1.2f), reach)));

            // Other drawn models: copies of this one standing the same way become instances; the
            // rest is resampled into the scene's voxels.
            var seen = new HashSet<(string, Vector3Int)>();
            foreach (ClipProbe.Instance inst in frame)
            {
                if (inst.Path == target.Path && inst.Matrix == target.Matrix) continue;
                Vector3 at = inst.Matrix.GetColumn(3);
                if (at.x < b0.x - 3 || at.y < b0.y - 3 || at.z < b0.z - 3 || at.x > b1.x + 3 || at.y > b1.y + 3 || at.z > b1.z + 3) continue;
                Model m = Cached(inst.Path);
                if (m == null) continue;
                if (!seen.Add((inst.Path, Vector3Int.RoundToInt(at * 100f)))) continue; // drawn twice
                if (inst.Path == target.Path && SameStanding(inst.Matrix, target.Matrix, f, out Vector3Int offset))
                {
                    modelObj.Copies.Add(offset);
                    continue;
                }
                Rasterize(m, inst.Matrix, f, objects.Cells, modelObj.Cells);
            }

            // The world's blocks that show (opaque, with a face open), as cubes of scene voxels.
            VoxelReader reader = VoxelReader.Create(em);
            BlockDefinition[] defs;
            using (var q = em.CreateEntityQuery(typeof(BlockRegistry)))
            {
                ref BlockDefinitionsBlob table = ref q.GetSingleton<BlockRegistry>().Value.Value;
                defs = new BlockDefinition[table.Blocks.Length];
                for (int i = 0; i < defs.Length; i++) defs[i] = table.Blocks[i];
            }
            {
                bool Opaque(int3 b)
                {
                    if (!reader.IsLoaded(b)) return false;
                    ushort id = reader.Block(b);
                    return id < defs.Length && defs[id].IsOpaque;
                }
                for (int x = b0.x; x < b1.x; x++)
                for (int y = b0.y; y < b1.y; y++)
                for (int z = b0.z; z < b1.z; z++)
                {
                    var b = new int3(x, y, z);
                    if (!Opaque(b)) continue;
                    bool open = !Opaque(b + new int3(1, 0, 0)) || !Opaque(b - new int3(1, 0, 0)) || !Opaque(b + new int3(0, 1, 0))
                        || !Opaque(b - new int3(0, 1, 0)) || !Opaque(b + new int3(0, 0, 1)) || !Opaque(b - new int3(0, 0, 1));
                    if (!open) continue;
                    BlockDefinition def = defs[reader.Block(b)];
                    byte side = RefColour(def.Side);
                    byte top = Opaque(b + new int3(0, 1, 0)) ? side : RefColour(def.Top);
                    FillBlock(b, f, side, top, blocks.Cells, modelObj.Cells, objects.Cells);
                }
            }
            Hollow(blocks.Cells, objects.Cells, modelObj.Cells);

            var all = new List<SceneObject> { modelObj, objects, blocks };
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            WriteScene(file, all, palette);
            Vector3Int pv = Vox(model.Pivot);
            string note = "{\n"
                + $"  \"modelo\": \"{target.Path}\",\n"
                + $"  \"feita_em\": \"{DateTime.Now:yyyy-MM-ddTHH:mm:ss}\",\n"
                + "  \"origem\": \"jogo\",\n"
                + $"  \"pivo_cena\": [{pv.x}, {pv.y}, {pv.z}],\n"
                + $"  \"escala\": {(f.Unit / VoxMesher.VoxelSize).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}\n"
                + "}\n";
            File.WriteAllText(Path.ChangeExtension(file, ".json"), note, new UTF8Encoding(false));
            return file;
        }

        static int Sq(int v) => v * v;

        /// <summary>Another drawing of the same model, turned the same way at the same size: where
        /// it sits, in scene voxels, if that is a whole number of them.</summary>
        static bool SameStanding(Matrix4x4 m, Matrix4x4 target, Frame f, out Vector3Int offset)
        {
            offset = default;
            for (int c = 0; c < 3; c++)
                if (((Vector3)m.GetColumn(c) - (Vector3)target.GetColumn(c)).sqrMagnitude > 1e-6f) return false;
            Vector3 d = f.Back.MultiplyVector((Vector3)m.GetColumn(3) - (Vector3)target.GetColumn(3)) / f.Unit;
            offset = Vector3Int.RoundToInt(d);
            return (d - (Vector3)offset).sqrMagnitude < 0.01f;
        }

        /// <summary>A drawn model's voxels into scene voxels (any turn and size), leaving the edited model's own.</summary>
        static void Rasterize(Model m, Matrix4x4 matrix, Frame f, Dictionary<Vector3Int, byte> into, Dictionary<Vector3Int, byte> keepOut)
        {
            Matrix4x4 inv = matrix.inverse;
            foreach (var pair in m.Cells)
            {
                Vector3Int v = pair.Key;
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                for (int k = 0; k < 8; k++)
                {
                    var corner = new Vector3(v.x + ((k & 1) == 0 ? -0.5f : 0.5f), v.y + ((k & 2) == 0 ? -0.5f : 0.5f), v.z + ((k & 4) == 0 ? -0.5f : 0.5f));
                    Vector3 c = f.Cell(matrix.MultiplyPoint3x4((corner - (Vector3)m.Pivot) * VoxMesher.VoxelSize));
                    lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c);
                }
                bool any = false;
                for (int x = Mathf.CeilToInt(lo.x - 0.5f); x <= Mathf.FloorToInt(hi.x + 0.5f); x++)
                for (int y = Mathf.CeilToInt(lo.y - 0.5f); y <= Mathf.FloorToInt(hi.y + 0.5f); y++)
                for (int z = Mathf.CeilToInt(lo.z - 0.5f); z <= Mathf.FloorToInt(hi.z + 0.5f); z++)
                {
                    var cell = new Vector3Int(x, y, z);
                    Vector3 q = inv.MultiplyPoint3x4(f.World(cell)) / VoxMesher.VoxelSize + (Vector3)m.Pivot;
                    if (Mathf.Abs(q.x - v.x) > 0.5f || Mathf.Abs(q.y - v.y) > 0.5f || Mathf.Abs(q.z - v.z) > 0.5f) continue;
                    any = true;
                    if (!keepOut.ContainsKey(cell)) into[cell] = pair.Value;
                }
                if (!any)
                {   // a voxel smaller than the scene's: the scene voxel its centre falls in
                    Vector3Int cell = Vector3Int.RoundToInt(f.Cell(matrix.MultiplyPoint3x4(((Vector3)v - (Vector3)m.Pivot) * VoxMesher.VoxelSize)));
                    if (!keepOut.ContainsKey(cell)) into[cell] = pair.Value;
                }
            }
        }

        /// <summary>One block as scene voxels: its sides' colour, its top layer the top's.</summary>
        static void FillBlock(int3 b, Frame f, byte side, byte top, Dictionary<Vector3Int, byte> into,
            Dictionary<Vector3Int, byte> model, Dictionary<Vector3Int, byte> objects)
        {
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            for (int k = 0; k < 8; k++)
            {
                Vector3 c = f.Cell(new Vector3(b.x + (k & 1), b.y + ((k >> 1) & 1), b.z + ((k >> 2) & 1)));
                lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c);
            }
            float topLayer = b.y + 1f - f.Unit;
            for (int x = Mathf.FloorToInt(lo.x); x <= Mathf.CeilToInt(hi.x); x++)
            for (int y = Mathf.FloorToInt(lo.y); y <= Mathf.CeilToInt(hi.y); y++)
            for (int z = Mathf.FloorToInt(lo.z); z <= Mathf.CeilToInt(hi.z); z++)
            {
                var cell = new Vector3Int(x, y, z);
                Vector3 w = f.World(cell);
                if (w.x < b.x || w.x >= b.x + 1 || w.y < b.y || w.y >= b.y + 1 || w.z < b.z || w.z >= b.z + 1) continue;
                if (model.ContainsKey(cell) || objects.ContainsKey(cell)) continue;
                into[cell] = w.y >= topLayer ? top : side;
            }
        }

        static readonly Vector3Int[] Sides =
        {
            new Vector3Int(1, 0, 0), new Vector3Int(-1, 0, 0), new Vector3Int(0, 1, 0),
            new Vector3Int(0, -1, 0), new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };

        /// <summary>Drop block voxels no one can see (all six sides covered): the file stays small.</summary>
        static void Hollow(Dictionary<Vector3Int, byte> blocks, Dictionary<Vector3Int, byte> objects, Dictionary<Vector3Int, byte> model)
        {
            bool Full(Vector3Int p) => blocks.ContainsKey(p) || objects.ContainsKey(p) || model.ContainsKey(p);
            var hidden = new List<Vector3Int>();
            foreach (Vector3Int p in blocks.Keys)
            {
                bool covered = true;
                foreach (Vector3Int d in Sides)
                    if (!Full(p + d)) { covered = false; break; }
                if (covered) hidden.Add(p);
            }
            foreach (Vector3Int p in hidden) blocks.Remove(p);
        }

        /// <summary>The game's palette (Resources/Vox/palette.txt) by index; firstFree is past its last colour.</summary>
        static Color32[] GamePalette(out int firstFree)
        {
            var colours = new Color32[256];
            firstFree = 16;
            TextAsset text = Resources.Load<TextAsset>("Vox/palette");
            if (text != null)
                foreach (string line in text.text.Split('\n'))
                {
                    string l = line.Trim();
                    if (l.Length == 0 || l[0] == '#') continue;
                    string[] parts = l.Split(' ');
                    if (parts.Length < 2 || !int.TryParse(parts[0], out int i) || i < 1 || i > 255) continue;
                    int rgb = Convert.ToInt32(parts[1], 16);
                    colours[i] = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                    if (i != VoxMesher.PivotIndex) firstFree = Mathf.Max(firstFree, i + 1);
                }
            colours[VoxMesher.PivotIndex] = new Color32(255, 0, 255, 255);
            return colours;
        }

        // ------------------------------------------------------------------ the .vox scene file

        /// <summary>Game axes (y up, facing +z) to MagicaVoxel's (z up, facing -y).</summary>
        static Vector3Int Vox(Vector3Int g) => new Vector3Int(g.x, -g.z, g.y);

        static void WriteScene(string file, List<SceneObject> objects, Color32[] palette)
        {
            var models = new List<(Vector3Int size, List<(Vector3Int p, byte c)> voxels)>();
            var places = new List<(int model, string name, int layer, Vector3Int t)>();
            foreach (SceneObject o in objects)
            {
                if (o.Cells.Count == 0) continue;
                var pieces = Split(o.Cells);
                for (int k = 0; k < pieces.Count; k++)
                {
                    var (min, size, voxels) = pieces[k];
                    int index = models.Count;
                    models.Add((size, voxels));
                    string name = pieces.Count == 1 ? o.Name : $"{o.Name} ({k + 1})";
                    var t = new Vector3Int(min.x + size.x / 2, min.y + size.y / 2, min.z + size.z / 2);
                    places.Add((index, name, o.Layer, t));
                    for (int c = 0; c < o.Copies.Count; c++)
                        places.Add((index, $"{name} - copia {c + 1}", LCopies, t + Vox(o.Copies[c])));
                }
            }

            var body = new MemoryStream();
            var w = new BinaryWriter(body);
            foreach (var (size, voxels) in models)
            {
                Chunk(w, "SIZE", c => { c.Write(size.x); c.Write(size.y); c.Write(size.z); });
                Chunk(w, "XYZI", c =>
                {
                    c.Write(voxels.Count);
                    foreach (var (p, col) in voxels) { c.Write((byte)p.x); c.Write((byte)p.y); c.Write((byte)p.z); c.Write(col); }
                });
            }
            Chunk(w, "nTRN", c => { c.Write(0); Dict(c); c.Write(1); c.Write(-1); c.Write(-1); c.Write(1); Dict(c); });
            Chunk(w, "nGRP", c =>
            {
                c.Write(1); Dict(c); c.Write(places.Count);
                for (int k = 0; k < places.Count; k++) c.Write(2 + 2 * k);
            });
            for (int k = 0; k < places.Count; k++)
            {
                var (model, name, layer, t) = places[k];
                int id = 2 + 2 * k;
                Chunk(w, "nTRN", c => { c.Write(id); Dict(c, "_name", name); c.Write(id + 1); c.Write(-1); c.Write(layer); c.Write(1); Dict(c, "_t", $"{t.x} {t.y} {t.z}"); });
                Chunk(w, "nSHP", c => { c.Write(id + 1); Dict(c); c.Write(1); c.Write(model); Dict(c); });
            }
            for (int l = 0; l < Layers.Length; l++)
            {
                int layer = l;
                Chunk(w, "LAYR", c => { c.Write(layer); Dict(c, "_name", Layers[layer], "_hidden", "0"); c.Write(-1); });
            }
            Chunk(w, "RGBA", c =>
            {
                for (int i = 1; i <= 256; i++) // entry k is index k + 1; the 256th is unused
                {
                    Color32 col = i < 256 ? palette[i] : default;
                    c.Write(col.r); c.Write(col.g); c.Write(col.b); c.Write((byte)255);
                }
            });
            w.Flush();

            using var file2 = new BinaryWriter(File.Create(file));
            file2.Write(Encoding.ASCII.GetBytes("VOX "));
            file2.Write(150);
            file2.Write(Encoding.ASCII.GetBytes("MAIN"));
            file2.Write(0);
            file2.Write((int)body.Length);
            file2.Write(body.ToArray());
        }

        /// <summary>Pieces of at most 256 voxels a side, in MagicaVoxel's axes: (min corner, size, voxels from it).</summary>
        static List<(Vector3Int min, Vector3Int size, List<(Vector3Int, byte)> voxels)> Split(Dictionary<Vector3Int, byte> cells)
        {
            var lo = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
            foreach (Vector3Int g in cells.Keys) lo = Vector3Int.Min(lo, Vox(g));
            var groups = new Dictionary<Vector3Int, List<(Vector3Int, byte)>>();
            foreach (var pair in cells)
            {
                Vector3Int p = Vox(pair.Key);
                Vector3Int key = new Vector3Int((p.x - lo.x) / 256, (p.y - lo.y) / 256, (p.z - lo.z) / 256);
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<(Vector3Int, byte)>();
                list.Add((p, pair.Value));
            }
            var keys = new List<Vector3Int>(groups.Keys);
            keys.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y != b.y ? a.y.CompareTo(b.y) : a.z.CompareTo(b.z));
            var pieces = new List<(Vector3Int, Vector3Int, List<(Vector3Int, byte)>)>();
            foreach (Vector3Int key in keys)
            {
                var list = groups[key];
                Vector3Int mn = list[0].Item1, mx = mn;
                foreach (var (p, _) in list) { mn = Vector3Int.Min(mn, p); mx = Vector3Int.Max(mx, p); }
                var local = new List<(Vector3Int, byte)>(list.Count);
                foreach (var (p, c) in list) local.Add((p - mn, c));
                pieces.Add((mn, mx - mn + Vector3Int.one, local));
            }
            return pieces;
        }

        static void Chunk(BinaryWriter w, string id, Action<BinaryWriter> content)
        {
            var ms = new MemoryStream();
            var c = new BinaryWriter(ms);
            content(c);
            c.Flush();
            w.Write(Encoding.ASCII.GetBytes(id));
            w.Write((int)ms.Length);
            w.Write(0);
            w.Write(ms.ToArray());
        }

        static void Dict(BinaryWriter w, params string[] pairs)
        {
            w.Write(pairs.Length / 2);
            foreach (string s in pairs)
            {
                byte[] b = Encoding.UTF8.GetBytes(s);
                w.Write(b.Length);
                w.Write(b);
            }
        }
    }
}
#endif
