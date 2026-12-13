using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Voxels
{
    /// <summary>
    /// Water surface of one subchunk, from a padded copy of its water amounts and solidity.
    /// A cell's top sits at amount / Water.Max of the voxel. Faces exist only where water meets
    /// open space: the top when nothing is above, the bottom when open air is below, and a side
    /// strip from the neighbour's level up to this cell's level. Faces with the same levels merge
    /// into larger rectangles; partial-height side strips never merge vertically.
    /// </summary>
    public static class WaterMesher
    {
        public static int PaddedIndex(int3 p, int3 size) => GreedyMesher.PaddedIndex(p, size);

        public static void Build(NativeArray<byte> amounts, NativeArray<bool> open, int3 size, float2 uv,
            NativeList<VoxelVertex> vertices, NativeList<uint> indices) => Build(amounts, open, default, size, uv, vertices, indices);

        /// <summary>As above, with how dark each cell's water is (padded, optional: water under the
        /// ground, in a cave), carried in the whole part of the u as the terrain's is.</summary>
        public static void Build(NativeArray<byte> amounts, NativeArray<bool> open, NativeArray<byte> dark, int3 size, float2 uv,
            NativeList<VoxelVertex> vertices, NativeList<uint> indices)
        {
            bool anyDark = dark.IsCreated;
            int maxLayer = math.max(size.x * size.y, math.max(size.y * size.z, size.x * size.z));
            var mask = new NativeArray<int>(maxLayer, Allocator.Temp);
            const int Full = Water.Max;

            for (int d = 0; d < 3; d++)
            {
                int u = (d + 1) % 3;
                int v = (d + 2) % 3;
                int uSize = size[u];
                int vSize = size[v];

                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    int3 step = int3.zero;
                    step[d] = sign;

                    for (int layer = 0; layer < size[d]; layer++)
                    {
                        // Key = own amount * 256 + neighbour amount, or 0 for no face.
                        for (int j = 0; j < vSize; j++)
                        for (int i = 0; i < uSize; i++)
                        {
                            int3 p = int3.zero;
                            p[d] = layer;
                            p[u] = i;
                            p[v] = j;
                            int a = amounts[PaddedIndex(p, size)];
                            int key = 0;
                            if (a > 0)
                            {
                                int3 q = p + step;
                                int qi = PaddedIndex(q, size);
                                int n = amounts[qi];
                                bool qOpen = open[qi];
                                if (d == 1 && sign > 0)
                                    key = n == 0 && qOpen ? a * 256 : 0;                // top
                                else if (d == 1)
                                    key = n == 0 && qOpen ? a * 256 : 0;                // bottom
                                else
                                    key = qOpen && n < a ? a * 256 + n : 0;              // side strip
                            }
                            if (key != 0 && anyDark) key |= dark[PaddedIndex(p, size)] << 20;
                            mask[i + j * uSize] = key;
                        }

                        for (int j = 0; j < vSize; j++)
                        for (int i = 0; i < uSize;)
                        {
                            int key = mask[i + j * uSize];
                            if (key == 0) { i++; continue; }
                            int darkness = (key >> 20) & 3;
                            int a = (key & 0xFFFFF) / 256;
                            int n = (key & 0xFFFFF) % 256;
                            // Side strips of partial water cannot stack: each sits on its own voxel.
                            bool verticalAxisIsV = d != 1 && v == 1;
                            bool verticalAxisIsU = d != 1 && u == 1;
                            bool stackable = a == Full && n == 0;

                            int w = 1;
                            while (i + w < uSize && mask[i + w + j * uSize] == key && (stackable || !verticalAxisIsU)) w++;
                            int h = 1;
                            bool grow = stackable || !verticalAxisIsV;
                            while (grow && j + h < vSize)
                            {
                                for (int k = 0; k < w; k++)
                                {
                                    if (mask[i + k + (j + h) * uSize] != key) { grow = false; break; }
                                }
                                if (grow) h++;
                            }

                            Emit(d, u, v, sign, layer, i, j, w, h, a, n, uv + new float2(darkness, 0f), vertices, indices);
                            for (int dj = 0; dj < h; dj++)
                            for (int di = 0; di < w; di++)
                                mask[i + di + (j + dj) * uSize] = 0;
                            i += w;
                        }
                    }
                }
            }
        }

        static void Emit(int d, int u, int v, int sign, int layer, int i, int j, int w, int h, int a, int n, float2 uv,
            NativeList<VoxelVertex> vertices, NativeList<uint> indices)
        {
            float top = a / (float)Water.Max;
            float bottom = n / (float)Water.Max;

            float3 origin = float3.zero;
            origin[d] = d == 1 ? (sign > 0 ? layer + top : layer) : (sign > 0 ? layer + 1 : layer);
            origin[u] = i;
            origin[v] = j;
            float3 du = float3.zero;
            du[u] = w;
            float3 dv = float3.zero;
            dv[v] = h;

            // Side strips span from the neighbour's level to this cell's level.
            if (d != 1)
            {
                if (u == 1) { origin[u] = i + bottom; du[u] = (w - 1) + top - bottom; }
                if (v == 1) { origin[v] = j + bottom; dv[v] = (h - 1) + top - bottom; }
            }

            float3 normal = float3.zero;
            normal[d] = sign;
            uint first = (uint)vertices.Length;
            vertices.Add(new VoxelVertex { Position = origin, Normal = normal, Uv = uv });
            vertices.Add(new VoxelVertex { Position = origin + du, Normal = normal, Uv = uv });
            vertices.Add(new VoxelVertex { Position = origin + du + dv, Normal = normal, Uv = uv });
            vertices.Add(new VoxelVertex { Position = origin + dv, Normal = normal, Uv = uv });
            if (sign > 0)
            {
                indices.Add(first); indices.Add(first + 1); indices.Add(first + 2);
                indices.Add(first); indices.Add(first + 2); indices.Add(first + 3);
            }
            else
            {
                indices.Add(first); indices.Add(first + 2); indices.Add(first + 1);
                indices.Add(first); indices.Add(first + 3); indices.Add(first + 2);
            }
        }
    }

    /// <summary>Builds the water meshes of a batch of subchunks, reading face neighbours across borders.</summary>
    [BurstCompile]
    public struct SubchunkWaterMeshJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Entity> Entities;
        [ReadOnly] public NativeArray<int3> Coords;
        [ReadOnly] public BufferLookup<VoxelCell> Cells;
        [ReadOnly] public BufferLookup<WaterCell> Water;
        [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
        [ReadOnly] public BlobAssetReference<BlockDefinitionsBlob> Blocks;
        [ReadOnly] public NativeArray<VertexAttributeDescriptor> Layout;
        public Mesh.MeshDataArray Output;
        public VoxelWorldConfig Config;
        public float2 Uv;
        /// <summary>Highest voxel y drawn (see <see cref="ViewSlice"/>).</summary>
        public int SliceY;

        public void Execute(int index)
        {
            int3 size = Config.SubchunkSize;
            int3 coord = Coords[index];
            int3 ps = size + 2;
            var amounts = new NativeArray<byte>(ps.x * ps.y * ps.z, Allocator.Temp);
            var open = new NativeArray<bool>(ps.x * ps.y * ps.z, Allocator.Temp);

            // Interior and the six face neighbours (unloaded neighbours count as open and dry).
            for (int y = -1; y <= size.y; y++)
            for (int z = -1; z <= size.z; z++)
            for (int x = -1; x <= size.x; x++)
            {
                var p = new int3(x, y, z);
                int outside = (x < 0 || x >= size.x ? 1 : 0) + (y < 0 || y >= size.y ? 1 : 0) + (z < 0 || z >= size.z ? 1 : 0);
                if (outside > 1) continue; // edges and corners are never read
                int pi = WaterMesher.PaddedIndex(p, size);
                if ((long)coord.y * size.y + p.y > SliceY)
                {
                    open[pi] = true; // above the cut: as if empty
                    continue;
                }
                int3 sub = coord + VoxelMath.FloorDiv(p, size);
                if (!Loaded.TryGetValue(sub, out Entity e))
                {
                    open[pi] = true;
                    continue;
                }
                int3 local = p - VoxelMath.FloorDiv(p, size) * size;
                int li = VoxelMath.LocalIndex(local, size);
                ushort block = Cells[e][li].Block;
                ref BlockDefinitionsBlob blocks = ref Blocks.Value;
                open[pi] = block < blocks.Blocks.Length && !blocks.Blocks[block].IsSolid;
                DynamicBuffer<WaterCell> water = Water[e];
                amounts[pi] = water.Length == 0 ? (byte)0 : water[li].Amount;
            }

            // Water under natural ground (a cave's pool or stream) is as dark as the cave around it.
            var wet = new NativeArray<bool>(amounts.Length, Allocator.Temp);
            for (int i = 0; i < amounts.Length; i++) wet[i] = amounts[i] > 0;
            NativeArray<byte> dark = CaveLight.Mark(wet, coord, size, SliceY, Loaded, Cells);
            var vertices = new NativeList<VoxelVertex>(256, Allocator.Temp);
            var indices = new NativeList<uint>(384, Allocator.Temp);
            WaterMesher.Build(amounts, open, dark, size, Uv, vertices, indices);

            Mesh.MeshData mesh = Output[index];
            mesh.SetVertexBufferParams(vertices.Length, Layout);
            mesh.GetVertexData<VoxelVertex>().CopyFrom(vertices.AsArray());
            mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
            mesh.GetIndexData<uint>().CopyFrom(indices.AsArray());
            mesh.subMeshCount = 1;
            float3 extent = size;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length)
            {
                bounds = new Bounds(extent * 0.5f, extent),
                vertexCount = vertices.Length,
            }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
        }
    }
}
