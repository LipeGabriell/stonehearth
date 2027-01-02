using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Client
{
    /// <summary>
    /// Finds voxel art clipping through itself: while recording, every model VoxArt draws is
    /// noted with who drew it (a villager, a machine, ...), and Overlaps then counts, for each
    /// pair of models drawn in the same frame, the voxels of one whose centre lies inside a voxel
    /// of the other (half a voxel or more of overlap). For tests: the animations are checked
    /// exactly as they are drawn.
    /// </summary>
    public static class ClipProbe
    {
        public static bool Recording;
        /// <summary>Who is drawing now; the draw systems set it before each thing they draw.</summary>
        public static string Owner = "";

        public struct Instance
        {
            public string Owner, Path;
            public Matrix4x4 Matrix;
            /// <summary>Um corpo de juntas macias (Rig): os voxels dele nesta pose (blocos, no referencial de
            /// Matrix), porque não há um .vox a girar inteiro. Null: um modelo comum.</summary>
            public Vector3[] Posed;
            /// <summary>Do corpo consigo mesmo: faces viradas do avesso numa junta e voxels de lugares distantes
            /// que se encontraram, e um exemplo. Zero: nada entra em nada.</summary>
            public int Folds;
            public string Fold;
        }

        public struct Hit
        {
            public string OwnerA, PathA, OwnerB, PathB;
            public int Voxels;
            /// <summary>One clipping voxel of the model it belongs to, counted from its pivot (as in Tools/voxart).</summary>
            public Vector3Int Where;
            public string WhereModel;
            public override string ToString() => $"{OwnerA} {PathA} x {OwnerB} {PathB}: {Voxels} voxels (e.g. {WhereModel} {Where})";
        }

        public static readonly List<Instance> Frame = new List<Instance>();

        internal static void Note(string path, Matrix4x4 matrix)
        {
            if (!Recording || path == null) return;
            Frame.Add(new Instance { Owner = Owner, Path = path, Matrix = matrix });
        }

        /// <summary>Um corpo de juntas macias, na pose em que foi desenhado.</summary>
        internal static void NoteBody(string path, Matrix4x4 matrix, RigBody body, Bone[] bones, float floor)
        {
            var at = new Dictionary<int3, (float3 sum, int n)>();
            int folds = 0;
            string example = null;
            for (int f = 0; f < body.Faces; f++)
            {
                int v = f * 4;
                float3 out0 = RigBody.Normal(body.Direction[f]);
                float3 middle = (body.Corners[v] + body.Corners[v + 2]) * 0.5f - out0 * 0.5f, posed = 0f, normal = 0f;
                for (int k = 0; k < 4; k++)
                {
                    RigBody.Weights4 w = body.Weights[v + k];
                    void Add(byte bone, byte weight)
                    {
                        if (weight == 0) return;
                        posed += bones[bone].At(middle) * (weight / 1020f);
                        normal += math.mul(bones[bone].R, out0) * (weight / 1020f);
                    }
                    Add(w.B0, w.W0); Add(w.B1, w.W1); Add(w.B2, w.W2); Add(w.B3, w.W3);
                }
                float3 a = body.Pose(v, bones), b = body.Pose(v + 1, bones), c = body.Pose(v + 2, bones), d = body.Pose(v + 3, bones);
                float3 face = math.cross(c - a, d - b);
                if ((body.Direction[f] & 1) == 1) face = -face;
                var cell = (int3)math.round(middle);
                if (math.dot(math.normalizesafe(face), math.normalizesafe(normal)) < 0.02f) { folds++; example ??= $"a face {cell} do avesso"; }
                posed.y = math.max(posed.y, floor + 0.5f);
                at.TryGetValue(cell, out var sum);
                at[cell] = (sum.sum + posed, sum.n + 1);
            }
            // Voxels de lugares distantes do corpo no mesmo lugar (os vizinhos de uma junta só se apertam).
            var points = new Vector3[at.Count];
            var grid = new Dictionary<int3, List<(int3 cell, float3 p)>>();
            int i = 0;
            foreach (var pair in at)
            {
                float3 p = pair.Value.sum / pair.Value.n;
                points[i++] = p * VoxMesher.VoxelSize;
                var key = (int3)math.floor(p);
                if (p.y > floor + 1f)
                    for (int k = 0; k < 27; k++)
                        if (grid.TryGetValue(key + new int3(k % 3 - 1, k / 3 % 3 - 1, k / 9 - 1), out var near))
                            foreach (var (cell, q) in near)
                                if (math.cmax(math.abs(cell - pair.Key)) > 4 && math.cmax(math.abs(q - p)) < 0.5f) { folds++; example ??= $"{cell} em {pair.Key}"; }
                if (!grid.TryGetValue(key, out var here)) grid[key] = here = new List<(int3, float3)>();
                here.Add((pair.Key, p));
            }
            Frame.Add(new Instance { Owner = Owner, Path = path, Matrix = matrix, Posed = points, Folds = folds, Fold = example });
        }

        /// <summary>As asas do dragão (uma malha, sem voxels): quatro pontos de cada face (o verso da membrana é o mesmo lugar), menos os das juntas,
        /// que entram na pele do corpo de propósito.</summary>
        internal static void NoteWings(string path, Matrix4x4 matrix, in WingPose wing, Bone chest, float floor)
        {
            var corners = new float3[DragonWings.Faces * 4];
            DragonWings.Build(wing, corners);
            var points = new List<Vector3>(DragonWings.Faces * 4);
            for (int v = 0; v < corners.Length; v += 4)
            for (int k = 0; k < 4; k++)
            {
                if (DragonWings.IsBack(v / 4)) break;
                float a = (k & 1) * 0.5f + 0.25f, b = (k >> 1) * 0.5f + 0.25f;
                float3 p = math.lerp(math.lerp(corners[v], corners[v + 1], a), math.lerp(corners[v + 3], corners[v + 2], a), b);
                if (DragonWings.AtJoint(p)) continue;
                p = chest.At(p);
                p.y = math.max(p.y, floor + 0.5f);
                points.Add(p * VoxMesher.VoxelSize);
            }
            Frame.Add(new Instance { Owner = Owner, Path = path, Matrix = matrix, Posed = points.ToArray() });
        }

        class Model
        {
            public HashSet<Vector3Int> Cells;
            public Vector3 Pivot;
            public Vector3[] Centres; // voxel centres, in blocks, model space
            public Bounds Bounds;
        }

        static readonly Dictionary<string, Model> s_models = new Dictionary<string, Model>();

        static Model Load(string path)
        {
            if (s_models.TryGetValue(path, out Model m)) return m;
            string file = Path.Combine(Application.dataPath, "Game/Client/Resources/Vox", path + ".vox");
            if (!File.Exists(file)) { s_models[path] = null; return null; }
            VoxMesher.Voxels v = VoxMesher.Read(File.ReadAllBytes(file));
            m = new Model { Cells = new HashSet<Vector3Int>(v.Cells.Keys), Pivot = v.Pivot };
            m.Centres = new Vector3[m.Cells.Count];
            int i = 0;
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (Vector3Int c in m.Cells)
            {
                Vector3 p = ((Vector3)c - v.Pivot) * VoxMesher.VoxelSize;
                m.Centres[i++] = p;
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            m.Bounds = new Bounds((min + max) * 0.5f, max - min + Vector3.one * VoxMesher.VoxelSize);
            s_models[path] = m;
            return m;
        }

        static Model Load(in Instance inst)
        {
            if (inst.Posed == null) return Load(inst.Path);
            var m = new Model { Cells = new HashSet<Vector3Int>(), Centres = inst.Posed };
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            foreach (Vector3 p in inst.Posed)
            {
                Vector3 v = p / VoxMesher.VoxelSize;
                m.Cells.Add(new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z)));
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            m.Bounds = new Bounds((min + max) * 0.5f, max - min + Vector3.one * VoxMesher.VoxelSize);
            return m;
        }

        static Bounds WorldBounds(Model m, Matrix4x4 matrix)
        {
            Bounds b = new Bounds(matrix.MultiplyPoint3x4(m.Bounds.center), Vector3.zero);
            Vector3 e = m.Bounds.extents;
            for (int k = 0; k < 8; k++)
                b.Encapsulate(matrix.MultiplyPoint3x4(m.Bounds.center + Vector3.Scale(e, new Vector3((k & 1) * 2 - 1, (k >> 1 & 1) * 2 - 1, (k >> 2 & 1) * 2 - 1))));
            return b;
        }

        /// <summary>Voxels of a lying inside voxels of b.</summary>
        static int Inside(Model a, Matrix4x4 ma, Model b, Matrix4x4 mb, out Vector3Int where)
        {
            Matrix4x4 toB = mb.inverse * ma;
            int count = 0;
            where = default;
            foreach (Vector3 p in a.Centres)
            {
                Vector3 q = toB.MultiplyPoint3x4(p) / VoxMesher.VoxelSize + b.Pivot;
                if (b.Cells.Contains(new Vector3Int(Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y), Mathf.RoundToInt(q.z))))
                {
                    if (count == 0)
                    {
                        Vector3 own = p / VoxMesher.VoxelSize; // from the pivot, as the art scripts number voxels
                        where = new Vector3Int(Mathf.RoundToInt(own.x), Mathf.RoundToInt(own.y), Mathf.RoundToInt(own.z));
                    }
                    count++;
                }
            }
            return count;
        }

        /// <summary>
        /// Voxels of a drawn model whose centre lies in a grid block that is not allowed (a block of
        /// terrain, or a block outside the object's own footprint). A centre on a block face counts
        /// as inside either block: the art's outer layer of voxels sits on its block's faces.
        /// </summary>
        public static int Outside(Instance inst, System.Func<Vector3Int, bool> allowed, out Vector3Int where)
        {
            where = default;
            Model m = Load(inst);
            if (m == null) return 0;
            int count = 0;
            foreach (Vector3 p in m.Centres)
            {
                Vector3 c = inst.Matrix.MultiplyPoint3x4(p);
                bool ok = false;
                for (int k = 0; k < 8 && !ok; k++)
                {
                    var block = new Vector3Int(
                        Mathf.FloorToInt(c.x + ((k & 1) == 0 ? -0.01f : 0.01f)),
                        Mathf.FloorToInt(c.y + ((k & 2) == 0 ? -0.01f : 0.01f)),
                        Mathf.FloorToInt(c.z + ((k & 4) == 0 ? -0.01f : 0.01f)));
                    ok = allowed(block);
                }
                if (ok) continue;
                if (count == 0)
                {
                    Vector3 own = p / VoxMesher.VoxelSize;
                    where = new Vector3Int(Mathf.RoundToInt(own.x), Mathf.RoundToInt(own.y), Mathf.RoundToInt(own.z));
                }
                count++;
            }
            return count;
        }

        /// <summary>As peças do quadro de quem veste um destes torsos, com a matriz de cada uma: Tools/voxart/atravessa.py refaz
        /// a conta sem o Unity, para ajustar uma roupa e ver na hora o que ainda encosta.</summary>
        public static void Dump(System.Text.StringBuilder to, string when, System.Predicate<string> torso)
        {
            var wearers = new HashSet<string>();
            foreach (Instance i in Frame) if (i.Posed == null && torso(i.Path)) wearers.Add(i.Owner);
            foreach (string owner in wearers)
            {
                to.Append("# ").Append(owner).Append(' ').Append(when).Append('\n');
                foreach (Instance i in Frame)
                {
                    if (i.Owner != owner || i.Posed != null) continue;
                    to.Append(i.Path);
                    for (int r = 0; r < 3; r++)
                        for (int c = 0; c < 4; c++) to.Append(' ').Append(i.Matrix[r, c].ToString("0.#####", System.Globalization.CultureInfo.InvariantCulture));
                    to.Append('\n');
                }
            }
        }

        /// <summary>Every pair of the frame's models that clip, among the pairs <paramref name="consider"/> accepts.</summary>
        public static List<Hit> Overlaps(List<Instance> frame, System.Func<Instance, Instance, bool> consider)
        {
            var hits = new List<Hit>();
            var models = new Model[frame.Count];
            var bounds = new Bounds[frame.Count];
            for (int i = 0; i < frame.Count; i++)
            {
                models[i] = Load(frame[i]);
                if (models[i] != null) bounds[i] = WorldBounds(models[i], frame[i].Matrix);
            }
            for (int i = 0; i < frame.Count; i++)
            for (int j = i + 1; j < frame.Count; j++)
            {
                if (models[i] == null || models[j] == null || !bounds[i].Intersects(bounds[j])) continue;
                if (!consider(frame[i], frame[j])) continue;
                int ab = Inside(models[i], frame[i].Matrix, models[j], frame[j].Matrix, out Vector3Int wa);
                int ba = Inside(models[j], frame[j].Matrix, models[i], frame[i].Matrix, out Vector3Int wb);
                if (ab + ba > 0)
                    hits.Add(new Hit
                    {
                        OwnerA = frame[i].Owner, PathA = frame[i].Path, OwnerB = frame[j].Owner, PathB = frame[j].Path,
                        Voxels = Mathf.Max(ab, ba), Where = ab > 0 ? wa : wb, WhereModel = ab > 0 ? frame[i].Path : frame[j].Path,
                    });
            }
            return hits;
        }
    }
}
