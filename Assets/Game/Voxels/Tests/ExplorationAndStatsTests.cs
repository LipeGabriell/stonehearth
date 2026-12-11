using System.Collections.Generic;
using Hearth.Village;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>Villager attributes, and caves hidden until explored plus the cut view.</summary>
    public class ExplorationAndStatsTests
    {
        // ------------------------------------------------------------------ attributes

        [Test]
        public void Stats_FollowTheMainStatsPlusABonus_AndVary()
        {
            var best = new HashSet<Profession>();
            for (uint look = 1; look < 400; look++)
            {
                VillagerStats s = VillagerStats.FromLook(look * 2654435761u);
                Assert.AreEqual(10, s.Mind + s.Body + s.Spirit, "everyone gets the same number of points");
                for (int i = 0; i < VillagerStats.Count; i++) Assert.That(s[i], Is.InRange(1, VillagerStats.MaxMain));
                Assert.That(s.Diligence - 10 * s.Mind, Is.InRange(1, 9));
                Assert.That(s.Curiosity - 10 * s.Mind, Is.InRange(1, 9));
                Assert.That(s.Muscle - 10 * s.Body, Is.InRange(1, 9));
                Assert.That(s.Stamina - 10 * s.Body, Is.InRange(1, 9));
                Assert.That(s.Speed - 77 - 3 * s.Body, Is.InRange(0, 5));
                Assert.That(s.Courage - 10 * s.Spirit, Is.InRange(1, 9));
                Assert.That(s.Willpower - 10 * s.Spirit, Is.InRange(1, 9));
                Assert.That(s.Compassion - 10 * s.Spirit, Is.InRange(1, 9));
                Assert.AreEqual(s.Stamina, s.MaxHealth, "one hit point per point of stamina");
                Assert.AreEqual(s.Muscle, VillagerStats.FromLook(look * 2654435761u).Muscle, "same looks, same stats");
                best.Add(s.BestProfession());
            }
            Assert.GreaterOrEqual(best.Count, 4, "different people suit different professions");
        }

        [Test]
        public void Stats_ChangeHowFastEachJobGoes()
        {
            var strong = new VillagerStats { Mind = 1, Body = 6, Spirit = 3, MuscleBonus = 9 };
            var clever = new VillagerStats { Mind = 6, Body = 1, Spirit = 3, MuscleBonus = 1 };
            Assert.Greater(strong.ForTask(TaskKind.Chop), clever.ForTask(TaskKind.Chop));
            Assert.Greater(strong.ForTask(TaskKind.Mine), clever.ForTask(TaskKind.Mine));
            Assert.Greater(clever.ForTask(TaskKind.Craft), strong.ForTask(TaskKind.Craft));
            Assert.Greater(strong.WalkFactor, clever.WalkFactor, "body makes villagers quicker on their feet");
            Assert.AreEqual(1f, VillagerStats.FromMain(3), 1e-5f, "an average main stat changes nothing");
            Assert.AreEqual(1f, VillagerStats.FromAttribute(35), 1e-5f, "an average attribute changes nothing");
            Assert.AreEqual(Profession.Woodcutter, strong.BestProfession());
            Assert.AreEqual(Profession.Carpenter, new VillagerStats { Mind = 6, Body = 1, Spirit = 3, DiligenceBonus = 9 }.BestProfession());
        }

        // ------------------------------------------------------------------ hidden faces

        [Test]
        public void HiddenFace_IsDrawnInTheUnknownColour()
        {
            var size = new int3(4, 4, 4);
            int3 ps = GreedyMesher.PaddedSize(size);
            var padded = new NativeArray<ushort>(ps.x * ps.y * ps.z, Allocator.Temp);
            var hidden = new NativeArray<bool>(padded.Length, Allocator.Temp);
            padded[GreedyMesher.PaddedIndex(new int3(1, 1, 1), size)] = BlockIds.Stone;
            hidden[GreedyMesher.PaddedIndex(new int3(1, 2, 1), size)] = true; // only the space above is unexplored
            var blocks = BlockCatalog.CreateDefault(Allocator.Temp);
            var vertices = new NativeList<VoxelVertex>(Allocator.Temp);
            var indices = new NativeList<uint>(Allocator.Temp);
            GreedyMesher.Build(padded, hidden, size, ref blocks.Value, vertices, indices);
            int unknown = 0;
            foreach (VoxelVertex v in vertices)
                if (math.all(math.abs(v.Uv - UvOf(BlockCatalog.UnknownIndex(BlockFace.Top))) < 1e-5f)) unknown++;
            Assert.AreEqual(24, vertices.Length);
            Assert.AreEqual(4, unknown, "just the top face looks into the unexplored space");
            blocks.Dispose();
        }

        static float2 UvOf(int index) => new float2(
            (index % BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteWidth,
            (index / BlockCatalog.PaletteWidth + 0.5f) / BlockCatalog.PaletteHeight);

        // ------------------------------------------------------------------ a cave in a world

        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit;
        SubchunkRenderSystem _render;

        static readonly int3 CaveSub = new int3(1, -8, 1);
        static readonly int3 RoofSub = new int3(1, -7, 1);
        static readonly int3 CaveMin = new int3(20, -124, 20);
        static readonly int3 CaveMax = new int3(22, -122, 22);

        void CreateWorldWithCave()
        {
            _world = new Unity.Entities.World("ExplorationTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _render = _world.CreateSystemManaged<SubchunkRenderSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            // Deep rock (stone for any seed), with more rock above it: a cave nobody has seen.
            VoxelWorldBootstrap.RequestLoad(_em, CaveSub);
            VoxelWorldBootstrap.RequestLoad(_em, RoofSub);
            Tick();
            for (int x = CaveMin.x; x <= CaveMax.x; x++)
            for (int y = CaveMin.y; y <= CaveMax.y; y++)
            for (int z = CaveMin.z; z <= CaveMax.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
            Tick();
        }

        [TearDown]
        public void TearDown()
        {
            ViewSlice.Reset();
            if (_world != null && _world.IsCreated)
                _world.Dispose();
            _world = null;
        }

        void Tick()
        {
            _streaming.Update(_world.Unmanaged);
            _edit.Update(_world.Unmanaged);
            _render.Update();
        }

        /// <summary>Vertices drawn in the unknown colour, optionally only where <paramref name="where"/> holds
        /// (positions local to the subchunk).</summary>
        int UnknownVertices(int3 coord, System.Func<Vector3, bool> where = null)
        {
            Assert.IsTrue(_render.TryGetMesh(coord, out Mesh mesh), $"no mesh for {coord}");
            var unknown = new List<Vector2>();
            for (int f = 0; f < 3; f++) unknown.Add((Vector2)(float2)UvOf(BlockCatalog.UnknownIndex((BlockFace)f)));
            int count = 0;
            Vector2[] uvs = mesh.uv;
            Vector3[] positions = mesh.vertices;
            for (int i = 0; i < uvs.Length; i++)
            {
                if (where != null && !where(positions[i])) continue;
                foreach (Vector2 u in unknown)
                    if ((uvs[i] - u).sqrMagnitude < 1e-8f) count++;
            }
            return count;
        }

        /// <summary>On the walls of the cave (local coordinates of the cave's box).</summary>
        static bool InCave(Vector3 p)
        {
            Vector3 min = (float3)(CaveMin - CaveSub * 16);
            Vector3 max = (float3)(CaveMax - CaveSub * 16 + 1);
            return p.x >= min.x - 1e-4f && p.x <= max.x + 1e-4f && p.y >= min.y - 1e-4f && p.y <= max.y + 1e-4f
                && p.z >= min.z - 1e-4f && p.z <= max.z + 1e-4f;
        }

        [Test]
        public void UnexploredCave_LooksLikeRock_UntilAVillagerSeesIt()
        {
            CreateWorldWithCave();
            Assert.Greater(UnknownVertices(CaveSub, InCave), 0, "the cave walls are drawn as unknown rock");

            VoxelReader reader = VoxelReader.Create(_em);
            Assert.IsTrue(Exploration.IsUnderground(ref reader, new int3(21, -122, 21)));
            int revealed = Exploration.Reveal(_em, ref reader, new int3(21, -123, 21));
            Assert.Greater(revealed, 0);
            Tick();
            Assert.AreEqual(0, UnknownVertices(CaveSub, InCave), "once seen, the cave shows its real colours");
        }

        [Test]
        public void CutView_LeavesOutEverythingAboveTheLevel()
        {
            CreateWorldWithCave();
            Assert.IsTrue(_render.TryGetMesh(CaveSub, out Mesh whole));
            float topBefore = whole.bounds.max.y;
            int level = -123;
            ViewSlice.Set(_em, level);
            Tick();
            Assert.IsTrue(_render.TryGetMesh(CaveSub, out Mesh cut));
            float highest = float.MinValue;
            foreach (Vector3 v in cut.vertices) highest = Mathf.Max(highest, v.y);
            float localTop = level - CaveSub.y * 16 + 1; // top of the highest voxel still drawn
            Assert.LessOrEqual(highest, localTop + 1e-4f, "nothing above the cut");
            Assert.Greater(UnknownVertices(CaveSub, p => Mathf.Abs(p.y - localTop) < 1e-4f), 0,
                "the cut through unexplored rock shows as unknown");

            ViewSlice.Set(_em, ViewSlice.Off);
            Tick();
            Assert.IsTrue(_render.TryGetMesh(CaveSub, out Mesh again));
            float highestAgain = float.MinValue;
            foreach (Vector3 v in again.vertices) highestAgain = Mathf.Max(highestAgain, v.y);
            Assert.Greater(highestAgain, localTop, "back to the whole world");
            Assert.AreEqual(topBefore, whole.bounds.max.y);
        }
    }
}
