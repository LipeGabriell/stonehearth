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
    /// <summary>EXTRA-2 no salão dos testes de aldeão: a volta do ataque pelos mesmos pontos e o miliciano na ronda.</summary>
    public partial class VillagerTests
    {
        /// <summary>EXTRA-2, aceite 7 (regra 12): o grupo que vai atacar por pontos volta do acampamento
        /// pelos mesmos pontos, na ordem inversa.</summary>
        [Test]
        public void Assault_ByPoints_ComesHomeThroughThemReversed()
        {
            AssaultWorld(warriors: 0, chief: false);
            OrcCamps.Keep(_em, Item.Log, 2);
            var guards = new List<Entity> { Fighter(new int3(22, Floor, 22)) };
            int3 p1 = new int3(24, Floor, 29), p2 = new int3(31, Floor, 29);
            string why = null;
            Assert.IsTrue(Routes.With(_em, new List<int3> { p1, p2 }, () => CampAssaults.Send(_em, guards, CampObjective.Loot, out why)), why);
            Entity going = _em.GetComponentData<OnJourney>(guards[0]).Group;
            var there = new List<int3>();
            Routes.Points(_em, going, there);
            CollectionAssert.AreEqual(new List<int3> { p1, p2 }, there, "there by the points");
            var home = new List<int3>();
            List<int3> homeRoute = null;
            for (int i = 0; i < 6000 && CampAssaults.Out(_em); i++)
            {
                AssaultStep(guards);
                if (homeRoute != null || !_em.HasComponent<OnJourney>(guards[0])) continue;
                Entity g = _em.GetComponentData<OnJourney>(guards[0]).Group;
                if (!_em.Exists(g) || _em.GetComponentData<TravelGroup>(g).Errand != TravelErrand.Home || _em.GetComponentData<TravelGroup>(g).State == TravelState.Planning) continue;
                Routes.Points(_em, g, home);
                homeRoute = new List<int3>();
                foreach (TravelStep s in _em.GetBuffer<TravelStep>(g)) homeRoute.Add(s.Cell);
            }
            Assert.IsFalse(CampAssaults.Out(_em), "the attack is over");
            Assert.IsNotNull(homeRoute, "they came home as a group");
            CollectionAssert.AreEqual(new List<int3> { p2, p1 }, home, "home by the same points, the other way round");
            int a = homeRoute.IndexOf(p2), b = homeRoute.IndexOf(p1);
            Assert.IsTrue(a >= 0 && b > a, "the way home passes them in that order");
        }

        /// <summary>EXTRA-2, aceite 15 (regra 17) e a ronda no save (aceite 13): o miliciano convocado,
        /// posto na ronda, anda os pontos no turno; dispensado, sai da ronda.</summary>
        [Test]
        public void Patrols_AMusteredMilitiaman_WalksTheRound_AndLeavesItWhenDismissed()
        {
            Entity colony = Colony.Ensure(_em);
            Entity v = Villager(new int3(27, Floor, 24), Profession.Worker);
            Assert.IsTrue(Militia.Mark(_em, v, true, out string why), why);
            var first = new int3(22, Floor, 25);
            var second = new int3(25, Floor, 20);
            Patrols.Toggle(_em, 1, first);
            Patrols.Toggle(_em, 1, second);
            Patrols.Assign(_em, v, 1, false, always: true);
            Assert.AreEqual(0, _em.GetComponentData<Villager>(v).PatrolGroup, "not mustered: no round");

            // Convocado e armado.
            Militiaman m = _em.GetComponentData<Militiaman>(v);
            m.Weapon = MilitiaWeapon.Spear;
            m.Duty = MilitiaDuty.Ready;
            _em.SetComponentData(v, m);
            _em.AddComponentData(Settlements.Village(_em), new MilitiaCall { Since = Now(), VigilAt = Now() });
            Assert.IsTrue(Patrols.Eligible(_em, v));
            Patrols.Assign(_em, v, 1, false, always: true);
            Assert.AreEqual(1, _em.GetComponentData<Villager>(v).PatrolGroup, "on the round");

            // A ronda com o miliciano vai e volta no save.
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(_em)));
            Assert.AreEqual(1, dto.villagers.Find(x => x.id == _em.GetComponentData<Villager>(v).Id).patrolGroup);

            bool reachedFirst = false, reachedSecond = false;
            for (int i = 0; i < 240; i++)
            {
                FeedAndRest(v);
                Tick();
                int3 feet = _em.GetComponentData<VillagerBody>(v).Feet;
                reachedFirst |= feet.Equals(first);
                reachedSecond |= reachedFirst && feet.Equals(second);
            }
            Assert.IsTrue(reachedSecond, "walks the round's points");

            Assert.IsTrue(Militia.Dismiss(_em, Settlements.Village(_em)));
            Assert.AreEqual(0, _em.GetComponentData<Villager>(v).PatrolGroup, "dismissed: off the round");
            Tick(20);
            Assert.AreNotEqual(TaskKind.Patrol, _em.GetComponentData<VillagerTask>(v).Kind);
        }
    }
}
