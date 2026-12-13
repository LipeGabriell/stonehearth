using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    /// <summary>
    /// How dark the ground is under the ground, for the meshers (the terrain's faces and a cave's
    /// water): 0 under the sky (no natural ground above: houses do not count), else by how far
    /// sideways, at its own height, the nearest open sky is: 1 a step from it, 2 up to three,
    /// 3 further (the light reaching into a cave mouth or under a skylight's rim, then darkness).
    /// Above the cut view nothing is dark. The shader turns the level into light (BlockLit).
    /// </summary>
    public static class CaveLight
    {
        /// <summary>Furthest the light reaches in from open sky, in voxels (past it: dark).</summary>
        public const int Reach = 3;

        /// <summary>
        /// The ground tops around a subchunk: its padded columns and <see cref="Reach"/> more on
        /// every side (index <see cref="WindowIndex"/>). Looked up a neighbouring stack of
        /// subchunks at a time, each subchunk's cells fetched once, not column by column.
        /// </summary>
        public struct Window
        {
            /// <summary>Highest natural ground of each column, from the top of what is loaded down to
            /// the subchunk's layer (int.MinValue: none there).</summary>
            public NativeArray<int> Tops;
            /// <summary>Is the column loaded at the subchunk's own height? One that is not lets no
            /// light in (the edge of what is loaded is not open sky; when it loads, its neighbours
            /// are redrawn).</summary>
            public NativeArray<bool> Known;
            public int Width;
            public bool IsCreated => Tops.IsCreated;
        }

        public static int WindowWidth(int3 size) => size.x + 2 + 2 * Reach;

        /// <summary>Index into a window of the column at a padded x, z (-1 to size).</summary>
        public static int WindowIndex(int x, int z, int width) => x + 1 + Reach + (z + 1 + Reach) * width;

        public static Window Tops(int3 coord, int3 size, NativeHashMap<int3, Entity> loaded, BufferLookup<VoxelCell> cells)
        {
            int gw = WindowWidth(size), gd = size.z + 2 + 2 * Reach;
            var window = new Window
            {
                Tops = new NativeArray<int>(gw * gd, Allocator.Temp),
                Known = new NativeArray<bool>(gw * gd, Allocator.Temp),
                Width = gw,
            };
            int3 origin = coord * size;
            int wx0 = origin.x - 1 - Reach, wz0 = origin.z - 1 - Reach;
            int sx0 = VoxelMath.FloorDiv(new int3(wx0, 0, wz0), size).x, sz0 = VoxelMath.FloorDiv(new int3(wx0, 0, wz0), size).z;
            int sx1 = VoxelMath.FloorDiv(new int3(wx0 + gw - 1, 0, wz0 + gd - 1), size).x;
            int sz1 = VoxelMath.FloorDiv(new int3(wx0 + gw - 1, 0, wz0 + gd - 1), size).z;
            for (int scz = sz0; scz <= sz1; scz++)
            for (int scx = sx0; scx <= sx1; scx++)
            {
                // This stack's columns in the window.
                int x0 = math.max(wx0, scx * size.x), x1 = math.min(wx0 + gw - 1, scx * size.x + size.x - 1);
                int z0 = math.max(wz0, scz * size.z), z1 = math.min(wz0 + gd - 1, scz * size.z + size.z - 1);
                bool own = loaded.ContainsKey(new int3(scx, coord.y, scz));
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = (x - wx0) + (z - wz0) * gw;
                    window.Tops[i] = int.MaxValue; // not found yet
                    window.Known[i] = own;
                }
                int topSub = coord.y;
                while (topSub - coord.y < 24 && loaded.ContainsKey(new int3(scx, topSub + 1, scz))) topSub++;
                for (int sy = topSub; sy >= coord.y; sy--)
                {
                    if (!loaded.TryGetValue(new int3(scx, sy, scz), out Entity e)) continue;
                    DynamicBuffer<VoxelCell> stack = cells[e];
                    bool all = true;
                    for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = (x - wx0) + (z - wz0) * gw;
                        if (window.Tops[i] != int.MaxValue) continue;
                        int lx = x - scx * size.x, lz = z - scz * size.z;
                        for (int ly = size.y - 1; ly >= 0; ly--)
                        {
                            if (!Exploration.IsNaturalGround(stack[VoxelMath.LocalIndex(new int3(lx, ly, lz), size)].Block)) continue;
                            window.Tops[i] = sy * size.y + ly;
                            break;
                        }
                        if (window.Tops[i] == int.MaxValue) all = false;
                    }
                    if (all) break;
                }
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = (x - wx0) + (z - wz0) * gw;
                    if (window.Tops[i] == int.MaxValue) window.Tops[i] = int.MinValue;
                }
            }
            return window;
        }

        /// <summary>As the other, looking the ground tops up itself (when some wanted cell needs them).</summary>
        public static NativeArray<byte> Mark(NativeArray<bool> wanted, int3 coord, int3 size, int sliceY,
            NativeHashMap<int3, Entity> loaded, BufferLookup<VoxelCell> cells)
        {
            bool any = false;
            for (int i = 0; i < wanted.Length && !any; i++) any = wanted[i];
            if (!any) return default;
            Window window = Tops(coord, size, loaded, cells);
            NativeArray<byte> dark = Mark(wanted, coord, size, sliceY, window);
            window.Tops.Dispose();
            window.Known.Dispose();
            return dark;
        }

        /// <summary>
        /// The darkness of each padded cell marked in <paramref name="wanted"/> (the cells whose
        /// faces or water are drawn). Default (not made) where none of them is under the ground.
        /// A cell is under open sky if it is above its column's ground, a step from it if above
        /// the lowest ground of the 3x3 columns around, and so on: so the lowest ground within one
        /// and within three columns (square min filters, once for all heights) is all it takes.
        /// </summary>
        public static NativeArray<byte> Mark(NativeArray<bool> wanted, int3 coord, int3 size, int sliceY, Window window)
        {
            int3 ps = GreedyMesher.PaddedSize(size);
            int gw = window.Width, gd = window.Tops.Length / gw;
            int3 origin = coord * size;

            // A column's own ground, then the lowest within one step, then within three (a column
            // not loaded counts as ground all the way up: no light from there).
            var low0 = new NativeArray<int>(gw * gd, Allocator.Temp);
            for (int i = 0; i < low0.Length; i++) low0[i] = window.Known[i] ? window.Tops[i] : int.MaxValue;
            var scratch = new NativeArray<int>(gw * gd, Allocator.Temp);
            var low1 = new NativeArray<int>(gw * gd, Allocator.Temp);
            MinAround(low0, low1, scratch, gw, gd);
            var low3 = new NativeArray<int>(gw * gd, Allocator.Temp);
            MinAround(low1, low3, scratch, gw, gd);
            MinAround(low3, low3, scratch, gw, gd);

            var dark = new NativeArray<byte>(ps.x * ps.y * ps.z, Allocator.Temp);
            bool any = false;
            for (int y = -1; y <= size.y; y++)
            {
                int wy = origin.y + y;
                if (wy > sliceY) break;
                for (int z = -1; z <= size.z; z++)
                for (int x = -1; x <= size.x; x++)
                {
                    int outside = (x < 0 || x >= size.x ? 1 : 0) + (y < 0 || y >= size.y ? 1 : 0) + (z < 0 || z >= size.z ? 1 : 0);
                    if (outside > 1) continue;
                    int c = WindowIndex(x, z, gw);
                    if (wy > low0[c]) continue; // under the sky
                    int pi = GreedyMesher.PaddedIndex(new int3(x, y, z), size);
                    if (!wanted[pi]) continue;
                    dark[pi] = (byte)(wy > low1[c] ? 1 : wy > low3[c] ? 2 : 3);
                    any = true;
                }
            }
            low0.Dispose();
            low1.Dispose();
            low3.Dispose();
            scratch.Dispose();
            if (any) return dark;
            dark.Dispose();
            return default;
        }

        /// <summary>The least of each 3x3 (one pass along x, one along z); to may be from.</summary>
        static void MinAround(NativeArray<int> from, NativeArray<int> to, NativeArray<int> scratch, int gw, int gd)
        {
            for (int z = 0; z < gd; z++)
            for (int x = 0; x < gw; x++)
            {
                int i = x + z * gw;
                int m = from[i];
                if (x > 0) m = math.min(m, from[i - 1]);
                if (x < gw - 1) m = math.min(m, from[i + 1]);
                scratch[i] = m;
            }
            for (int z = 0; z < gd; z++)
            for (int x = 0; x < gw; x++)
            {
                int i = x + z * gw;
                int m = scratch[i];
                if (z > 0) m = math.min(m, scratch[i - gw]);
                if (z < gd - 1) m = math.min(m, scratch[i + gw]);
                to[i] = m;
            }
        }

    }
}
