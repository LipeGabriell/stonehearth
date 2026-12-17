using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    public class OutpostTests
    {
        [TestCase(1, 0, 0, true)]
        [TestCase(1, 1, 0, true)]
        [TestCase(0, -1, 1, true)]
        [TestCase(1, 2, 0, false)]
        [TestCase(1, -2, 0, false)]
        [TestCase(1, 0, 1, false)]
        public void CartRequiresAdjacentColumnsWithAtMostOneVoxelOfClimb(int x, int y, int z, bool valid)
        {
            int3 from = new int3(15, 24, 15);
            Assert.AreEqual(valid, Outposts.CanCartStep(from, from + new int3(x, y, z)));
        }

        [Test]
        public void ResidentsAndInTransitCargoRoundTripWithNewEntityIdentities()
        {
            using var world = new World("Outpost save");
            EntityManager em = world.EntityManager;
            Entity first = ColonySetup.SpawnVillager(em, "Dora", new int3(10, 1, 10), Profession.Worker, 42);
            int personId = em.GetComponentData<Villager>(first).Id;
            var site = new int3(65, 3, 12);
            var dto = new OutpostSave
            {
                site = new GameSave.V3(site), gate = new GameSave.V3(new int3(12, 1, 8)),
                cartCell = new GameSave.V3(new int3(33, 2, 8)), satellite = true, mayor = personId,
                food = 8, tools = 1, cargoFood = 5, trip = 1, progress = 1.4f, miningCursor = 21,
                crew = new List<int> { personId },
                goods = new List<OutpostSave.Goods> { new OutpostSave.Goods { item = (int)Item.IronOre, stored = 4, cargo = 2 } },
                road = new List<GameSave.V3> { new GameSave.V3(new int3(33, 2, 8)), new GameSave.V3(new int3(34, 3, 8)) }
            };
            Outposts.Restore(em, new List<OutpostSave> { dto });
            var saved = Outposts.Capture(em);
            Entity formerPost = Outposts.AtRegion(em, Regions.Of(site.xz));
            em.DestroyEntity(first);
            Entity next = ColonySetup.SpawnVillager(em, "Dora", new int3(10, 1, 10), Profession.Worker, 42);
            Villager villager = em.GetComponentData<Villager>(next);
            villager.Id = personId;
            em.SetComponentData(next, villager);

            Outposts.Restore(em, saved);
            Entity restored = Outposts.AtRegion(em, Regions.Of(site.xz));
            Assert.AreNotEqual(formerPost, restored);
            Assert.AreEqual(next, em.GetBuffer<OutpostCrew>(restored)[0].Villager);
            Assert.AreEqual(restored, em.GetComponentData<OutpostResident>(next).Settlement);
            Assert.IsTrue(em.HasComponent<Away>(next));
            Outpost state = em.GetComponentData<Outpost>(restored);
            Assert.AreEqual(next, state.Mayor);
            Assert.AreEqual(5, state.CargoFood);
            Assert.AreEqual(21, state.MiningCursor);
            Assert.AreEqual(2, em.GetBuffer<OutpostGoods>(restored)[0].Cargo);
            Assert.AreEqual(2, em.GetBuffer<OutpostRoad>(restored).Length);
            Assert.AreEqual(1, Outposts.SatelliteCount(em));
            state.RouteBlocked = true;
            em.SetComponentData(restored, state);
            Assert.AreEqual(0, Outposts.SatelliteCount(em));
        }

        [Test]
        public void OutpostDispatchConsumesRealFoodAndTransfersItExactlyOnce()
        {
            using var world = new World("Outpost dispatch");
            EntityManager em = world.EntityManager;
            VoxelWorldConfig cfg = VoxelWorldBootstrap.ConfigFor(42, WorldSize.Small);
            VoxelWorldBootstrap.CreateWorld(em, cfg);
            world.CreateSystem<BlockRegistrySystem>();
            world.CreateSystem<SubchunkStreamingSystem>();
            TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            int3 site = default;
            for (int z = 32; z < 160 && site.Equals(default); z += 8)
            for (int x = 32; x < 160 && site.Equals(default); x += 8)
            {
                TerrainColumn c = TerrainGenerator.Column(x, z, terrain);
                if (!c.HasWater) site = new int3(x, c.Surface + 1, z);
            }
            Assert.IsFalse(site.Equals(default), "The test needs a dry cart stop.");
            Entity colony = Colony.Ensure(em);
            em.AddComponentData(colony, new ColonyBanner { Cell = site });
            Entity resident = ColonySetup.SpawnVillager(em, "Dora", site, Profession.Worker, 42);
            int id = em.GetComponentData<Villager>(resident).Id;
            Entity pile = StockpileOps.Create(em, site + new int3(2, 0, 0), new int2(2, 1));
            var slots = em.GetBuffer<StockpileSlot>(pile);
            StockpileOps.Deposit(slots, Item.Bread, 7);
            StockpileOps.Deposit(slots, Item.Pickaxe, 1);
            Outposts.Restore(em, new List<OutpostSave> { new OutpostSave
            {
                site = new GameSave.V3(site), gate = new GameSave.V3(site), cartCell = new GameSave.V3(site),
                nextWork = WorldTime.DayLength, crew = new List<int> { id }
            } });
            var system = world.CreateSystemManaged<OutpostSystem>();
            system.Update();
            Entity post = Outposts.AtRegion(em, Regions.Of(site.xz));
            Outpost sent = em.GetComponentData<Outpost>(post);
            Assert.AreEqual(1, sent.Trip, "The route job should return one point for colocated stops.");
            Assert.AreEqual(3, sent.CargoFood);
            Assert.AreEqual(1, sent.CargoTools);
            Assert.AreEqual(4, StockpileOps.Count(em.GetBuffer<StockpileSlot>(pile), Item.Bread));
            Assert.AreEqual(0, StockpileOps.Count(em.GetBuffer<StockpileSlot>(pile), Item.Pickaxe));
            em.GetBuffer<OutpostGoods>(post).Add(new OutpostGoods { Item = Item.CopperOre, Stored = 2 });

            em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.StartOfGame.Seconds + 1 });
            system.Update();
            Outpost unloading = em.GetComponentData<Outpost>(post);
            Assert.AreEqual(2, unloading.Trip);
            Assert.AreEqual(3, unloading.Food);
            Assert.AreEqual(1, unloading.Tools);
            Assert.AreEqual(0, unloading.CargoFood);
            Assert.AreEqual(0, unloading.CargoTools);
            Assert.AreEqual(0, em.GetBuffer<OutpostGoods>(post)[0].Stored);
            Assert.AreEqual(2, em.GetBuffer<OutpostGoods>(post)[0].Cargo);

            em.AddComponentData(colony, new OrcCamp { Location = site.xz });
            em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.StartOfGame.Seconds + 2 });
            system.Update();
            Assert.IsTrue(em.GetComponentData<Outpost>(post).Contested);
            Assert.AreEqual(2, em.GetBuffer<OutpostGoods>(post)[0].Cargo);
            em.SetComponentData(colony, new OrcCamp { Location = site.xz, Cleared = true });
            for (int t = 3; t < 6; t++)
            {
                em.SetComponentData(colony, new WorldTime { Seconds = WorldTime.StartOfGame.Seconds + t });
                system.Update();
            }
            Assert.IsFalse(em.GetComponentData<Outpost>(post).Contested);
            Assert.AreEqual(1, em.GetComponentData<Outpost>(post).Deliveries);
            Assert.AreEqual(0, em.GetBuffer<OutpostGoods>(post)[0].Cargo);
            using var groundQuery = em.CreateEntityQuery(typeof(GroundItem));
            using var ground = groundQuery.ToComponentDataArray<GroundItem>(Allocator.Temp);
            Assert.AreEqual(1, ground.Length);
            Assert.AreEqual(Item.CopperOre, ground[0].Item);
            Assert.AreEqual(2, ground[0].Count);
        }
    }
}
