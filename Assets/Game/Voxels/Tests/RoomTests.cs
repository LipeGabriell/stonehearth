using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>Rooms found by their walls, and how decorating them raises their beauty.</summary>
    public class RoomTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit;
        MechanicsSystem _mechanics;
        const int Floor = -124;

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("RoomTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _mechanics = _world.CreateSystemManaged<MechanicsSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            for (int sx = 1; sx <= 2; sx++)
                VoxelWorldBootstrap.RequestLoad(_em, new int3(sx, -8, 1));
            Tick();
            // A big hall in the rock, with a small walled room inside it (x 30..36, z 20..25,
            // walls 4 high, a stone ceiling), its floor of planks.
            for (int x = 16; x <= 47; x++)
            for (int y = Floor; y <= Floor + 10; y++)
            for (int z = 16; z <= 31; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            for (int x = 30; x <= 36; x++)
            for (int z = 20; z <= 25; z++)
            {
                bool wall = x == 30 || x == 36 || z == 20 || z == 25;
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - 1, z), BlockIds.Planks);
                for (int y = Floor; y < Floor + 4; y++)
                    if (wall) VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Stone);
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor + 4, z), BlockIds.Stone);
            }
            Tick();
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        void Tick()
        {
            _streaming.Update(_world.Unmanaged);
            _edit.Update(_world.Unmanaged);
            _mechanics.Update();
        }

        RoomInfo RoomAt(int3 cell)
        {
            VoxelReader reader = VoxelReader.Create(_em);
            Rooms.Find(_em, ref reader, cell, out RoomInfo info);
            return info;
        }

        [Test]
        public void AClosedRoom_IsFound_AndTheOpenHallIsNot()
        {
            RoomInfo inside = RoomAt(new int3(33, Floor, 22));
            Assert.IsTrue(inside.Enclosed, "walls, floor and ceiling all round");
            Assert.AreEqual(5 * 4, inside.FloorCells);
            Assert.IsFalse(RoomAt(new int3(20, Floor, 20)).Enclosed, "the big hall is too big to be a room");
        }

        [Test]
        public void Decorating_RaisesTheBeauty()
        {
            RoomInfo bare = RoomAt(new int3(33, Floor, 22));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Table, new int3(32, Floor, 22), 0, out _));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.FlowerPot, new int3(35, Floor, 24), 0, out _));
            Tick();
            RoomInfo decorated = RoomAt(new int3(33, Floor, 22));
            Assert.Greater(decorated.Beauty, bare.Beauty, "a table and a flower pot make it nicer");
            Assert.Greater(decorated.Stars, 0);
            Assert.AreEqual(Rooms.Score(bare.BeautyPoints, bare.FloorCells), bare.Beauty, 1e-5f);
        }

        [Test]
        public void AFinePiece_AddsMoreBeauty_AndExpertsMakeThemOften()
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Table, new int3(32, Floor, 22), 0, out Entity table));
            Tick();
            float plain = RoomAt(new int3(35, Floor, 24)).BeautyPoints;
            _em.AddComponentData(table, new PartQuality { Quality = Quality.Excellent });
            float fine = RoomAt(new int3(35, Floor, 24)).BeautyPoints;
            Assert.AreEqual(plain + Qualities.BeautyBonus(Quality.Excellent), fine, 1e-4f, "an excellent table makes the room nicer");
            Assert.Greater(Qualities.ValueFactor(Quality.Fine), 1f, "and a fine piece is worth more");

            int expert = 0, beginner = 0;
            for (int i = 0; i < 1000; i++)
            {
                if (Qualities.Roll(2, i / 1000f) != Quality.Common) expert++;
                if (Qualities.Roll(0, i / 1000f) != Quality.Common) beginner++;
            }
            Assert.Greater(expert, 400, "an expert makes fine pieces often");
            Assert.Less(beginner, 100, "a beginner seldom");

            DynamicBuffer<FineGoods> goods = FineStock.Of(_em);
            FineStock.Add(goods, Item.Chair, Quality.Fine);
            FineStock.Add(goods, Item.Chair, Quality.Masterpiece);
            Assert.AreEqual(Quality.Masterpiece, FineStock.TakeBest(goods, Item.Chair), "the best piece goes first");
            Assert.AreEqual(Quality.Fine, FineStock.TakeBest(goods, Item.Chair));
            Assert.AreEqual(Quality.Common, FineStock.TakeBest(goods, Item.Chair), "then the common ones");
        }
    }
}
