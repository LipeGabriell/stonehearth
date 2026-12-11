using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hearth.Voxels
{
    [StructLayout(LayoutKind.Sequential)]
    public struct VoxelVertex
    {
        public float3 Position;
        public float3 Normal;
        public float2 Uv;

        public static NativeArray<VertexAttributeDescriptor> CreateLayout(Allocator allocator)
        {
            var layout = new NativeArray<VertexAttributeDescriptor>(3, allocator);
            layout[0] = new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3);
            layout[1] = new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3);
            layout[2] = new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2);
            return layout;
        }
    }

    /// <summary>
    /// Face culling plus greedy meshing over one subchunk. Works on a padded copy of the cells
    /// (one extra layer on every side, holding the face neighbours) so faces on subchunk borders
    /// are culled against the neighbouring subchunk.
    /// </summary>
    public static class GreedyMesher
    {
        public static int3 PaddedSize(int3 size) => size + 2;

        /// <summary>Index into the padded array; p ranges from -1 to size on each axis.</summary>
        public static int PaddedIndex(int3 p, int3 size)
        {
            int3 ps = size + 2;
            return (p.x + 1) + ps.x * ((p.z + 1) + ps.z * (p.y + 1));
        }

        /// <summary>
        /// Emit quads for every opaque cell face whose neighbour is not opaque, merging coplanar
        /// faces with the same palette entry into larger rectangles. Positions are local to the
        /// subchunk (0..size).
        /// </summary>
        public static void Build(
            NativeArray<ushort> padded, int3 size, ref BlockDefinitionsBlob blocks,
            NativeList<VoxelVertex> vertices, NativeList<uint> indices)
        {
            int maxLayer = math.max(size.x * size.y, math.max(size.y * size.z, size.x * size.z));
            var mask = new NativeArray<ushort>(maxLayer, Allocator.Temp);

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
                    BlockFace face = d != 1 ? BlockFace.Side : sign > 0 ? BlockFace.Top : BlockFace.Bottom;

                    for (int layer = 0; layer < size[d]; layer++)
                    {
                        // Mask of visible faces in this layer: the block id, or 0 for none.
                        for (int j = 0; j < vSize; j++)
                        for (int i = 0; i < uSize; i++)
                        {
                            int3 p = int3.zero;
                            p[d] = layer;
                            p[u] = i;
                            p[v] = j;
                            ushort block = padded[PaddedIndex(p, size)];
                            ushort neighbour = padded[PaddedIndex(p + step, size)];
                            bool visible = block != BlockIds.Air && blocks.IsOpaque(block) && !blocks.IsOpaque(neighbour);
                            mask[i + j * uSize] = visible ? block : (ushort)0;
                        }

                        for (int j = 0; j < vSize; j++)
                        for (int i = 0; i < uSize;)
                        {
                            ushort block = mask[i + j * uSize];
                            if (block == 0)
                            {
                                i++;
                                continue;
                            }

                            int w = 1;
                            while (i + w < uSize && mask[i + w + j * uSize] == block)
                                w++;

                            int h = 1;
                            bool grow = true;
                            while (grow && j + h < vSize)
                            {
                                for (int k = 0; k < w; k++)
                                {
                                    if (mask[i + k + (j + h) * uSize] != block)
                                    {
                                        grow = false;
                                        break;
                                    }
                                }
                                if (grow)
                                    h++;
                            }

                            EmitQuad(d, u, v, sign, layer, i, j, w, h, block, face, vertices, indices);

                            for (int dj = 0; dj < h; dj++)
                            for (int di = 0; di < w; di++)
                                mask[i + di + (j + dj) * uSize] = 0;
                            i += w;
                        }
                    }
                }
            }
        }

        static void EmitQuad(
            int d, int u, int v, int sign, int layer, int i, int j, int w, int h,
            ushort block, BlockFace face, NativeList<VoxelVertex> vertices, NativeList<uint> indices)
        {
            float3 origin = float3.zero;
            origin[d] = sign > 0 ? layer + 1 : layer;
            origin[u] = i;
            origin[v] = j;
            float3 du = float3.zero;
            du[u] = w;
            float3 dv = float3.zero;
            dv[v] = h;
            float3 normal = float3.zero;
            normal[d] = sign;

            int paletteIndex = BlockCatalog.PaletteIndex(block, face);
            float2 uv = new float2(
                (paletteIndex % BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteWidth,
                (paletteIndex / BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteHeight);

            uint first = (uint)vertices.Length;
            vertices.Add(new VoxelVertex { Position = origin, Normal = normal, Uv = uv });
            vertices.Add(new VoxelVertex { Position = origin + du, Normal = normal, Uv = uv });
            vertices.Add(new VoxelVertex { Position = origin + du + dv, Normal = normal, Uv = uv });
            vertices.Add(new VoxelVertex { Position = origin + dv, Normal = normal, Uv = uv });

            // e_u x e_v = e_d, so (0,1,2) faces +d. Unity draws clockwise-from-the-viewer
            // triangles, which is this order seen from outside a +d face; -d faces flip it.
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

    /// <summary>
    /// Meshes a batch of dirty subchunks in parallel: copies each one plus its six face
    /// neighbours into a padded array, runs the greedy mesher, and writes the result straight
    /// into Unity mesh data.
    /// </summary>
    [BurstCompile]
    public struct SubchunkMeshJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Entity> Entities;
        [ReadOnly] public NativeArray<int3> Coords;
        [ReadOnly] public BufferLookup<VoxelCell> Cells;
        [ReadOnly] public NativeHashMap<int3, Entity> Loaded;
        [ReadOnly] public BlobAssetReference<BlockDefinitionsBlob> Blocks;
        [ReadOnly] public NativeArray<VertexAttributeDescriptor> Layout;
        public Mesh.MeshDataArray Output;
        public VoxelWorldConfig Config;

        public void Execute(int index)
        {
            int3 size = Config.SubchunkSize;
            int3 coord = Coords[index];
            int3 ps = GreedyMesher.PaddedSize(size);
            var padded = new NativeArray<ushort>(ps.x * ps.y * ps.z, Allocator.Temp);

            DynamicBuffer<VoxelCell> own = Cells[Entities[index]];
            for (int y = 0; y < size.y; y++)
            for (int z = 0; z < size.z; z++)
            for (int x = 0; x < size.x; x++)
            {
                var p = new int3(x, y, z);
                padded[GreedyMesher.PaddedIndex(p, size)] = own[VoxelMath.LocalIndex(p, size)].Block;
            }

            for (int d = 0; d < 3; d++)
            {
                CopyNeighbourFace(padded, coord, d, 1);
                CopyNeighbourFace(padded, coord, d, -1);
            }

            var vertices = new NativeList<VoxelVertex>(1024, Allocator.Temp);
            var indices = new NativeList<uint>(1536, Allocator.Temp);
            GreedyMesher.Build(padded, size, ref Blocks.Value, vertices, indices);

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

        /// <summary>
        /// Fill one face of the padding. A loaded neighbour gives its border layer; an unloaded one
        /// counts as air, so the loaded region shows closed walls at its edge; below the world's
        /// floor counts as solid, so the bottom of the world is never drawn.
        /// </summary>
        void CopyNeighbourFace(NativeArray<ushort> padded, int3 coord, int d, int sign)
        {
            int3 size = Config.SubchunkSize;
            int u = (d + 1) % 3;
            int v = (d + 2) % 3;
            int3 neighbourCoord = coord;
            neighbourCoord[d] += sign;

            bool loaded = Loaded.TryGetValue(neighbourCoord, out Entity neighbour);
            DynamicBuffer<VoxelCell> cells = loaded ? Cells[neighbour] : default;
            bool belowWorld = d == 1 && sign < 0 && coord.y * size.y <= Config.MinY;
            ushort fallback = belowWorld ? BlockIds.Bedrock : BlockIds.Air;

            for (int j = 0; j < size[v]; j++)
            for (int i = 0; i < size[u]; i++)
            {
                int3 p = int3.zero;
                p[d] = sign > 0 ? size[d] : -1;
                p[u] = i;
                p[v] = j;

                ushort block = fallback;
                if (loaded)
                {
                    int3 q = p;
                    q[d] = sign > 0 ? 0 : size[d] - 1;
                    block = cells[VoxelMath.LocalIndex(q, size)].Block;
                }
                padded[GreedyMesher.PaddedIndex(p, size)] = block;
            }
        }
    }
}
