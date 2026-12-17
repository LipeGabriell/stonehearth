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
            NativeList<VoxelVertex> vertices, NativeList<uint> indices) =>
            Build(padded, default, size, ref blocks, vertices, indices);

        /// <summary>Bit set on a mask entry whose face looks into unexplored ground.</summary>
        const ushort HiddenBit = 0x8000;
        /// <summary>A mask entry's strata band sits in these bits (block ids stay below 4096).</summary>
        const int BandShift = 12;
        const ushort IdMask = 0x0FFF;
        /// <summary>No strata (tests, previews): every side its plain colour.</summary>
        public const int NoStrata = int.MinValue;

        /// <summary>
        /// As above; a face whose open neighbour is marked in <paramref name="hidden"/> (padded,
        /// optional) is drawn in the plain colours of unexplored ground instead of its block's.
        /// </summary>
        public static void Build(
            NativeArray<ushort> padded, NativeArray<bool> hidden, int3 size, ref BlockDefinitionsBlob blocks,
            NativeList<VoxelVertex> vertices, NativeList<uint> indices) =>
            Build(padded, hidden, size, ref blocks, vertices, indices, NoStrata);

        /// <summary>
        /// As above; with the world height of the subchunk's first layer (originY), the sides of
        /// rock and earth take their strata band's colour (BlockCatalog.Band), and only faces of the
        /// same band merge.
        /// </summary>
        public static void Build(
            NativeArray<ushort> padded, NativeArray<bool> hidden, int3 size, ref BlockDefinitionsBlob blocks,
            NativeList<VoxelVertex> vertices, NativeList<uint> indices, int originY) =>
            Build(padded, hidden, default, size, ref blocks, vertices, indices, originY);

        /// <summary>
        /// As above, with how dark each open cell is (padded, optional; 0 under the sky to 3 deep
        /// under the ground, see SubchunkMeshJob.MarkDark): a face takes the darkness of the cell it
        /// looks into, carried to the shader in the whole part of its palette u (models have none).
        /// </summary>
        public static void Build(
            NativeArray<ushort> padded, NativeArray<bool> hidden, NativeArray<byte> dark, int3 size, ref BlockDefinitionsBlob blocks,
            NativeList<VoxelVertex> vertices, NativeList<uint> indices, int originY)
        {
            bool strata = originY != NoStrata;
            bool anyHidden = hidden.IsCreated;
            bool anyDark = dark.IsCreated;
            int maxLayer = math.max(size.x * size.y, math.max(size.y * size.z, size.x * size.z));
            var mask = new NativeArray<uint>(maxLayer, Allocator.Temp);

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
                            bool frame = IsFrame(block);
                            if (frame && d == 0 && sign == 1 && (!anyHidden || !hidden[PaddedIndex(p, size)]))
                                EmitFrame(p, block, padded, size, ref blocks, vertices, indices);
                            bool visible = !frame && block != BlockIds.Air && blocks.IsOpaque(block) &&
                                (IsFrame(neighbour) || !blocks.IsOpaque(neighbour));
                            if (visible && strata && d != 1 && BlockCatalog.HasStrata(block))
                                block |= (ushort)(BlockCatalog.Band(originY + p.y) << BandShift);
                            if (visible && anyHidden && (hidden[PaddedIndex(p, size)] || hidden[PaddedIndex(p + step, size)])) block |= HiddenBit;
                            uint entry = visible ? block : 0u;
                            if (visible && anyDark) entry |= (uint)dark[PaddedIndex(p + step, size)] << 16;
                            mask[i + j * uSize] = entry;
                        }

                        for (int j = 0; j < vSize; j++)
                        for (int i = 0; i < uSize;)
                        {
                            uint block = mask[i + j * uSize];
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

                            EmitQuad(d, u, v, sign, sign > 0 ? layer + 1 : layer, i, j, w, h, block, face, vertices, indices);

                            for (int dj = 0; dj < h; dj++)
                            for (int di = 0; di < w; di++)
                                mask[i + di + (j + dj) * uSize] = 0;
                            i += w;
                        }
                    }
                }
            }
        }

        static bool IsFrame(ushort id) => id == BlockIds.Ladder || id == BlockIds.Scaffold;

        // Geometry lives in the same Burst mesh as the terrain, including on chunk boundaries.
        static void EmitFrame(int3 p, ushort id, NativeArray<ushort> cells, int3 size,
            ref BlockDefinitionsBlob blocks, NativeList<VoxelVertex> vertices, NativeList<uint> indices)
        {
            if (id == BlockIds.Scaffold)
            {
                for (int x = 0; x < 2; x++)
                for (int z = 0; z < 2; z++)
                    Timber(p + new float3(.05f + x * .76f, 0, .05f + z * .76f), new float3(.14f, .875f, .14f), BlockIds.Ladder, vertices, indices);
                for (int i = 0; i < 3; i++)
                    Timber(p + new float3(.015f, .875f, .015f + i * .33f), new float3(.97f, .125f, .31f), id, vertices, indices);
                return;
            }
            int axis = 2;
            float offset = .44f;
            for (int k = 0; k < 8; k++)
            {
                int d = k % 4 < 2 ? 2 : 0;
                int3 n = p;
                if (k >= 4) n.y--;
                n[d] += k % 2 == 0 ? 1 : -1;
                ushort adjacent = cells[PaddedIndex(n, size)];
                if (!blocks.IsOpaque(adjacent) || IsFrame(adjacent)) continue;
                axis = d;
                offset = k % 2 == 0 ? .84f : .04f;
                break;
            }
            for (int i = 0; i < 4; i++)
            {
                float3 start = i < 2 ? new float3(.08f + i * .72f, 0, offset) : new float3(.2f, .19f + (i - 2) * .5f, offset);
                float3 span = i < 2 ? new float3(.12f, 1, .12f) : new float3(.6f, .12f, .12f);
                Timber(p + (axis == 2 ? start : start.zyx), axis == 2 ? span : span.zyx,
                    i < 2 ? id : BlockIds.Scaffold, vertices, indices);
            }
        }

        static void Timber(float3 start, float3 span, ushort id, NativeList<VoxelVertex> vertices, NativeList<uint> indices)
        {
            for (int d = 0; d < 3; d++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int u = (d + 1) % 3, v = (d + 2) % 3;
                var face = d != 1 ? BlockFace.Side : sign > 0 ? BlockFace.Top : BlockFace.Bottom;
                EmitQuad(d, u, v, sign, sign > 0 ? start[d] + span[d] : start[d], start[u], start[v],
                    span[u], span[v], id, face, vertices, indices);
            }
        }

        static void EmitQuad(
            int d, int u, int v, int sign, float layer, float i, float j, float w, float h,
            uint entry, BlockFace face, NativeList<VoxelVertex> vertices, NativeList<uint> indices)
        {
            ushort block = (ushort)(entry & 0xFFFF);
            int darkness = (int)((entry >> 16) & 3);
            float3 origin = float3.zero;
            origin[d] = layer;
            origin[u] = i;
            origin[v] = j;
            float3 du = float3.zero;
            du[u] = w;
            float3 dv = float3.zero;
            dv[v] = h;
            float3 normal = float3.zero;
            normal[d] = sign;

            int band = (block >> BandShift) & 3;
            ushort id = (ushort)(block & IdMask);
            int paletteIndex = (block & HiddenBit) != 0 ? BlockCatalog.UnknownIndex(face)
                : band != 0 ? BlockCatalog.StrataIndex(id, band)
                : BlockCatalog.PaletteIndex(id, face);
            float2 uv = new float2(
                (paletteIndex % BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteWidth + darkness,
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
        /// <summary>Regions the villagers have explored (see <see cref="Exploration"/>); optional.</summary>
        [ReadOnly] public NativeParallelHashSet<int3> Explored;
        /// <summary>Highest voxel y drawn (see <see cref="ViewSlice"/>); int.MaxValue for all.</summary>
        public int SliceY;
        /// <summary>Voxels of finished buildings left out of the view (see <see cref="BuildingView"/>).</summary>
        [ReadOnly] public NativeParallelHashSet<int3> Cutaway;
        public bool UseCutaway;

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

            // The ground tops around (what is under the ground, hidden or dark), looked up once,
            // and only where some cell can need them (not in solid rock under the cut).
            CaveLight.Window tops = NeedsTops(padded, coord) ? CaveLight.Tops(coord, Config.SubchunkSize, Loaded, Cells) : default;
            NativeArray<bool> hidden = default;
            if (Explored.IsCreated)
            {
                HideUnseenOre(padded, coord);
                if (tops.IsCreated)
                {
                    hidden = MarkHidden(padded, coord, tops);
                    FillHidden(padded, hidden, coord);
                }
            }
            NativeArray<byte> dark = tops.IsCreated ? MarkDark(padded, coord, tops) : default;
            ApplySlice(padded, coord);
            if (UseCutaway) ApplyCutaway(padded, coord);

            var vertices = new NativeList<VoxelVertex>(1024, Allocator.Temp);
            var indices = new NativeList<uint>(1536, Allocator.Temp);
            GreedyMesher.Build(padded, hidden, dark, size, ref Blocks.Value, vertices, indices, VoxelMath.SubchunkOrigin(coord, size).y);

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
        /// Open cells (and cells above the cut) that lie under natural ground in a region nobody
        /// has explored: faces looking into them are drawn as unknown rock.
        /// </summary>
        NativeArray<bool> MarkHidden(NativeArray<ushort> padded, int3 coord, CaveLight.Window tops)
        {
            int3 size = Config.SubchunkSize;
            int3 ps = GreedyMesher.PaddedSize(size);
            var hidden = new NativeArray<bool>(ps.x * ps.y * ps.z, Allocator.Temp);
            int3 origin = coord * size;
            ref BlockDefinitionsBlob blocks = ref Blocks.Value;
            for (int y = -1; y <= size.y; y++)
            for (int z = -1; z <= size.z; z++)
            for (int x = -1; x <= size.x; x++)
            {
                int outside = (x < 0 || x >= size.x ? 1 : 0) + (y < 0 || y >= size.y ? 1 : 0) + (z < 0 || z >= size.z ? 1 : 0);
                if (outside > 1) continue; // edges and corners are never read
                var p = new int3(x, y, z);
                int pi = GreedyMesher.PaddedIndex(p, size);
                int3 world = origin + p;
                if (blocks.IsOpaque(padded[pi]) && world.y <= SliceY) continue;
                if (world.y >= tops.Tops[CaveLight.WindowIndex(x, z, tops.Width)]) continue;
                hidden[pi] = !Explored.Contains(Exploration.RegionOf(world));
            }
            return hidden;
        }

        /// <summary>
        /// The open cells nobody has seen under the ground (at or below the cut) become rock: an
        /// unexplored cave is not drawn at all, as if the ground were whole (no faces inside it,
        /// and the cut over it shows plain unknown rock). Its faces turn up once it is explored.
        /// </summary>
        void FillHidden(NativeArray<ushort> padded, NativeArray<bool> hidden, int3 coord)
        {
            int3 size = Config.SubchunkSize;
            int3 origin = coord * size;
            ref BlockDefinitionsBlob blocks = ref Blocks.Value;
            for (int y = -1; y <= size.y; y++)
            {
                if (origin.y + y > SliceY) break;
                for (int z = -1; z <= size.z; z++)
                for (int x = -1; x <= size.x; x++)
                {
                    int pi = GreedyMesher.PaddedIndex(new int3(x, y, z), size);
                    if (hidden[pi] && !blocks.IsOpaque(padded[pi])) padded[pi] = BlockIds.Stone;
                }
            }
        }

        /// <summary>How dark each open cell is (see <see cref="CaveLight"/>); default where none is.</summary>
        NativeArray<byte> MarkDark(NativeArray<ushort> padded, int3 coord, CaveLight.Window tops)
        {
            ref BlockDefinitionsBlob blocks = ref Blocks.Value;
            var open = new NativeArray<bool>(padded.Length, Allocator.Temp);
            for (int i = 0; i < padded.Length; i++) open[i] = !blocks.IsOpaque(padded[i]);
            return CaveLight.Mark(open, coord, Config.SubchunkSize, SliceY, tops);
        }

        /// <summary>Does any cell read by the hidden and dark passes need the ground tops: one open,
        /// or above the cut (taken out later)? Solid rock under the cut needs none.</summary>
        bool NeedsTops(NativeArray<ushort> padded, int3 coord)
        {
            int3 size = Config.SubchunkSize;
            if (coord.y * size.y + size.y > SliceY) return true; // part of it is above the cut
            ref BlockDefinitionsBlob blocks = ref Blocks.Value;
            for (int y = -1; y <= size.y; y++)
            for (int z = -1; z <= size.z; z++)
            for (int x = -1; x <= size.x; x++)
            {
                int outside = (x < 0 || x >= size.x ? 1 : 0) + (y < 0 || y >= size.y ? 1 : 0) + (z < 0 || z >= size.z ? 1 : 0);
                if (outside > 1) continue; // edges and corners are never read
                if (!blocks.IsOpaque(padded[GreedyMesher.PaddedIndex(new int3(x, y, z), size)])) return true;
            }
            return false;
        }

        /// <summary>Ore in a region nobody has seen is drawn as the rock around it (the notebook:
        /// the free camera does not give the veins away).</summary>
        void HideUnseenOre(NativeArray<ushort> padded, int3 coord)
        {
            int3 size = Config.SubchunkSize;
            int3 origin = coord * size;
            for (int y = -1; y <= size.y; y++)
            for (int z = -1; z <= size.z; z++)
            for (int x = -1; x <= size.x; x++)
            {
                var p = new int3(x, y, z);
                int pi = GreedyMesher.PaddedIndex(p, size);
                if (!BlockIds.IsOre(padded[pi]) || Explored.Contains(Exploration.RegionOf(origin + p))) continue;
                ushort rock = BlockIds.Stone;
                for (int k = 0; k < 6; k++)
                {
                    int3 n = p + (k == 0 ? new int3(1, 0, 0) : k == 1 ? new int3(-1, 0, 0) : k == 2 ? new int3(0, 1, 0)
                        : k == 3 ? new int3(0, -1, 0) : k == 4 ? new int3(0, 0, 1) : new int3(0, 0, -1));
                    if (math.any(n < -1) || math.any(n > size)) continue;
                    ushort b = padded[GreedyMesher.PaddedIndex(n, size)];
                    if (Geology.IsHostRock(b)) { rock = b; break; }
                }
                padded[pi] = rock;
            }
        }

        /// <summary>Roofs and walls the building view takes off become air.</summary>
        void ApplyCutaway(NativeArray<ushort> padded, int3 coord)
        {
            int3 size = Config.SubchunkSize;
            int3 origin = coord * size;
            for (int y = -1; y <= size.y; y++)
            for (int z = -1; z <= size.z; z++)
            for (int x = -1; x <= size.x; x++)
            {
                var p = new int3(x, y, z);
                if (Cutaway.Contains(origin + p)) padded[GreedyMesher.PaddedIndex(p, size)] = BlockIds.Air;
            }
        }

        /// <summary>Everything above the cut level becomes air, so the cut shows as a floor.</summary>
        void ApplySlice(NativeArray<ushort> padded, int3 coord)
        {
            int3 size = Config.SubchunkSize;
            if (SliceY == int.MaxValue) return;
            long firstCutLong = (long)SliceY - (long)coord.y * size.y + 1; // local y of the first row above the cut
            if (firstCutLong > size.y) return;
            int firstCut = (int)math.max(firstCutLong, -1L);
            int3 ps = GreedyMesher.PaddedSize(size);
            for (int y = math.max(-1, firstCut); y <= size.y; y++)
            for (int z = -1; z <= size.z; z++)
            for (int x = -1; x <= size.x; x++)
                padded[GreedyMesher.PaddedIndex(new int3(x, y, z), size)] = BlockIds.Air;
        }

        /// <summary>
        /// What an unloaded neighbour counts as. Below: rock (the world loads down to its lowest
        /// floor and a layer more, so what is under it is ground nobody sees; the bottom of the
        /// world likewise). Beside: rock if its column has loaded layers above it (it is deeper
        /// than that column was loaded, so under its ground), air if not (the sky over a lower
        /// column, or outside the world: the walls at the world's edge are drawn).
        /// </summary>
        ushort UnloadedFill(int3 neighbourCoord, int d, int sign)
        {
            if (d == 1) return sign < 0 ? BlockIds.Bedrock : BlockIds.Air;
            for (int up = 1; up <= 16; up++)
                if (Loaded.ContainsKey(neighbourCoord + new int3(0, up, 0))) return BlockIds.Bedrock;
            return BlockIds.Air;
        }

        /// <summary>
        /// Fill one face of the padding. A loaded neighbour gives its border layer; an unloaded one
        /// is filled as <see cref="UnloadedFill"/> says.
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
            ushort fallback = loaded ? BlockIds.Air : UnloadedFill(neighbourCoord, d, sign);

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
