using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    public class RegionalDiscoveryTests
    {
        [Test]
        public void NaturalChamber_IsRecordedExactlyOnceAndOnlyFromUnderground()
        {
            using var world = new World("Karst discovery");
            EntityManager em = world.EntityManager;
            world.CreateSystem<SubchunkStreamingSystem>();
            VoxelWorldBootstrap.CreateWorld(em, VoxelWorldBootstrap.ConfigForTest(777, 32));
            Entity colony = Colony.Ensure(em);
            TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            int3 eyes = default;
            bool picked = false;
            foreach (Cavern cave in terrain.Map.Caverns)
            {
                int2 center = (int2)math.floor(cave.Centre);
                TerrainColumn column = TerrainGenerator.Column(center.x, center.y, terrain);
                if (column.CaveKind != 1 || column.CaveHeight < 3) continue;
                eyes = new int3(center.x, column.CaveFloor + 2, center.y);
                Assert.IsFalse(CaveDiscovery.Discover(em, colony, new int3(center.x, column.Surface + 2, center.y)));
                picked = true;
                break;
            }
            Assert.IsTrue(picked, "the natural seed contains a roofed cavern");
            Assert.IsTrue(CaveDiscovery.Discover(em, colony, eyes));
            Assert.IsFalse(CaveDiscovery.Discover(em, colony, eyes));
            Assert.AreEqual(1, CaveDiscovery.Count(em, colony));
            Assert.AreEqual(1, em.GetBuffer<RegionalSite>(colony).Length);
            Assert.AreEqual(eyes.y - 1, RegionalDiscovery.Capture(em, colony)[0].entranceY);
        }

        /// <summary>The lead on the map is the nearest opening, and its point stands on the ground there.</summary>
        [Test]
        public void TheCaveLead_IsTheNearestOpening_AndStandsOnItsGround()
        {
            using var world = new World("Cave lead");
            EntityManager em = world.EntityManager;
            world.CreateSystem<SubchunkStreamingSystem>();
            VoxelWorldBootstrap.CreateWorld(em, VoxelWorldBootstrap.ConfigForTest(777, 32));
            TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            int found = 0;
            for (int x = 64; x < 512; x += 128)
            for (int z = 64; z < 512; z += 128)
            {
                if (!RegionalDiscovery.TryLead(terrain, new int2(x, z), out int3 point, out float2 chamber, out bool skylight)) continue;
                found++;
                TerrainColumn ground = TerrainGenerator.Column(point.x, point.z, terrain);
                Assert.AreEqual(ground.Surface + 1, point.y, $"from {x}, {z}");
                float2 opening = default;
                float best = float.PositiveInfinity;
                foreach (Cavern cave in terrain.Map.Caverns)
                {
                    float d = math.distancesq(cave.Skylight, new float2(x, z));
                    if (cave.SkyRadius > 0f && d < best) { best = d; opening = cave.Skylight; }
                }
                if (skylight) Assert.AreEqual((int2)math.floor(opening), point.xz, $"from {x}, {z}");
                else
                {
                    bool mouth = false;
                    foreach (CaveTunnel tunnel in terrain.Map.Tunnels)
                        if (((int2)math.floor(tunnel.B)).Equals(point.xz) && tunnel.A.Equals(chamber))
                        {
                            mouth = true;
                            Assert.LessOrEqual(math.distancesq(tunnel.B, new float2(x, z)), best, $"from {x}, {z}");
                            break;
                        }
                    Assert.IsTrue(mouth, $"from {x}, {z}: the point is a tunnel's mouth");
                }
            }
            Assert.Greater(found, 0, "the natural seed has an opening");
        }

        [Test]
        public void TheFirstHighlandVisit_RecordsAColdSlope_TheColdIsTheGeneralRuleNow()
        {
            using var world = new World("Highland discovery");
            EntityManager em = world.EntityManager;
            world.CreateSystem<SubchunkStreamingSystem>();
            VoxelWorldBootstrap.CreateWorld(em, VoxelWorldBootstrap.ConfigForTest(1, 32));
            Entity colony = Colony.Ensure(em);
            RegionalDiscovery.Restore(em, colony, new[] { new RegionalDiscovery.SiteDto() });
            TerrainContext terrain = VoxelWorldBootstrap.TerrainContextOf(em);
            Assert.IsTrue(RegionalDiscovery.TryHighlandLead(terrain, new int2(256), out int3 target),
                "the natural seed has cold grass at altitude");
            Entity scout = em.CreateEntity(typeof(Villager), typeof(VillagerTask), typeof(VillagerBody));
            em.SetComponentData(scout, new Villager { Profession = Profession.Cartographer });
            Assert.IsFalse(RegionalDiscovery.VisitHighland(em, colony, scout, target + new int3(0, 5, 0)),
                "a view of the place does not count as a visit");
            Assert.IsTrue(RegionalDiscovery.VisitHighland(em, colony, scout, target));
            // H4-3: o resfriado do horto de altitude saiu; o frio de lá é a regra geral (Frost).
            Assert.IsFalse(em.HasComponent<Illness>(scout));
            Assert.IsFalse(RegionalDiscovery.VisitHighland(em, colony, scout, target), "recorded once");
            RegionalDiscovery.SiteDto[] saved = RegionalDiscovery.Capture(em, colony);
            RegionalDiscovery.Restore(em, colony, saved);
            Assert.IsTrue(em.GetBuffer<RegionalSite>(colony)[1].Highland);

            // A second campaign with a stocked vest reaches the same site.
            RegionalDiscovery.Restore(em, colony, new[] { saved[0] });
            Assert.IsFalse(RegionalDiscovery.EquipVest(em, scout, out _));
            Entity pile = StockpileOps.Create(em, target, new int2(1));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Vest, 1);
            Assert.IsTrue(RegionalDiscovery.EquipVest(em, scout, out string why), why);
            Assert.AreEqual(0, StockpileOps.Count(em.GetBuffer<StockpileSlot>(pile), Item.Vest));
            Assert.IsTrue(RegionalDiscovery.VisitHighland(em, colony, scout, target));
            Assert.IsFalse(em.HasComponent<Illness>(scout));
        }

        [Test]
        public void Cultivation_UsesStock_GrowsARealCrop_AndRecoversAfterFlooding()
        {
            using var world = new World("Cave cultivation");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            SystemHandle edit = world.CreateSystem<VoxelEditSystem>();
            SystemHandle discovery = world.CreateSystem<RegionalDiscoverySystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4);
            VoxelWorldBootstrap.CreateWorld(em, config);
            Entity colony = Colony.Ensure(em);
            var sub = new int3(1, -8, 1);
            var entrance = new int3(24, -124, 24);
            em.AddComponentData(colony, new ColonyBanner { Cell = entrance });
            VoxelWorldBootstrap.RequestLoad(em, sub);
            streaming.Update(world.Unmanaged);
            for (int z = -3; z <= 3; z++)
            for (int x = -3; x <= 3; x++)
            for (int y = 0; y <= 4; y++)
                VoxelWorldBootstrap.RequestEdit(em, entrance + new int3(x, y, z), BlockIds.Air);
            edit.Update(world.Unmanaged);
            VoxelReader reader = VoxelReader.Create(em);
            Exploration.Reveal(em, ref reader, entrance + new int3(0, 1, 0));

            var key = new int2(1, 2);
            RegionalDiscovery.Restore(em, colony, new[]
            {
                new RegionalDiscovery.SiteDto
                {
                    chamberX = key.x, chamberZ = key.y,
                    entranceX = entrance.x, entranceY = entrance.y, entranceZ = entrance.z,
                },
            });
            Entity pile = StockpileOps.Create(em, entrance, new int2(2));
            Assert.IsFalse(RegionalDiscovery.Plant(em, colony, key, out _));
            Assert.IsFalse(em.GetBuffer<RegionalSite>(colony)[0].Cultivated);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Mushroom, 4);
            Assert.IsTrue(RegionalDiscovery.Plant(em, colony, key, out string why), why);
            Assert.AreEqual(2, StockpileOps.Count(em.GetBuffer<StockpileSlot>(pile), Item.Mushroom));
            Assert.IsFalse(RegionalDiscovery.Plant(em, colony, key, out _), "no double planting or double charge");
            RegionalSite site = em.GetBuffer<RegionalSite>(colony)[0];
            em.SetComponentData(colony, new WorldTime { Seconds = site.ReadyAt + 1 });
            discovery.Update(world.Unmanaged);
            edit.Update(world.Unmanaged);
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(em, site.Bed, out ushort crop));
            Assert.AreEqual(BlockIds.Mushroom, crop);
            Assert.IsTrue(RegionalDiscovery.MarkCrop(em, colony, key));
            Assert.IsTrue(RegionalDiscovery.MarkCrop(em, colony, key));
            Assert.AreEqual(1, em.GetBuffer<HarvestOrder>(colony).Length);

            // Simulate a flooded and then drained floor using the actual voxel buffer.
            using var query = em.CreateEntityQuery(typeof(VoxelWorldState));
            VoxelWorldState state = query.GetSingleton<VoxelWorldState>();
            Entity chunk = state.LoadedSubchunks[sub];
            int cell = VoxelMath.LocalIndex(VoxelMath.WorldToLocal(site.Bed, new int3(16)), new int3(16));
            DynamicBuffer<WaterCell> water = em.GetBuffer<WaterCell>(chunk);
            if (water.Length == 0) water.Resize(16 * 16 * 16, Unity.Collections.NativeArrayOptions.ClearMemory);
            water[cell] = new WaterCell { Amount = 8 };
            double floodAt = site.ReadyAt + 10;
            em.SetComponentData(colony, new WorldTime { Seconds = floodAt });
            discovery.Update(world.Unmanaged);
            Assert.IsTrue(em.GetBuffer<RegionalSite>(colony)[0].Flooded);
            Assert.IsFalse(RegionalDiscovery.MarkCrop(em, colony, key));

            var snapshot = RegionalDiscovery.Capture(em, colony);
            string json = JsonUtility.ToJson(snapshot[0]);
            RegionalDiscovery.Restore(em, colony, new[] { JsonUtility.FromJson<RegionalDiscovery.SiteDto>(json) });
            Assert.IsTrue(em.GetBuffer<RegionalSite>(colony)[0].Flooded);
            Assert.AreEqual(site.Bed, em.GetBuffer<RegionalSite>(colony)[0].Bed);
            edit.Update(world.Unmanaged);
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(em, site.Bed, out ushort floodedCrop));
            Assert.AreEqual(BlockIds.Air, floodedCrop, "flooding destroys the ripe crop");
            water = em.GetBuffer<WaterCell>(chunk);
            water[cell] = default;
            em.SetComponentData(colony, new WorldTime { Seconds = floodAt + 10 });
            discovery.Update(world.Unmanaged);
            RegionalSite drained = em.GetBuffer<RegionalSite>(colony)[0];
            Assert.IsFalse(drained.Flooded);
            Assert.Greater(drained.ReadyAt, floodAt + 10);

        }
    }
}
