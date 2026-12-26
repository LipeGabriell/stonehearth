using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// EXTRA-11, lote 1: cada acampamento é uma entidade com clã e número, e estrutura, saque, cativo,
    /// patrulha, bando e estandarte sabem de qual são. Com dois no mundo, nada de um vale no outro.
    /// </summary>
    public class OrcClansTests
    {
        World _world;
        EntityManager Em => _world.EntityManager;
        int _a, _b;

        [SetUp]
        public void SetUp()
        {
            _world = new World("OrcClansTests");
            Colony.Ensure(Em);
            _a = Put(ClanId.CrimsonFang, new int2(100, 100), far: false);
            _b = Put(ClanId.WhiteWolf, new int2(400, 100), far: true);
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        int Put(ClanId clan, int2 at, bool far)
        {
            OrcCamp c = OrcCamps.Founded(at, 0);
            c.Clan = clan;
            c.Far = far;
            c.Built = true;
            c.Center = new int3(at.x, 10, at.y);
            int id = Em.GetComponentData<OrcCamp>(OrcCamps.Put(Em, c)).CampId;
            foreach (CampStructureKind kind in new[] { CampStructureKind.Totem, CampStructureKind.Cage, CampStructureKind.Depot })
                Em.SetComponentData(Em.CreateEntity(typeof(CampStructure)), new CampStructure { CampId = id, Kind = kind, Cell = new int3(at.x + (int)kind, 10, at.y) });
            return id;
        }

        OrcCamp Camp(int id)
        {
            Assert.IsTrue(OrcCamps.Of(Em, id, out _, out OrcCamp c));
            return c;
        }

        Entity Orc(int camp, RaiderKind kind = RaiderKind.Raider)
        {
            Entity e = Em.CreateEntity(typeof(Raider), typeof(RaiderStep));
            Em.SetComponentData(e, new Raider { CampId = camp, Kind = kind, Health = 1f, MaxHealth = 1f, Position = new float3(5, 10, 5) });
            return e;
        }

        Entity Villager(string name)
        {
            Entity v = Em.CreateEntity(typeof(Villager), typeof(VillagerBody));
            Em.SetComponentData(v, new Villager { Name = name, Id = name.Length });
            return v;
        }

        [Test]
        public void EachCampHasItsOwnNumberAndClan_AndTheFirstIsTheFrontOne()
        {
            Assert.AreNotEqual(_a, _b);
            Assert.IsTrue(OrcCamps.Has(Em, out _, out OrcCamp front));
            Assert.AreEqual(_a, front.CampId, "quem pergunta sem dizer qual fala do de frente");
            Assert.AreEqual(ClanId.WhiteWolf, Camp(_b).Clan);
            Assert.IsFalse(Camp(_b).Front, "o de longe nunca é o de frente");
            Assert.AreEqual(2, OrcCamps.All(Em).Count);
        }

        [Test]
        public void WhatOneCampHolds_IsNotTheOthers()
        {
            Assert.IsTrue(OrcCamps.Structure(Em, CampStructureKind.Totem, out CampStructure totem, _b));
            Assert.AreEqual(400, totem.Cell.x, "a estrutura dele, e não a primeira que achar");
            Assert.IsTrue(OrcCamps.Structure(Em, CampStructureKind.Totem, out totem));
            Assert.AreEqual(100, totem.Cell.x);

            // O saque: o orc do segundo leva a pilha ao depósito do segundo.
            Entity orc = Orc(_b);
            Raider r = Em.GetComponentData<Raider>(orc);
            r.Loot = Item.Log;
            r.LootCount = 6;
            Em.SetComponentData(orc, r);
            float before = Camp(_a).Supply, other = Camp(_b).Supply;
            OrcCamps.Enter(Em, orc, 0);
            Assert.AreEqual(6, OrcCamps.LootOf(Em, Item.Log, _b));
            Assert.AreEqual(0, OrcCamps.LootOf(Em, Item.Log, _a));
            Assert.AreEqual(before, Camp(_a).Supply);
            Assert.AreEqual(other + CampRules.SupplyPerPile, Camp(_b).Supply, 1e-3f);

            // O cativo: na jaula de quem o levou.
            Entity v = Villager("Bia");
            OrcCamps.Hold(Em, v, 0, _b);
            Assert.AreEqual(0, Defense.Captives(Em, _a).Count);
            Assert.AreEqual(1, Defense.Captives(Em, _b).Count);
            Assert.AreEqual(1, Defense.Captives(Em).Count, "ao todo");
            Assert.IsNotNull(CampAssaults.Unworkable(Em, CampObjective.FreeCaptives, _a), "não há quem soltar no primeiro");
            Assert.IsNull(CampAssaults.Unworkable(Em, CampObjective.FreeCaptives, _b));

            // Quem cai é descontado do acampamento de onde é.
            int warriors = Camp(_a).Warriors;
            OrcCamps.Fallen(Em, RaiderKind.Raider, 0, _b);
            Assert.AreEqual(warriors, Camp(_a).Warriors);
            Assert.AreEqual(CampRules.StartWarriors - 1, Camp(_b).Warriors);
        }

        [Test]
        public void PatrolBandChiefAndBanner_KnowTheirCamp()
        {
            OrcPatrols.NewParty(Em, new PatrolParty { CampId = _a, News = 1f });
            OrcPatrols.NewParty(Em, new PatrolParty { CampId = _b, News = 2f });
            Assert.IsTrue(OrcPatrols.Party(Em, out _, out PatrolParty p, _b));
            Assert.AreEqual(2f, p.News);
            Em.AddComponentData(Orc(_b), new OrcPatrol());
            Assert.IsTrue(OrcPatrols.Out(Em, _b));
            Assert.IsFalse(OrcPatrols.Out(Em, _a));

            Em.AddComponent<Warband>(Orc(_b));
            Assert.AreEqual(1, OrcCamps.BandOut(Em, _b).Count);
            Assert.AreEqual(0, OrcCamps.BandOut(Em, _a).Count);

            Entity chiefA = Orc(_a, RaiderKind.Chief), chiefB = Orc(_b, RaiderKind.Chief);
            Assert.AreEqual(chiefA, Banners.Chief(Em, _a));
            Assert.AreEqual(chiefB, Banners.Chief(Em, _b));
            Banners.Set(Em, new BannerState { Place = BannerPlace.Camp, CampId = _b });
            Assert.IsTrue(Banners.AtTheCamp(Em, _b));
            Assert.IsFalse(Banners.AtTheCamp(Em, _a), "fincado num, o outro não o tem");
        }

        /// <summary>Um bando por vez no mundo: com dois prontos sai o de mais alerta, e com um fora ninguém mais.</summary>
        [Test]
        public void OneBandAtATime_TheMostAlertFirst()
        {
            Set(_a, 80f);
            Set(_b, 90f);
            Assert.IsFalse(OrcCamps.MayGather(Em, Camp(_a)));
            Assert.IsTrue(OrcCamps.MayGather(Em, Camp(_b)));
            Set(_b, 90f, warriors: 1); // sem gente para um bando não segura o outro
            Assert.IsTrue(OrcCamps.MayGather(Em, Camp(_a)));
            Set(_b, 10f, band: BandPhase.Out);
            Assert.IsFalse(OrcCamps.MayGather(Em, Camp(_a)));
        }

        void Set(int id, float alert, int warriors = 6, BandPhase band = BandPhase.None)
        {
            Assert.IsTrue(OrcCamps.Of(Em, id, out Entity e, out OrcCamp c));
            c.Alert = alert;
            c.Warriors = warriors;
            c.Band = band;
            Em.SetComponentData(e, c);
        }

        /// <summary>EXTRA-11, 11: destruído, quem está fora vai para o outro acampamento do clã, com o que leva.</summary>
        [Test]
        public void ACampFallen_ItsOrcsOutGoToTheClansOtherCamp()
        {
            int c = Put(ClanId.WhiteWolf, new int2(700, 100), far: true);
            Entity orc = Orc(_b), stranger = Orc(_a);
            Em.AddComponent<Warband>(orc);
            Em.AddComponent<Warband>(stranger);
            Entity v = Villager("Caio");
            Em.AddComponentData(v, new Captive { Carrier = orc, CampId = _b });
            Raider r = Em.GetComponentData<Raider>(orc);
            r.Carrying = v;
            Em.SetComponentData(orc, r);
            int warriors = Camp(c).Warriors;
            OrcCamps.Rehome(Em, Camp(_b));
            Assert.AreEqual(c, Em.GetComponentData<Raider>(orc).CampId);
            Assert.AreEqual(c, Em.GetComponentData<Captive>(v).CampId, "o cativo vai junto");
            Assert.AreEqual(warriors + 1, Camp(c).Warriors);
            Assert.AreEqual(_a, Em.GetComponentData<Raider>(stranger).CampId, "o de outro clã não muda");
        }

        /// <summary>A cratera vai para o acampamento mais perto dela, e o ataque a vizinho sai de quem está ao alcance.</summary>
        [Test]
        public void CraterAndNeighbourRaid_ComeFromTheCampAtHand()
        {
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            DynamicBuffer<MeteorCrater> craters = Meteors.Craters(Em);
            craters.Add(new MeteorCrater { Column = new int2(100, 260), Fallen = true, Ore = 6, Shower = WorldEvents.Of(Em).Count });
            craters.Add(new MeteorCrater { Column = new int2(420, 100), Fallen = true, Ore = 6, Shower = WorldEvents.Of(Em).Count });
            Meteors.End(Em, 0);
            Assert.AreEqual(_b, Meteors.Craters(Em)[1].CampId);
            Assert.Greater(Meteors.Craters(Em)[1].OrcsAt, 0.0);
            Assert.AreEqual(0.0, Meteors.Craters(Em)[0].OrcsAt, "um bando só, como hoje");

            Set(_b, 0f, warriors: 7);
            Set(_a, 0f, warriors: 7);
            Entity town = Em.CreateEntity(typeof(Town), typeof(TownDiplomacy));
            Em.SetComponentData(town, new Town { Name = "Vau", Location = new int2(500, 100), Population = 20 });
            TownRaids.Daily(Em, town, 1);
            Assert.IsFalse(TownRaids.Of(Em, town, out _), "a hora ainda não chegou");
            TownRaids.Daily(Em, town, 1 + (DiplomacyRules.OrcRaidEveryMost + 1) * WorldTime.DayLength);
            Assert.IsTrue(TownRaids.Of(Em, town, out TownRaid raid));
            Assert.AreEqual(_b, raid.CampId, "o de frente está longe demais dela");
            Assert.AreEqual(raid.Orcs, TownRaids.OrcsOut(Em, _b));
            Assert.AreEqual(0, TownRaids.OrcsOut(Em, _a));
        }

        /// <summary>O que é novo vai e volta num save, com vários acampamentos.</summary>
        [Test]
        public void SeveralCamps_GoIntoTheSaveAndBack()
        {
            Set(_b, 63f, warriors: 7);
            OrcCamps.Keep(Em, Item.Bread, 4, _b);
            OrcCamps.Keep(Em, Item.Log, 9, _a);
            Assert.IsTrue(OrcCamps.Of(Em, _b, out Entity eb, out _));
            Em.GetBuffer<CampNotice>(eb).Add(new CampNotice { Cell = new int3(1, 2, 3) });
            OrcPatrols.NewParty(Em, new PatrolParty { CampId = _b, News = 5f });
            string json = JsonUtility.ToJson(OrcCampSave.Capture(Em));
            StringAssert.Contains("lobo-branco", json, "o clã vai pelo id em texto");

            using var back = new World("OrcClansBack");
            EntityManager em = back.EntityManager;
            OrcCampSave save = JsonUtility.FromJson<OrcCampSave>(json);
            OrcCampSave.Restore(em, save);
            foreach (OrcPatrols.PartySave party in save.patrols) OrcPatrols.Restore(em, party);
            Assert.AreEqual(2, OrcCamps.All(em).Count);
            Assert.IsTrue(OrcCamps.Of(em, _b, out Entity e, out OrcCamp c));
            Assert.AreEqual(ClanId.WhiteWolf, c.Clan);
            Assert.AreEqual(63f, c.Alert);
            Assert.AreEqual(7, c.Warriors);
            Assert.IsTrue(c.Far && !c.Front);
            Assert.AreEqual(4, OrcCamps.LootOf(em, Item.Bread, _b));
            Assert.AreEqual(9, OrcCamps.LootOf(em, Item.Log, _a));
            Assert.AreEqual(1, em.GetBuffer<CampNotice>(e).Length);
            Assert.IsTrue(OrcCamps.Structure(em, CampStructureKind.Cage, out CampStructure cage, _b));
            Assert.AreEqual(400 + (int)CampStructureKind.Cage, cage.Cell.x);
            Assert.IsTrue(OrcPatrols.Party(em, out _, out PatrolParty p, _b));
            Assert.AreEqual(5f, p.News);
            int next = em.GetComponentData<OrcCamp>(OrcCamps.Put(em, OrcCamps.Founded(new int2(9, 9), 0))).CampId;
            Assert.Greater(next, math.max(_a, _b), "o número nunca se repete");
        }

        [Test]
        public void EveryClan_HasAnIdANameAndAColourOfItsOwn()
        {
            var ids = new HashSet<string>();
            for (ClanId c = ClanId.CrimsonFang; c < ClanId.Count; c++)
            {
                Assert.IsTrue(ids.Add(ClanRules.IdOf(c)), c.ToString());
                Assert.AreEqual(c, ClanRules.Parse(ClanRules.IdOf(c)));
                Assert.IsNotEmpty(ClanRules.Name(c));
                for (ClanId d = ClanId.CrimsonFang; d < c; d++)
                    Assert.Greater(math.distance(ClanRules.Of(c).Cloth, ClanRules.Of(d).Cloth), 0.12f, $"{c} e {d} se distinguem");
            }
        }
    }
}
