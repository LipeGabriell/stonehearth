using System.Collections.Generic;
using System.IO;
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
            Model m = Load(inst.Path);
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

        /// <summary>Every pair of the frame's models that clip, among the pairs <paramref name="consider"/> accepts.</summary>
        public static List<Hit> Overlaps(List<Instance> frame, System.Func<Instance, Instance, bool> consider)
        {
            var hits = new List<Hit>();
            var models = new Model[frame.Count];
            var bounds = new Bounds[frame.Count];
            for (int i = 0; i < frame.Count; i++)
            {
                models[i] = Load(frame[i].Path);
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
