using System.IO;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class GameSaveTests
    {
        sealed class Game : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly SystemBase[] _managed;

            public Game(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                var construction = World.CreateSystemManaged<ConstructionSystem>();
                var stock = World.CreateSystemManaged<StockSystem>();
                var villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                var towns = World.CreateSystemManaged<TownSystem>();
                var mechanics = World.CreateSystemManaged<MechanicsSystem>();
                _managed = new SystemBase[] { construction, stock, villagers, towns, mechanics };
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _managed[0].Update();
                    _managed[1].Update();
                    _managed[2].Update();
                    _edit.Update(World.Unmanaged);
                    _managed[3].Update();
                    _managed[4].Update();
                }
            }

            public void Dispose() => World.Dispose();
        }

        static int Count(EntityManager em, System.Type type)
        {
            using var q = em.CreateEntityQuery(type);
            return q.CalculateEntityCount();
        }

        [Test]
        public void AGame_SavesAndLoads_WithItsVillageIntact()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-save-test");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            int3 banner;
            ColonyStock stockBefore;
            int coins, sites, parts, orders;
            double time;

            using (var game = new Game("Before"))
            {
                EntityManager em = game.Em;
                VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                VoxelWorldBootstrap.CreateWorld(em, config);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 2, banner.xz / 16 + 2, 1);
                game.Tick();
                ColonySetup.StartColony(em, banner, 3);
                Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.25f, TimeScale = 1f });
                Assert.IsTrue(ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(banner + new int3(4, 0, 4)), out _, builders: 0).Ok);
                ProductionApi.AddOrder(em, 9, OrderMode.KeepStock, 3);
                VoxelWorldBootstrap.RequestEdit(em, banner + new int3(-6, -1, -6), BlockIds.Air);
                game.Tick(400);
                // A gearbox with some sides closed, floating clear of the village.
                MechanicsApi.TryPlace(em, PartKind.Gearbox, banner + new int3(-9, 12, -9), 0, out Entity gearbox, built: true, check: false);
                MechanicsApi.SetClosed(em, gearbox, (1 << 0) | (1 << Directions.Up));

                stockBefore = Colony.Stock(em);
                coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
                time = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
                sites = Count(em, typeof(ConstructionSite));
                parts = Count(em, typeof(MechanicalPart));
                orders = Count(em, typeof(ProductionOrder));
                GameSave.Save(em, folder);
            }

            Assert.IsTrue(GameSave.Exists(folder));
            using (var game = new Game("After"))
            {
                EntityManager em = game.Em;
                GameSave.ColonyDto dto = GameSave.BeginLoad(em, folder);
                Assert.AreEqual(banner, dto.banner.I);
                using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                    VoxelWorldBootstrap.RequestLoadAroundSurface(em, q.GetSingleton<VoxelWorldConfig>(), banner.xz / 16 - 2, banner.xz / 16 + 2, 1);
                game.Tick(2);
                GameSave.RestoreColony(em, dto);
                game.Tick();

                Assert.AreEqual(4, Count(em, typeof(Hearth.Village.Villager)), "the four villagers are back");
                Assert.AreEqual(stockBefore.Total, Colony.Stock(em).Total, "the stockpile holds what it held");
                Assert.AreEqual(coins, em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins);
                Assert.AreEqual(time, em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds, 0.5);
                Assert.AreEqual(sites, Count(em, typeof(ConstructionSite)));
                Assert.AreEqual(parts, Count(em, typeof(MechanicalPart)));
                Assert.AreEqual(orders, Count(em, typeof(ProductionOrder)));
                using (var gq = em.CreateEntityQuery(typeof(MechanicalPart)))
                using (var all = gq.ToComponentDataArray<MechanicalPart>(Unity.Collections.Allocator.Temp))
                {
                    bool found = false;
                    foreach (MechanicalPart p in all)
                        if (p.Kind == PartKind.Gearbox && p.Anchor.Equals(banner + new int3(-9, 12, -9)))
                        {
                            found = true;
                            Assert.AreEqual((1 << 0) | (1 << Directions.Up), p.Closed, "a gearbox keeps its closed sides");
                        }
                    Assert.IsTrue(found, "the gearbox is back");
                }
                Assert.AreEqual(2, Count(em, typeof(Town)), "the neighbouring towns are remembered, not made again");
                Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(em, banner + new int3(-6, -1, -6), out ushort dug));
                Assert.AreEqual(BlockIds.Air, dug, "voxel edits are restored");
                game.Tick(100); // and the colony keeps running
            }
            Directory.Delete(folder, true);
        }
    }
}
