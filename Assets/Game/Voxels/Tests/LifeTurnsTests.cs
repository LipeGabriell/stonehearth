using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>A vida em rodízio (VillagerLife.cs): numa vila cheia cada um come, dorme e pensa na sua vez, sem
    /// perder nem ganhar tempo por isso.</summary>
    public partial class VillagerTests
    {
        List<Entity> Crowd(int count)
        {
            var all = new List<Entity>();
            for (int i = 0; i < count; i++) all.Add(Villager(new int3(18 + i % 28, Floor, 18 + i / 28 * 3)));
            foreach (Entity v in all) FeedAndRest(v);
            return all;
        }

        [Test]
        public void Life_ACrowdGetsAsHungryAsAFew()
        {
            List<Entity> all = Crowd(60);
            Tick(40);
            float perTick = Dt / WorldTime.DayLength * _em.GetComponentData<ColonyClock>(Colony.Ensure(_em)).EffectiveCalendarRate * VillagerRules.FoodPerDay;
            var factors = new List<float>();
            foreach (Entity v in all)
            {
                float factor = VillagerTraits.FoodFactor(_em.GetComponentData<Villager>(v)) * (_em.GetComponentData<Villager>(v).Trait == Trait.Hearty ? 0.75f : 1f);
                factors.Add((1f - _em.GetComponentData<VillagerNeeds>(v).Food) / (perTick * factor));
            }
            foreach (float ticks in factors) Assert.That(ticks, Is.InRange(32f, 40.5f), "o tempo inteiro passou para cada um, menos no máximo a vez que falta");
        }

        [Test]
        public void Life_InACrowd_AThoughtComesWithinATurn()
        {
            List<Entity> all = Crowd(60);
            Tick(8);
            foreach (Entity v in all)
            {
                VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
                n.Energy = 0.2f;
                _em.SetComponentData(v, n);
            }
            Tick(4); // 60 aldeões: quatro vezes
            foreach (Entity v in all) Assert.IsTrue(Thinks(v, ThoughtKind.Tired), "cansado, e já sabe disso");
        }

        /// <summary>O olhar guardado da obra (ConstructionSystem.Look.cs) diz o mesmo que uma conta feita do zero, com a
        /// casa subindo, o andaime indo e vindo, e alguém arrancando um bloco já posto.</summary>
        [Test]
        public void SiteLook_AnswersAsIfLookedAtAnew()
        {
            Stock(Item.Log, 200);
            Stock(Item.Stone, 100);
            var spec = new RoomSpec
            {
                Corner = new int3(26, Floor, 20), Size = new int2(6, 5), WallHeight = 4, Floor = BlockIds.StoneBrick,
                Wall = BlockIds.Planks, Roof = BlockIds.RoofTiles, Foundation = BlockIds.StoneBrick, RoofStyle = RoofStyle.Gable,
            };
            Assert.IsTrue(ConstructionApi.SubmitRoom(_em, spec, out Entity site, builders: 0).Ok);
            var team = new[] { Villager(new int3(20, Floor, 24)), Villager(new int3(21, Floor, 24)), Villager(new int3(22, Floor, 24)) };
            var kept = new List<(int Index, List<int3> Spots)>();
            var anew = new List<(int Index, List<int3> Spots)>();
            bool tore = false;
            int compared = 0;
            for (int tick = 0; tick < 1500; tick++)
            {
                foreach (Entity v in team) FeedAndRest(v);
                Tick();
                ConstructionSite s = _em.GetComponentData<ConstructionSite>(site);
                if (s.Status == SiteStatus.Complete) break;
                _construction.BeginWork();
                int page = 0;
                _construction.Candidates(site, (_, _) => false, kept, 8, ref page);
                bool down = _construction.FindTakeDown(site, out ConstructionSystem.SiteWork tower);
                _construction.ForgetLooks();
                page = 0;
                _construction.Candidates(site, (_, _) => false, anew, 8, ref page);
                Assert.AreEqual(down, _construction.FindTakeDown(site, out ConstructionSystem.SiteWork towerAnew));
                Assert.AreEqual(towerAnew.TowerBase, tower.TowerBase);
                Assert.AreEqual(anew.Count, kept.Count, $"no passo {tick}");
                for (int i = 0; i < anew.Count; i++)
                {
                    Assert.AreEqual(anew[i].Index, kept[i].Index, $"no passo {tick}");
                    CollectionAssert.AreEqual(anew[i].Spots, kept[i].Spots, $"no passo {tick}");
                }
                compared++;
                _construction.Update(); // o resumo é feito antes de os aldeões trabalharem
                int left = 0;
                int3 laid = default;
                DynamicBuffer<BuildTask> tasks = _em.GetBuffer<BuildTask>(site);
                for (int i = 0; i < tasks.Length; i++)
                    if (!tasks[i].Done) left++;
                    else if (tasks[i].Block == BlockIds.Planks) laid = tasks[i].Voxel;
                Assert.AreEqual(left, _em.GetComponentData<ConstructionSite>(site).Remaining, "o resumo da obra é o do plano");
                if (tore || laid.Equals(default)) continue;
                tore = true;
                VoxelWorldBootstrap.RequestEdit(_em, laid, BlockIds.Air);
                Tick(2);
                foreach (BuildTask t in _em.GetBuffer<BuildTask>(site)) if (t.Voxel.Equals(laid)) Assert.IsFalse(t.Done, "o que sumiu volta a faltar");
            }
            Assert.IsTrue(tore);
            Assert.Greater(compared, 100);
        }
    }
}
