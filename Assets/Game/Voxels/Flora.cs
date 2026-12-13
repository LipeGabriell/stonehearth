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
        Birch = 3,
        /// <summary>Fruit trees: apples and oranges hang on them to pick.</summary>
        Apple = 4,
        Orange = 5,
    }

    /// <summary>How big a tree grew: bigger trees have thicker trunks and give more wood.</summary>
    public enum TreeSize : byte
    {
        Small = 0,
        Medium = 1,
        Large = 2,
        Ancient = 3,
    }

    /// <summary>A generated tree: trunk (Trunk x Trunk columns from Base, its corner) up
    /// TrunkHeight voxels, crown around its top; Variant picks which of its size's models draws
    /// it, turned Turn quarter turns about the trunk's middle. Its blocks are its model's own
    /// (TreeShapes, one model voxel per block).</summary>
    public struct TreeSite
    {
        public TreeKind Kind;
        public TreeSize Size;
        public byte Variant;
        public byte Turn;
        public int3 Base;
        public int TrunkHeight;
        /// <summary>Built from the older shapes (TreeShapesV16): a tree of a world made before
        /// generator 18, which keeps the trees it was saved with.</summary>
        public bool Old;
        public bool Exists => Kind != TreeKind.None;
        public int Top => Base.y + Flora.ShapeHead(Old, Flora.ModelOf(this) * TreeShapes.Stride + 4) - 1;
        /// <summary>Trunk width in columns, as its model has it (oaks 1, 2, 3, 4; others 1, 1, 2).</summary>
        public int Trunk => Flora.TrunkOf(Kind, Size, Old);
        public bool BearsFruit => Kind == TreeKind.Apple || Kind == TreeKind.Orange;
        /// <summary>Logs it gives when felled.</summary>
        public int Logs => Size switch { TreeSize.Small => 2, TreeSize.Medium => 5, TreeSize.Large => 10, _ => 20 };
    }

    /// <summary>
    /// Trees and berry bushes, placed deterministically on a jittered grid: at most one tree per
    /// Grid x Grid cell, on flat dry ground (not on cliff lips or river banks), denser inside
    /// forest patches. Trees are ordinary voxels (logs and leaves, not drawn by the terrain mesh:
    /// FloraRenderSystem draws each tree's model over them), so chopping one is a set of edits.
    /// </summary>
    public static class Flora
    {
        public const int Grid = 5;
        /// <summary>Farthest a crown reaches sideways from its trunk's base column (an ancient oak's).</summary>
        public const int CrownRadius = TreeShapesV16.MaxReach > TreeShapes.MaxReach ? TreeShapesV16.MaxReach : TreeShapes.MaxReach > 6 ? TreeShapes.MaxReach : 6;
        /// <summary>Tallest tree, ground to top leaf.</summary>
        public const int MaxHeight = TreeShapesV16.MaxHeight > TreeShapes.MaxHeight ? TreeShapesV16.MaxHeight : TreeShapes.MaxHeight > 17 ? TreeShapes.MaxHeight : 17;

        /// <summary>How far past a rectangle of columns its trees' questions about the ground may
        /// reach (their crowns, their neighbours' trunks and branches): margin for site tables.</summary>
        public const int LookAround = 2 * CrownRadius + 6 * Grid;

        public static int TrunkOf(TreeKind kind, TreeSize size, bool old = false) => ShapeHead(old, Model(kind, size, 0) * TreeShapes.Stride + 2);

        /// <summary>Does this world grow the older trees (TreeShapesV16: worlds before generator 18)?</summary>
        public static bool OldShapes(in TerrainContext ctx) => !TerrainGenerator.HalfBlockTrees(ctx.Map.Version);

        /// <summary>A model header entry of the world's tree shapes (old: TreeShapesV16; both have one
        /// layout). The tables are read in place: Burst takes static readonly arrays, not references.</summary>
        public static int ShapeHead(bool old, int i) => old ? TreeShapesV16.Header[i] : TreeShapes.Header[i];

        /// <summary>A box entry of the world's tree shapes.</summary>
        public static sbyte ShapeBox(bool old, int i) => old ? TreeShapesV16.Boxes[i] : TreeShapes.Boxes[i];

        /// <summary>Which of TreeShapes' models a tree is (only oaks grow ancient: the others come
        /// in three sizes, see TryTreeAlone).</summary>
        public static int ModelOf(in TreeSite tree) => Model(tree.Kind, tree.Size, tree.Variant);

        static int Model(TreeKind kind, TreeSize size, int variant)
        {
            int k = math.max(0, (int)kind - 1);
            return TreeShapes.First[k] + math.min((int)size, TreeShapes.Sizes[k] - 1) * TreeShapes.Variants + variant % TreeShapes.Variants;
        }

        /// <summary>The block a tree's leaves are (hidden: the model shows them).</summary>
        public static ushort LeafBlock(TreeKind kind) => kind == TreeKind.Pine ? BlockIds.PineLeaves : BlockIds.OakLeaves;

        static uint Hash(int2 cell, float2 seedOffset, uint salt)
        {
            return math.hash(new int4(cell, (int)(seedOffset.x * 977f), (int)salt * 31 + (int)(seedOffset.y * 613f)));
        }

        /// <summary>Hash, mixed from generator 17 (TerrainGenerator.Mix): before, trees fell in
        /// diagonal rows; older worlds keep theirs where they stood.</summary>
        static uint Hash(int2 cell, in TerrainContext ctx, uint salt)
        {
            uint h = Hash(cell, ctx.SeedOffset, salt);
            return TerrainGenerator.Ecosystem(ctx.Map.Version) ? TerrainGenerator.Mix(h) : h;
        }

        static float Unit(uint h) => (h & 0xFFFFFF) / (float)0x1000000;

        /// <summary>Is there a tree in this grid cell, and where. Trunks and branches never pass
        /// through another tree's, and crowns do not crowd each other (they may overlap a little,
        /// small trees more than big ones): of two such trees the one ranking higher (bigger as
        /// rolled, then by its hash) stands and the other does not grow. A tree's own shape never
        /// depends on its neighbours, so this needs no order.</summary>
        public static bool TryTree(int2 cell, in TerrainContext ctx, out TreeSite tree)
        {
            if (!TryTreeAlone(cell, ctx, out tree)) return false;
            bool old = tree.Old;
            Roll me = RollCell(cell, ctx);
            int reach = math.max(WoodReach(me.Size, old), CrownReach(me.Size, old));
            int cells = (reach + math.max(WoodReach(TreeSize.Ancient, old), CrownReach(TreeSize.Ancient, old))) / (2 * Grid) + 2;
            for (int dz = -cells; dz <= cells; dz++)
            for (int dx = -cells; dx <= cells; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int2 other = cell + new int2(dx, dz);
                Roll o = RollCell(other, ctx);
                if (!o.Grows) continue;
                if (o.Rank < me.Rank || (o.Rank == me.Rank && (other.y < cell.y || (other.y == cell.y && other.x < cell.x)))) continue;
                // Too far apart for their wood or crowns to meet (corners, doubled; slack for trunks).
                int2 gap = math.abs(2 * (o.P - me.P));
                int otherReach = math.max(WoodReach(o.Size, old), CrownReach(o.Size, old));
                if (math.cmax(gap) > reach + otherReach + 2 * Grid) continue;
                if (!TryTreeAlone(other, ctx, out TreeSite n)) continue;
                if (WoodMeets(tree, n) || Crowded(tree, n)) { tree = default; return false; }
            }
            return true;
        }

        struct Roll
        {
            public int2 P;
            public float Forest;
            public uint H, S;
            public TreeSize Size;
            public uint Rank;
            public bool Grows;
        }

        /// <summary>A cell's tree as rolled from its hash and the woods' noise alone (no ground looked
        /// at): whether one may grow, where in the cell (anywhere: not a grid), its size before the
        /// ground trims it (about 35% small, 35% medium, 25% large and, in the woods, 5% ancient),
        /// and its rank. Small clearings open in the woods.</summary>
        static Roll RollCell(int2 cell, in TerrainContext ctx)
        {
            var r = new Roll { H = Hash(cell, ctx, 1) };
            r.P = cell * Grid + new int2((int)(r.H % Grid), (int)((r.H >> 8) % Grid));
            float2 fp = r.P;
            r.Forest = noise.snoise(fp * 0.012f + ctx.SeedOffset * 2.3f + 91.7f);
            float glade = noise.snoise(fp * 0.05f + ctx.SeedOffset * 1.7f - 33.1f);
            float chance = r.Forest > 0.3f ? 0.75f : r.Forest > 0f ? 0.2f : 0.025f;
            // Generator 17: woods line the rivers (the riparian strip), thick near the water.
            float riparian = ctx.Map.RiparianAt(fp);
            if (r.Forest > 0f && glade > 0.6f && riparian < 0.35f) chance = 0f; // a clearing
            if (riparian > 0f) chance = math.max(chance, 0.2f + 0.65f * riparian);
            r.S = math.hash(new int2((int)r.H, 0x5EED));
            float roll = Unit(r.S);
            r.Size = roll < 0.05f && r.Forest > 0.2f ? TreeSize.Ancient
                : roll < 0.30f ? TreeSize.Large
                : roll < 0.65f ? TreeSize.Medium : TreeSize.Small;
            r.Rank = ((uint)r.Size << 30) | (math.hash(new int2((int)r.H, 0x2A4C)) >> 2);
            r.Grows = Unit(r.H >> 4) < chance;
            return r;
        }

        /// <summary>How far a size's crown may reach from its trunk's middle, doubled: the widest of
        /// its models, of any kind.</summary>
        static int CrownReach(TreeSize size, bool old)
        {
            int r = 0;
            for (int k = 0; k < TreeShapes.First.Length; k++)
            {
                int first = TreeShapes.First[k] + math.min((int)size, TreeShapes.Sizes[k] - 1) * TreeShapes.Variants;
                for (int v = 0; v < TreeShapes.Variants; v++) r = math.max(r, ModelCrown(first + v, old));
            }
            return r + 1;
        }

        static int ModelCrown(int model, bool old)
        {
            int h = model * TreeShapes.Stride, c2 = ShapeHead(old, h + 2) - 1;
            return math.max(math.max(math.abs(2 * ShapeHead(old, h + 5) - c2), math.abs(2 * ShapeHead(old, h + 6) - c2)),
                            math.max(math.abs(2 * ShapeHead(old, h + 7) - c2), math.abs(2 * ShapeHead(old, h + 8) - c2))) + 1;
        }

        /// <summary>Would these two crowns crowd each other: their trunks closer than a share of their
        /// crowns' reaches (small trees may stand closer, big ones need their room)?</summary>
        static bool Crowded(in TreeSite a, in TreeSite b)
        {
            int2 ma = 2 * a.Base.xz + (a.Trunk - 1), mb = 2 * b.Base.xz + (b.Trunk - 1);
            int d = math.cmax(math.abs(ma - mb));
            int ra = ModelCrown(ModelOf(a), a.Old), rb = ModelCrown(ModelOf(b), b.Old);
            float share = a.Size == TreeSize.Small || b.Size == TreeSize.Small ? 0.3f
                : a.Size >= TreeSize.Large && b.Size >= TreeSize.Large ? 0.5f : 0.4f;
            if (a.Kind == TreeKind.Pine && b.Kind == TreeKind.Pine) share += 0.1f; // dense pines would read as one dark mass
            return d < (ra + rb) * share;
        }

        /// <summary>How far a tree's wood may reach from its trunk's middle, doubled: the widest of
        /// its size's models, of any kind.</summary>
        static int WoodReach(TreeSize size, bool old)
        {
            int r = 0;
            for (int k = 0; k < TreeShapes.First.Length; k++)
            {
                int first = TreeShapes.First[k] + math.min((int)size, TreeShapes.Sizes[k] - 1) * TreeShapes.Variants;
                for (int v = 0; v < TreeShapes.Variants; v++) r = math.max(r, ShapeHead(old, (first + v) * TreeShapes.Stride + 9));
            }
            return r + 1;
        }


        /// <summary>Box i of a tree, turned and placed in the world (false: not wood).</summary>
        public static int BoxCount(in TreeSite t) => ShapeHead(t.Old, ModelOf(t) * TreeShapes.Stride + 1);

        public static bool WoodBox(in TreeSite t, int i, out int3 lo, out int3 hi)
        {
            int w = t.Trunk;
            int b = (ShapeHead(t.Old, ModelOf(t) * TreeShapes.Stride) + i) * 7;
            lo = hi = default;
            if (ShapeBox(t.Old, b + 6) != TreeShapes.Wood) return false;
            int2 a = Turned(new int2(ShapeBox(t.Old, b), ShapeBox(t.Old, b + 2)), w, t.Turn);
            int2 c = Turned(new int2(ShapeBox(t.Old, b + 3), ShapeBox(t.Old, b + 5)), w, t.Turn);
            lo = t.Base + new int3(math.min(a.x, c.x), ShapeBox(t.Old, b + 1), math.min(a.y, c.y));
            hi = t.Base + new int3(math.max(a.x, c.x), ShapeBox(t.Old, b + 4), math.max(a.y, c.y));
            return true;
        }

        /// <summary>The cells where a fruit tree's fruit hang (whether picked or not), in the world.</summary>
        public static void FruitCells(in TreeSite t, System.Collections.Generic.List<int3> cells)
        {
            cells.Clear();
            int n = BoxCount(t), w = t.Trunk;
            int first = ShapeHead(t.Old, ModelOf(t) * TreeShapes.Stride);
            for (int i = 0; i < n; i++)
            {
                int b = (first + i) * 7;
                if (ShapeBox(t.Old, b + 6) != TreeShapes.Fruit) continue;
                int2 a = Turned(new int2(ShapeBox(t.Old, b), ShapeBox(t.Old, b + 2)), w, t.Turn);
                cells.Add(t.Base + new int3(a.x, ShapeBox(t.Old, b + 1), a.y));
            }
        }

        /// <summary>Does any block of the tree (wood or leaves) fall in the box lo..hi?</summary>
        public static bool Touches(in TreeSite t, int3 lo, int3 hi)
        {
            int n = BoxCount(t), w = t.Trunk;
            int first = ShapeHead(t.Old, ModelOf(t) * TreeShapes.Stride);
            for (int i = 0; i < n; i++)
            {
                int b = (first + i) * 7;
                int2 a = Turned(new int2(ShapeBox(t.Old, b), ShapeBox(t.Old, b + 2)), w, t.Turn);
                int2 e = Turned(new int2(ShapeBox(t.Old, b + 3), ShapeBox(t.Old, b + 5)), w, t.Turn);
                int3 blo = t.Base + new int3(math.min(a.x, e.x), ShapeBox(t.Old, b + 1), math.min(a.y, e.y));
                int3 bhi = t.Base + new int3(math.max(a.x, e.x), ShapeBox(t.Old, b + 4), math.max(a.y, e.y));
                if (math.all(blo <= hi) && math.all(lo <= bhi)) return true;
            }
            return false;
        }

        /// <summary>A model column (from the trunk's corner) turned about the trunk's middle: a turn
        /// takes x to -z, as Quaternion.Euler(0, 90, 0) does when the model is drawn.</summary>
        static int2 Turned(int2 local, int trunk, int turn)
        {
            int2 q = 2 * local - (trunk - 1);
            for (int i = 0; i < turn; i++) q = new int2(q.y, -q.x);
            return (q + (trunk - 1)) / 2;
        }

        static bool WoodMeets(in TreeSite a, in TreeSite b)
        {
            int na = BoxCount(a), nb = BoxCount(b);
            for (int i = 0; i < na; i++)
            {
                if (!WoodBox(a, i, out int3 alo, out int3 ahi)) continue;
                for (int j = 0; j < nb; j++)
                {
                    if (!WoodBox(b, j, out int3 blo, out int3 bhi)) continue;
                    if (math.all(alo <= bhi) && math.all(blo <= ahi)) return true;
                }
            }
            return false;
        }

        /// <summary>The tree this cell grows on its own ground, neighbours aside (enough to judge how
        /// wooded a place is). Calls Column a few times: the trunk's columns must be level, and no
        /// branch may go into the ground.</summary>
        public static bool TryTreeAlone(int2 cell, in TerrainContext ctx, out TreeSite tree)
        {
            tree = default;
            Roll roll = RollCell(cell, ctx);
            if (!roll.Grows) return false;
            uint h = roll.H, s = roll.S;
            int2 p = roll.P;
            float forest = roll.Forest;

            TerrainColumn column = TerrainGenerator.Column(p.x, p.y, ctx);
            if (column.HasWater || column.Rocky || column.Biome == Biome.Desert) return false;
            // Flat ground around the trunk: no trees hanging over cliff edges or in river banks.
            for (int d = 0; d < 4; d++)
            {
                int2 q = p + (d == 0 ? new int2(2, 0) : d == 1 ? new int2(-2, 0) : d == 2 ? new int2(0, 2) : new int2(0, -2));
                TerrainColumn n = TerrainGenerator.Column(q.x, q.y, ctx);
                if (n.Surface != column.Surface || n.HasWater) return false;
            }

            bool riverside = column.Riparian > 40;                       // generator 17's riparian woods
            bool pine = column.Biome == Biome.Cold || (!riverside && forest > 0.45f && Unit(h >> 12) < 0.35f);
            // In the temperate woods, birches among the oaks; at the woods' edges and in the open,
            // now and then a fruit tree, apples or oranges. By the rivers, oaks and many birches.
            float species = Unit(math.hash(new int2((int)h, 0x5BEC1E)));
            TreeKind kind = pine ? TreeKind.Pine
                : riverside ? (species > 0.55f ? TreeKind.Birch : TreeKind.Oak)
                : forest < 0.3f && species < 0.3f ? (species < 0.15f ? TreeKind.Apple : TreeKind.Orange)
                : forest > 0f && species > 0.75f ? TreeKind.Birch
                : TreeKind.Oak;
            TreeSize size = roll.Size;
            if (kind != TreeKind.Oak && size == TreeSize.Ancient) size = TreeSize.Large; // only oaks grow ancient
            byte variant = (byte)((s >> 24) % TreeShapes.Variants);
            byte turn = (byte)(math.hash(new int2((int)h, 0x7A11)) & 3);
            // A thick trunk needs its columns level, and no branch may go into the ground; where
            // they would not fit, a smaller tree grows.
            for (; ; size--)
            {
                tree = new TreeSite
                {
                    Kind = kind,
                    Size = size,
                    Variant = variant,
                    Turn = turn,
                    Base = new int3(p.x, column.Surface + 1, p.y),
                    Old = OldShapes(ctx),
                };
                tree.TrunkHeight = ShapeHead(tree.Old, ModelOf(tree) * TreeShapes.Stride + 3);
                if (Level(p, tree.Trunk, column.Surface, ctx) && AboveGround(tree, ctx)) return true;
                if (size == TreeSize.Small) { tree = default; return false; }
            }
        }

        /// <summary>No wood box of the tree reaches into the ground: under each box's farthest
        /// corner from the trunk, the ground is below the box.</summary>
        static bool AboveGround(in TreeSite t, in TerrainContext ctx)
        {
            int n = BoxCount(t);
            int2 middle2 = 2 * t.Base.xz + (t.Trunk - 1);
            for (int i = 0; i < n; i++)
            {
                if (!WoodBox(t, i, out int3 lo, out int3 hi)) continue;
                if (lo.y == t.Base.y && math.all(lo.xz >= t.Base.xz) && math.all(hi.xz < t.Base.xz + t.Trunk)) continue; // the trunk itself: Level saw to it
                int2 far = new int2(math.abs(2 * lo.x - middle2.x) > math.abs(2 * hi.x - middle2.x) ? lo.x : hi.x,
                                    math.abs(2 * lo.z - middle2.y) > math.abs(2 * hi.z - middle2.y) ? lo.z : hi.z);
                if (TerrainGenerator.Column(far.x, far.y, ctx).Surface >= lo.y) return false;
            }
            return true;
        }

        static bool Level(int2 p, int t, int surface, in TerrainContext ctx)
        {
            for (int dz = 0; dz < t; dz++)
            for (int dx = 0; dx < t; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                TerrainColumn c = TerrainGenerator.Column(p.x + dx, p.y + dz, ctx);
                if (c.Surface != surface || c.HasWater) return false;
            }
            return true;
        }

        /// <summary>A berry bush in this grid cell (offset grid, sparser than trees).</summary>
        public static bool TryBush(int2 cell, in TerrainContext ctx, out int3 voxel)
        {
            voxel = default;
            uint h = Hash(cell, ctx, 2);
            if (Unit(h) >= 0.29f) return false;
            int2 p = cell * Grid + new int2((int)((h >> 8) % Grid), (int)((h >> 16) % Grid));
            TerrainColumn column = TerrainGenerator.Column(p.x, p.y, ctx);
            if (column.HasWater || column.Rocky || column.Biome != Biome.Temperate || column.Boulder || column.Beach) return false;
            // Bushes crowd the riverside (generator 17); elsewhere as before.
            if (Unit(h) >= 0.09f + 0.2f * column.Riparian / 255f) return false;
            voxel = new int3(p.x, column.Surface + 1, p.y);
            return true;
        }

        /// <summary>The block a tree puts in a voxel, or Air. These blocks are what villagers bump
        /// into and fell; the tree is drawn by its voxel-art model over them.</summary>
        public static ushort TreeBlock(in TreeSite tree, int3 v) =>
            ShapeBlock(ModelOf(tree), tree.Turn, tree.Trunk, v - tree.Base, LeafBlock(tree.Kind), tree.Old);

        /// <summary>A tree model's block at d (from its trunk's corner block, in the world, turned):
        /// turned back about the trunk's middle, then looked up in its boxes. Wood (logs) wins over
        /// a fruit, a fruit over leaves (the tree's own leaf block).</summary>
        public static ushort ShapeBlock(int model, int turn, int trunk, int3 d, ushort leafBlock, bool old = false)
        {
            // (The shape tables are read in place: Burst takes static readonly arrays, not references to them.)
            int h = model * TreeShapes.Stride;
            if (d.y < 0 || d.y >= ShapeHead(old, h + 4)) return BlockIds.Air;
            // Offsets from the trunk's middle, doubled to stay whole; turning back is (x, z) -> (-z, x).
            int2 q = 2 * d.xz - (trunk - 1);
            for (int i = 0; i < turn; i++) q = new int2(-q.y, q.x);
            int2 l = (q + (trunk - 1)) / 2;
            if (l.x < ShapeHead(old, h + 5) || l.x > ShapeHead(old, h + 6)
                || l.y < ShapeHead(old, h + 7) || l.y > ShapeHead(old, h + 8)) return BlockIds.Air;
            int first = ShapeHead(old, h), count = ShapeHead(old, h + 1);
            bool leaves = false, fruit = false;
            for (int b = first * 7, end = (first + count) * 7; b < end; b += 7)
            {
                if (l.x < ShapeBox(old, b) || l.x > ShapeBox(old, b + 3) || d.y < ShapeBox(old, b + 1)
                    || d.y > ShapeBox(old, b + 4) || l.y < ShapeBox(old, b + 2) || l.y > ShapeBox(old, b + 5)) continue;
                sbyte kind = ShapeBox(old, b + 6);
                if (kind == TreeShapes.Wood) return BlockIds.Log;
                if (kind == TreeShapes.Fruit) fruit = true;
                else leaves = true;
            }
            return fruit ? BlockIds.Fruit : leaves ? leafBlock : BlockIds.Air;
        }

        /// <summary>The generated tree whose wood (trunk, roots or branches) holds this voxel, if any
        /// (or whose block of another kind it is: a fruit's).</summary>
        public static bool TryTreeContaining(int3 voxel, in TerrainContext ctx, out TreeSite tree, ushort of = BlockIds.Log)
        {
            int2 c0 = (int2)math.floor((float2)(voxel.xz - CrownRadius) / Grid);
            int2 c1 = (int2)math.floor((float2)(voxel.xz + CrownRadius) / Grid);
            for (int cz = c0.y; cz <= c1.y; cz++)
            for (int cx = c0.x; cx <= c1.x; cx++)
            {
                if (!TryTree(new int2(cx, cz), ctx, out tree)) continue;
                if (math.cmax(math.abs(voxel.xz - tree.Base.xz)) > CrownRadius) continue;
                if (TreeBlock(tree, voxel) == of) return true;
            }
            tree = default;
            return false;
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

        /// <summary>The tree whose trunk corner is this voxel, quickly (its neighbours not looked at):
        /// for a voxel the world still has a log in, a tree that grew there.</summary>
        public static bool TryStandingTreeAt(int3 trunkBase, in TerrainContext ctx, out TreeSite tree)
        {
            int2 cell = (int2)math.floor((float2)trunkBase.xz / Grid);
            return TryTreeAlone(cell, ctx, out tree) && tree.Base.Equals(trunkBase);
        }

        /// <summary>Box i of a tree, turned and placed in the world, and the block it holds (log,
        /// the tree's leaves, or fruit).</summary>
        public static void Box(in TreeSite t, int i, out int3 lo, out int3 hi, out ushort block)
        {
            int w = t.Trunk;
            int b = (ShapeHead(t.Old, ModelOf(t) * TreeShapes.Stride) + i) * 7;
            int2 a = Turned(new int2(ShapeBox(t.Old, b), ShapeBox(t.Old, b + 2)), w, t.Turn);
            int2 c = Turned(new int2(ShapeBox(t.Old, b + 3), ShapeBox(t.Old, b + 5)), w, t.Turn);
            lo = t.Base + new int3(math.min(a.x, c.x), ShapeBox(t.Old, b + 1), math.min(a.y, c.y));
            hi = t.Base + new int3(math.max(a.x, c.x), ShapeBox(t.Old, b + 4), math.max(a.y, c.y));
            sbyte kind = ShapeBox(t.Old, b + 6);
            block = kind == TreeShapes.Wood ? BlockIds.Log : kind == TreeShapes.Fruit ? BlockIds.Fruit : LeafBlock(t.Kind);
        }
    }
}

namespace Hearth.Voxels
{
    /// <summary>The trees of a rectangle of grid cells, in parallel under Burst (each tree looks
    /// at its neighbours, too slow to ask for a whole region on the main thread).</summary>
    [Unity.Burst.BurstCompile]
    public struct TreeScanJob : Unity.Jobs.IJobParallelFor
    {
        public int Width;
        public int2 MinCell;
        /// <summary>Each tree on its own ground, neighbours aside (much quicker; some of these never
        /// grow, beaten by a neighbour: check the world's blocks before trusting one).</summary>
        public bool Alone;
        [ReadOnly] public TerrainContext Context;
        [WriteOnly] public NativeArray<TreeSite> Trees;
        [WriteOnly] public NativeArray<bool> Found;

        public void Execute(int i)
        {
            int2 cell = MinCell + new int2(i % Width, i / Width);
            TreeSite tree;
            Found[i] = Alone ? Flora.TryTreeAlone(cell, Context, out tree) : Flora.TryTree(cell, Context, out tree);
            Trees[i] = tree;
        }

        /// <summary>Generated trees in the grid cells from minCell to maxCell.</summary>
        public static System.Collections.Generic.List<TreeSite> Scan(in TerrainContext ctx, int2 minCell, int2 maxCell, bool alone = false)
        {
            int2 size = maxCell - minCell + 1;
            int count = size.x * size.y;
            var trees = new NativeArray<TreeSite>(count, Allocator.TempJob);
            var found = new NativeArray<bool>(count, Allocator.TempJob);
            // Margin: each tree looks at its neighbours' ground a few cells and a crown away.
            int margin = Flora.LookAround;
            TerrainContext withSites = ctx.WithSites(minCell * Flora.Grid - margin, (maxCell + 1) * Flora.Grid + margin, Allocator.TempJob);
            new TreeScanJob { Width = size.x, MinCell = minCell, Alone = alone, Context = withSites, Trees = trees, Found = found }
                .Schedule(count, 4).Complete();
            withSites.Sites.Dispose();
            var list = new System.Collections.Generic.List<TreeSite>();
            for (int i = 0; i < count; i++)
                if (found[i]) list.Add(trees[i]);
            trees.Dispose();
            found.Dispose();
            return list;
        }
    }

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

namespace Hearth.Voxels
{
    /// <summary>
    /// One tree looked up on the main thread, under Burst: the tree whose trunk corner a voxel
    /// is, or the one whose wood a voxel belongs to. The generator behind it (terrain columns,
    /// the neighbours' spacing) costs tens of milliseconds as plain C#; compiled it is a blink.
    /// </summary>
    [Unity.Burst.BurstCompile]
    public struct TreeLookupJob : IJob
    {
        [ReadOnly] public TerrainContext Context;
        public int3 Voxel;
        public bool Containing;
        [WriteOnly] public NativeArray<TreeSite> Tree;
        [WriteOnly] public NativeArray<bool> Found;

        public void Execute()
        {
            TreeSite tree;
            Found[0] = Containing ? Flora.TryTreeContaining(Voxel, Context, out tree) : Flora.TryStandingTreeAt(Voxel, Context, out tree);
            Tree[0] = tree;
        }

        /// <summary>Flora.TryStandingTreeAt (or TryTreeContaining), the same answer, compiled.</summary>
        public static bool Find(in TerrainContext ctx, int3 voxel, bool containing, out TreeSite tree)
        {
            var trees = new NativeArray<TreeSite>(1, Allocator.TempJob);
            var found = new NativeArray<bool>(1, Allocator.TempJob);
            // The feature-site table for the ground the lookup reads (as TreeScanJob does).
            int margin = Flora.LookAround + Flora.CrownRadius + Flora.Grid;
            TerrainContext withSites = ctx.WithSites(voxel.xz - margin, voxel.xz + margin, Allocator.TempJob);
            new TreeLookupJob { Context = withSites, Voxel = voxel, Containing = containing, Tree = trees, Found = found }.Run();
            withSites.Sites.Dispose();
            tree = trees[0];
            bool ok = found[0];
            trees.Dispose();
            found.Dispose();
            return ok;
        }
    }
}
