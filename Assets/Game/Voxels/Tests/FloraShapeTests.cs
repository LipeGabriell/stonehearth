using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>The trees' blocks are their models' voxels (one per block): wherever the drawing puts
    /// a voxel of the model, turned any of the four ways, the game has the same block.</summary>
    public class FloraShapeTests
    {
        static int3 Drawn(int3 local, int trunk, int turn)
        {
            // As FloraRenderSystem draws a tree: the voxel's offset from the trunk's middle, turned
            // by Unity's own rotation, from the middle of the trunk's blocks.
            float c = (trunk - 1) * 0.5f;
            Vector3 off = Quaternion.Euler(0f, turn * 90f, 0f) * new Vector3(local.x - c, 0f, local.z - c);
            return new int3((int)math.floor(trunk * 0.5f + off.x), local.y, (int)math.floor(trunk * 0.5f + off.z));
        }

        static bool InWood(int model, int3 p)
        {
            int h = model * TreeShapes.Stride;
            for (int b = TreeShapes.Header[h] * 7, end = (TreeShapes.Header[h] + TreeShapes.Header[h + 1]) * 7; b < end; b += 7)
                if (TreeShapes.Boxes[b + 6] == TreeShapes.Wood
                    && p.x >= TreeShapes.Boxes[b] && p.x <= TreeShapes.Boxes[b + 3]
                    && p.y >= TreeShapes.Boxes[b + 1] && p.y <= TreeShapes.Boxes[b + 4]
                    && p.z >= TreeShapes.Boxes[b + 2] && p.z <= TreeShapes.Boxes[b + 5]) return true;
            return false;
        }

        [Test]
        public void Trees_BlocksMatchTheDrawnModel_InEveryTurn()
        {
            int checkedVoxels = 0;
            for (int model = 0; model < TreeShapes.Models; model++)
            {
                int h = model * TreeShapes.Stride;
                int trunk = TreeShapes.Header[h + 2];
                TreeKind kind = TreeKind.Oak;
                for (int k = 0; k < TreeShapes.First.Length; k++)
                    if (model >= TreeShapes.First[k]) kind = (TreeKind)(k + 1);
                ushort leafBlock = Flora.LeafBlock(kind);
                if (kind == TreeKind.Oak) Assert.AreEqual(model / TreeShapes.Variants + 1, trunk, "an oak's trunk is as wide as its size says");
                Assert.That(trunk, Is.InRange(1, 4));
                for (int b = TreeShapes.Header[h] * 7, end = (TreeShapes.Header[h] + TreeShapes.Header[h + 1]) * 7; b < end; b += 7)
                {
                    // Two corners of each box.
                    var lo = new int3(TreeShapes.Boxes[b], TreeShapes.Boxes[b + 1], TreeShapes.Boxes[b + 2]);
                    var hi = new int3(TreeShapes.Boxes[b + 3], TreeShapes.Boxes[b + 4], TreeShapes.Boxes[b + 5]);
                    foreach (int3 local in new[] { lo, hi })
                    {
                        ushort want = TreeShapes.Boxes[b + 6] == TreeShapes.Wood || InWood(model, local) ? BlockIds.Log
                            : TreeShapes.Boxes[b + 6] == TreeShapes.Fruit ? BlockIds.Fruit : leafBlock;
                        for (int turn = 0; turn < 4; turn++)
                        {
                            int3 d = Drawn(local, trunk, turn);
                            Assert.AreEqual(want, Flora.ShapeBlock(model, turn, trunk, d, leafBlock), $"model {model}, voxel {local}, turn {turn}");
                            Assert.LessOrEqual(math.cmax(math.abs(d.xz)), Flora.CrownRadius, "within the reach the world looks for trees");
                            Assert.Less(d.y, Flora.MaxHeight);
                            checkedVoxels++;
                        }
                    }
                }
                // The trunk's corner block, where the game looks for a standing tree, is wood.
                for (int turn = 0; turn < 4; turn++)
                    Assert.AreEqual(BlockIds.Log, Flora.ShapeBlock(model, turn, trunk, int3.zero, leafBlock));
            }
            Assert.Greater(checkedVoxels, 500);
        }

        /// <summary>In a stretch of generated world, no two trees' trunks, roots or branches share
        /// a block (their leaves may), and no wood goes into the ground.</summary>
        [Test]
        public void World_TreesNeverCrossTrunksOrBranches_NorGrowIntoTheGround()
        {
            using var terrain = new TestTerrain(12345, 512);
            var trees = TreeScanJob.Scan(terrain.Context, new int2(10, 10), new int2(90, 90));
            int big = 0, crossed = 0, buried = 0;
            var counts = new int[4];
            for (int a = 0; a < trees.Count; a++)
            {
                TreeSite t = trees[a];
                counts[(int)t.Size]++;
                if (t.Size >= TreeSize.Large) big++;
                for (int i = 0; i < Flora.BoxCount(t); i++)
                {
                    if (!Flora.WoodBox(t, i, out int3 lo, out int3 hi)) continue;
                    for (int z = lo.z; z <= hi.z; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                        if (TerrainGenerator.Column(x, z, terrain.Context).Surface >= lo.y) buried++;
                    for (int b = a + 1; b < trees.Count; b++)
                    {
                        TreeSite o = trees[b];
                        if (math.cmax(math.abs(o.Base.xz - t.Base.xz)) > 2 * Flora.CrownRadius) continue;
                        for (int j = 0; j < Flora.BoxCount(o); j++)
                            if (Flora.WoodBox(o, j, out int3 olo, out int3 ohi) && math.all(lo <= ohi) && math.all(olo <= hi)) crossed++;
                    }
                }
            }
            var kinds = new int[6];
            foreach (TreeSite t in trees) kinds[(int)t.Kind]++;
            Debug.Log($"[FloraShapeTests] {trees.Count} trees: small {counts[0]}, medium {counts[1]}, large {counts[2]}, ancient {counts[3]}; "
                      + $"oak {kinds[1]}, pine {kinds[2]}, birch {kinds[3]}, apple {kinds[4]}, orange {kinds[5]}");
            Assert.Greater(kinds[3], 5, "birches among the trees");
            Assert.Greater(kinds[4] + kinds[5], 5, "fruit trees among the trees");
            Assert.Greater(trees.Count, 100, "a forest grows");
            Assert.Greater(big, 5, "with big trees in it");
            Assert.AreEqual(0, crossed, "wood boxes of two trees sharing blocks");
            Assert.AreEqual(0, buried, "wood boxes reaching into the ground");
        }

        /// <summary>Villagers (three blocks tall) walk under any tree: past the trunk and its roots
        /// (boxes standing on the foot row), nothing starts lower than the fourth block.</summary>
        [Test]
        public void Trees_LeaveHeadroomToWalkUnder()
        {
            for (int model = 0; model < TreeShapes.Models; model++)
            {
                int h = model * TreeShapes.Stride;
                for (int b = TreeShapes.Header[h] * 7, end = (TreeShapes.Header[h] + TreeShapes.Header[h + 1]) * 7; b < end; b += 7)
                {
                    int y0 = TreeShapes.Boxes[b + 1];
                    if (y0 == 0) continue; // the trunk and its roots
                    bool trunkUpper = TreeShapes.Boxes[b + 6] == TreeShapes.Wood && TreeShapes.Boxes[b] >= 0 && TreeShapes.Boxes[b + 2] >= 0
                        && TreeShapes.Boxes[b + 3] < TreeShapes.Header[h + 2] && TreeShapes.Boxes[b + 5] < TreeShapes.Header[h + 2];
                    if (trunkUpper) continue;
                    Assert.GreaterOrEqual(y0, CharacterScale.BodyCells, $"model {model}: a box starting at row {y0} blocks the way under it");
                }
            }
        }

        [Test]
        public void Pines_ComeInThreeSizes_AnAncientOneDrawnAsLarge()
        {
            var tree = new TreeSite { Kind = TreeKind.Pine, Size = TreeSize.Ancient, Base = new int3(0, 5, 0) };
            var large = tree;
            large.Size = TreeSize.Large;
            Assert.AreEqual(Flora.ModelOf(large), Flora.ModelOf(tree));
            Assert.AreEqual(BlockIds.Log, Flora.TreeBlock(tree, tree.Base));
            Assert.Greater(tree.Top, tree.Base.y + 12, "a big pine stands tall");
        }

        [Test]
        public void Oaks_BiggerGiveMoreWood_AndStandOnTheirWholeTrunk()
        {
            int[] logs = { 2, 5, 10, 20 };
            for (int size = 0; size < 4; size++)
            {
                var tree = new TreeSite { Kind = TreeKind.Oak, Size = (TreeSize)size, Base = new int3(10, 5, 10) };
                Assert.AreEqual(logs[size], tree.Logs);
                Assert.AreEqual(size + 1, tree.Trunk);
                for (int z = 0; z < tree.Trunk; z++)
                for (int x = 0; x < tree.Trunk; x++)
                for (byte turn = 0; turn < 4; turn++)
                {
                    tree.Turn = turn;
                    Assert.AreEqual(BlockIds.Log, Flora.TreeBlock(tree, tree.Base + new int3(x, 0, z)), $"size {size}: trunk column {x},{z}");
                }
                Assert.Greater(tree.Top, tree.Base.y + tree.Trunk * 3, "taller the thicker");
            }
        }

        /// <summary>The trees in half-block voxels grow in worlds made from generator 18; a world
        /// saved before keeps the trees it had (TreeShapesV16), so nothing it built lands inside a
        /// tree that changed shape.</summary>
        [Test]
        public void OlderWorlds_KeepTheirTrees_NewWorldsGrowTheNewOnes()
        {
            using var before = new TestTerrain(12345, 256, 17);
            using var now = new TestTerrain(12345, 256);
            Assert.IsTrue(Flora.OldShapes(before.Context));
            Assert.IsFalse(Flora.OldShapes(now.Context));
            int seen = 0;
            for (int cz = 4; cz < 48 && seen < 20; cz++)
            for (int cx = 4; cx < 48 && seen < 20; cx++)
            {
                if (!Flora.TryTreeAlone(new int2(cx, cz), before.Context, out TreeSite t)) continue;
                Assert.IsTrue(t.Old, "an older world's tree");
                int model = Flora.ModelOf(t);
                Assert.AreEqual(TreeShapesV16.Header[model * TreeShapesV16.Stride + 3], t.TrunkHeight, "its trunk as the old tree had it");
                // Every block the tree puts in the world is the old model's.
                for (int i = 0; i < Flora.BoxCount(t); i++)
                {
                    Flora.Box(t, i, out int3 lo, out int3 hi, out ushort block);
                    if (block == BlockIds.Log) Assert.AreEqual(BlockIds.Log, Flora.TreeBlock(t, lo), "its wood where the old model has it");
                }
                Assert.AreEqual(TreeShapesV16.Header[model * TreeShapesV16.Stride + 1], Flora.BoxCount(t));
                seen++;
            }
            Assert.Greater(seen, 5, "trees grow in the older world");
            seen = 0;
            for (int cz = 4; cz < 48 && seen < 20; cz++)
            for (int cx = 4; cx < 48 && seen < 20; cx++)
            {
                if (!Flora.TryTreeAlone(new int2(cx, cz), now.Context, out TreeSite t)) continue;
                Assert.IsFalse(t.Old);
                Assert.AreEqual(TreeShapes.Header[Flora.ModelOf(t) * TreeShapes.Stride + 1], Flora.BoxCount(t));
                seen++;
            }
            Assert.Greater(seen, 5, "trees grow in the new world");
        }
    }
}
