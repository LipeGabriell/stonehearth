using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;

namespace Hearth.Voxels.Tests
{
    public class SocietyTests
    {
        [Test]
        public void ChildrenInheritFamilyTraditionsWithoutInheritingMerits()
        {
            using var world = new World("Families and lineage");
            EntityManager em = world.EntityManager;
            Entity a = ColonySetup.SpawnVillager(em, "Ana", default, Profession.Worker, 1);
            Entity b = ColonySetup.SpawnVillager(em, "Bia", default, Profession.Worker, 2);
            Villager first = em.GetComponentData<Villager>(a);
            first.Lineage = FamilyTrait.Garden;
            first.Merit = VillagerMerit.Grower;
            em.SetComponentData(a, first);
            em.SetComponentData(a, new VillagerNeeds { Mood = 0.9f });
            em.SetComponentData(b, new VillagerNeeds { Mood = 0.9f });
            // H3-4: a couple forms from two happy friends with a tie of 60, not by registration order.
            Bonds.Add(em, a, b, FamilyRules.PairBondAt, 0.0);

            Entity child = Entity.Null;
            for (uint day = 1; day <= Families.HappyDaysForAChild; day++) child = Families.Day(em, day);
            Assert.AreNotEqual(Entity.Null, child);
            Villager born = em.GetComponentData<Villager>(child);
            Assert.AreEqual(FamilyTrait.Garden, born.Lineage);
            Assert.AreEqual(VillagerMerit.None, born.Merit);
            Assert.AreEqual(1.08f, VillagerTraits.WorkFactor(born, TaskKind.Harvest), 1e-5f);
        }

        [Test]
        public void MeritsAreEarnedAtThresholdsAndRestoredFromOlderDeeds()
        {
            using var world = new World("Merits");
            EntityManager em = world.EntityManager;
            Entity e = ColonySetup.SpawnVillager(em, "Dora", default, Profession.Worker, 3);
            Villager villager = em.GetComponentData<Villager>(e);
            villager.Lineage = FamilyTrait.Workshop;
            em.SetComponentData(e, villager);

            Deeds.Add(em, e, DeedKind.Crafted, Deeds.CraftingForMerit - 1);
            Assert.AreEqual(VillagerMerit.None, em.GetComponentData<Villager>(e).Merit);
            Deeds.Add(em, e, DeedKind.Crafted);
            Deeds.Add(em, e, DeedKind.Explored);
            em.GetBuffer<VillagerDeed>(e).Add(new VillagerDeed { Kind = DeedKind.Built, Count = Deeds.BuildingForMerit });
            Deeds.RestoreMerits(em, e);

            villager = em.GetComponentData<Villager>(e);
            Assert.AreEqual(VillagerMerit.Artisan | VillagerMerit.Trailblazer | VillagerMerit.Builder, villager.Merit);
            Assert.AreEqual(1.08f * 1.12f, VillagerTraits.WorkFactor(villager, TaskKind.Craft), 1e-5f);
            Assert.AreEqual(1f, VillagerTraits.WorkFactor(villager, TaskKind.Harvest), 1e-5f);
            Assert.AreEqual(1.10f, VillagerTraits.WalkFactor(villager), 1e-5f);
        }

        [Test]
        public void RegionalCenterRequiresSatelliteCitiesAndKeepsEarlierUnlocks()
        {
            using var world = new World("Regional rank");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity shrine = em.CreateEntity(typeof(MechanicalPart));
            em.SetComponentData(shrine, new MechanicalPart { Kind = PartKind.Shrine });
            int houses = TownRanks.From[TownRanks.RegionalCenter] / TownScore.PerHouse + 1;
            for (int i = 0; i < houses; i++)
            {
                Entity site = em.CreateEntity(typeof(ConstructionSite));
                em.SetComponentData(site, new ConstructionSite { Status = SiteStatus.Complete, Total = 60 });
            }

            TownRanks.Update(em);
            Assert.AreEqual(TownRanks.City, TownRanks.Of(em).Rank);
            Assert.IsTrue(Expedition.CanSend(em));
            Assert.IsTrue(TownGovernments.CanChoose(em), "H3-3: o governo é oferecido na Cidade");

            // H3-1: cidades ligadas (com prefeito, de pé, e a carroça passou nos últimos 3 dias).
            Entity satellite = Entity.Null;
            for (int i = 0; i < TownRanks.RegionalSatellites; i++)
            {
                satellite = em.CreateEntity(typeof(Outpost), typeof(OutpostCargo));
                em.SetComponentData(satellite, new Outpost { Phase = OutpostPhase.Founded, Site = new Unity.Mathematics.int3(i * 200, 0, 0) });
                em.AddComponentData(satellite, new City { MayorId = 1 + i, LastLink = i == TownRanks.RegionalSatellites - 1 ? 0 : 1 });
            }
            TownRanks.Update(em);
            Assert.AreEqual(TownRanks.City, TownRanks.Of(em).Rank);
            City linked = em.GetComponentData<City>(satellite);
            linked.LastLink = 1;
            em.SetComponentData(satellite, linked);
            TownRanks.Update(em);
            Assert.AreEqual(TownRanks.RegionalCenter, TownRanks.Of(em).Rank);
            em.DestroyEntity(satellite);
            TownRanks.Update(em);
            Assert.AreEqual(TownRanks.RegionalCenter, TownRanks.Of(em).Rank);
            Assert.IsTrue(TownStances.Choose(em, TownStance.Merchant));
            Assert.IsTrue(TownGovernments.Choose(em, TownGovernment.Federation));
            Assert.AreEqual(0.9f * 0.95f, TownStances.BuyFactor(em), 1e-5f);
            Assert.AreEqual(1.1f * 1.05f, TownStances.SellFactor(em), 1e-5f);
            Assert.IsFalse(TownGovernments.Choose(em, TownGovernment.Republic));
        }
    }
}
