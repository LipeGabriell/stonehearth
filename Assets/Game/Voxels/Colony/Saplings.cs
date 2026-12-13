using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Village
{
    /// <summary>A spot the player marked for a tree: a farmer who knows the trade plants a sapling there.</summary>
    [InternalBufferCapacity(0)]
    public struct TreePlantOrder : IBufferElementData
    {
        public int3 Spot;
    }

    /// <summary>A tree the village planted: a sapling first (no blocks), then a small, medium and
    /// large tree of the world's own shapes, its blocks stamped as it grows.</summary>
    [InternalBufferCapacity(0)]
    public struct PlantedTree : IBufferElementData
    {
        public TreeSite Tree;
        /// <summary>-1 while a sapling; then the size it has reached.</summary>
        public int Stage;
        /// <summary>Days of growing so far (winter does not count).</summary>
        public float Days;
        /// <summary>Its blocks have been seen in the world since its last growth (so a missing foot log means felled).</summary>
        public bool Standing;
    }

    /// <summary>Saplings and replanting: felling sometimes leaves a sapling, an experienced farmer
    /// plants them, and they grow through the tree sizes over the days.</summary>
    public static class Saplings
    {
        /// <summary>Days from planting to each size (sapling → small → medium → large).</summary>
        public const float SmallAfter = 2f, MediumAfter = 5f, LargeAfter = 10f;
        /// <summary>Share of felled trees that leave a sapling.</summary>
        public const float SaplingChance = 0.5f;

        public static int StageFor(float days) =>
            days >= LargeAfter ? (int)TreeSize.Large : days >= MediumAfter ? (int)TreeSize.Medium : days >= SmallAfter ? (int)TreeSize.Small : -1;

        /// <summary>The tree that grows from a sapling here: pine in the cold, oak or birch elsewhere.</summary>
        public static TreeSite TreeAt(int3 spot, in TerrainContext ctx, TreeSize size)
        {
            TerrainColumn column = TerrainGenerator.Column(spot.x, spot.z, ctx);
            uint h = math.hash(spot);
            TreeKind kind = column.Biome == Biome.Cold ? TreeKind.Pine : h % 4 == 0 ? TreeKind.Birch : TreeKind.Oak;
            var tree = new TreeSite
            {
                Kind = kind,
                Size = size,
                Variant = (byte)((h >> 8) % TreeShapes.Variants),
                Turn = (byte)((h >> 16) & 3),
                Base = spot,
                Old = Flora.OldShapes(ctx), // an older world grows its older trees
            };
            tree.TrunkHeight = Flora.ShapeHead(tree.Old, Flora.ModelOf(tree) * TreeShapes.Stride + 3);
            return tree;
        }

        /// <summary>Grow every planted tree by dt (world seconds); a tree that reaches a new size
        /// has its old blocks taken away and the new ones put where there is room.</summary>
        public static void Grow(EntityManager em, Entity colony, float dt, Season season, DynamicBuffer<VoxelEditRequest> edits, ref VoxelReader world)
        {
            if (!em.HasBuffer<PlantedTree>(colony) || season == Season.Winter) return;
            DynamicBuffer<PlantedTree> trees = em.GetBuffer<PlantedTree>(colony);
            TerrainContext ctx = default;
            bool haveCtx = false;
            for (int i = trees.Length - 1; i >= 0; i--)
            {
                PlantedTree t = trees[i];
                // Felled (its foot log gone) after it stood: forget it. Just grown, its blocks may not be in yet.
                if (t.Stage >= 0 && world.IsLoaded(t.Tree.Base))
                {
                    if (world.Block(t.Tree.Base) == BlockIds.Log) t.Standing = true;
                    else if (t.Standing) { trees.RemoveAt(i); continue; }
                }
                t.Days += dt / WorldTime.DayLength;
                int stage = StageFor(t.Days);
                if (stage > t.Stage)
                {
                    if (!haveCtx) { ctx = VoxelWorldBootstrap.TerrainContextOf(em); haveCtx = true; }
                    s_cleared.Clear();
                    if (t.Stage >= 0) Stamp(t.Tree, edits, ref world, clear: true);
                    t.Tree = TreeAt(t.Tree.Base, ctx, (TreeSize)stage);
                    Stamp(t.Tree, edits, ref world, clear: false);
                    t.Stage = stage;
                    t.Standing = false;
                }
                trees[i] = t;
            }
        }

        /// <summary>What the smaller tree's clearing takes away this growth: the bigger one may build there
        /// (the edits are applied in order, the clearing first).</summary>
        static readonly System.Collections.Generic.HashSet<int3> s_cleared = new System.Collections.Generic.HashSet<int3>();

        static void Stamp(in TreeSite tree, DynamicBuffer<VoxelEditRequest> edits, ref VoxelReader world, bool clear)
        {
            for (int i = 0, n = Flora.BoxCount(tree); i < n; i++)
            {
                Flora.Box(tree, i, out int3 lo, out int3 hi, out ushort block);
                if (block == BlockIds.Fruit) continue;
                for (int y = lo.y; y <= hi.y; y++)
                for (int z = lo.z; z <= hi.z; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    var p = new int3(x, y, z);
                    ushort now = world.Block(p);
                    if (clear ? now == block : now == BlockIds.Air || s_cleared.Contains(p))
                    {
                        edits.Add(new VoxelEditRequest { Voxel = p, Block = clear ? BlockIds.Air : block });
                        if (clear) s_cleared.Add(p);
                    }
                }
            }
        }

        /// <summary>The planted tree standing at this trunk base, if any.</summary>
        public static bool TryPlantedAt(EntityManager em, Entity colony, int3 trunkBase, out TreeSite tree, out int index)
        {
            tree = default;
            index = -1;
            if (!em.HasBuffer<PlantedTree>(colony)) return false;
            DynamicBuffer<PlantedTree> trees = em.GetBuffer<PlantedTree>(colony);
            for (int i = 0; i < trees.Length; i++)
                if (trees[i].Stage >= 0 && trees[i].Tree.Base.Equals(trunkBase)) { tree = trees[i].Tree; index = i; return true; }
            return false;
        }

        public static void Plant(EntityManager em, Entity colony, int3 spot)
        {
            if (!em.HasBuffer<PlantedTree>(colony)) em.AddBuffer<PlantedTree>(colony);
            em.GetBuffer<PlantedTree>(colony).Add(new PlantedTree { Tree = new TreeSite { Kind = TreeKind.Oak, Base = spot }, Stage = -1 });
        }
    }
}
