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
    /// H1-3: attacking the orc camp, in the hall of the villager tests: the village at its west
    /// end, the camp (its structures laid by hand, no blocks) at its east end.
    /// </summary>
    public partial class VillagerTests
    {
        static readonly int3 AssaultBanner = new int3(20, Floor, 22);
        static readonly int3 CampTotem = new int3(40, Floor, 24);
        static readonly int3 CampCage = new int3(43, Floor, 28);
        static readonly int3 CampDepot = new int3(43, Floor, 20);

        RaidSystem _assaultRaids;
        TravelSystem _assaultTravel;
        CampAssaultSystem _assault;

        /// <summary>The camp standing with so many warriors (and the chief or not) living in it.</summary>
        void AssaultWorld(int warriors, bool chief, float supply = 60f, int2? banner = null)
        {
            int3 b = banner.HasValue ? new int3(banner.Value.x, Floor, banner.Value.y) : AssaultBanner;
            _assaultRaids = RaidWorld(b);
            _assaultTravel = _world.CreateSystemManaged<TravelSystem>();
            _assaultTravel.PlanAtOnce = true; // the road is planned within Send (the game plans it in the background)
            _assault = _world.CreateSystemManaged<CampAssaultSystem>();
            Defense.SetRules(_em, new DefenseRules { Difficulty = Difficulty.Normal });
            Entity colony = Colony.Ensure(_em);
            OrcCamp camp = OrcCamps.Founded(CampTotem.xz, Now());
            camp.Built = true;
            camp.RequestedLoad = true;
            camp.Center = CampTotem;
            camp.Warriors = warriors;
            camp.ChiefAlive = chief;
            camp.Alert = 0f;
            camp.Supply = supply;
            _em.AddComponentData(colony, camp);
            LayStructure(CampStructureKind.Totem, CampTotem);
            LayStructure(CampStructureKind.Fire, new int3(40, Floor, 27));
            LayStructure(CampStructureKind.Depot, CampDepot);
            LayStructure(CampStructureKind.Cage, CampCage);
            // The orcs settle in, one an update.
            for (int i = 0; i < warriors + 4; i++) _assaultRaids.Update();
            Assert.AreEqual(warriors + (chief ? 1 : 0), Count(typeof(AtCamp)), "the orcs live in the camp");
        }

        void LayStructure(CampStructureKind kind, int3 cell)
        {
            Entity e = _em.CreateEntity(typeof(CampStructure));
            _em.SetComponentData(e, new CampStructure { Kind = kind, Cell = cell, Health = CampRules.StructureHealth });
        }

        int Count(System.Type type)
        {
            using var q = _em.CreateEntityQuery(type);
            return q.CalculateEntityCount();
        }

        void AssaultStep(List<Entity> fed)
        {
            foreach (Entity v in fed) if (_em.Exists(v)) FeedAndRest(v);
            Tick();
            _assaultTravel.Update();
            _assaultRaids.Update();
            _assault.Update();
        }

        Entity Fighter(int3 feet, Profession p = Profession.Guard)
        {
            Entity v = Villager(feet, p);
            FeedAndRest(v);
            return v;
        }

        CampStructure StructureOf(CampStructureKind kind)
        {
            Assert.IsTrue(OrcCamps.Structure(_em, kind, out CampStructure s), kind.ToString());
            return s;
        }

        /// <summary>Acceptance 1: three guards against a camp with two warriors at home free the captive, who walks home with them.</summary>
        [Test]
        public void Assault_ThreeGuards_FreeTheCaptive_WhoWalksHome()
        {
            AssaultWorld(warriors: 2, chief: false);
            Entity captive = Villager(new int3(30, Floor, 30));
            _em.AddComponentData(captive, new Captive { AtCamp = true, KillAt = Now() + 3 * WorldTime.DayLength });
            VillagerBody cb = _em.GetComponentData<VillagerBody>(captive);
            cb.Position = VillagerBody.Centre(CampCage);
            _em.SetComponentData(captive, cb);
            var guards = new List<Entity> { Fighter(new int3(22, Floor, 21)), Fighter(new int3(22, Floor, 23)), Fighter(new int3(23, Floor, 22)) };
            Assert.AreEqual(null, CampAssaults.Blocked(_em));
            Assert.IsTrue(CampAssaults.Send(_em, guards, CampObjective.FreeCaptives, out string why), why);
            Assert.AreEqual("já há um grupo no acampamento", CampAssaults.Blocked(_em));
            Assert.IsTrue(_em.HasComponent<OnJourney>(guards[0]), "they set off together on the road");
            bool fought = false, freed = false;
            var fed = new List<Entity>(guards) { captive };
            for (int i = 0; i < 6000 && CampAssaults.Out(_em); i++)
            {
                AssaultStep(fed);
                if (CampAssaults.Has(_em, out _, out CampAssault a) && a.Phase == AssaultPhase.Fighting) fought = true;
                freed |= _em.Exists(captive) && !_em.HasComponent<Captive>(captive);
            }
            Assert.IsTrue(fought, "they reached the camp");
            Assert.IsTrue(freed, "the captive came out of the cage");
            Assert.IsFalse(CampAssaults.Out(_em), "and the attack is over");
            Assert.IsTrue(_em.Exists(captive) && !_em.HasComponent<Captive>(captive) && !_em.HasComponent<Assaulting>(captive));
            Assert.IsFalse(_em.HasComponent<OnJourney>(captive), "home");
            Assert.Less(math.distance(_em.GetComponentData<VillagerBody>(captive).Position.xz, VillagerBody.Centre(AssaultBanner).xz), 10f, "walked to the village");
            Assert.Less(_em.GetComponentData<OrcCamp>(Colony.Ensure(_em)).Warriors, 2, "the camp lost warriors in the fight");
        }

        /// <summary>Acceptance 2 and 5: no totem down with the chief alive at the camp; with it dead the
        /// camp falls, its structures left as ruins; no band nor patrol for at least 12 days, then a new
        /// camp elsewhere, at least 40 blocks from the old one.</summary>
        [Test]
        public void Assault_TheTotem_WaitsForTheChief_ThenTheCampFallsAndAnotherComes()
        {
            // The banner in the middle of the little world, so a new place 40 blocks away exists.
            AssaultWorld(warriors: 0, chief: false, banner: new int2(32, 32));
            Entity colony = Colony.Ensure(_em);
            OrcCamp camp = _em.GetComponentData<OrcCamp>(colony);
            camp.Location = new int2(53, 32); // where it was put down: on the circle the camps are drawn on
            _em.SetComponentData(colony, camp);
            Entity chief = _assaultRaids.Spawn(new int3(32, Floor, 28), RaiderKind.Chief);
            _em.AddComponentData(chief, new AtCamp { Spot = new int3(32, Floor, 28) });
            Entity guard = Fighter(CampTotem + new int3(1, 0, 0));
            _em.AddComponentData(guard, new Assaulting { LastHealth = 1f });
            _em.AddComponentData(colony, new CampAssault { Objective = CampObjective.Totem, Phase = AssaultPhase.Fighting });
            Assert.AreEqual("totem: o chefe está no acampamento", CampAssaults.TotemBlock(_em));
            for (int i = 0; i < (int)(40f / Dt); i++) _assault.Update();
            Assert.AreEqual(0f, StructureOf(CampStructureKind.Totem).Work, "no work on the totem with the chief there");
            Assert.IsTrue(Defense.CampStands(_em));

            _em.DestroyEntity(chief); // the chief falls
            Assert.IsNull(CampAssaults.TotemBlock(_em));
            double before = Now();
            for (int i = 0; i < (int)(CampRules.TotemSeconds / Dt) + 8 && Defense.CampStands(_em); i++) _assault.Update();
            Assert.IsFalse(Defense.CampStands(_em), "the totem is down: the camp is destroyed");
            Assert.AreEqual(0, Count(typeof(CampStructure)));
            Assert.AreEqual(4, Count(typeof(CampRuin)), "its structures stay as ruins");
            camp = _em.GetComponentData<OrcCamp>(colony);
            Assert.GreaterOrEqual(camp.ReturnAt, before + CampRules.ReturnMinDays * WorldTime.DayLength - 1.0);
            Assert.LessOrEqual(camp.ReturnAt, before + CampRules.ReturnMaxDays * WorldTime.DayLength + 1.0);

            // Twelve days (less a minute) on: no band, no patrol, no camp.
            WorldTime time = _em.GetComponentData<WorldTime>(colony);
            time.Seconds = camp.ReturnAt - 60.0;
            _em.SetComponentData(colony, time);
            for (int i = 0; i < 8; i++) _assaultRaids.Update();
            Assert.IsTrue(_em.GetComponentData<OrcCamp>(colony).Cleared);
            Assert.IsFalse(OrcPatrols.Out(_em));
            Assert.IsFalse(_em.HasComponent<RaidWarning>(colony));
            Assert.AreEqual(0, Count(typeof(AtCamp)));

            time.Seconds = camp.ReturnAt + 1.0;
            _em.SetComponentData(colony, time);
            _assaultRaids.Update();
            OrcCamp fresh = _em.GetComponentData<OrcCamp>(colony);
            Assert.IsFalse(fresh.Cleared, "another band settled");
            Assert.GreaterOrEqual(math.distance((float2)fresh.Location, new float2(53, 32)), CampRules.NewCampFarFromOld);
            Assert.AreEqual(CampRules.NewBandWarriors, fresh.Warriors);
            Assert.AreEqual(CampRules.NewBandSupply, fresh.Supply, 1e-3f);
            Assert.AreEqual(CampRules.NewBandAlert, fresh.Alert, 1e-3f);
            Assert.IsTrue(fresh.ChiefAlive);
        }

        /// <summary>Acceptance 3, the depot burnt: supply 50 down, the loot inside gone.</summary>
        [Test]
        public void Assault_BurningTheDepot_TakesFiftySupplyAndTheLoot()
        {
            AssaultWorld(warriors: 0, chief: false, supply: 80f);
            Entity colony = Colony.Ensure(_em);
            OrcCamps.Keep(_em, Item.Bread, 6);
            Pieces.Add(_em, Pieces.Orcs(_em), Pieces.Made(new Hearth.Village.Villager { Id = 904, Profession = Profession.Cook }, Item.Bread, CraftQuality.Rare));
            Entity guard = Fighter(CampDepot + new int3(-1, 0, 0));
            _em.AddComponentData(guard, new Assaulting { LastHealth = 1f });
            _em.AddComponentData(colony, new CampAssault { Objective = CampObjective.BurnDepot, Phase = AssaultPhase.Fighting });
            for (int i = 0; i < (int)(CampRules.BurnSeconds / Dt) + 8 && !StructureOf(CampStructureKind.Depot).Burnt; i++) _assault.Update();
            Assert.IsTrue(StructureOf(CampStructureKind.Depot).Burnt);
            Assert.AreEqual(30f, _em.GetComponentData<OrcCamp>(colony).Supply, 1e-3f);
            Assert.AreEqual(0, OrcCamps.LootOf(_em, Item.Bread), "what was stolen burnt with it");
            Assert.AreEqual(0, Pieces.Count(_em, Pieces.Orcs(_em), Item.Bread), "e a peça com ele");
            Assert.AreEqual("o depósito já queimou", CampAssaults.Unworkable(_em, CampObjective.BurnDepot));
        }

        /// <summary>Acceptance 3, the loot fetched: ten supply a pile, and the pile reaches the village's stock.</summary>
        [Test]
        public void Assault_FetchingTheLoot_TakesTenAPile_AndThePileReachesTheStock()
        {
            AssaultWorld(warriors: 0, chief: false);
            Entity colony = Colony.Ensure(_em);
            OrcCamps.Keep(_em, Item.Log, 5);
            Pieces.Add(_em, Pieces.Orcs(_em), Pieces.Made(new Hearth.Village.Villager { Id = 904, Profession = Profession.Carpenter }, Item.Log, CraftQuality.Rare));
            int logs = InStock(Item.Log);
            var guards = new List<Entity> { Fighter(new int3(22, Floor, 22)) };
            Assert.IsTrue(CampAssaults.Send(_em, guards, CampObjective.Loot, out string why), why);
            for (int i = 0; i < 6000 && (CampAssaults.Out(_em) || InStock(Item.Log) < logs + 5); i++) AssaultStep(guards);
            Assert.IsFalse(CampAssaults.Out(_em));
            Assert.AreEqual(0, OrcCamps.LootOf(_em, Item.Log), "taken from the depot");
            Assert.AreEqual(50f, _em.GetComponentData<OrcCamp>(colony).Supply, 1e-3f, "ten supply for the pile");
            Assert.AreEqual(logs + 5, InStock(Item.Log), "and into the village's stock");
            Assert.AreEqual(1, Pieces.Count(_em, colony, Item.Log), "a peça voltou com o saque");
            Assert.AreEqual(904, Pieces.Of(_em, colony)[0].MakerId);
        }

        /// <summary>Acceptance 4: half the group down and it falls back on its own; each fighter on
        /// their feet carries one who fell, and who is left lying is in the cage.</summary>
        [Test]
        public void Assault_AWeakGroup_FallsBack_AndWhoIsLeftIsCaged()
        {
            AssaultWorld(warriors: 0, chief: false);
            Entity colony = Colony.Ensure(_em);
            Entity up = Fighter(new int3(36, Floor, 24));
            Entity downA = Fighter(new int3(37, Floor, 23));
            Entity downB = Fighter(new int3(37, Floor, 25));
            foreach (Entity v in new[] { up, downA, downB }) _em.AddComponentData(v, new Assaulting { LastHealth = 1f });
            Defense.KnockDown(_em, downA, Now());
            Defense.KnockDown(_em, downB, Now());
            _em.AddComponentData(colony, new CampAssault { Objective = CampObjective.Totem, Phase = AssaultPhase.Fighting });
            _assault.Update();
            Assert.IsTrue(CampAssaults.Has(_em, out _, out CampAssault a));
            Assert.AreEqual(AssaultPhase.Homeward, a.Phase, "it falls back");
            Assert.IsTrue(a.Retreating);
            Assert.IsTrue(_em.HasComponent<OnJourney>(up));
            bool aCaged = _em.HasComponent<Captive>(downA), bCaged = _em.HasComponent<Captive>(downB);
            Assert.IsTrue(aCaged ^ bCaged, "one carried home, one left in the cage");
            Entity caged = aCaged ? downA : downB, carried = aCaged ? downB : downA;
            Assert.IsTrue(_em.GetComponentData<Captive>(caged).AtCamp);
            Assert.Less(math.distance(_em.GetComponentData<VillagerBody>(caged).Position, VillagerBody.Centre(CampCage)), 1f, "in the cage");
            Assert.IsTrue(_em.HasComponent<OnJourney>(carried), "carried with the group");
            Assert.AreEqual(1, Defense.Captives(_em).Count);
        }

        /// <summary>Acceptance 6: the attack through the save: on the way, at the totem's work, falling
        /// back, and in the days with no camp.</summary>
        [Test]
        public void Assault_GoesThroughTheSave_InEveryState()
        {
            AssaultWorld(warriors: 0, chief: false);
            Entity colony = Colony.Ensure(_em);
            var guards = new List<Entity> { Fighter(new int3(22, Floor, 21)), Fighter(new int3(22, Floor, 23)) };
            Assert.IsTrue(CampAssaults.Send(_em, guards, CampObjective.Totem, out string why), why);
            for (int i = 0; i < 10; i++) AssaultStep(guards);
            AssaultRoundTrip("a caminho");

            // At the totem, its work half done.
            for (int i = 0; i < 4000 && !(CampAssaults.Has(_em, out _, out CampAssault a) && a.Phase == AssaultPhase.Fighting); i++) AssaultStep(guards);
            for (int i = 0; i < 4000 && StructureOf(CampStructureKind.Totem).Work < 10f; i++) AssaultStep(guards);
            Assert.GreaterOrEqual(StructureOf(CampStructureKind.Totem).Work, 10f, "the totem is being worked");
            AssaultRoundTrip("no totem");

            CampAssaults.Retreat(_em);
            AssaultRoundTrip("recuando (ordem dada)");
            AssaultStep(guards);
            AssaultRoundTrip("recuando");

            for (int i = 0; i < 4000 && CampAssaults.Out(_em); i++) AssaultStep(guards);
            CampAssaults.Destroy(_em, Now());
            AssaultRoundTrip("sem acampamento");
        }

        void AssaultRoundTrip(string state)
        {
            Entity colony = Colony.Ensure(_em);
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(_em)));
            bool out_ = CampAssaults.Has(_em, out _, out CampAssault was);
            int workerId = was.Worker != Entity.Null && _em.Exists(was.Worker) ? _em.GetComponentData<Villager>(was.Worker).Id : 0;
            int members = CampAssaults.Members(_em).Count, groups = Count(typeof(TravelGroup)), ruins = Count(typeof(CampRuin));
            var work = new Dictionary<CampStructureKind, float>();
            using (var q = _em.CreateEntityQuery(typeof(CampStructure)))
            using (var all = q.ToComponentDataArray<CampStructure>(Allocator.Temp))
                foreach (CampStructure s in all) work[s.Kind] = s.Work;
            OrcCamp camp = _em.GetComponentData<OrcCamp>(colony);

            using var restored = new TravelWorld("CampAssault.Restored", road: false);
            EntityManager em = restored.Em;
            GameSave.RestoreColony(em, dto);
            Entity home = Colony.Ensure(em);
            Assert.AreEqual(out_, CampAssaults.Has(em, out _, out CampAssault now), state);
            if (out_)
            {
                Assert.AreEqual(was.Phase, now.Phase, state);
                Assert.AreEqual(was.Objective, now.Objective, state);
                Assert.AreEqual(was.RetreatOrdered, now.RetreatOrdered, state);
                Assert.AreEqual(was.Retreating, now.Retreating, state);
                Assert.AreEqual(workerId, now.Worker != Entity.Null ? em.GetComponentData<Villager>(now.Worker).Id : 0, state + ": the worker");
            }
            Assert.AreEqual(members, CampAssaults.Members(em).Count, state + ": the group");
            using (var q = em.CreateEntityQuery(typeof(TravelGroup))) Assert.AreEqual(groups, q.CalculateEntityCount(), state + ": on the road");
            using (var q = em.CreateEntityQuery(typeof(CampRuin))) Assert.AreEqual(ruins, q.CalculateEntityCount(), state + ": the ruins");
            using (var q = em.CreateEntityQuery(typeof(CampStructure)))
            using (var all = q.ToComponentDataArray<CampStructure>(Allocator.Temp))
            {
                Assert.AreEqual(work.Count, all.Length, state + ": the structures");
                foreach (CampStructure s in all) Assert.AreEqual(work[s.Kind], s.Work, 1e-4f, state + ": the work on " + s.Kind);
            }
            OrcCamp after = em.GetComponentData<OrcCamp>(home);
            Assert.AreEqual(camp.Cleared, after.Cleared, state);
            Assert.AreEqual(camp.ReturnAt, after.ReturnAt, 1e-6, state + ": when the next band comes");
        }
    }
}
