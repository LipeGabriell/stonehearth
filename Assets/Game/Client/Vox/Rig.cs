using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Client
{
    /// <summary>
    /// Desenha os corpos de juntas macias (RigBody) e as asas do dragão: uma malha por bicho, com os cantos
    /// refeitos em Burst quando a pose muda, no mesmo material, paleta e sombras dos modelos de voxel
    /// (VoxArt). As cores e os índices não mudam. Na pausa nada é refeito.
    /// </summary>
    public static class Rig
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Corner
        {
            public float3 Position, Normal;
        }

        /// <summary>O corpo em memória do Burst, um por modelo.</summary>
        sealed class Shape
        {
            public RigBody Body;
            /// <summary>Os cantos sem repetição (cada um é de umas quatro faces): o lugar em repouso e os ossos.</summary>
            public NativeArray<float3> Rest;
            public NativeArray<RigBody.Weights4> Weights;
            /// <summary>Qual deles é cada canto de face.</summary>
            public NativeArray<int> Point;
            public NativeArray<byte> Direction;
            public NativeArray<float3> Placed;
        }

        /// <summary>A malha de um bicho desenhado.</summary>
        sealed class Copy
        {
            public Mesh Mesh;
            public NativeArray<Corner> Corners;
            public NativeArray<Bone> Bones;
            public float Floor;
            public WingPose Wing;
            public bool Ready;
        }

        static readonly Dictionary<string, Shape> s_shapes = new Dictionary<string, Shape>();
        static readonly Dictionary<(string, int, bool), Copy> s_copies = new Dictionary<(string, int, bool), Copy>();
        static readonly byte[][] s_wingPaint = new byte[2][];
        static bool s_hooked;

        /// <summary>Sem chão (no ar): nenhum canto é segurado.</summary>
        public const float NoFloor = -1e6f;
        /// <summary>A sola (a face de baixo do voxel y 0): em terra, o que desceria mais que isto encosta no chão.</summary>
        public const float Floor = -0.5f;

        static void Hook()
        {
            if (s_hooked) return;
            s_hooked = true;
            AppDomain.CurrentDomain.DomainUnload += (_, _) => Release();
            Application.quitting += Release;
        }

        static void Release()
        {
            foreach (Shape s in s_shapes.Values)
                if (s != null && s.Rest.IsCreated) { s.Rest.Dispose(); s.Weights.Dispose(); s.Point.Dispose(); s.Direction.Dispose(); s.Placed.Dispose(); }
            foreach (Copy c in s_copies.Values)
            {
                if (c.Corners.IsCreated) c.Corners.Dispose();
                if (c.Bones.IsCreated) c.Bones.Dispose();
            }
            s_shapes.Clear();
            s_copies.Clear();
        }

        /// <summary>O corpo de um modelo de Resources/Vox/rigs (null, com um aviso, se falta).</summary>
        public static RigBody Body(string name) => ShapeOf(name)?.Body;

        static Shape ShapeOf(string name)
        {
            if (s_shapes.TryGetValue(name, out Shape s)) return s;
            Hook();
            TextAsset file = Resources.Load<TextAsset>("Vox/rigs/" + name);
            if (file == null)
            {
                Debug.LogWarning($"Falta o corpo Resources/Vox/rigs/{name}.bytes.");
                return s_shapes[name] = null;
            }
            RigBody body = RigBody.Read(file.bytes);
            Resources.UnloadAsset(file);
            var known = new Dictionary<(float3, RigBody.Weights4), int>();
            var rest = new List<float3>();
            var weights = new List<RigBody.Weights4>();
            var point = new int[body.Corners.Length];
            for (int i = 0; i < point.Length; i++)
            {
                var key = (body.Corners[i], body.Weights[i]);
                if (!known.TryGetValue(key, out point[i]))
                {
                    known[key] = point[i] = rest.Count;
                    rest.Add(key.Item1);
                    weights.Add(key.Item2);
                }
            }
            s = new Shape
            {
                Body = body, Rest = new NativeArray<float3>(rest.ToArray(), Allocator.Persistent), Weights = new NativeArray<RigBody.Weights4>(weights.ToArray(), Allocator.Persistent),
                Point = new NativeArray<int>(point, Allocator.Persistent), Direction = new NativeArray<byte>(body.Direction, Allocator.Persistent),
                Placed = new NativeArray<float3>(rest.Count, Allocator.Persistent),
            };
            return s_shapes[name] = s;
        }

        /// <summary>A cor, a sombra dos cantos e os dois triângulos de uma face.</summary>
        internal static void Face(int f, byte color, byte shade, bool flipped, Vector2[] uvs, int[] indices)
        {
            int a0 = shade & 3, a1 = shade >> 2 & 3, a2 = shade >> 4 & 3, a3 = shade >> 6 & 3, v = f * 4, i = f * 6;
            float u = (color + 0.5f) / 256f;
            for (int k = 0; k < 4; k++) uvs[v + k] = new Vector2(u, ((shade >> (2 * k) & 3) + 0.5f) / VoxMesher.AoLevels);
            // A diagonal do VoxMesher, a que deixa a sombra dos cantos igual.
            int s = a0 + a2 < a1 + a3 ? 1 : 0;
            int p = v + s, q = v + (1 + s) % 4, r = v + (2 + s) % 4, t = v + (3 + s) % 4;
            indices[i] = p; indices[i + 1] = flipped ? r : q; indices[i + 2] = flipped ? q : r;
            indices[i + 3] = p; indices[i + 4] = flipped ? t : r; indices[i + 5] = flipped ? r : t;
        }

        static Copy Make(string name, int faces, int bones, Func<int, (byte color, byte shade, bool flipped)> look)
        {
            Hook();
            int n = faces * 4;
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(n,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3, 0),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 1));
            var uvs = new Vector2[n];
            var indices = new int[faces * 6];
            for (int f = 0; f < faces; f++)
            {
                var (color, shade, flipped) = look(f);
                Face(f, color, shade, flipped, uvs, indices);
            }
            mesh.SetVertexBufferData(uvs, 0, 0, n, 1);
            mesh.indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            return new Copy { Mesh = mesh, Corners = new NativeArray<Corner>(n, Allocator.Persistent), Bones = new NativeArray<Bone>(bones, Allocator.Persistent) };
        }

        static bool Same(NativeArray<Bone> a, Bone[] b)
        {
            for (int i = 0; i < a.Length; i++)
                if (!a[i].O.Equals(b[i].O) || !a[i].R.Equals(b[i].R)) return false;
            return true;
        }

        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        /// <summary>
        /// Um corpo na pose dos `bones`. `who` separa os que aparecem no mesmo quadro; `other` usa a segunda
        /// tinta (o dragão errante); `palette`, outras cores (o lobo-espírito); `floor` é a altura (voxels) que nenhum canto passa para baixo.
        /// </summary>
        public static void Draw(string name, Bone[] bones, Matrix4x4 root, int who, bool other = false, float floor = NoFloor, Texture2D palette = null)
        {
            Shape shape = ShapeOf(name);
            if (shape == null || !VoxArt.Ready) return;
            if (!s_copies.TryGetValue((name, who, other), out Copy copy) || copy.Mesh == null)
            {
                RigBody b = shape.Body;
                s_copies[(name, who, other)] = copy = Make(name, b.Faces, b.Bones, f => (other ? b.Other[f] : b.Color[f], b.Shade[f], (b.Direction[f] & 1) == 1));
            }
            if (!copy.Ready || copy.Floor != floor || !Same(copy.Bones, bones))
            {
                copy.Ready = true;
                copy.Floor = floor;
                for (int i = 0; i < copy.Bones.Length; i++) copy.Bones[i] = bones[i];
                JobHandle placed = new Place { Rest = shape.Rest, Weights = shape.Weights, Bones = copy.Bones, Floor = floor, Out = shape.Placed }.Schedule(shape.Rest.Length, 1024);
                new Skin { Placed = shape.Placed, Point = shape.Point, Direction = shape.Direction, Out = copy.Corners }.Schedule(shape.Body.Faces, 1024, placed).Complete();
                copy.Mesh.SetVertexBufferData(copy.Corners, 0, 0, copy.Corners.Length, 0, Quiet);
                copy.Mesh.bounds = Bounds(copy.Corners);
            }
            VoxArt.Draw(copy.Mesh, root, palette);
            if (ClipProbe.Recording) ClipProbe.NoteBody("rigs/" + name, root, shape.Body, bones, floor);
        }

        /// <summary>As duas asas do dragão, presas no peito.</summary>
        public static void DrawWings(in WingPose wing, Bone chest, Matrix4x4 root, int who, bool wanderer, float floor = NoFloor)
        {
            if (!VoxArt.Ready) return;
            if (!s_copies.TryGetValue(("wings", who, wanderer), out Copy copy) || copy.Mesh == null)
            {
                byte[] paint = s_wingPaint[wanderer ? 1 : 0] ??= DragonWings.Paint(wanderer);
                s_copies[("wings", who, wanderer)] = copy = Make("wings", DragonWings.Faces, 1, f => (paint[f], (byte)255, false));
            }
            if (!copy.Ready || copy.Floor != floor || !copy.Bones[0].O.Equals(chest.O) || !copy.Bones[0].R.Equals(chest.R) || !copy.Wing.Equals(wing))
            {
                copy.Ready = true;
                copy.Floor = floor;
                copy.Bones[0] = chest;
                copy.Wing = wing;
                new Wings { Wing = wing, Chest = chest, Floor = floor, Out = copy.Corners }.Schedule().Complete();
                copy.Mesh.SetVertexBufferData(copy.Corners, 0, 0, copy.Corners.Length, 0, Quiet);
                copy.Mesh.bounds = Bounds(copy.Corners);
            }
            VoxArt.Draw(copy.Mesh, root);
            if (ClipProbe.Recording) ClipProbe.NoteWings("rigs/wings", root, wing, chest, floor);
        }

        /// <summary>A caixa do que está desenhado, por uma amostra dos cantos, com folga.</summary>
        static Bounds Bounds(NativeArray<Corner> corners)
        {
            float3 lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < corners.Length; i += 97)
            {
                lo = math.min(lo, corners[i].Position);
                hi = math.max(hi, corners[i].Position);
            }
            return new Bounds((lo + hi) * 0.5f, hi - lo + 1f);
        }

        /// <summary>Cada canto no lugar dele na pose.</summary>
        [BurstCompile]
        struct Place : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float3> Rest;
            [ReadOnly] public NativeArray<RigBody.Weights4> Weights;
            [ReadOnly] public NativeArray<Bone> Bones;
            public float Floor;
            [WriteOnly] public NativeArray<float3> Out;

            public void Execute(int corner)
            {
                RigBody.Weights4 w = Weights[corner];
                float3 p = Rest[corner];
                float3 at = Bones[w.B0].At(p) * w.W0;
                if (w.W1 > 0) at += Bones[w.B1].At(p) * w.W1;
                if (w.W2 > 0) at += Bones[w.B2].At(p) * w.W2;
                if (w.W3 > 0) at += Bones[w.B3].At(p) * w.W3;
                at /= 255f;
                at.y = math.max(at.y, Floor);
                Out[corner] = at;
            }
        }

        /// <summary>As faces: os quatro cantos e a normal da face como ela ficou.</summary>
        [BurstCompile]
        struct Skin : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float3> Placed;
            [ReadOnly] public NativeArray<int> Point;
            [ReadOnly] public NativeArray<byte> Direction;
            [NativeDisableParallelForRestriction, WriteOnly] public NativeArray<Corner> Out;

            public void Execute(int face)
            {
                int v = face * 4;
                float3 a = Placed[Point[v]], b = Placed[Point[v + 1]], c = Placed[Point[v + 2]], d = Placed[Point[v + 3]];
                float3 n = math.cross(c - a, d - b);
                if ((Direction[face] & 1) == 1) n = -n;
                n = math.normalizesafe(n, new float3(0f, 1f, 0f));
                Out[v] = new Corner { Position = a * VoxMesher.VoxelSize, Normal = n };
                Out[v + 1] = new Corner { Position = b * VoxMesher.VoxelSize, Normal = n };
                Out[v + 2] = new Corner { Position = c * VoxMesher.VoxelSize, Normal = n };
                Out[v + 3] = new Corner { Position = d * VoxMesher.VoxelSize, Normal = n };
            }
        }

        [BurstCompile]
        struct Wings : IJob
        {
            public WingPose Wing;
            public Bone Chest;
            public float Floor;
            [WriteOnly] public NativeArray<Corner> Out;

            public void Execute()
            {
                var at = new NativeArray<float3>(DragonWings.Faces * 4, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                DragonWings.Build(Wing, at.AsSpan());
                for (int i = 0; i < at.Length; i++)
                {
                    float3 p = Chest.At(at[i]);
                    p.y = math.max(p.y, Floor);
                    at[i] = p;
                }
                for (int v = 0; v < at.Length; v += 4)
                {
                    float3 n = math.normalizesafe(math.cross(at[v + 2] - at[v], at[v + 3] - at[v + 1]), new float3(0f, 1f, 0f));
                    for (int k = 0; k < 4; k++) Out[v + k] = new Corner { Position = at[v + k] * VoxMesher.VoxelSize, Normal = n };
                }
                at.Dispose();
            }
        }
    }
}
