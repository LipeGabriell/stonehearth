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
        /// <summary>The desert's: a green column, arms on the bigger ones (Flora.CactusChance).</summary>
        Cactus = 6,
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
        public bool Exists => Kind != TreeKind.None;
        public int Top => Base.y + Flora.ShapeHead(Flora.ModelOf(this) * TreeShapes.Stride + 4) - 1;
        /// <summary>Trunk width in columns, as its model has it (oaks 1, 2, 3, 4; others 1, 1, 2).</summary>
        public int Trunk => Flora.TrunkOf(Kind, Size);
        public bool BearsFruit => Kind == TreeKind.Apple || Kind == TreeKind.Orange;
        /// <summary>Logs it gives when felled.</summary>
        public int Logs => Size switch { TreeSize.Small => 1, TreeSize.Medium => 2, TreeSize.Large => 3, _ => 4 };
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
        /// <summary>Share of the desert's grid cells that grow a cactus.</summary>
        public const float CactusChance = 0.12f;
        /// <summary>Farthest a crown reaches sideways from its trunk's base column (an ancient oak's).</summary>
        public const int CrownRadius = TreeShapes.MaxReach > 6 ? TreeShapes.MaxReach : 6;
        /// <summary>Tallest tree, ground to top leaf.</summary>
        public const int MaxHeight = TreeShapes.MaxHeight > 17 ? TreeShapes.MaxHeight : 17;

        /// <summary>How far past a rectangle of columns its trees' questions about the ground may
        /// reach (their crowns, their neighbours' trunks and branches): margin for site tables.</summary>
        public const int LookAround = 2 * CrownRadius + 6 * Grid;

        public static int TrunkOf(TreeKind kind, TreeSize size) => ShapeHead(Model(kind, size, 0) * TreeShapes.Stride + 2);

        /// <summary>A model header entry of the tree shapes. The tables are read in place: Burst
        /// takes static readonly arrays, not references.</summary>
        public static int ShapeHead(int i) => TreeShapes.Header[i];

        /// <summary>A box entry of the tree shapes.</summary>
        public static sbyte ShapeBox(int i) => TreeShapes.Boxes[i];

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

        /// <summary>A mixed hash (TerrainGenerator.Mix): the plain vector hash put trees in diagonal rows.</summary>
        static uint Hash(int2 cell, in TerrainContext ctx, uint salt) => TerrainGenerator.Mix(Hash(cell, ctx.SeedOffset, salt));

        static float Unit(uint h) => (h & 0xFFFFFF) / (float)0x1000000;

        /// <summary>Is there a tree in this grid cell, and where. Trunks and branches never pass
        /// through another tree's, and crowns do not crowd each other (they may overlap a little,
        /// small trees more than big ones): of two such trees the one ranking higher (bigger as
        /// rolled, then by its hash) stands and the other does not grow. A tree's own shape never
        /// depends on its neighbours, so this needs no order.</summary>
        public static bool TryTree(int2 cell, in TerrainContext ctx, out TreeSite tree)
        {
            if (!TryTreeAlone(cell, ctx, out tree)) return false;
            Roll me = RollCell(cell, ctx);
            int reach = math.max(WoodReach(me.Size), CrownReach(me.Size));
            int cells = (reach + math.max(WoodReach(TreeSize.Ancient), CrownReach(TreeSize.Ancient))) / (2 * Grid) + 2;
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
                int otherReach = math.max(WoodReach(o.Size), CrownReach(o.Size));
                if (math.cmax(gap) > reach + otherReach + 2 * Grid) continue;
                if (!TryTreeAlone(other, ctx, out TreeSite n)) continue;
                if (WoodMeets(tree, n) || Crowded(tree, n)) { tree = default; return false; }
            }
            return true;
        }

        /// <summary>How far each size of tree reaches from its trunk (wood or crown, the widest model):
        /// worked out once for a whole scan.</summary>
        internal static int4 Reaches()
        {
            int4 reach = 0;
            for (int s = 0; s < 4; s++) reach[s] = math.max(WoodReach((TreeSize)s), CrownReach((TreeSize)s));
            return reach;
        }

        /// <summary>Cells already rolled, each with the tree it grows on its own ground (none: default).</summary>
        internal interface ITriedCells
        {
            Roll Roll(int2 cell);
            TreeSite Alone(int2 cell);
        }

        /// <summary>How many grid cells away a tree may still be beaten by another.</summary>
        internal static int CellsAround(int mine, int widest) => (mine + widest) / (2 * Grid) + 2;

        /// <summary>TryTree's question (does a neighbour ranking higher keep this one from growing?), the cells
        /// round it already rolled and their trees already tried on their own ground.</summary>
        internal static bool Beaten<T>(int2 cell, in TreeSite tree, in T near, int4 reaches) where T : struct, ITriedCells
        {
            Roll me = near.Roll(cell);
            int reach = reaches[(int)me.Size];
            int cells = CellsAround(reach, reaches[3]);
            for (int dz = -cells; dz <= cells; dz++)
            for (int dx = -cells; dx <= cells; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int2 other = cell + new int2(dx, dz);
                Roll o = near.Roll(other);
                if (!o.Grows) continue;
                if (o.Rank < me.Rank || (o.Rank == me.Rank && (other.y < cell.y || (other.y == cell.y && other.x < cell.x)))) continue;
                int2 gap = math.abs(2 * (o.P - me.P));
                if (math.cmax(gap) > reach + reaches[(int)o.Size] + 2 * Grid) continue;
                TreeSite n = near.Alone(other);
                if (n.Exists && (WoodMeets(tree, n) || Crowded(tree, n))) return true;
            }
            return false;
        }

        /// <summary>How wooded a point is (the woods' noise, -1..1: above 0.3 the woods' heart,
        /// 0..0.3 their edge, below 0 the open).</summary>
        public static float ForestAt(float2 p, in TerrainContext ctx) => ctx.Map.Blocks.Made
            // No mundo novo os bosques e as clareiras já estão no mapa (0 a 7).
            ? Geo.GeoBlocks.WoodsOf(ctx.Map.Blocks.Cover[ctx.Map.Blocks.Index((int2)math.floor(p))]) * 0.13f - 0.12f
            : noise.snoise(p * 0.012f + ctx.SeedOffset * 2.3f + 91.7f);

        /// <summary>The species that rules the stand a point is in: the woods grow in stands of
        /// one kind (a stand ~50 voxels across, its own kind from a hash), not a mix tree by tree.
        /// 0 oak, 1 pine, 2 birch.</summary>
        static int StandKind(float2 p, in TerrainContext ctx)
        {
            // The nearest of jittered stand centres (a Voronoi cell), so stands have irregular edges.
            float2 q = p / StandSize;
            int2 c = (int2)math.floor(q);
            float best = float.MaxValue;
            uint kind = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int2 n = c + new int2(dx, dz);
                uint h = Hash(n, ctx, 9);
                float2 centre = n + new float2((h & 0xFF) / 255f, ((h >> 8) & 0xFF) / 255f);
                float d = math.distancesq(q, centre);
                if (d < best) { best = d; kind = h >> 16; }
            }
            uint pick = kind % 100u;
            return pick < 50u ? 0 : pick < 75u ? 1 : 2;
        }

        const float StandSize = 48f;

        internal struct Roll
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
        internal static Roll RollCell(int2 cell, in TerrainContext ctx)
        {
            var r = new Roll { H = Hash(cell, ctx, 1) };
            r.P = cell * Grid + new int2((int)(r.H % Grid), (int)((r.H >> 8) % Grid));
            float2 fp = r.P;
            r.Forest = ForestAt(fp, ctx);
            // H4-5: a floresta ancestral é mata fechada entre as árvores ancestrais.
            bool ancient = ctx.Map.Forest.Exists && AncientGrove.InForest(ctx.Map, fp);
            if (ancient) r.Forest = math.max(r.Forest, 0.45f);
            float glade = noise.snoise(fp * 0.05f + ctx.SeedOffset * 1.7f - 33.1f);
            float chance = r.Forest > 0.3f ? 0.75f : r.Forest > 0f ? 0.2f : ctx.Map.Blocks.Made ? 0.045f : 0.025f;
            // Generator 17: woods line the rivers (the riparian strip), thick near the water.
            float riparian = ctx.Map.RiparianAt(fp);
            // No mundo novo a mata da margem já está no mapa, com as clareiras por onde a água aparece.
            if (ctx.Map.Blocks.Made) riparian = r.Forest > 0f ? riparian * 0.6f : 0f;
            if (r.Forest > 0f && glade > 0.6f && riparian < 0.35f) chance = 0f; // a clearing
            if (riparian > 0f) chance = math.max(chance, 0.2f + 0.65f * riparian);
            // Nada nasce na estrada nem encostado nela.
            if (ctx.Map.Blocks.Made && chance > 0f)
                for (int k = 0; k < 9; k++)
                    if (ctx.Map.Blocks.IsRoad(ctx.Map.Blocks.Index(r.P + new int2(k % 3, k / 3) * 3 - 2))) { chance = 0f; break; }
            r.S = math.hash(new int2((int)r.H, 0x5EED));
            float roll = Unit(r.S);
            // Deep in the woods the trees are older and bigger (the young ones shaded out); at the
            // edges and in the open they are smaller.
            float deep = math.saturate((r.Forest - 0.3f) / 0.4f);
            float edge = 1f - math.saturate(r.Forest / 0.3f);
            r.Size = roll < 0.02f + 0.08f * deep && r.Forest > 0.2f ? TreeSize.Ancient
                : roll < 0.22f + 0.2f * deep ? TreeSize.Large
                : roll < 0.62f + 0.1f * deep - 0.12f * edge ? TreeSize.Medium : TreeSize.Small;
            r.Rank = ((uint)r.Size << 30) | (math.hash(new int2((int)r.H, 0x2A4C)) >> 2);
            r.Grows = Unit(r.H >> 4) < chance;
            // H4-5: nada cresce nas clareiras da floresta ancestral nem encostado numa árvore ancestral.
            if (r.Grows && ancient && (AncientGrove.Clearing(ctx.Map, fp, ctx.SeedOffset) || AncientGrove.Crowds(ctx.Map, fp, 3f)))
                r.Grows = false;
            // H4-4: no pântano crescem os salgueiros-do-brejo, não as árvores comuns.
            if (r.Grows && ctx.Map.Swamp.Exists && Swamp.InSwamp(ctx.Map.Swamp, fp, ctx.SeedOffset)) r.Grows = false;
            return r;
        }

        /// <summary>How far a size's crown may reach from its trunk's middle, doubled: the widest of
        /// its models, of any kind.</summary>
        static int CrownReach(TreeSize size)
        {
            int r = 0;
            for (int k = 0; k < TreeShapes.First.Length; k++)
            {
                int first = TreeShapes.First[k] + math.min((int)size, TreeShapes.Sizes[k] - 1) * TreeShapes.Variants;
                for (int v = 0; v < TreeShapes.Variants; v++) r = math.max(r, ModelCrown(first + v));
            }
            return r + 1;
        }

        static int ModelCrown(int model)
        {
            int h = model * TreeShapes.Stride, c2 = ShapeHead(h + 2) - 1;
            return math.max(math.max(math.abs(2 * ShapeHead(h + 5) - c2), math.abs(2 * ShapeHead(h + 6) - c2)),
                            math.max(math.abs(2 * ShapeHead(h + 7) - c2), math.abs(2 * ShapeHead(h + 8) - c2))) + 1;
        }

        /// <summary>Would these two crowns crowd each other: their trunks closer than a share of their
        /// crowns' reaches (small trees may stand closer, big ones need their room)?</summary>
        static bool Crowded(in TreeSite a, in TreeSite b)
        {
            int2 ma = 2 * a.Base.xz + (a.Trunk - 1), mb = 2 * b.Base.xz + (b.Trunk - 1);
            int d = math.cmax(math.abs(ma - mb));
            int ra = ModelCrown(ModelOf(a)), rb = ModelCrown(ModelOf(b));
            float share = a.Size == TreeSize.Small || b.Size == TreeSize.Small ? 0.3f
                : a.Size >= TreeSize.Large && b.Size >= TreeSize.Large ? 0.5f : 0.4f;
            if (a.Kind == TreeKind.Pine && b.Kind == TreeKind.Pine) share += 0.1f; // dense pines would read as one dark mass
            return d < (ra + rb) * share;
        }

        /// <summary>How far a tree's wood may reach from its trunk's middle, doubled: the widest of
        /// its size's models, of any kind.</summary>
        static int WoodReach(TreeSize size)
        {
            int r = 0;
            for (int k = 0; k < TreeShapes.First.Length; k++)
            {
                int first = TreeShapes.First[k] + math.min((int)size, TreeShapes.Sizes[k] - 1) * TreeShapes.Variants;
                for (int v = 0; v < TreeShapes.Variants; v++) r = math.max(r, ShapeHead((first + v) * TreeShapes.Stride + 9));
            }
            return r + 1;
        }


        /// <summary>Box i of a tree, turned and placed in the world (false: not wood).</summary>
        public static int BoxCount(in TreeSite t) => ShapeHead(ModelOf(t) * TreeShapes.Stride + 1);

        public static bool WoodBox(in TreeSite t, int i, out int3 lo, out int3 hi)
        {
            int w = t.Trunk;
            int b = (ShapeHead(ModelOf(t) * TreeShapes.Stride) + i) * 7;
            lo = hi = default;
            if (ShapeBox(b + 6) != TreeShapes.Wood) return false;
            int2 a = Turned(new int2(ShapeBox(b), ShapeBox(b + 2)), w, t.Turn);
            int2 c = Turned(new int2(ShapeBox(b + 3), ShapeBox(b + 5)), w, t.Turn);
            lo = t.Base + new int3(math.min(a.x, c.x), ShapeBox(b + 1), math.min(a.y, c.y));
            hi = t.Base + new int3(math.max(a.x, c.x), ShapeBox(b + 4), math.max(a.y, c.y));
            return true;
        }

        /// <summary>The cells where a fruit tree's fruit hang (whether picked or not), in the world.</summary>
        public static void FruitCells(in TreeSite t, System.Collections.Generic.List<int3> cells)
        {
            cells.Clear();
            int n = BoxCount(t), w = t.Trunk;
            int first = ShapeHead(ModelOf(t) * TreeShapes.Stride);
            for (int i = 0; i < n; i++)
            {
                int b = (first + i) * 7;
                if (ShapeBox(b + 6) != TreeShapes.Fruit) continue;
                int2 a = Turned(new int2(ShapeBox(b), ShapeBox(b + 2)), w, t.Turn);
                cells.Add(t.Base + new int3(a.x, ShapeBox(b + 1), a.y));
            }
        }

        /// <summary>Does any block of the tree (wood or leaves) fall in the box lo..hi?</summary>
        public static bool Touches(in TreeSite t, int3 lo, int3 hi)
        {
            int n = BoxCount(t), w = t.Trunk;
            int first = ShapeHead(ModelOf(t) * TreeShapes.Stride);
            for (int i = 0; i < n; i++)
            {
                int b = (first + i) * 7;
                int2 a = Turned(new int2(ShapeBox(b), ShapeBox(b + 2)), w, t.Turn);
                int2 e = Turned(new int2(ShapeBox(b + 3), ShapeBox(b + 5)), w, t.Turn);
                int3 blo = t.Base + new int3(math.min(a.x, e.x), ShapeBox(b + 1), math.min(a.y, e.y));
                int3 bhi = t.Base + new int3(math.max(a.x, e.x), ShapeBox(b + 4), math.max(a.y, e.y));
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
            uint h = roll.H, s = roll.S;
            // Cacti grow where trees do not (the desert): a cell that grows no tree may still
            // grow one, so only those few cells look at the ground here.
            bool maybeCactus = Unit(h >> 8) < CactusChance;
            if (!roll.Grows && !maybeCactus) return false;
            int2 p = roll.P;
            float forest = roll.Forest;

            TerrainColumn column = TerrainGenerator.Column(p.x, p.y, ctx);
            bool desert = column.Biome == Biome.Desert;
            if (column.HasWater || column.Rocky || column.Volcano != 0 || (desert ? !maybeCactus : !roll.Grows)) return false; // H4-6: nada no cone nem no anel
            // Flat ground around the trunk: no trees hanging over cliff edges or in river banks.
            for (int d = 0; d < 4; d++)
            {
                int2 q = p + (d == 0 ? new int2(2, 0) : d == 1 ? new int2(-2, 0) : d == 2 ? new int2(0, 2) : new int2(0, -2));
                TerrainColumn n = TerrainGenerator.Column(q.x, q.y, ctx);
                if (n.Surface != column.Surface || n.HasWater) return false;
            }

            bool riverside = column.Riparian > 40;                       // the riparian woods
            // The woods grow in stands of one kind (oak, pine or birch), a few of other kinds among
            // them; high dry ground leans to pines. By the water, oaks and many birches (the
            // pioneers of the banks); at the woods' edges and in the open, now and then a fruit tree.
            float species = Unit(math.hash(new int2((int)h, 0x5BEC1E)));
            int stand = StandKind(p, ctx);
            if (column.Surface >= TerrainGenerator.MountainBase && stand == 0 && species < 0.4f) stand = 1;
            if (Unit(h >> 12) < 0.18f) stand = (stand + 1 + (int)(species * 2f)) % 3; // a stranger in the stand
            TreeKind kind = desert ? TreeKind.Cactus
                : column.Biome == Biome.Cold ? TreeKind.Pine
                : riverside ? (species > 0.55f ? TreeKind.Birch : TreeKind.Oak)
                : forest < 0.3f && species < 0.3f ? (species < 0.15f ? TreeKind.Apple : TreeKind.Orange)
                : stand == 1 ? TreeKind.Pine : stand == 2 ? TreeKind.Birch : TreeKind.Oak;
            TreeSize size = desert ? (TreeSize)((s >> 20) % 3u) : roll.Size;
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
                };
                tree.TrunkHeight = ShapeHead(ModelOf(tree) * TreeShapes.Stride + 3);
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

        /// <summary>The column where a cell's bush would stand, if it has one.</summary>
        static int2 BushPlace(int2 cell, in TerrainContext ctx)
        {
            uint h = Hash(cell, ctx, 2);
            return cell * Grid + new int2((int)((h >> 8) % Grid), (int)((h >> 16) % Grid));
        }

        /// <summary>A berry bush in this grid cell (offset grid, sparser than trees).</summary>
        public static bool TryBush(int2 cell, in TerrainContext ctx, out int3 voxel)
        {
            voxel = default;
            uint h = Hash(cell, ctx, 2);
            if (Unit(h) >= 0.15f) return false;
            int2 p = BushPlace(cell, ctx);
            TerrainColumn column = TerrainGenerator.Column(p.x, p.y, ctx);
            if (column.HasWater || column.Rocky || column.Volcano != 0 || column.Biome != Biome.Temperate || column.Boulder || column.Beach) return false;
            if (column.Mossy && (AncientGrove.Clearing(ctx.Map, p, ctx.SeedOffset) || AncientGrove.Crowds(ctx.Map, p, 2f))) return false; // H4-5
            // Bushes crowd the riverside and the woods' edge (the shrub belt between wood and meadow);
            // few in the woods' shade, some out in the open.
            float forest = ForestAt(p, ctx);
            // (About half as many as before: berries are a help in the first days, not a larder.)
            float belt = forest > -0.12f && forest < 0.3f ? 0.06f : forest >= 0.3f ? -0.02f : 0f;
            if (Unit(h) >= 0.03f + belt + 0.09f * column.Riparian / 255f) return false;
            voxel = new int3(p.x, column.Surface + 1, p.y);
            return true;
        }

        /// <summary>The block a tree puts in a voxel, or Air. These blocks are what villagers bump
        /// into and fell; the tree is drawn by its voxel-art model over them.</summary>
        public static ushort TreeBlock(in TreeSite tree, int3 v) =>
            ShapeBlock(ModelOf(tree), tree.Turn, tree.Trunk, v - tree.Base, LeafBlock(tree.Kind));

        /// <summary>A tree model's block at d (from its trunk's corner block, in the world, turned):
        /// turned back about the trunk's middle, then looked up in its boxes. Wood (logs) wins over
        /// a fruit, a fruit over leaves (the tree's own leaf block).</summary>
        public static ushort ShapeBlock(int model, int turn, int trunk, int3 d, ushort leafBlock)
        {
            // (The shape tables are read in place: Burst takes static readonly arrays, not references to them.)
            int h = model * TreeShapes.Stride;
            if (d.y < 0 || d.y >= ShapeHead(h + 4)) return BlockIds.Air;
            // Offsets from the trunk's middle, doubled to stay whole; turning back is (x, z) -> (-z, x).
            int2 q = 2 * d.xz - (trunk - 1);
            for (int i = 0; i < turn; i++) q = new int2(-q.y, q.x);
            int2 l = (q + (trunk - 1)) / 2;
            if (l.x < ShapeHead(h + 5) || l.x > ShapeHead(h + 6)
                || l.y < ShapeHead(h + 7) || l.y > ShapeHead(h + 8)) return BlockIds.Air;
            int first = ShapeHead(h), count = ShapeHead(h + 1);
            bool leaves = false, fruit = false;
            for (int b = first * 7, end = (first + count) * 7; b < end; b += 7)
            {
                if (l.x < ShapeBox(b) || l.x > ShapeBox(b + 3) || d.y < ShapeBox(b + 1)
                    || d.y > ShapeBox(b + 4) || l.y < ShapeBox(b + 2) || l.y > ShapeBox(b + 5)) continue;
                sbyte kind = ShapeBox(b + 6);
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
        public static void Collect(int2 min, int2 max, in TerrainContext ctx, NativeList<TreeSite> trees, NativeList<int3> bushes, in TreeTable table = default)
        {
            int2 c0 = (int2)math.floor((float2)(min - CrownRadius) / Grid);
            int2 c1 = (int2)math.floor((float2)(max + CrownRadius) / Grid);
            for (int cz = c0.y; cz <= c1.y; cz++)
            for (int cx = c0.x; cx <= c1.x; cx++)
            {
                if (table.TryGet(new int2(cx, cz), out TreeSite tree) ? tree.Exists : TryTree(new int2(cx, cz), ctx, out tree)) trees.Add(tree);
                int2 place = BushPlace(new int2(cx, cz), ctx);
                if (math.all(place >= min & place <= max) && TryBush(new int2(cx, cz), ctx, out int3 bush))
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
            int b = (ShapeHead(ModelOf(t) * TreeShapes.Stride) + i) * 7;
            int2 a = Turned(new int2(ShapeBox(b), ShapeBox(b + 2)), w, t.Turn);
            int2 c = Turned(new int2(ShapeBox(b + 3), ShapeBox(b + 5)), w, t.Turn);
            lo = t.Base + new int3(math.min(a.x, c.x), ShapeBox(b + 1), math.min(a.y, c.y));
            hi = t.Base + new int3(math.max(a.x, c.x), ShapeBox(b + 4), math.max(a.y, c.y));
            sbyte kind = ShapeBox(b + 6);
            block = kind == TreeShapes.Wood ? BlockIds.Log : kind == TreeShapes.Fruit ? BlockIds.Fruit : LeafBlock(t.Kind);
        }
    }
}

namespace Hearth.Voxels
{
    /// <summary>
    /// The trees of a rectangle of grid cells, under Burst. First every cell, with a margin round the rectangle, is
    /// rolled and its tree tried on its own ground; then each tree of the rectangle is held against its neighbours,
    /// read from there. (Asked one by one, each tree tried all its neighbours anew: the same ground, looked at dozens
    /// of times.) Begin leaves it running and Take waits for it; Scan does both.
    /// </summary>
    public struct TreeScan : System.IDisposable
    {
        [Unity.Burst.BurstCompile]
        struct AloneJob : Unity.Jobs.IJobFor
        {
            public int2 Min;
            public int Width, Margin, Height;
            [ReadOnly] public TerrainContext Context;
            [WriteOnly] public NativeArray<Flora.Roll> Rolls;
            [WriteOnly] public NativeArray<TreeSite> Alone;

            public void Execute(int i)
            {
                var at = new int2(i % Width, i / Width);
                Flora.Roll roll = Flora.RollCell(Min + at, Context);
                Rolls[i] = roll;
                // (Round the rectangle only what may beat a tree of it matters: a cactus beats none.)
                bool mine = at.x >= Margin && at.x < Width - Margin && at.y >= Margin && at.y < Height - Margin;
                Alone[i] = (mine || roll.Grows) && Flora.TryTreeAlone(Min + at, Context, out TreeSite tree) ? tree : default;
            }
        }

        [Unity.Burst.BurstCompile]
        struct StandsJob : Unity.Jobs.IJobFor, Flora.ITriedCells
        {
            public int2 Min, First;
            public int Width, Columns;
            public bool AloneOnly;
            public int4 Reaches;
            [ReadOnly] public NativeArray<Flora.Roll> Rolls;
            [ReadOnly] public NativeArray<TreeSite> Alone;
            [WriteOnly] public NativeArray<TreeSite> Trees;

            int At(int2 cell) => cell.x - Min.x + (cell.y - Min.y) * Width;
            public Flora.Roll Roll(int2 cell) => Rolls[At(cell)];
            TreeSite Flora.ITriedCells.Alone(int2 cell) => Alone[At(cell)];

            public void Execute(int i)
            {
                int2 cell = First + new int2(i % Columns, i / Columns);
                TreeSite tree = Alone[At(cell)];
                Trees[i] = tree.Exists && (AloneOnly || !Flora.Beaten(cell, tree, this, Reaches)) ? tree : default;
            }
        }

        public Unity.Jobs.JobHandle Handle;
        NativeArray<Flora.Roll> _rolls;
        NativeArray<TreeSite> _alone, _trees;
        FeatureSiteGrid _sites;

        /// <summary>Start looking for the generated trees in the grid cells from minCell to maxCell. alone: each on its
        /// own ground, neighbours aside (some of these never grow: check the world's blocks before trusting one).
        /// background: on one worker thread, out of the way of the frame's own work; otherwise on all of them.</summary>
        public static TreeScan Begin(in TerrainContext ctx, int2 minCell, int2 maxCell, bool alone = false, bool background = false)
        {
            int4 reaches = Flora.Reaches();
            int margin = alone ? 0 : Flora.CellsAround(reaches[3], reaches[3]);
            int2 min = minCell - margin, size = maxCell - minCell + 1, whole = size + 2 * margin;
            int ground = Flora.LookAround;
            TerrainContext withSites = ctx.WithSites(min * Flora.Grid - ground, (maxCell + margin + 1) * Flora.Grid + ground, Allocator.Persistent, out Unity.Jobs.JobHandle sites);
            var scan = new TreeScan
            {
                _rolls = new NativeArray<Flora.Roll>(whole.x * whole.y, Allocator.Persistent, NativeArrayOptions.UninitializedMemory),
                _alone = new NativeArray<TreeSite>(whole.x * whole.y, Allocator.Persistent, NativeArrayOptions.UninitializedMemory),
                _trees = new NativeArray<TreeSite>(size.x * size.y, Allocator.Persistent, NativeArrayOptions.UninitializedMemory),
                _sites = withSites.Sites,
            };
            var first = new AloneJob { Min = min, Width = whole.x, Height = whole.y, Margin = margin, Context = withSites, Rolls = scan._rolls, Alone = scan._alone };
            var then = new StandsJob { Min = min, First = minCell, Width = whole.x, Columns = size.x, AloneOnly = alone, Reaches = reaches, Rolls = scan._rolls, Alone = scan._alone, Trees = scan._trees };
            scan.Handle = background
                ? then.Schedule(scan._trees.Length, first.Schedule(scan._alone.Length, sites))
                : then.ScheduleParallel(scan._trees.Length, 16, first.ScheduleParallel(scan._alone.Length, 4, sites));
            return scan;
        }

        /// <summary>The trees found (waiting for them if need be); the scan is spent.</summary>
        public System.Collections.Generic.List<TreeSite> Take()
        {
            Handle.Complete();
            var list = new System.Collections.Generic.List<TreeSite>();
            for (int i = 0; i < _trees.Length; i++)
                if (_trees[i].Exists) list.Add(_trees[i]);
            Dispose();
            return list;
        }

        public void Dispose()
        {
            Handle.Complete();
            if (!_trees.IsCreated) return;
            _rolls.Dispose();
            _alone.Dispose();
            _trees.Dispose();
            _sites.Dispose();
            _trees = default;
        }

        /// <summary>Generated trees in the grid cells from minCell to maxCell, now.</summary>
        public static System.Collections.Generic.List<TreeSite> Scan(in TerrainContext ctx, int2 minCell, int2 maxCell, bool alone = false) =>
            Begin(ctx, minCell, maxCell, alone).Take();
    }

    /// <summary>
    /// The trees that may reach into some columns of subchunks, worked out once for all of them (see TreeScan): filling
    /// each subchunk by itself would ask again for every tree of its column and of the ones beside it. Empty (default):
    /// it knows nothing, and who asks looks for itself.
    /// </summary>
    public struct TreeTable : System.IDisposable
    {
        [ReadOnly] NativeHashMap<int2, int> _at;
        [ReadOnly] NativeArray<TreeSite> _trees;

        /// <summary>Is this cell in the table? Then tree is the one standing in it, or none (not Exists).</summary>
        public bool TryGet(int2 cell, out TreeSite tree)
        {
            tree = default;
            if (!_at.IsCreated || !_at.TryGetValue(cell, out int i) || i >= _trees.Length) return false;
            tree = _trees[i];
            return true;
        }

        [Unity.Burst.BurstCompile]
        struct AloneJob : Unity.Jobs.IJobParallelFor
        {
            /// <summary>How many of the cells, the first ones, are the table's own; the others only stand round them.</summary>
            public int Own;
            [ReadOnly] public TerrainContext Context;
            [ReadOnly] public NativeArray<int2> Cells;
            [WriteOnly] public NativeArray<Flora.Roll> Rolls;
            [WriteOnly] public NativeArray<TreeSite> Alone;

            public void Execute(int i)
            {
                Flora.Roll roll = Flora.RollCell(Cells[i], Context);
                Rolls[i] = roll;
                Alone[i] = (i < Own || roll.Grows) && Flora.TryTreeAlone(Cells[i], Context, out TreeSite tree) ? tree : default;
            }
        }

        [Unity.Burst.BurstCompile]
        struct StandsJob : Unity.Jobs.IJobParallelFor, Flora.ITriedCells
        {
            public int4 Reaches;
            [ReadOnly] public NativeArray<int2> Cells;
            [ReadOnly] public NativeHashMap<int2, int> At;
            [ReadOnly] public NativeArray<Flora.Roll> Rolls;
            [ReadOnly] public NativeArray<TreeSite> Alone;
            [WriteOnly] public NativeArray<TreeSite> Trees;

            public Flora.Roll Roll(int2 cell) => Rolls[At[cell]];
            TreeSite Flora.ITriedCells.Alone(int2 cell) => Alone[At[cell]];

            public void Execute(int i)
            {
                TreeSite tree = Alone[i];
                Trees[i] = tree.Exists && !Flora.Beaten(Cells[i], tree, this, Reaches) ? tree : default;
            }
        }

        /// <summary>For the columns of these subchunks. Both the context (with its table of sites) and what is given
        /// here must outlive ready.</summary>
        public static TreeTable For(NativeArray<int3> subchunks, int3 size, in TerrainContext ctx, out Unity.Jobs.JobHandle ready, Unity.Jobs.JobHandle after = default)
        {
            int4 reaches = Flora.Reaches();
            int margin = Flora.CellsAround(reaches[3], reaches[3]);
            var columns = new NativeHashSet<int2>(subchunks.Length, Allocator.Temp);
            for (int i = 0; i < subchunks.Length; i++) columns.Add(subchunks[i].xz);
            var at = new NativeHashMap<int2, int>(columns.Count * 256, Allocator.TempJob);
            var cells = new NativeList<int2>(columns.Count * 256, Allocator.TempJob);
            int own = 0;
            for (int ring = 0; ring <= margin; ring += margin)
            {
                foreach (int2 column in columns)
                {
                    int2 min = column * size.xz;
                    int2 c0 = (int2)math.floor((float2)(min - Flora.CrownRadius) / Flora.Grid) - ring;
                    int2 c1 = (int2)math.floor((float2)(min + size.xz - 1 + Flora.CrownRadius) / Flora.Grid) + ring;
                    for (int z = c0.y; z <= c1.y; z++)
                    for (int x = c0.x; x <= c1.x; x++)
                        if (at.TryAdd(new int2(x, z), cells.Length)) cells.Add(new int2(x, z));
                }
                if (ring == 0) own = cells.Length;
            }
            columns.Dispose();
            var rolls = new NativeArray<Flora.Roll>(cells.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var alone = new NativeArray<TreeSite>(cells.Length, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            var table = new TreeTable { _at = at, _trees = new NativeArray<TreeSite>(own, Allocator.TempJob, NativeArrayOptions.UninitializedMemory) };
            Unity.Jobs.JobHandle tried = new AloneJob { Own = own, Context = ctx, Cells = cells.AsArray(), Rolls = rolls, Alone = alone }.Schedule(cells.Length, 8, after);
            ready = new StandsJob { Reaches = reaches, Cells = cells.AsArray(), At = at, Rolls = rolls, Alone = alone, Trees = table._trees }.Schedule(own, 8, tried);
            cells.Dispose(ready);
            rolls.Dispose(ready);
            alone.Dispose(ready);
            return table;
        }

        public void Dispose()
        {
            _at.Dispose();
            _trees.Dispose();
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

        /// <summary>Generated bush voxels in the grid cells from minCell to maxCell, now.</summary>
        public static System.Collections.Generic.List<int3> Scan(in TerrainContext ctx, int2 minCell, int2 maxCell) => Begin(ctx, minCell, maxCell).Take();

        /// <summary>The same, left running (background: on one worker thread).</summary>
        public static SpotScan Begin(in TerrainContext ctx, int2 minCell, int2 maxCell, bool background = false)
        {
            int2 size = maxCell - minCell + 1;
            int count = size.x * size.y;
            // Margin: a bush may sit anywhere in its cell, and sites shape the ground under it.
            TerrainContext withSites = ctx.WithSites(minCell * Flora.Grid - Flora.Grid, (maxCell + 2) * Flora.Grid, Allocator.Persistent, out Unity.Jobs.JobHandle sites);
            var scan = new SpotScan(count, withSites.Sites);
            var job = new BushScanJob { Width = size.x, MinCell = minCell, Context = withSites, Bushes = scan.Spots, Found = scan.Found };
            scan.Handle = background ? job.Schedule(count, count, sites) : job.Schedule(count, 16, sites);
            return scan;
        }
    }

    /// <summary>The cave mushrooms of a rectangle of columns (only the few that may have one are looked at).</summary>
    [Unity.Burst.BurstCompile]
    public struct MushroomScanJob : Unity.Jobs.IJobParallelFor
    {
        public int Width;
        public int2 Min;
        [ReadOnly] public TerrainContext Context;
        [WriteOnly] public NativeArray<int3> Mushrooms;
        [WriteOnly] public NativeArray<bool> Found;

        public void Execute(int i)
        {
            int2 at = Min + new int2(i % Width, i / Width);
            int3 spot = default;
            Found[i] = TerrainGenerator.MushroomColumn(at.x, at.y, Context.SeedOffset)
                && TerrainGenerator.TryMushroom(at.x, at.y, TerrainGenerator.Column(at.x, at.y, Context), Context.SeedOffset, out spot);
            Mushrooms[i] = spot;
        }

        public static SpotScan Begin(in TerrainContext ctx, int2 min, int2 max, bool background = false)
        {
            int2 size = max - min + 1;
            int count = size.x * size.y;
            TerrainContext withSites = ctx.WithSites(min, max, Allocator.Persistent, out Unity.Jobs.JobHandle sites);
            var scan = new SpotScan(count, withSites.Sites);
            var job = new MushroomScanJob { Width = size.x, Min = min, Context = withSites, Mushrooms = scan.Spots, Found = scan.Found };
            scan.Handle = background ? job.Schedule(count, count, sites) : job.Schedule(count, 64, sites);
            return scan;
        }
    }

    /// <summary>Single voxels being looked for (bushes, mushrooms): Take waits for them.</summary>
    public struct SpotScan : System.IDisposable
    {
        public Unity.Jobs.JobHandle Handle;
        internal NativeArray<int3> Spots;
        internal NativeArray<bool> Found;
        FeatureSiteGrid _sites;

        internal SpotScan(int count, FeatureSiteGrid sites)
        {
            Handle = default;
            Spots = new NativeArray<int3>(count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            Found = new NativeArray<bool>(count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _sites = sites;
        }

        public System.Collections.Generic.List<int3> Take()
        {
            Handle.Complete();
            var list = new System.Collections.Generic.List<int3>();
            for (int i = 0; i < Spots.Length; i++)
                if (Found[i]) list.Add(Spots[i]);
            Dispose();
            return list;
        }

        public void Dispose()
        {
            Handle.Complete();
            if (!Spots.IsCreated) return;
            Spots.Dispose();
            Found.Dispose();
            _sites.Dispose();
            Spots = default;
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
        public ushort Of;
        [WriteOnly] public NativeArray<TreeSite> Tree;
        [WriteOnly] public NativeArray<bool> Found;

        public void Execute()
        {
            TreeSite tree;
            Found[0] = Containing ? Flora.TryTreeContaining(Voxel, Context, out tree, Of) : Flora.TryStandingTreeAt(Voxel, Context, out tree);
            Tree[0] = tree;
        }

        /// <summary>Flora.TryStandingTreeAt (or TryTreeContaining), the same answer, compiled.</summary>
        public static bool Find(in TerrainContext ctx, int3 voxel, bool containing, out TreeSite tree, ushort of = BlockIds.Log)
        {
            var trees = new NativeArray<TreeSite>(1, Allocator.TempJob);
            var found = new NativeArray<bool>(1, Allocator.TempJob);
            // The feature-site table for the ground the lookup reads (as TreeScan does).
            int margin = Flora.LookAround + Flora.CrownRadius + Flora.Grid;
            TerrainContext withSites = ctx.WithSites(voxel.xz - margin, voxel.xz + margin, Allocator.TempJob);
            new TreeLookupJob { Context = withSites, Voxel = voxel, Containing = containing, Of = of, Tree = trees, Found = found }.Run();
            withSites.Sites.Dispose();
            tree = trees[0];
            bool ok = found[0];
            trees.Dispose();
            found.Dispose();
            return ok;
        }
    }
}
