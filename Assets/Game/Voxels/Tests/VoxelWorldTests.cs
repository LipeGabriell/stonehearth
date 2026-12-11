using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class VoxelMathTests
    {
        [Test]
        public void WorldToSubchunk_RoundsTowardNegativeInfinity()
        {
            var size = new int3(16, 16, 16);
            Assert.AreEqual(new int3(-1, -1, -2), VoxelMath.WorldToSubchunk(new int3(-1, -16, -17), size));
            Assert.AreEqual(new int3(0, 1, 0), VoxelMath.WorldToSubchunk(new int3(15, 16, 0), size));
            Assert.AreEqual(new int3(15, 0, 15), VoxelMath.WorldToLocal(new int3(-1, -16, -17), size));
        }

        [Test]
        public void LocalIndex_RoundTrips_ForNonCubicSubchunks()
        {
            var size = new int3(16, 32, 16);
            for (int i = 0; i < size.x * size.y * size.z; i += 37)
                Assert.AreEqual(i, VoxelMath.LocalIndex(VoxelMath.LocalFromIndex(i, size), size));
            Assert.AreEqual(1, VoxelMath.LocalIndex(new int3(1, 0, 0), size));
            Assert.AreEqual(16, VoxelMath.LocalIndex(new int3(0, 0, 1), size));
            Assert.AreEqual(256, VoxelMath.LocalIndex(new int3(0, 1, 0), size));
        }

        [Test]
        public void Validate_RejectsSubchunksMisalignedWithWorldLimits()
        {
            var config = VoxelWorldBootstrap.DefaultConfig(1);
            config.SubchunkSize = new int3(16, 24, 16); // 256 is not a multiple of 24
            Assert.Throws<ArgumentException>(() => VoxelWorldBootstrap.Validate(config));
        }
    }

    public class TerrainGeneratorTests
    {
        static ushort[] Generate(ulong seed, int3 coord)
        {
            var config = VoxelWorldBootstrap.DefaultConfig(seed);
            using var cells = new NativeArray<VoxelCell>(config.SubchunkVolume, Allocator.Temp);
            TerrainGenerator.Fill(cells, coord, config, TerrainGenerator.SeedOffset(seed));
            var result = new ushort[cells.Length];
            for (int i = 0; i < cells.Length; i++) result[i] = cells[i].Block;
            return result;
        }

        [Test]
        public void SameSeed_GivesSameCells()
        {
            CollectionAssert.AreEqual(Generate(42, new int3(3, 0, 5)), Generate(42, new int3(3, 0, 5)));
        }

        [Test]
        public void DifferentSeeds_GiveDifferentTerrain()
        {
            CollectionAssert.AreNotEqual(Generate(1, new int3(3, 0, 5)), Generate(2, new int3(3, 0, 5)));
        }

        [Test]
        public void BottomLayer_IsBedrock_AndTopOfWorld_IsAir()
        {
            var config = VoxelWorldBootstrap.DefaultConfig(7);
            ushort[] bottom = Generate(7, new int3(0, config.MinY / 16, 0));
            ushort[] top = Generate(7, new int3(0, config.MaxY / 16 - 1, 0));
            for (int i = 0; i < 16 * 16; i++) // first horizontal layer
                Assert.AreEqual(BlockIds.Bedrock, bottom[i]);
            Assert.That(top, Has.All.EqualTo(BlockIds.Air));
        }
    }

    public class VoxelWorldSystemsTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming;
        SystemHandle _edit;

        void CreateWorld(ulong seed)
        {
            _world = new Unity.Entities.World("VoxelWorldTests");
            _em = _world.EntityManager;
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();

            var config = VoxelWorldBootstrap.DefaultConfig(seed);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
        }

        [SetUp]
        public void SetUp() => CreateWorld(99);

        [TearDown]
        public void TearDown()
        {
            if (_world != null && _world.IsCreated)
                _world.Dispose();
        }

        void Tick()
        {
            _streaming.Update(_world.Unmanaged);
            _edit.Update(_world.Unmanaged);
        }

        VoxelWorldState State
        {
            get
            {
                using var q = _em.CreateEntityQuery(typeof(VoxelWorldState));
                return q.GetSingleton<VoxelWorldState>();
            }
        }

        Entity Subchunk(int3 coord)
        {
            Assert.IsTrue(State.LoadedSubchunks.TryGetValue(coord, out Entity e), $"subchunk {coord} not loaded");
            return e;
        }

        ushort Block(int3 voxel)
        {
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(_em, voxel, out ushort block), $"voxel {voxel} not readable");
            return block;
        }

        [Test]
        public void Load_CreatesOneGeneratedSubchunk_MarkedDirty()
        {
            var coord = new int3(1, 0, 2);
            VoxelWorldBootstrap.RequestLoad(_em, coord);
            VoxelWorldBootstrap.RequestLoad(_em, coord); // duplicate in the same batch
            Tick();
            VoxelWorldBootstrap.RequestLoad(_em, coord); // already loaded
            Tick();

            Assert.AreEqual(1, State.LoadedSubchunks.Count);
            Entity e = Subchunk(coord);
            Assert.AreEqual(coord, _em.GetComponentData<SubchunkCoord>(e).Value);
            Assert.AreEqual(16 * 16 * 16, _em.GetBuffer<VoxelCell>(e).Length);
            Assert.IsTrue(_em.IsComponentEnabled<MeshDirty>(e));

            var config = VoxelWorldBootstrap.DefaultConfig(99);
            using var expected = new NativeArray<VoxelCell>(config.SubchunkVolume, Allocator.Temp);
            TerrainGenerator.Fill(expected, coord, config, TerrainGenerator.SeedOffset(99));
            var cells = _em.GetBuffer<VoxelCell>(e);
            for (int i = 0; i < cells.Length; i++)
                Assert.AreEqual(expected[i].Block, cells[i].Block);
        }

        [Test]
        public void Load_OutsideTheWorld_IsIgnored()
        {
            VoxelWorldBootstrap.RequestLoad(_em, new int3(-1, 0, 0));
            VoxelWorldBootstrap.RequestLoad(_em, new int3(4, 0, 0));      // 4 columns wide
            VoxelWorldBootstrap.RequestLoad(_em, new int3(0, 16, 0));     // y 256 is above MaxY
            VoxelWorldBootstrap.RequestLoad(_em, new int3(0, -17, 0));    // below MinY
            Tick();
            Assert.AreEqual(0, State.LoadedSubchunks.Count);
        }

        [Test]
        public void LoadOrder_DoesNotChangeContents()
        {
            var a = new int3(0, 0, 0);
            var b = new int3(1, 0, 0);
            VoxelWorldBootstrap.RequestLoad(_em, a);
            VoxelWorldBootstrap.RequestLoad(_em, b);
            Tick();
            ushort[] first = ReadCells(Subchunk(a));
            ushort[] second = ReadCells(Subchunk(b));
            _world.Dispose();

            CreateWorld(99);
            VoxelWorldBootstrap.RequestLoad(_em, b);
            Tick();
            VoxelWorldBootstrap.RequestLoad(_em, a);
            Tick();
            CollectionAssert.AreEqual(first, ReadCells(Subchunk(a)));
            CollectionAssert.AreEqual(second, ReadCells(Subchunk(b)));
        }

        ushort[] ReadCells(Entity e)
        {
            var cells = _em.GetBuffer<VoxelCell>(e);
            var result = new ushort[cells.Length];
            for (int i = 0; i < cells.Length; i++) result[i] = cells[i].Block;
            return result;
        }

        [Test]
        public void Edit_ChangesCell_BumpsVersion_AndMarksBorderNeighbour()
        {
            var left = new int3(0, 0, 0);
            var right = new int3(1, 0, 0);
            var below = new int3(0, -1, 0);
            VoxelWorldBootstrap.RequestLoad(_em, left);
            VoxelWorldBootstrap.RequestLoad(_em, right);
            VoxelWorldBootstrap.RequestLoad(_em, below);
            Tick();
            foreach (var c in new[] { left, right, below })
                _em.SetComponentEnabled<MeshDirty>(Subchunk(c), false);

            var voxel = new int3(15, 5, 3); // on left's +x border, not on its -y border
            ushort before = Block(voxel);
            ushort after = before == BlockIds.Stone ? BlockIds.Air : BlockIds.Stone;
            VoxelWorldBootstrap.RequestEdit(_em, voxel, after);
            Tick();

            Assert.AreEqual(after, Block(voxel));
            Assert.AreEqual(1u, _em.GetComponentData<SubchunkVersion>(Subchunk(left)).EditVersion);
            Assert.IsTrue(_em.IsComponentEnabled<MeshDirty>(Subchunk(left)));
            Assert.IsTrue(_em.IsComponentEnabled<MeshDirty>(Subchunk(right)));
            Assert.IsFalse(_em.IsComponentEnabled<MeshDirty>(Subchunk(below)));
            Assert.AreEqual(0u, _em.GetComponentData<SubchunkVersion>(Subchunk(right)).EditVersion);
        }

        [Test]
        public void Edit_SurvivesUnloadAndReload()
        {
            var coord = new int3(2, 0, 2);
            var voxel = new int3(40, 3, 33);
            VoxelWorldBootstrap.RequestLoad(_em, coord);
            Tick();
            VoxelWorldBootstrap.RequestEdit(_em, voxel, BlockIds.Bedrock);
            Tick();

            VoxelWorldBootstrap.RequestUnload(_em, coord);
            Tick();
            Assert.IsFalse(State.LoadedSubchunks.ContainsKey(coord));
            Assert.IsFalse(VoxelWorldBootstrap.TryGetBlock(_em, voxel, out _));
            using (var q = _em.CreateEntityQuery(typeof(SubchunkCoord)))
                Assert.AreEqual(0, q.CalculateEntityCount());

            VoxelWorldBootstrap.RequestLoad(_em, coord);
            Tick();
            Assert.AreEqual(BlockIds.Bedrock, Block(voxel));
        }

        [Test]
        public void Edit_OfUnloadedSubchunk_AppliesWhenItLoads()
        {
            var voxel = new int3(5, -20, 5); // subchunk (0, -2, 0)
            VoxelWorldBootstrap.RequestEdit(_em, voxel, BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(_em, voxel, BlockIds.Grass); // the last edit wins
            Tick();

            VoxelWorldBootstrap.RequestLoad(_em, new int3(0, -2, 0));
            Tick();
            Assert.AreEqual(BlockIds.Grass, Block(voxel));
            Assert.AreEqual(1, State.Deltas.Count);
        }

        [Test]
        public void UnloadAndLoad_InOneUpdate_Reloads()
        {
            var coord = new int3(0, 0, 0);
            VoxelWorldBootstrap.RequestLoad(_em, coord);
            Tick();
            Entity before = Subchunk(coord);

            VoxelWorldBootstrap.RequestUnload(_em, coord);
            VoxelWorldBootstrap.RequestLoad(_em, coord);
            Tick();
            Assert.IsFalse(_em.Exists(before));
            Assert.AreEqual(1, State.LoadedSubchunks.Count);
        }
    }
}
