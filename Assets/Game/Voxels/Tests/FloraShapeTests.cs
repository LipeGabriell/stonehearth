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

        /// <summary>Each cell asked by itself, with its neighbours tried anew: the plain answer a scan must give.</summary>
        [Unity.Burst.BurstCompile]
        struct OneByOneJob : Unity.Jobs.IJobParallelFor
        {
            public int2 First;
            public int Width;
            [Unity.Collections.ReadOnly] public TerrainContext Context;
            [Unity.Collections.WriteOnly] public Unity.Collections.NativeArray<TreeSite> Trees;
            public void Execute(int i) => Trees[i] = Flora.TryTree(First + new int2(i % Width, i / Width), Context, out TreeSite tree) ? tree : default;
        }

        [Test]
        public void AScan_FindsTheSameTrees_AsAskingCellByCell([Values(TerrainStyles.Natural, TerrainStyles.Highlands)] byte style)
        {
            const int Side = 512, Cells = 60;
            using var map = WorldMap.Create(4321, new int2(Side), Unity.Collections.Allocator.TempJob, TerrainGenerator.CurrentVersion, style);
            TerrainContext ctx = TerrainContext.For(4321, map);
            var first = new int2(20, 20);
            TerrainContext withSites = ctx.WithSites(first * Flora.Grid - Flora.LookAround, (first + Cells) * Flora.Grid + Flora.LookAround, Unity.Collections.Allocator.TempJob);
            var plain = new Unity.Collections.NativeArray<TreeSite>(Cells * Cells, Unity.Collections.Allocator.TempJob);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Unity.Jobs.IJobParallelForExtensions.Schedule(new OneByOneJob { First = first, Width = Cells, Context = withSites, Trees = plain }, plain.Length, 4).Complete();
            double before = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            System.Collections.Generic.List<TreeSite> scan = TreeScan.Scan(ctx, first, first + Cells - 1);
            double after = watch.Elapsed.TotalMilliseconds;
            withSites.Sites.Dispose();
            int at = 0, wrong = 0;
            foreach (TreeSite t in plain)
            {
                if (!t.Exists) continue;
                if (at >= scan.Count || !scan[at].Base.Equals(t.Base) || scan[at].Kind != t.Kind || scan[at].Size != t.Size || scan[at].Variant != t.Variant || scan[at].Turn != t.Turn) wrong++;
                at++;
            }
            plain.Dispose();
            // Uma região de verdade, sozinha num fio, como o jogo pede.
            watch.Restart();
            TreeScan one = TreeScan.Begin(ctx, first, first + 7, background: true);
            one.Take();
            Debug.Log($"[Medida] árvores de {Cells} x {Cells} células, relevo {style}: uma a uma {before:0.0} ms, de uma vez {after:0.0} ms; uma região num fio só {watch.Elapsed.TotalMilliseconds:0.0} ms; {scan.Count} árvores");
            Assert.AreEqual(at, scan.Count);
            Assert.AreEqual(0, wrong);
            Assert.Greater(scan.Count, 50);
        }

        [Unity.Burst.BurstCompile]
        struct FillJob : Unity.Jobs.IJobParallelFor
        {
            [Unity.Collections.ReadOnly] public Unity.Collections.NativeArray<int3> Coords;
            [Unity.Collections.ReadOnly] public TerrainContext Context;
            [Unity.Collections.ReadOnly] public TreeTable Trees;
            [Unity.Collections.ReadOnly] public ColumnTable Ground;
            public VoxelWorldConfig Config;
            public bool UseTable;
            [Unity.Collections.NativeDisableParallelForRestriction] public Unity.Collections.NativeArray<VoxelCell> Cells;

            public void Execute(int i)
            {
                int volume = Config.SubchunkVolume;
                var water = new Unity.Collections.NativeArray<WaterCell>(volume, Unity.Collections.Allocator.Temp);
                var cells = Cells.GetSubArray(i * volume, volume);
                if (UseTable) TerrainGenerator.Fill(cells, water, Coords[i], Config, Context, Trees, Ground);
                else TerrainGenerator.Fill(cells, water, Coords[i], Config, Context);
            }
        }

        /// <summary>The ground filled from the batch's tables (trees and columns) is block for block the one each
        /// subchunk fills working everything out by itself.</summary>
        [Test]
        public void GroundFromTheTables_IsTheSame_AsEachSubchunkWorkingItOut([Values(TerrainStyles.Natural, TerrainStyles.Highlands)] byte style)
        {
            const int Side = 512;
            using var map = WorldMap.Create(4321, new int2(Side), Unity.Collections.Allocator.TempJob, TerrainGenerator.CurrentVersion, style);
            var config = VoxelWorldBootstrap.DefaultConfig(4321);
            int2 size = config.SubchunkSize.xz;
            var coords = new Unity.Collections.NativeList<int3>(Unity.Collections.Allocator.TempJob);
            // Duas ilhas de colunas e uma sozinha, como a câmera pede: o lote não é um retângulo.
            for (int z = 0; z < 12; z++)
            for (int x = 0; x < 12; x++)
                if ((x < 5 && z < 6) || (x > 6 && z > 4) || (x == 6 && z == 0))
                    for (int y = config.MinY / config.SubchunkSize.y; y < config.MaxY / config.SubchunkSize.y; y++)
                        coords.Add(new int3(x + 8, y, z + 8));
            TerrainContext ctx = TerrainContext.For(4321, map).WithSites(8 * size - Flora.LookAround, 20 * size + Flora.LookAround, Unity.Collections.Allocator.TempJob);
            var plain = new Unity.Collections.NativeArray<VoxelCell>(coords.Length * config.SubchunkVolume, Unity.Collections.Allocator.TempJob);
            var fast = new Unity.Collections.NativeArray<VoxelCell>(coords.Length * config.SubchunkVolume, Unity.Collections.Allocator.TempJob);
            TreeTable table = TreeTable.For(coords.AsArray(), config.SubchunkSize, ctx, out Unity.Jobs.JobHandle ready);
            ready.Complete();
            ColumnTable ground = ColumnTable.For(coords.AsArray(), config.SubchunkSize, ctx, out ready);
            ready.Complete();
            var job = new FillJob { Coords = coords.AsArray(), Context = ctx, Trees = table, Ground = ground, Config = config, Cells = plain };
            Unity.Jobs.IJobParallelForExtensions.Schedule(job, coords.Length, 1).Complete(); // (Burst compiles here, not in the measure.)
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Unity.Jobs.IJobParallelForExtensions.Schedule(job, coords.Length, 1).Complete();
            double before = watch.Elapsed.TotalMilliseconds;
            table.Dispose();
            ground.Dispose();
            watch.Restart();
            table = TreeTable.For(coords.AsArray(), config.SubchunkSize, ctx, out ready);
            ground = ColumnTable.For(coords.AsArray(), config.SubchunkSize, ctx, out Unity.Jobs.JobHandle columnsReady);
            job.Trees = table;
            job.Ground = ground;
            job.UseTable = true;
            job.Cells = fast;
            Unity.Jobs.IJobParallelForExtensions.Schedule(job, coords.Length, 1, Unity.Jobs.JobHandle.CombineDependencies(ready, columnsReady)).Complete();
            double after = watch.Elapsed.TotalMilliseconds;
            int wrong = 0, wood = 0;
            for (int i = 0; i < plain.Length; i++)
            {
                if (plain[i].Block != fast[i].Block) wrong++;
                if (plain[i].Block == BlockIds.Log) wood++;
            }
            Debug.Log($"[Medida] chão de {coords.Length} pedaços, relevo {style}: cada um por si {before:0.0} ms, com as tabelas {after:0.0} ms; {wood} blocos de tronco");
            table.Dispose();
            ground.Dispose();
            ctx.Sites.Dispose();
            coords.Dispose();
            plain.Dispose();
            fast.Dispose();
            Assert.Greater(wood, 1000);
            Assert.AreEqual(0, wrong);
        }

        /// <summary>In a stretch of generated world, no two trees' trunks, roots or branches share
        /// a block (their leaves may), and no wood goes into the ground.</summary>
        [Test]
        public void World_TreesNeverCrossTrunksOrBranches_NorGrowIntoTheGround()
        {
            using var terrain = new TestTerrain(12345, 512);
            var trees = TreeScan.Scan(terrain.Context, new int2(10, 10), new int2(90, 90));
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
            var kinds = new int[System.Enum.GetValues(typeof(TreeKind)).Length];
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
            int[] logs = { 1, 2, 3, 4 };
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

    }
}
