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
    /// A transformação do Druida (`correspondence` e `change` de preview_druida_bosque_v2.py): os voxels do
    /// aldeão, com a cara e a roupa dele, se reorganizam até virar o bicho, dos pés para cima, com um clarão
    /// verde no meio do caminho. Cada voxel do aldeão tem um par no bicho, achado partindo as duas nuvens ao
    /// meio, sempre no lado mais comprido, até sobrarem uns poucos. No caminho eles andam numa grade: um
    /// voxel por célula, então nenhum atravessa outro. A volta é a mesma, ao contrário.
    /// </summary>
    public sealed class BeastMorph
    {
        /// <summary>Quanto dura (segundos de tela em 1×).</summary>
        public const float Seconds = 1.48f;

        const int Side = Lattice.Side;
        const int TextureWide = 128, TextureHigh = 256, MaxVoxels = TextureWide * TextureHigh, MaxFaces = 60000;

        [StructLayout(LayoutKind.Sequential)]
        struct Corner
        {
            public float3 Position, Normal;
            public float2 Uv;
        }

        struct Pair
        {
            public float3 A, B;
            public float3 ColorA, ColorB;
        }

        readonly Mesh _mesh;
        readonly Texture2D _texture;
        readonly Material _material;
        NativeList<Pair> _pairs;
        JobHandle _pairing;
        NativeArray<int> _field;
        NativeList<int3> _cells;
        NativeList<float3> _colors;
        NativeList<Corner> _corners;

        public BeastMorph()
        {
            _mesh = new Mesh { name = "Transformação do Druida", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(MaxFaces * 4, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            var indices = new int[MaxFaces * 6];
            for (int f = 0; f < MaxFaces; f++)
            {
                int i = f * 6, v = f * 4;
                indices[i] = v; indices[i + 1] = v + 1; indices[i + 2] = v + 2; indices[i + 3] = v; indices[i + 4] = v + 2; indices[i + 5] = v + 3;
            }
            _mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
            _mesh.SetIndexBufferData(indices, 0, 0, indices.Length);
            _mesh.bounds = new Bounds(new Vector3(0f, 2f, 0f), Vector3.one * 8f);
            _texture = new Texture2D(TextureWide, TextureHigh, TextureFormat.RGBA32, false) { name = "Cores da transformação", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            _material = VoxArt.MaterialWith(_texture, "Transformação do Druida (runtime)");
            _pairs = new NativeList<Pair>(16384, Allocator.Persistent);
            _field = new NativeArray<int>(Side * Side * Side, Allocator.Persistent);
            _cells = new NativeList<int3>(16384, Allocator.Persistent);
            _colors = new NativeList<float3>(16384, Allocator.Persistent);
            _corners = new NativeList<Corner>(65536, Allocator.Persistent);
        }

        public void Dispose()
        {
            _pairing.Complete();
            if (_pairs.IsCreated) { _pairs.Dispose(); _field.Dispose(); _cells.Dispose(); _colors.Dispose(); _corners.Dispose(); }
            if (_mesh != null) Object.Destroy(_mesh);
            if (_texture != null) Object.Destroy(_texture);
            if (_material != null) Object.Destroy(_material);
        }

        // ------------------------------------------------------------------ os voxels de um modelo importado

        static readonly Dictionary<Mesh, (float3[] cells, byte[] colors)> s_solid = new Dictionary<Mesh, (float3[], byte[])>();

        /// <summary>As células cheias de um modelo (o centro em voxels, contado do pivô, e o índice da paleta), lidas
        /// da malha dele: cada face diz a célula de que é a pele; o miolo leva a cor da pele mais perto, embaixo.</summary>
        static (float3[] cells, byte[] colors) Solid(Mesh mesh)
        {
            if (s_solid.TryGetValue(mesh, out var known)) return known;
            Vector3[] v = mesh.vertices, n = mesh.normals;
            Vector2[] uv = mesh.uv;
            var skin = new Dictionary<int3, byte>();
            // O pivô pode cair entre dois voxels: as células têm todas a mesma fração.
            float3 fraction = v.Length > 0 ? math.frac(((float3)v[0] + (float3)v[2]) * 0.5f / VoxMesher.VoxelSize - (float3)n[0] * 0.5f + 1e-3f) : 0f;
            fraction = math.select(0f, 0.5f, math.abs(fraction - 0.5f) < 0.25f);
            int3 lo = int.MaxValue, hi = int.MinValue;
            for (int i = 0; i + 3 < v.Length; i += 4)
            {
                var c = (int3)math.round(((float3)v[i] + (float3)v[i + 2]) * 0.5f / VoxMesher.VoxelSize - (float3)n[i] * 0.5f - fraction);
                skin[c] = (byte)Mathf.FloorToInt(uv[i].x * 256f);
                lo = math.min(lo, c);
                hi = math.max(hi, c);
            }
            // O ar de fora, a partir da borda da caixa; o que ele não alcança é cheio.
            lo -= 1; hi += 1;
            int3 size = hi - lo + 1;
            var air = new bool[size.x * size.y * size.z];
            int At(int3 c) { int3 p = c - lo; return p.x + size.x * (p.y + size.y * p.z); }
            var open = new Stack<int3>();
            open.Push(lo);
            air[At(lo)] = true;
            while (open.Count > 0)
            {
                int3 c = open.Pop();
                for (int d = 0; d < 6; d++)
                {
                    int3 p = c;
                    p[d >> 1] += (d & 1) == 0 ? 1 : -1;
                    if (math.any(p < lo) || math.any(p > hi) || skin.ContainsKey(p) || air[At(p)]) continue;
                    air[At(p)] = true;
                    open.Push(p);
                }
            }
            var cells = new List<float3>();
            var colors = new List<byte>();
            for (int z = lo.z; z <= hi.z; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                byte last = 0;
                for (int y = lo.y; y <= hi.y; y++)
                {
                    var c = new int3(x, y, z);
                    if (air[At(c)]) continue;
                    if (skin.TryGetValue(c, out byte color)) last = color;
                    cells.Add((float3)c + fraction);
                    colors.Add(last);
                }
            }
            return s_solid[mesh] = (cells.ToArray(), colors.ToArray());
        }

        /// <summary>
        /// Prepara os pares: `person` são os pedaços do aldeão como seriam desenhados agora (`root` leva ao
        /// referencial dele), `beast` o corpo do bicho. O trabalho corre em segundo plano durante o gesto.
        /// </summary>
        public void Begin(List<(Mesh mesh, Matrix4x4 matrix, Texture2D palette)> person, Matrix4x4 root, RigBody beast)
        {
            _pairing.Complete();
            Matrix4x4 local = root.inverse;
            var a = new NativeList<float3>(8192, Allocator.TempJob);
            var ca = new NativeList<float3>(8192, Allocator.TempJob);
            foreach (var (mesh, matrix, palette) in person)
            {
                if (mesh == null) continue;
                Matrix4x4 m = local * matrix;
                Color32[] colors = VoxArt.Colors(palette);
                var (cells, index) = Solid(mesh);
                for (int i = 0; i < cells.Length; i++)
                {
                    a.Add((float3)m.MultiplyPoint3x4(cells[i] * VoxMesher.VoxelSize) / VoxMesher.VoxelSize);
                    Color32 c = colors[index[i]];
                    ca.Add(new float3(c.r, c.g, c.b));
                }
            }
            int4[] body = beast.Cells;
            var b = new NativeArray<float3>(body.Length, Allocator.TempJob);
            var cb = new NativeArray<float3>(body.Length, Allocator.TempJob);
            Color32[] own = VoxArt.Colors(null);
            for (int i = 0; i < body.Length; i++)
            {
                b[i] = body[i].xyz;
                Color32 c = own[body[i].w];
                cb[i] = new float3(c.r, c.g, c.b);
            }
            _pairs.Clear();
            _pairing = new Match { A = a, B = b, ColorA = ca, ColorB = cb, Pairs = _pairs }.Schedule();
            a.Dispose(_pairing);
            ca.Dispose(_pairing);
            JobHandle.ScheduleBatchedJobs();
        }

        /// <summary>Os voxels a caminho: u 0 é o aldeão, 1 é o bicho.</summary>
        public void Draw(float u, Matrix4x4 root)
        {
            _pairing.Complete();
            new Travel { Pairs = _pairs, U = u, Field = _field, Cells = _cells, Colors = _colors, Corners = _corners, Texture = _texture.GetRawTextureData<Color32>() }.Schedule().Complete();
            _texture.Apply(false, false);
            int n = math.min(_corners.Length, MaxFaces * 4);
            if (n == 0) return;
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;
            _mesh.SetVertexBufferData(_corners.AsArray(), 0, 0, n, 0, quiet);
            _mesh.SetSubMesh(0, new SubMeshDescriptor(0, n / 4 * 6), quiet);
            if (!Hearth.Voxels.ViewSlice.HidesThingAt(root.m13))
                Graphics.RenderMesh(new RenderParams(_material) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true }, _mesh, 0, root);
            if (ClipProbe.Recording)
            {
                var points = new Vector3[_cells.Length];
                for (int i = 0; i < points.Length; i++) points[i] = (float3)_cells[i] * VoxMesher.VoxelSize;
                ClipProbe.Frame.Add(new ClipProbe.Instance { Owner = ClipProbe.Owner, Path = "rigs/transformação", Matrix = root, Posed = points });
            }
            // A luz solta em volta.
            for (int k = 0; k < 46; k++)
            {
                float q = math.frac(k * 0.618f + u * 0.89f), angle = 2f * math.PI * (k * 0.388f + u), radius = 14f + 5f * math.sin(k);
                float size = math.sin(math.PI * u) * (1f + 0.6f * math.cos(k));
                if (size < 0.1f) continue;
                Vector3 p = root.MultiplyPoint3x4(new Vector3(radius * math.cos(angle), q * 35f, radius * math.sin(angle)) * VoxMesher.VoxelSize);
                CubeFx.Add(p, size * VoxMesher.VoxelSize, Light[k & 3], true);
            }
        }

        static readonly Color[] Light =
        {
            new Color(0.95f, 1.5f, 0.75f), new Color(0.65f, 1.35f, 1f), new Color(1.6f, 1.4f, 0.75f), new Color(1.1f, 1.7f, 1.4f),
        };

        // ------------------------------------------------------------------ as contas

        struct ByAxis : IComparer<int>
        {
            [ReadOnly] public NativeArray<float3> P;
            public int Axis;
            public int Compare(int a, int b)
            {
                int c = P[a][Axis].CompareTo(P[b][Axis]);
                return c != 0 ? c : a.CompareTo(b);
            }
        }

        /// <summary>A grade em volta do bicho. Classe à parte: o Burst compila os campos estáticos de quem ele toca,
        /// e os do BeastMorph são gerenciados.</summary>
        static class Lattice
        {
            public const int Side = 72;
            /// <summary>Onde fica o voxel (0, 0, 0).</summary>
            public static int3 Origin => new int3(36, 4, 36);
            public static int3 Direction(int d) => new int3(d == 0 ? 1 : d == 1 ? -1 : 0, d == 2 ? 1 : d == 3 ? -1 : 0, d == 4 ? 1 : d == 5 ? -1 : 0);
            public static int Slot(int3 c) { int3 p = c + Origin; return p.x + Side * (p.y + Side * p.z); }
            public static bool Holds(int3 c) => math.all(c + Origin >= 1) && math.all(c + Origin <= Side - 2);
        }

        [BurstCompile]
        struct Match : IJob
        {
            [ReadOnly] public NativeList<float3> A, ColorA;
            [ReadOnly, DeallocateOnJobCompletion] public NativeArray<float3> B, ColorB;
            public NativeList<Pair> Pairs;

            public void Execute()
            {
                NativeArray<float3> a = A.AsArray(), ca = ColorA.AsArray();
                var x = new NativeArray<int>(a.Length, Allocator.Temp);
                var y = new NativeArray<int>(B.Length, Allocator.Temp);
                for (int i = 0; i < x.Length; i++) x[i] = i;
                for (int i = 0; i < y.Length; i++) y[i] = i;
                var todo = new NativeList<int4>(64, Allocator.Temp);
                if (x.Length > 0 && y.Length > 0) todo.Add(new int4(0, x.Length, 0, y.Length));
                while (todo.Length > 0)
                {
                    int4 part = todo[todo.Length - 1];
                    todo.RemoveAt(todo.Length - 1);
                    int nx = part.y - part.x, ny = part.w - part.z;
                    if (math.min(nx, ny) <= 3)
                    {
                        int count = math.max(nx, ny);
                        for (int i = 0; i < count; i++)
                        {
                            int p = x[part.x + i * nx / count], q = y[part.z + i * ny / count];
                            Pairs.Add(new Pair { A = a[p], B = B[q], ColorA = ca[p], ColorB = ColorB[q] });
                        }
                        continue;
                    }
                    float3 spread = Spread(a, x, part.x, part.y) + Spread(B, y, part.z, part.w);
                    int axis = spread.x >= spread.y && spread.x >= spread.z ? 0 : spread.y >= spread.z ? 1 : 2;
                    x.GetSubArray(part.x, nx).Sort(new ByAxis { P = a, Axis = axis });
                    y.GetSubArray(part.z, ny).Sort(new ByAxis { P = B, Axis = axis });
                    int mx = part.x + nx / 2, my = part.z + ny / 2;
                    todo.Add(new int4(part.x, mx, part.z, my));
                    todo.Add(new int4(mx, part.y, my, part.w));
                }
            }

            static float3 Spread(NativeArray<float3> p, NativeArray<int> index, int from, int to)
            {
                float3 lo = float.MaxValue, hi = float.MinValue;
                for (int i = from; i < to; i++) { lo = math.min(lo, p[index[i]]); hi = math.max(hi, p[index[i]]); }
                return hi - lo;
            }
        }

        [BurstCompile]
        struct Travel : IJob
        {
            [ReadOnly] public NativeList<Pair> Pairs;
            public float U;
            public NativeArray<int> Field;
            public NativeList<int3> Cells;
            public NativeList<float3> Colors;
            public NativeList<Corner> Corners;
            public NativeArray<Color32> Texture;

            public void Execute()
            {
                for (int i = 0; i < Field.Length; i++) Field[i] = 0;
                Cells.Clear();
                Colors.Clear();
                Corners.Clear();
                for (int i = 0; i < Pairs.Length && Cells.Length < MaxVoxels; i++)
                {
                    Pair p = Pairs[i];
                    // Dos pés para cima.
                    float h = math.saturate(U * 1.28f - 0.28f * p.A.y / 42f);
                    h = h * h * (3f - 2f * h);
                    float3 at = math.lerp(p.A, p.B, h);
                    float swell = math.sin(h * math.PI);
                    at.y -= swell * math.min(3f, at.y * 0.2f);
                    at.z += swell * at.y * 0.22f;
                    float shine = math.exp(-math.lengthsq((h - 0.52f) / 0.13f)) * 0.44f;
                    float3 color = math.lerp(math.lerp(p.ColorA, p.ColorB, h), new float3(137f, 255f, 192f), shine);
                    int3 cell = (int3)math.round(at);
                    cell.y = math.max(cell.y, 0);
                    cell = math.clamp(cell, 1 - Lattice.Origin, Side - 2 - Lattice.Origin);
                    int slot = Lattice.Slot(cell);
                    // Dois no mesmo lugar: fica o último, como um voxel só.
                    if (Field[slot] > 0) { Colors[Field[slot] - 1] = color; continue; }
                    Cells.Add(cell);
                    Colors.Add(color);
                    Field[slot] = Cells.Length;
                }
                // As frestas do meio do caminho, com três vizinhos ou mais, se fecham.
                if (U > 0.06f && U < 0.94f)
                {
                    int moving = Cells.Length;
                    for (int i = 0; i < moving; i++)
                    for (int d = 0; d < 6; d++)
                    {
                        int3 c = Cells[i] + Lattice.Direction(d);
                        if (c.y < 0 || !Lattice.Holds(c) || Field[Lattice.Slot(c)] != 0 || Cells.Length >= MaxVoxels) continue;
                        int links = 0, from = 0;
                        for (int e = 0; e < 6; e++)
                        {
                            int f = Field[Lattice.Slot(c + Lattice.Direction(e))];
                            if (f > 0 && f <= moving) { links++; from = math.max(from, f); }
                        }
                        if (links < 3) continue;
                        Cells.Add(c);
                        Colors.Add(Colors[from - 1]);
                        Field[Lattice.Slot(c)] = Cells.Length;
                    }
                }
                for (int i = 0; i < Cells.Length; i++)
                {
                    float3 color = math.clamp(Colors[i], 0f, 255f);
                    Texture[i] = new Color32((byte)color.x, (byte)color.y, (byte)color.z, 255);
                    var uv = new float2((i % TextureWide + 0.5f) / TextureWide, (i / TextureWide + 0.5f) / TextureHigh);
                    for (int d = 0; d < 6; d++)
                    {
                        int3 n = Lattice.Direction(d);
                        if (Field[Lattice.Slot(Cells[i] + n)] != 0 || Corners.Length >= MaxFaces * 4) continue;
                        float3 normal = n, u = math.abs(normal.yzx), v = math.cross(normal, u), middle = (Cells[i] + normal * 0.5f) * VoxMesher.VoxelSize;
                        u *= 0.5f * VoxMesher.VoxelSize;
                        v *= 0.5f * VoxMesher.VoxelSize;
                        Corners.Add(new Corner { Position = middle - u - v, Normal = normal, Uv = uv });
                        Corners.Add(new Corner { Position = middle + u - v, Normal = normal, Uv = uv });
                        Corners.Add(new Corner { Position = middle + u + v, Normal = normal, Uv = uv });
                        Corners.Add(new Corner { Position = middle - u + v, Normal = normal, Uv = uv });
                    }
                }
            }
        }
    }
}
