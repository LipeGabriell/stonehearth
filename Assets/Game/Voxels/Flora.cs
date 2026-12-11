using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Hearth.Voxels
{
    public enum TreeKind : byte
    {
        None = 0,
        Oak = 1,
        Pine = 2,
    }

    /// <summary>A generated tree: trunk from Base up TrunkHeight voxels, crown around its top.</summary>
    public struct TreeSite
    {
        public TreeKind Kind;
        public int3 Base;
        public int TrunkHeight;
        public bool Exists => Kind != TreeKind.None;
        public int Top => Base.y + TrunkHeight + (Kind == TreeKind.Pine ? 2 : 1);
    }

    /// <summary>
    /// Trees and berry bushes, placed deterministically on a jittered grid: at most one tree per
    /// Grid x Grid cell, on flat dry ground (not on cliff lips or river banks), denser inside
    /// forest patches. Trees are ordinary voxels (logs and leaves), so chopping one is a set of edits.
    /// </summary>
    public static class Flora
    {
        public const int Grid = 5;
        /// <summary>Farthest a crown reaches sideways from its trunk.</summary>
        public const int CrownRadius = 2;
        /// <summary>Tallest tree, ground to top leaf.</summary>
        public const int MaxHeight = 11;

        static uint Hash(int2 cell, float2 seedOffset, uint salt)
        {
            return math.hash(new int4(cell, (int)(seedOffset.x * 977f), (int)salt * 31 + (int)(seedOffset.y * 613f)));
        }

        static float Unit(uint h) => (h & 0xFFFFFF) / (float)0x1000000;

        /// <summary>Is there a tree in this grid cell, and where. Calls Column a few times.</summary>
        public static bool TryTree(int2 cell, in TerrainContext ctx, out TreeSite tree)
        {
            tree = default;
            uint h = Hash(cell, ctx.SeedOffset, 1);
            int2 p = cell * Grid + 1 + new int2((int)(h % 3), (int)((h >> 8) % 3));
            float2 fp = p;
            float forest = noise.snoise(fp * 0.012f + ctx.SeedOffset * 2.3f + 91.7f);
            float chance = forest > 0.3f ? 0.55f : forest > 0f ? 0.14f : 0.025f;
            if (Unit(h >> 4) >= chance) return false;

            TerrainColumn column = TerrainGenerator.Column(p.x, p.y, ctx);
            if (column.HasWater || column.Rocky || column.Biome == Biome.Desert || column.HasCave) return false;
            // Flat ground around the trunk: no trees hanging over cliff edges or in river banks.
            for (int d = 0; d < 4; d++)
            {
                int2 q = p + (d == 0 ? new int2(2, 0) : d == 1 ? new int2(-2, 0) : d == 2 ? new int2(0, 2) : new int2(0, -2));
                TerrainColumn n = TerrainGenerator.Column(q.x, q.y, ctx);
                if (n.Surface != column.Surface || n.HasWater) return false;
            }

            bool pine = column.Biome == Biome.Cold || (forest > 0.45f && Unit(h >> 12) < 0.35f);
            tree = new TreeSite
            {
                Kind = pine ? TreeKind.Pine : TreeKind.Oak,
                Base = new int3(p.x, column.Surface + 1, p.y),
                TrunkHeight = pine ? 6 + (int)((h >> 20) % 3) : 5 + (int)((h >> 20) % 3),
            };
            return true;
        }

        /// <summary>A berry bush in this grid cell (offset grid, sparser than trees).</summary>
        public static bool TryBush(int2 cell, in TerrainContext ctx, out int3 voxel)
        {
            voxel = default;
            uint h = Hash(cell, ctx.SeedOffset, 2);
            if (Unit(h) >= 0.09f) return false;
            int2 p = cell * Grid + new int2((int)((h >> 8) % Grid), (int)((h >> 16) % Grid));
            TerrainColumn column = TerrainGenerator.Column(p.x, p.y, ctx);
            if (column.HasWater || column.Rocky || column.Biome != Biome.Temperate || column.HasCave) return false;
            voxel = new int3(p.x, column.Surface + 1, p.y);
            return true;
        }

        /// <summary>The block a tree puts in a voxel, or Air.</summary>
        public static ushort TreeBlock(in TreeSite tree, int3 v)
        {
            int3 d = v - tree.Base;
            if (d.x == 0 && d.z == 0 && d.y >= 0 && d.y < tree.TrunkHeight) return BlockIds.Log;
            int ax = math.abs(d.x), az = math.abs(d.z);
            if (ax > CrownRadius || az > CrownRadius) return BlockIds.Air;
            int top = tree.TrunkHeight;
            if (tree.Kind == TreeKind.Oak)
            {
                // A rounded block of leaves around the top of the trunk, high enough to walk under.
                if (d.y < top - 1 || d.y > top + 1) return BlockIds.Air;
                int r = d.y == top + 1 ? 1 : 2;
                if (ax > r || az > r) return BlockIds.Air;
                if (r == 2 && ax == 2 && az == 2) return BlockIds.Air;
                return BlockIds.OakLeaves;
            }
            // Pine: a stepped cone from a little above the ground to a tip above the trunk.
            if (d.y < 3 || d.y > top + 2) return BlockIds.Air;
            int layer = top + 2 - d.y; // 0 at the tip
            int radius = layer == 0 ? 0 : layer <= 2 ? 1 : 2;
            if (ax > radius || az > radius) return BlockIds.Air;
            if (radius == 2 && ax == 2 && az == 2) return BlockIds.Air;
            if ((layer & 1) == 1 && radius == 2 && (ax == 2 || az == 2) && ax + az > 2) return BlockIds.Air;
            return BlockIds.PineLeaves;
        }

        /// <summary>Trees and bushes that can touch a box of columns, for filling a subchunk.</summary>
        public static void Collect(int2 min, int2 max, in TerrainContext ctx, NativeList<TreeSite> trees, NativeList<int3> bushes)
        {
            int2 c0 = (int2)math.floor((float2)(min - CrownRadius) / Grid);
            int2 c1 = (int2)math.floor((float2)(max + CrownRadius) / Grid);
            for (int cz = c0.y; cz <= c1.y; cz++)
            for (int cx = c0.x; cx <= c1.x; cx++)
            {
                if (TryTree(new int2(cx, cz), ctx, out TreeSite tree)) trees.Add(tree);
                if (TryBush(new int2(cx, cz), ctx, out int3 bush)
                    && bush.x >= min.x && bush.x <= max.x && bush.z >= min.y && bush.z <= max.y)
                    bushes.Add(bush);
            }
        }

        /// <summary>The generated tree whose trunk base is exactly this voxel, if any.</summary>
        public static bool TryTreeAt(int3 trunkBase, in TerrainContext ctx, out TreeSite tree)
        {
            int2 cell = (int2)math.floor((float2)trunkBase.xz / Grid);
            return TryTree(cell, ctx, out tree) && tree.Base.Equals(trunkBase);
        }
    }
}

namespace Hearth.Voxels
{
    /// <summary>Which grid cells of a rectangle hold a berry bush, in parallel under Burst
    /// (the generator is too slow to ask a few hundred times on the main thread in one frame).</summary>
    [Unity.Burst.BurstCompile]
    public struct BushScanJob : Unity.Jobs.IJobParallelFor
    {
        public int Width;
        public int2 MinCell;
        [ReadOnly] public TerrainContext Context;
        [WriteOnly] public NativeArray<int3> Bushes;
        [WriteOnly] public NativeArray<bool> Found;

        public void Execute(int i)
        {
            Found[i] = Flora.TryBush(MinCell + new int2(i % Width, i / Width), Context, out int3 bush);
            Bushes[i] = bush;
        }

        /// <summary>Generated bush voxels in the grid cells from minCell to maxCell.</summary>
        public static System.Collections.Generic.List<int3> Scan(in TerrainContext ctx, int2 minCell, int2 maxCell)
        {
            int2 size = maxCell - minCell + 1;
            int count = size.x * size.y;
            var bushes = new NativeArray<int3>(count, Allocator.TempJob);
            var found = new NativeArray<bool>(count, Allocator.TempJob);
            // Margin: a bush may sit anywhere in its cell, and sites shape the ground under it.
            TerrainContext withSites = ctx.WithSites(minCell * Flora.Grid - Flora.Grid, (maxCell + 2) * Flora.Grid, Allocator.TempJob);
            new BushScanJob { Width = size.x, MinCell = minCell, Context = withSites, Bushes = bushes, Found = found }
                .Schedule(count, 16).Complete();
            withSites.Sites.Dispose();
            var list = new System.Collections.Generic.List<int3>();
            for (int i = 0; i < count; i++)
                if (found[i]) list.Add(bushes[i]);
            bushes.Dispose();
            found.Dispose();
            return list;
        }
    }
}
