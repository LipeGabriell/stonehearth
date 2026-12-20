using System.IO;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    public class SubchunkRenderSystemTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming;
        SystemHandle _edit;
        SubchunkRenderSystem _render;

        // Deep underground: y -128..-113 is stone everywhere for any seed (the surface never goes that low).
        static readonly int3 Deep = new int3(1, -8, 1);

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("SubchunkRenderTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _render = _world.CreateSystemManaged<SubchunkRenderSystem>();

            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
        }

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
            _render.Update();
        }

        int VertexCount(int3 coord)
        {
            Assert.IsTrue(_render.TryGetMesh(coord, out Mesh mesh), $"no mesh for {coord}");
            return mesh.vertexCount;
        }

        [Test]
        public void TerrainMaterial_UsesTheBlockLitShader()
        {
            // URP's Simple Lit, with the light worked out per block (Shaders/BlockLit.shader).
            var material = Resources.Load<Material>(SubchunkRenderSystem.MaterialResource);
            Assert.IsNotNull(material);
            Assert.AreEqual("Hearth/Block Lit", material.shader.name);
            Assert.IsTrue(material.shader.isSupported, "the block-lit shader compiles");
        }

        [Test]
        public void CubeParticleMaterials_ShipInResources()
        {
            // The square particles' materials: in Resources so a build carries them.
            var lit = Resources.Load<Material>("Fx/CubeLit");
            var glow = Resources.Load<Material>("Fx/CubeGlow");
            Assert.IsNotNull(lit);
            Assert.IsNotNull(glow);
            Assert.IsTrue(lit.enableInstancing && glow.enableInstancing, "drawn many at once");
            Assert.AreEqual("Hearth/Cube Glow", glow.shader.name); // unlit, into the edge fog like the rest
        }

        [Test]
        public void IsolatedSolidSubchunk_ShowsItsSixSides_UntilNeighboursLoad()
        {
            VoxelWorldBootstrap.RequestLoad(_em, Deep);
            Tick();
            Assert.AreEqual(1, _render.MeshesBuiltLastUpdate);
            Assert.Greater(VertexCount(Deep), 0, "unloaded neighbours count as air, so the sides show");
            Assert.IsTrue(_render.TryGetMesh(Deep, out Mesh isolated));
            foreach (Vector3 v in isolated.vertices)
            {
                bool onShell = v.x == 0 || v.x == 16 || v.y == 0 || v.y == 16 || v.z == 0 || v.z == 16;
                Assert.IsTrue(onShell, $"solid rock: every visible face is on the outer shell, not at {v}");
            }
            // Six sides, each split only by the horizontal rock bands (one quad per band and side,
            // top and bottom whole): far fewer quads than one per voxel face.
            Assert.Less(VertexCount(Deep), 6 * 16 * 4, "greedy merging still applies within each band");

            foreach (int3 dir in VoxelMath.FaceDirections)
                VoxelWorldBootstrap.RequestLoad(_em, Deep + dir);
            Tick();
            Assert.AreEqual(7, _render.MeshesBuiltLastUpdate, "the six new subchunks plus the centre, whose borders changed");
            Assert.AreEqual(0, VertexCount(Deep), "fully enclosed by stone: nothing visible");
        }

        [Test]
        public void Edit_RebuildsOnlyAffectedSubchunks()
        {
            var neighbour = Deep + new int3(1, 0, 0);
            VoxelWorldBootstrap.RequestLoad(_em, Deep);
            VoxelWorldBootstrap.RequestLoad(_em, neighbour);
            VoxelWorldBootstrap.RequestLoad(_em, Deep + new int3(0, 0, 1));
            Tick();
            Tick();
            Assert.AreEqual(0, _render.MeshesBuiltLastUpdate, "nothing changed, nothing rebuilt");

            int before = VertexCount(Deep);
            int3 origin = VoxelMath.SubchunkOrigin(Deep, new int3(16));
            // Seen (as the one digging would see it): a hole nobody has seen stays rock.
            using (var q = _em.CreateEntityQuery(typeof(VoxelWorldState)))
            {
                VoxelWorldState state = q.GetSingleton<VoxelWorldState>();
                state.Explored.Add(Exploration.RegionOf(origin + new int3(5, 5, 5)));
                state.Explored.Add(Exploration.RegionOf(origin + new int3(15, 5, 5)));
            }
            VoxelWorldBootstrap.RequestEdit(_em, origin + new int3(5, 5, 5), BlockIds.Air);
            Tick();
            Assert.AreEqual(1, _render.MeshesBuiltLastUpdate, "interior edit: only its own subchunk");
            Assert.AreEqual(before + 6 * 4, VertexCount(Deep), "a one-voxel hole adds six inward faces");

            VoxelWorldBootstrap.RequestEdit(_em, origin + new int3(15, 5, 5), BlockIds.Air);
            Tick();
            Assert.AreEqual(2, _render.MeshesBuiltLastUpdate, "border edit: its subchunk and the neighbour across that border");
        }

        [Test]
        public void Unload_RemovesTheMesh()
        {
            VoxelWorldBootstrap.RequestLoad(_em, Deep);
            Tick();
            Assert.AreEqual(1, _render.MeshCount);
            VoxelWorldBootstrap.RequestUnload(_em, Deep);
            Tick();
            Assert.AreEqual(0, _render.MeshCount);
        }

        [Test]
        public void MeshBudget_SpreadsWorkOverFrames()
        {
            _render.MaxMeshesPerUpdate = 2;
            for (int x = 0; x < 3; x++)
                VoxelWorldBootstrap.RequestLoad(_em, new int3(x, -8, 0));
            Tick();
            Assert.AreEqual(2, _render.MeshesBuiltLastUpdate);
            Tick();
            Assert.AreEqual(1, _render.MeshesBuiltLastUpdate);
        }
    }

    public class VoxelWorldSaveTests
    {
        [Test]
        public void WriteThenRead_RoundTrips()
        {
            var data = new VoxelWorldSaveData { Config = VoxelWorldBootstrap.DefaultConfig(0xDEADBEEF12345678UL) };
            data.Edits.Add(new VoxelEdit(new int3(1, -200, 3), BlockIds.Air));
            data.Edits.Add(new VoxelEdit(new int3(500, 40, 7), BlockIds.Stone));

            using var stream = new MemoryStream();
            VoxelWorldSave.Write(stream, data);
            stream.Position = 0;
            VoxelWorldSaveData read = VoxelWorldSave.Read(stream);

            Assert.AreEqual(data.Config.Seed, read.Config.Seed);
            Assert.AreEqual(data.Config.SubchunkSize, read.Config.SubchunkSize);
            Assert.AreEqual(data.Config.MinY, read.Config.MinY);
            CollectionAssert.AreEqual(data.Edits, read.Edits);
        }

        [Test]
        public void Read_RejectsOtherFiles()
        {
            using var stream = new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
            Assert.Throws<InvalidDataException>(() => VoxelWorldSave.Read(stream));
        }

        [Test]
        public void EditsSurviveSaveAndReopen()
        {
            var voxelA = new int3(20, 3, 20);
            var voxelB = new int3(21, -40, 20);
            byte[] bytes;

            using (var first = new Unity.Entities.World("BeforeSave"))
            {
                var streaming = first.CreateSystem<SubchunkStreamingSystem>();
                var edit = first.CreateSystem<VoxelEditSystem>();
                VoxelWorldBootstrap.CreateWorld(first.EntityManager, VoxelWorldBootstrap.DefaultConfig(77));
                VoxelWorldBootstrap.RequestEdit(first.EntityManager, voxelA, BlockIds.Bedrock);
                VoxelWorldBootstrap.RequestEdit(first.EntityManager, voxelB, BlockIds.Air);
                streaming.Update(first.Unmanaged);
                edit.Update(first.Unmanaged);

                using var stream = new MemoryStream();
                VoxelWorldSave.Write(stream, VoxelWorldSave.Capture(first.EntityManager));
                bytes = stream.ToArray();
            }

            using var second = new Unity.Entities.World("AfterLoad");
            var streaming2 = second.CreateSystem<SubchunkStreamingSystem>();
            var edit2 = second.CreateSystem<VoxelEditSystem>();
            VoxelWorldSave.Restore(second.EntityManager, VoxelWorldSave.Read(new MemoryStream(bytes)));
            VoxelWorldBootstrap.RequestLoad(second.EntityManager, new int3(1, 0, 1));
            VoxelWorldBootstrap.RequestLoad(second.EntityManager, new int3(1, -3, 1));
            streaming2.Update(second.Unmanaged);
            edit2.Update(second.Unmanaged);

            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(second.EntityManager, voxelA, out ushort a));
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(second.EntityManager, voxelB, out ushort b));
            Assert.AreEqual(BlockIds.Bedrock, a);
            Assert.AreEqual(BlockIds.Air, b);
        }
    }

    public class VoxelRaycastTests
    {
        [Test]
        public void RayDown_HitsTheSurface_WithUpwardNormal()
        {
            using var world = new Unity.Entities.World("Raycast");
            var streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(3);
            VoxelWorldBootstrap.CreateWorld(world.EntityManager, config);
            for (int y = -4; y <= 3; y++)
                VoxelWorldBootstrap.RequestLoad(world.EntityManager, new int3(0, y, 0));
            streaming.Update(world.Unmanaged);

            // Water is not solid: the ray passes through it and stops on the ground (or river/sea bed).
            int surface = TerrainGenerator.SurfaceHeight(7, 9, VoxelWorldBootstrap.TerrainContextOf(world.EntityManager));
            Assert.IsTrue(VoxelRaycast.Cast(world.EntityManager, new float3(7.5f, 60.5f, 9.5f), new float3(0, -1, 0), 200f, out VoxelHit hit));
            Assert.AreEqual(new int3(7, surface, 9), hit.Voxel);
            Assert.AreEqual(new int3(0, 1, 0), hit.Normal);
        }
    }
}
