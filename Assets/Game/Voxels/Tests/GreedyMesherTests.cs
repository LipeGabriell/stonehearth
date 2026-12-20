using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class GreedyMesherTests
    {
        static readonly int3 Size = new int3(4, 4, 4);
        BlobAssetReference<BlockDefinitionsBlob> _blocks;

        [SetUp]
        public void SetUp() => _blocks = BlockCatalog.CreateDefault(Allocator.Persistent);

        [TearDown]
        public void TearDown() => _blocks.Dispose();

        /// <summary>Padded array filled with <paramref name="padding"/> everywhere, interior set by <paramref name="interior"/>.</summary>
        static NativeArray<ushort> Padded(ushort padding, System.Func<int3, ushort> interior)
        {
            int3 ps = GreedyMesher.PaddedSize(Size);
            var padded = new NativeArray<ushort>(ps.x * ps.y * ps.z, Allocator.Temp);
            for (int i = 0; i < padded.Length; i++) padded[i] = padding;
            for (int y = 0; y < Size.y; y++)
            for (int z = 0; z < Size.z; z++)
            for (int x = 0; x < Size.x; x++)
            {
                var p = new int3(x, y, z);
                padded[GreedyMesher.PaddedIndex(p, Size)] = interior(p);
            }
            return padded;
        }

        (NativeList<VoxelVertex> vertices, NativeList<uint> indices) Mesh(NativeArray<ushort> padded)
        {
            var vertices = new NativeList<VoxelVertex>(Allocator.Temp);
            var indices = new NativeList<uint>(Allocator.Temp);
            GreedyMesher.Build(padded, Size, ref _blocks.Value, vertices, indices);
            return (vertices, indices);
        }

        [TestCase(BlockIds.Ladder, 4)]
        [TestCase(BlockIds.Scaffold, 7)]
        public void Frame_OpenTimbersLeaveTheWallVisible(ushort frame, int pieces)
        {
            var (v, i) = Mesh(Padded(BlockIds.Air, p => p.Equals(new int3(1, 2, 1)) ? frame :
                p.Equals(new int3(1, 2, 2)) ? BlockIds.Stone : BlockIds.Air));
            Assert.AreEqual((pieces + 1) * 24, v.Length);
            Assert.AreEqual((pieces + 1) * 36, i.Length);
            foreach (var vertex in v)
                Assert.IsTrue(math.all(vertex.Position >= new float3(1,2,1)) && math.all(vertex.Position <= new float3(2,3,3)));
        }

        [Test]
        public void SingleBlock_HasSixFaces()
        {
            var (v, i) = Mesh(Padded(BlockIds.Air, p => p.Equals(new int3(1, 2, 1)) ? BlockIds.Stone : BlockIds.Air));
            Assert.AreEqual(24, v.Length);
            Assert.AreEqual(36, i.Length);
        }

        [Test]
        public void SolidCube_MergesEachSideIntoOneQuad()
        {
            var (v, _) = Mesh(Padded(BlockIds.Air, _ => BlockIds.Stone));
            Assert.AreEqual(6 * 4, v.Length);
            for (int q = 0; q < v.Length; q += 4)
            {
                float3 diagonal = math.abs(v[q + 2].Position - v[q].Position);
                Assert.AreEqual(8f, math.csum(diagonal), 1e-5f, "each merged quad spans a whole 4x4 side");
            }
        }

        [Test]
        public void SolidCube_SurroundedBySolid_HasNoFaces()
        {
            var (v, i) = Mesh(Padded(BlockIds.Stone, _ => BlockIds.Stone));
            Assert.AreEqual(0, v.Length);
            Assert.AreEqual(0, i.Length);
        }

        [Test]
        public void DifferentBlocks_AreNotMerged()
        {
            // Lower half stone, upper half dirt: each side splits in two, top dirt, bottom stone.
            var (v, _) = Mesh(Padded(BlockIds.Air, p => p.y < 2 ? BlockIds.Stone : BlockIds.Dirt));
            Assert.AreEqual((4 * 2 + 2) * 4, v.Length);
        }

        [Test]
        public void Triangles_FaceTheirNormal()
        {
            var (v, i) = Mesh(Padded(BlockIds.Air, p => p.y <= p.x ? BlockIds.Stone : BlockIds.Air));
            Assert.Greater(i.Length, 0);
            for (int t = 0; t < i.Length; t += 3)
            {
                VoxelVertex a = v[(int)i[t]], b = v[(int)i[t + 1]], c = v[(int)i[t + 2]];
                // Unity's front faces are clockwise as seen by the viewer, which makes
                // cross(b - a, c - a) point toward the viewer, i.e. along the outward normal.
                float3 n = math.cross(b.Position - a.Position, c.Position - a.Position);
                Assert.Greater(math.dot(n, a.Normal), 0f, $"triangle {t / 3} is wound away from its normal {a.Normal}");
            }
        }

        [Test]
        public void RockSides_ShowLevelStrata_InTheWorld()
        {
            // A solid stone cube at world height 0: its sides split into the strata bands of the
            // heights they span, each band its own colour; tops keep their plain colour.
            var vertices = new NativeList<VoxelVertex>(Allocator.Temp);
            var indices = new NativeList<uint>(Allocator.Temp);
            GreedyMesher.Build(Padded(BlockIds.Air, _ => BlockIds.Stone), default, Size, ref _blocks.Value, vertices, indices, 0);
            var bands = new System.Collections.Generic.HashSet<int>();
            for (int k = 0; k < vertices.Length; k += 4)
            {
                VoxelVertex a = vertices[k];
                if (a.Normal.y > 0f)
                {
                    Assert.AreEqual(Uv(BlockCatalog.PaletteIndex(BlockIds.Stone, BlockFace.Top)), a.Uv, "tops stay plain");
                    continue;
                }
                if (a.Normal.y < 0f) continue;
                int y = (int)math.floor(math.min(a.Position.y, vertices[k + 2].Position.y) + 0.01f);
                int band = BlockCatalog.Band(y);
                float2 want = Uv(band == 0 ? BlockCatalog.PaletteIndex(BlockIds.Stone, BlockFace.Side) : BlockCatalog.StrataIndex(BlockIds.Stone, band));
                Assert.AreEqual(want.x, a.Uv.x, 1e-6f, $"side quad at y {y}");
                Assert.AreEqual(want.y, a.Uv.y, 1e-6f, $"side quad at y {y}");
                bands.Add(band);
            }
            Assert.Greater(bands.Count, 1, "more than one band shows on a 4 high cliff");
            vertices.Dispose();
            indices.Dispose();
        }

        [Test]
        public void Grass_UsesTopColourOnTop_AndSideColourOnSides()
        {
            var (v, _) = Mesh(Padded(BlockIds.Air, p => p.Equals(int3.zero) ? BlockIds.Grass : BlockIds.Air));
            float2 topUv = Uv(BlockCatalog.PaletteIndex(BlockIds.Grass, BlockFace.Top));
            float2 sideUv = Uv(BlockCatalog.PaletteIndex(BlockIds.Grass, BlockFace.Side));
            for (int k = 0; k < v.Length; k++)
            {
                float2 expected = v[k].Normal.y > 0 ? topUv : v[k].Normal.y < 0 ? Uv(BlockCatalog.PaletteIndex(BlockIds.Grass, BlockFace.Bottom)) : sideUv;
                Assert.AreEqual(expected, v[k].Uv);
            }
        }

        static float2 Uv(int index) => new float2(
            (index % BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteWidth,
            (index / BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteHeight);
    }
}
