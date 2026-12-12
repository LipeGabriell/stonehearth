using Hearth.Village;
using NUnit.Framework;
using Unity.Entities;

namespace Hearth.Voxels.Tests
{
    /// <summary>Mood from readable thoughts: the sum, its limits, renewal and expiry.</summary>
    public class MoodTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        Entity _v;

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("MoodTests");
            _em = _world.EntityManager;
            _v = _em.CreateEntity(typeof(Thought));
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        DynamicBuffer<Thought> Mind => _em.GetBuffer<Thought>(_v);

        [Test]
        public void Mood_IsHalfPlusTheThoughts()
        {
            Assert.AreEqual(0.5f, Thoughts.Mood(Mind), 1e-5f, "no thoughts, an even mood");
            Thoughts.Add(Mind, ThoughtKind.SleptInBed, 0);
            Thoughts.Add(Mind, ThoughtKind.AteAtTable, 0);
            float expected = 0.5f + (Thoughts.Value(ThoughtKind.SleptInBed) + Thoughts.Value(ThoughtKind.AteAtTable)) / 100f;
            Assert.AreEqual(expected, Thoughts.Mood(Mind), 1e-5f);
        }

        [Test]
        public void TheSameThought_IsRenewed_NotDoubled()
        {
            Thoughts.Add(Mind, ThoughtKind.AteAtTable, 0);
            Thoughts.Add(Mind, ThoughtKind.AteAtTable, 100);
            Assert.AreEqual(1, Mind.Length);
            Assert.AreEqual(100 + 0.5 * WorldTime.DayLength, Mind[0].Until, 1e-6, "the later meal sets how long it lasts");
        }

        [Test]
        public void Memories_FadeAfterTheirTime_StatesStayWhileTheyHold()
        {
            Thoughts.Add(Mind, ThoughtKind.AteAtTable, 0);
            Thoughts.Set(Mind, ThoughtKind.Rested, true);
            Thoughts.Expire(Mind, 0.5 * WorldTime.DayLength - 1);
            Assert.IsTrue(Thoughts.Has(Mind, ThoughtKind.AteAtTable), "still remembered half a day later, almost");
            Thoughts.Expire(Mind, 0.5 * WorldTime.DayLength + 1);
            Assert.IsFalse(Thoughts.Has(Mind, ThoughtKind.AteAtTable), "gone after its time");
            Assert.IsTrue(Thoughts.Has(Mind, ThoughtKind.Rested), "a state does not expire");
            Thoughts.Set(Mind, ThoughtKind.Rested, false);
            Assert.IsFalse(Thoughts.Has(Mind, ThoughtKind.Rested), "it goes when its condition does");
        }

        [Test]
        public void Mood_StaysBetweenTheFloorAndOne()
        {
            foreach (ThoughtKind bad in new[] { ThoughtKind.Starving, ThoughtKind.Exhausted, ThoughtKind.Weak, ThoughtKind.Hungry, ThoughtKind.Tired })
                Thoughts.Set(Mind, bad, true);
            Assert.AreEqual(Thoughts.Floor, Thoughts.Mood(Mind), 1e-5f, "no thought takes mood below the floor");
            Mind.Clear();
            foreach (ThoughtKind good in new[] { ThoughtKind.WellFed, ThoughtKind.Rested, ThoughtKind.HasATrade, ThoughtKind.GoodAtTheirTrade, ThoughtKind.Cheerful })
                Thoughts.Set(Mind, good, true);
            Thoughts.Add(Mind, ThoughtKind.SleptInBed, 0);
            Thoughts.Add(Mind, ThoughtKind.AteAtTable, 0);
            Assert.AreEqual(1f, Thoughts.Mood(Mind), 1e-5f, "and none takes it above 1");
        }

        [Test]
        public void EveryThought_HasAName()
        {
            foreach (ThoughtKind kind in System.Enum.GetValues(typeof(ThoughtKind)))
                if (kind != ThoughtKind.None) Assert.IsNotEmpty(Thoughts.Name(kind), kind.ToString());
        }

        [Test]
        public void MoodLevels_HaveFiveSteps_AndTheArrowFollowsTheHours()
        {
            Assert.AreEqual(MoodLevel.Content, MoodLevels.Of(Thoughts.Base), "no thoughts: content");
            Assert.AreEqual(MoodLevel.Sad, MoodLevels.Of(Thoughts.Floor));
            Assert.AreEqual(MoodLevel.Radiant, MoodLevels.Of(1f));
            var seen = new System.Collections.Generic.HashSet<MoodLevel>();
            MoodLevel last = MoodLevel.Sad;
            for (int i = 20; i <= 100; i++)
            {
                MoodLevel level = MoodLevels.Of(i / 100f);
                Assert.GreaterOrEqual((int)level, (int)last, "a better mood is never a lower level");
                last = level;
                seen.Add(level);
            }
            Assert.AreEqual(MoodLevels.Count, seen.Count, "every level can be reached");
            for (int l = 0; l < MoodLevels.Count; l++) Assert.IsNotEmpty(MoodLevels.Name((MoodLevel)l));

            var history = new MoodHistory();
            history.Sample(0.5f, 10.0);
            Assert.AreEqual(0, MoodLevels.Trend(history.HourAgo, 0.5f), "steady at first");
            history.Sample(0.7f, 10.0 + MoodHistory.Every / 2);
            Assert.AreEqual(0.5f, history.LastSample, "within the hour: no new sample");
            history.Sample(0.7f, 10.0 + MoodHistory.Every);
            Assert.AreEqual(1, MoodLevels.Trend(history.HourAgo, 0.7f), "better than an hour ago: up");
            history.Sample(0.4f, 10.0 + 2 * MoodHistory.Every);
            Assert.AreEqual(-1, MoodLevels.Trend(history.HourAgo, 0.4f), "worse: down");
        }
    }
}
