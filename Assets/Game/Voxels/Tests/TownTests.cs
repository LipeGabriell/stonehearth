using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class TownTests
    {
        [Test]
        public void Traders_Visit_AndTradeWithTheStockpile()
        {
            using var world = new Unity.Entities.World("Towns");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var construction = world.CreateSystemManaged<ConstructionSystem>();
            var stock = world.CreateSystemManaged<StockSystem>();
            var villagers = world.CreateSystemManaged<VillagerSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            var towns = world.CreateSystemManaged<TownSystem>();
            void Tick()
            {
                streaming.Update(world.Unmanaged);
                construction.Update();
                stock.Update();
                villagers.Update();
                edit.Update(world.Unmanaged);
                towns.Update();
            }

            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 3, banner.xz / 16 + 3, 1);
            Tick();
            ColonySetup.StartColony(em, banner, 7);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 0.5f, TimeScale = 1f });

            Tick();
            using var townQuery = em.CreateEntityQuery(typeof(Town));
            Assert.AreEqual(2, townQuery.CalculateEntityCount(), "two neighbouring towns");
            using NativeArray<Entity> all = townQuery.ToEntityArray(Allocator.Temp);
            Entity town = all[0];
            Town t = em.GetComponentData<Town>(town);
            t.NextTrader = 0;
            em.SetComponentData(town, t);

            bool arrived = false;
            for (int i = 0; i < 2000 && !arrived; i++)
            {
                Tick();
                arrived = Trade.TraderPresent(em, town);
            }
            Assert.IsTrue(arrived, "the trader walked to the banner");

            int coins = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
            Assert.IsTrue(Trade.Sell(em, town, Item.Plank, 5), "sell planks");
            int afterSale = em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins;
            Assert.Greater(afterSale, coins);
            Assert.IsTrue(Trade.Buy(em, town, t.Produces1, 1), "buy the town's speciality");
            Assert.Less(em.GetComponentData<Treasury>(Colony.Ensure(em)).Coins, afterSale);
            Assert.Greater(em.GetComponentData<Town>(town).Relation, 0.1f, "trading improves relations");
        }
    }
}
