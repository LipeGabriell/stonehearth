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
    }
}
