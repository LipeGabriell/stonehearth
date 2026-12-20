using System.Collections.Generic;
using System.IO;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>H3-4: titles that count, marks, friendship and family (the spec's acceptance, 1 to 13).</summary>
    public class LivesTests
    {
        static Entity Spawn(EntityManager em, string name, uint look, float3 at = default, Profession p = Profession.Worker)
        {
            Entity v = ColonySetup.SpawnVillager(em, name, (int3)math.floor(at), p, look);
            return v;
        }

        static void Mood(EntityManager em, Entity v, float mood)
        {
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Mood = mood;
            n.Health = 1f;
            em.SetComponentData(v, n);
        }

        static bool HasThought(EntityManager em, Entity v, ThoughtKind kind) => Thoughts.Has(em.GetBuffer<Thought>(v), kind);

        static int Id(EntityManager em, Entity v) => em.GetComponentData<Villager>(v).Id;

        static Villager Of(EntityManager em, Entity v) => em.GetComponentData<Villager>(v);

        static void SetDay(EntityManager em, int day) =>
            em.SetComponentData(Colony.Ensure(em), new WorldTime { Seconds = (day - 1) * (double)WorldTime.DayLength + 600 });

        // ------------------------------------------------------------------ 1. titles

        [Test]
        public void ATitle_GivesItsBonus_FromTheDeedThatEarnsIt()
        {
            using var world = new World("Titles");
            EntityManager em = world.EntityManager;
            var speed = new (DeedKind kind, TaskKind task, float factor)[]
            {
                (DeedKind.Felled, TaskKind.Chop, TitleRules.ChopFactor),
                (DeedKind.Mined, TaskKind.Mine, TitleRules.MineFactor),
                (DeedKind.Built, TaskKind.Build, TitleRules.BuildFactor),
                (DeedKind.Foraged, TaskKind.Forage, TitleRules.ForageFactor),
                (DeedKind.Fished, TaskKind.Fish, TitleRules.FishFactor),
                (DeedKind.Treated, TaskKind.TreatPatient, TitleRules.TreatFactor),
                (DeedKind.Treated, TaskKind.HelpUp, TitleRules.TreatFactor),
            };
            uint look = 10;
            foreach (var (kind, task, factor) in speed)
            {
                Entity v = Spawn(em, "Tito", look++);
                int needed = Deeds.Titles[Deeds.TitleIndex(kind)].Count;
                Deeds.Add(em, v, kind, needed - 1);
                float before = VillagerTraits.WorkFactor(Of(em, v), task);
                Assert.IsFalse(VillagerTraits.HasTitle(Of(em, v), kind), $"{kind}: one short");
                Deeds.Add(em, v, kind);
                Assert.IsTrue(VillagerTraits.HasTitle(Of(em, v), kind), $"{kind}: the title at {needed}");
                Assert.AreEqual(before * factor, VillagerTraits.WorkFactor(Of(em, v), task), 1e-5f, $"{kind} at {task}");
            }
            // The builder's title on top of the builder's merit: both multiply.
            Entity builder = Spawn(em, "Obra", look++);
            Deeds.Add(em, builder, DeedKind.Built, Deeds.Titles[Deeds.TitleIndex(DeedKind.Built)].Count);
            Assert.AreEqual(1.12f * TitleRules.BuildFactor, VillagerTraits.WorkFactor(Of(em, builder), TaskKind.Build), 1e-5f);

            Entity artisan = Spawn(em, "Arte", look++), grower = Spawn(em, "Horta", look++), terror = Spawn(em, "Terror", look++);
            Deeds.Add(em, artisan, DeedKind.Crafted, 60);
            Deeds.Add(em, grower, DeedKind.Harvested, 60);
            Deeds.Add(em, terror, DeedKind.Beaten, 5);
            Assert.AreEqual(TitleRules.CraftQualityBands, VillagerTraits.QualityBands(Of(em, artisan)));
            Assert.AreEqual(1, VillagerTraits.ExtraCrop(Of(em, grower), 0.05f));
            Assert.AreEqual(0, VillagerTraits.ExtraCrop(Of(em, grower), 0.5f));
            Assert.AreEqual(TitleRules.OrcAttack, VillagerTraits.OrcAttack(Of(em, terror)), 1e-5f);
            Assert.AreEqual(0f, VillagerTraits.OrcAttack(Of(em, grower)), 1e-5f);
        }

        // ------------------------------------------------------------------ 2. veteran

        [Test]
        public void ThreeRaidsWon_MakeAVeteran_AndAFighterNearHimFallsBackLater()
        {
            using var world = new World("Veteran");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity vet = Spawn(em, "Velho", 31, new float3(10, 0, 10), Profession.Guard);
            Entity near = Spawn(em, "Perto", 32, new float3(15, 0, 10), Profession.Guard);
            Entity far = Spawn(em, "Longe", 33, new float3(40, 0, 10), Profession.Guard);
            int nearAlone = Lives.FightCourage(em, near, Of(em, near));
            for (int raid = 1; raid <= MarkRules.VeteranRaids; raid++)
            {
                Assert.IsFalse(Marks.Has(Of(em, vet), VillagerMark.Veteran), $"not yet after {raid - 1}");
                Lives.SetFlag(em, vet, LifeFlags.FoughtThisRaid, true);
                LivesSystem.EndRaid(em, true);
            }
            Assert.IsTrue(Marks.Has(Of(em, vet), VillagerMark.Veteran));
            Assert.AreEqual(Of(em, vet).Stats.Courage + MarkRules.VeteranCourage, Lives.FightCourage(em, vet, Of(em, vet)));
            Assert.AreEqual(nearAlone + MarkRules.NearVeteranCourage, Lives.FightCourage(em, near, Of(em, near)), "five blocks from the veteran");
            Assert.AreEqual(Of(em, far).Stats.Courage, Lives.FightCourage(em, far, Of(em, far)), "thirty blocks away: nothing");
            // A lost raid counts for nothing.
            Entity other = Spawn(em, "Outro", 34, new float3(60, 0, 10), Profession.Guard);
            for (int raid = 0; raid < 3; raid++) { Lives.SetFlag(em, other, LifeFlags.FoughtThisRaid, true); LivesSystem.EndRaid(em, false); }
            Assert.IsFalse(Marks.Has(Of(em, other), VillagerMark.Veteran));
        }

        // ------------------------------------------------------------------ 3. scar

        [Test]
        public void FallingAndBeingHelpedUp_LeavesAScar_ScaredOnlyInTheNextFight()
        {
            using var world = new World("Scar");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            LivesSystem lives = world.CreateSystemManaged<LivesSystem>();
            Entity guard = Spawn(em, "Guarda", 41, new float3(10, 0, 10), Profession.Guard);
            Entity healer = Spawn(em, "Cura", 42, new float3(30, 0, 30), Profession.Healer);
            int courage = Of(em, guard).Stats.Courage;
            em.AddComponentData(guard, new KnockedOut { DiesAt = 1e9 });
            Assert.IsTrue(Defense.Treat(em, guard, healer));
            Assert.IsTrue(Marks.Has(Of(em, guard), VillagerMark.Scar));
            Assert.AreEqual(MarkRules.ScarDefense, VillagerTraits.DefenseBonus(Of(em, guard)), 1e-5f);
            Assert.AreEqual(BondRules.CaredFor, Bonds.Of(em, guard, Id(em, healer)), "a tie with who got them up");
            Assert.AreEqual(courage + MarkRules.FreshScarCourage, Lives.FightCourage(em, guard, Of(em, guard)), "scared before the next fight");

            lives.Update();
            Entity orc = em.CreateEntity(typeof(Raider));
            em.SetComponentData(orc, new Raider { Health = 10f, MaxHealth = 10f, Position = new float3(11, 0, 10) });
            em.SetComponentData(guard, new VillagerTask { Kind = TaskKind.Defend, Entity = orc });
            lives.Update();
            Assert.IsTrue(Lives.HasFlag(em, guard, LifeFlags.FoughtThisRaid));
            Assert.AreEqual(courage + MarkRules.FreshScarCourage, Lives.FightCourage(em, guard, Of(em, guard)), "in that fight, still scared");
            em.DestroyEntity(orc);
            lives.Update();
            Assert.AreEqual(courage, Lives.FightCourage(em, guard, Of(em, guard)), "after it, once only");
            Assert.AreEqual(MarkRules.ScarDefense, VillagerTraits.DefenseBonus(Of(em, guard)), 1e-5f, "the defence stays");
            Assert.AreEqual(1, Lives.Life(em, guard).RaidsWon);
        }

        // ------------------------------------------------------------------ 4. the fourth mark

        [Test]
        public void TheFourthMark_DoesNotGoIn_UntilOneIsChosenToLeave()
        {
            using var world = new World("Four marks");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity v = Spawn(em, "Marta", 51);
            Assert.IsTrue(Marks.Give(em, v, VillagerMark.Veteran));
            Assert.IsTrue(Marks.Give(em, v, VillagerMark.Cured));
            Assert.IsTrue(Marks.Give(em, v, VillagerMark.Travelled));
            Assert.IsFalse(Marks.Give(em, v, VillagerMark.Veteran), "each mark once");
            VillagerMark three = Of(em, v).Marks;
            Assert.IsFalse(Marks.Give(em, v, VillagerMark.Freed));
            Assert.AreEqual(three, Of(em, v).Marks, "without a choice, nothing changes");
            Assert.AreEqual(VillagerMark.Freed, Marks.Pending(em, v), "the fourth waits for the choice");
            Assert.IsFalse(Marks.Give(em, v, VillagerMark.Scar), "one choice at a time");
            Assert.AreEqual(VillagerMark.Freed, Marks.Pending(em, v));
            Assert.IsTrue(Marks.Resolve(em, v, VillagerMark.Cured), "Cured leaves, Freed goes in");
            Assert.AreEqual(VillagerMark.None, Marks.Pending(em, v));
            Assert.IsTrue(Marks.Has(Of(em, v), VillagerMark.Freed));
            Assert.IsFalse(Marks.Has(Of(em, v), VillagerMark.Cured));
            Assert.AreEqual(MarkRules.Most, Marks.Count(Of(em, v).Marks));
            Assert.IsFalse(Marks.Replace(em, v, VillagerMark.Cured, VillagerMark.Scar), "only a mark they have can leave");
        }

        [Test]
        public void TheFourthMark_KeepingTheThree_DropsTheNewOne()
        {
            using var world = new World("Keep three");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity v = Spawn(em, "Rui", 52);
            Marks.Give(em, v, VillagerMark.Veteran);
            Marks.Give(em, v, VillagerMark.Cured);
            Marks.Give(em, v, VillagerMark.Travelled);
            VillagerMark three = Of(em, v).Marks;
            Marks.Give(em, v, VillagerMark.Parent);
            Assert.IsTrue(Marks.Resolve(em, v, VillagerMark.None));
            Assert.AreEqual(three, Of(em, v).Marks);
            Assert.AreEqual(VillagerMark.None, Marks.Pending(em, v));
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(Colony.Ensure(em));
            StringAssert.Contains("não entrou", log[log.Length - 1].Text.ToString());
            Assert.IsFalse(Marks.Give(em, v, VillagerMark.Parent), "each mark once");
            Assert.IsFalse(Marks.Resolve(em, v, VillagerMark.None), "nothing waits");
        }

        // ------------------------------------------------------------------ 5, 6. surname and strong tradition

        static (Entity a, Entity b) Couple(EntityManager em, uint look, FamilyTrait la, FamilyTrait lb)
        {
            Entity a = Spawn(em, "Ana", look), b = Spawn(em, "Beto", look + 1);
            Lives.GiveSurname(em, a);
            Lives.GiveSurname(em, b);
            Villager va = Of(em, a), vb = Of(em, b);
            va.Lineage = la; vb.Lineage = lb;
            em.SetComponentData(a, va);
            em.SetComponentData(b, vb);
            return (a, b);
        }

        static Entity BirthOf(EntityManager em, Entity a, Entity b)
        {
            Mood(em, a, 0.9f); Mood(em, b, 0.9f);
            Bonds.Add(em, a, b, FamilyRules.PairBondAt, 0.0);
            Entity child = Entity.Null;
            for (uint day = 1; day <= Families.HappyDaysForAChild + 1 && child == Entity.Null; day++)
            {
                Mood(em, a, 0.9f); Mood(em, b, 0.9f);
                child = Families.Day(em, day);
            }
            return child;
        }

        [Test]
        public void EveryNewAdult_HasASurname_AndAChildTakesTheOneOfTheTradition()
        {
            using var world = new World("Surnames");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            var seen = new HashSet<ushort>();
            for (uint i = 0; i < 12; i++)
            {
                Entity v = Spawn(em, "Gente", 100 + i);
                Lives.GiveSurname(em, v);
                ushort s = Lives.Life(em, v).Surname;
                Assert.AreNotEqual(0, s, "everyone arriving has one");
                Assert.IsTrue(seen.Add(s), "no repeat while there are free ones");
            }
            var (a, b) = Couple(em, 200, FamilyTrait.Garden, FamilyTrait.None);
            Entity child = BirthOf(em, a, b);
            Assert.AreNotEqual(Entity.Null, child);
            Assert.AreEqual(FamilyTrait.Garden, Of(em, child).Lineage);
            Assert.AreEqual(Lives.Life(em, a).Surname, Lives.Life(em, child).Surname, "the surname of the parent the tradition came from");
            Assert.AreEqual(Id(em, a), Lives.Life(em, child).ParentA);
            Assert.AreEqual(Id(em, b), Lives.Life(em, child).ParentB);
            Assert.AreEqual(VillagerMark.None, Of(em, child).Marks);
            Assert.AreEqual(0, Of(em, child).Titles);

            Mood(em, a, 0.4f); Mood(em, b, 0.4f); // the first couple rests: the next child is the second couple's
            var (c, d) = Couple(em, 300, FamilyTrait.Trail, FamilyTrait.Hearth);
            Entity other = BirthOf(em, c, d);
            Villager o = Of(em, other);
            ushort expected = o.Lineage == FamilyTrait.Trail ? Lives.Life(em, c).Surname : Lives.Life(em, d).Surname;
            Assert.AreEqual(expected, Lives.Life(em, other).Surname);
        }

        [Test]
        public void TwoParentsOfTheWorkshop_GiveAChildTheStrongTradition()
        {
            using var world = new World("Strong");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            var (a, b) = Couple(em, 400, FamilyTrait.Workshop, FamilyTrait.Workshop);
            Entity child = BirthOf(em, a, b);
            Villager c = Of(em, child);
            Assert.AreEqual(FamilyTrait.Workshop, c.Lineage);
            Assert.IsTrue(c.StrongLineage);
            Assert.AreEqual(FamilyRules.StrongLineageBonus, VillagerTraits.WorkFactor(c, TaskKind.Craft), 1e-5f);
            Assert.AreEqual(FamilyRules.LineageBonus, VillagerTraits.WorkFactor(Of(em, a), TaskKind.Craft), 1e-5f, "the parents keep 8%");
        }

        // ------------------------------------------------------------------ 7. what a child takes

        [Test]
        public void FourHundredBirths_PersonalityFromAParentAboutHalf_StatsWithinOneOfTheAverage()
        {
            var pa = new Villager { Trait = Trait.Diligent, Stats = new VillagerStats { Mind = 6, Body = 1, Spirit = 3 } };
            var pb = new Villager { Trait = Trait.Loner, Stats = new VillagerStats { Mind = 1, Body = 6, Spirit = 4 } };
            int fromParent = 0;
            for (uint seed = 1; seed <= 400; seed++)
            {
                var random = Random.CreateFromIndex(seed);
                var child = new Villager { Stats = VillagerStats.FromLook(seed) };
                Families.Inherit(ref child, pa, pb, ref random, out _);
                if (child.Trait == pa.Trait || child.Trait == pb.Trait) fromParent++;
                for (int i = 0; i < VillagerStats.Count; i++)
                {
                    float mean = (pa.Stats[i] + pb.Stats[i]) * 0.5f;
                    Assert.LessOrEqual(math.abs(child.Stats[i] - mean), 1f, $"stat {i} of birth {seed}");
                    Assert.That(child.Stats[i], Is.InRange(1, VillagerStats.MaxMain));
                }
            }
            // Half from a parent by inheritance, and a drawn one now and then happens to match a parent's.
            Assert.That(fromParent / 400f, Is.InRange(0.45f, 0.70f), $"{fromParent} of 400");
        }

        // ------------------------------------------------------------------ 8. learned at home

        [Test]
        public void AChildTakingAParentsTrade_StartsWithAQuarterOfTheirExperience()
        {
            using var world = new World("Learned at home");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity parent = Spawn(em, "Mestre", 61, default, Profession.Carpenter);
            Villager p = Of(em, parent);
            p.Experience = 400;
            em.SetComponentData(parent, p);
            Entity child = Spawn(em, "Filho", 62);
            Lives.SetLife(em, child, new VillagerLife { ParentA = p.Id });
            Villager c = Of(em, child);
            c.Profession = Profession.Carpenter;
            em.SetComponentData(child, c);
            Lives.OnTookTrade(em, child);
            Assert.AreEqual(100, Of(em, child).Experience);

            // A parent who died first: what they knew is in the book.
            Entity smith = Spawn(em, "Ferreira", 63, default, Profession.Smith);
            Villager s = Of(em, smith);
            s.Experience = 600;
            em.SetComponentData(smith, s);
            Entity orphan = Spawn(em, "Órfão", 64);
            Lives.SetLife(em, orphan, new VillagerLife { ParentB = s.Id });
            Defense.Die(em, smith, "de febre, sem tratamento");
            Villager o = Of(em, orphan);
            o.Profession = Profession.Smith;
            em.SetComponentData(orphan, o);
            Lives.OnTookTrade(em, orphan);
            Assert.AreEqual(150, Of(em, orphan).Experience);
        }

        // ------------------------------------------------------------------ 9. friends

        static void Task(EntityManager em, Entity v, TaskKind kind, Entity on = default, int index = 0) =>
            em.SetComponentData(v, new VillagerTask { Kind = kind, Entity = on, Index = index });

        [Test]
        public void ThreeDaysAtTheSameWorkshop_MakeFriends_StrangersNot_NeverMoreThanThree()
        {
            using var world = new World("Friends");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity a = Spawn(em, "Ana", 71, new float3(10, 0, 10)), b = Spawn(em, "Bia", 72, new float3(12, 0, 10));
            Entity c = Spawn(em, "Caio", 73, new float3(80, 0, 80)), d = Spawn(em, "Davi", 74, new float3(10, 0, 90));
            Task(em, a, TaskKind.Craft); Task(em, b, TaskKind.Craft);
            for (int day = 0; day < 3; day++)
            {
                for (int hour = 0; hour < 8; hour++) Bonds.Hour(em, day * 1440.0 + hour * 60.0);
                Bonds.Fade(em);
            }
            Assert.GreaterOrEqual(Bonds.Of(em, a, Id(em, b)), BondRules.FriendAt);
            Assert.IsTrue(Bonds.AreFriends(em, a, b) && Bonds.AreFriends(em, b, a));
            Assert.AreEqual(0, Bonds.Of(em, c, Id(em, d)), "never met");
            Assert.IsFalse(Bonds.AreFriends(em, c, d));

            // Seven at the same fire for days: everyone close, nobody with more than three friends.
            var ring = new List<Entity>();
            for (int i = 0; i < 7; i++)
            {
                Entity v = Spawn(em, "Roda", 500u + (uint)i, new float3(200 + i % 3, 0, 200 + i / 3));
                Task(em, v, TaskKind.Leisure, default, Leisure.Campfire);
                ring.Add(v);
            }
            for (int day = 0; day < 5; day++)
            {
                for (int hour = 0; hour < 12; hour++) Bonds.Hour(em, 10000.0 + day * 1440.0 + hour * 60.0);
                Bonds.Fade(em);
            }
            foreach (Entity v in ring)
            {
                Assert.LessOrEqual(em.GetBuffer<Bond>(v).Length, BondRules.MostBonds);
                int friends = Bonds.Friends(em, v).Count;
                Assert.LessOrEqual(friends, BondRules.MostFriends);
            }
            // Ties are the same on both sides.
            foreach (Entity v in ring)
                foreach (Bond bond in em.GetBuffer<Bond>(v))
                    Assert.AreEqual(bond.Value, Bonds.Of(em, ColonyLog.Find(em, bond.Id), Id(em, v)));
            // Children only with children and their parents.
            Entity kid = Spawn(em, "Nina", 81, new float3(201, 0, 201));
            em.AddComponentData(kid, new Child());
            Bonds.Hour(em, 20000.0);
            Assert.AreEqual(0, em.GetBuffer<Bond>(kid).Length);
        }

        [Test]
        public void HappySingles_PairUp_OnlyAsFriendsWithATieOfSixty_AndNeverKin()
        {
            using var world = new World("Pairing");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity a = Spawn(em, "Ana", 91), b = Spawn(em, "Beto", 92), sad = Spawn(em, "Triste", 93);
            Mood(em, a, 0.9f); Mood(em, b, 0.9f); Mood(em, sad, 0.4f);
            Families.Day(em, 1);
            Assert.IsFalse(em.HasComponent<Family>(a), "happy, but strangers: no pair");
            Bonds.Add(em, a, b, FamilyRules.PairBondAt - 1, 0.0);
            Families.Day(em, 2);
            Assert.IsFalse(em.HasComponent<Family>(a), "friends, but under 60");
            Bonds.Add(em, a, b, 1, 0.0);
            Families.Day(em, 3);
            Assert.IsTrue(em.HasComponent<Family>(a) && em.HasComponent<Family>(b));
            Assert.AreEqual(Id(em, b), em.GetComponentData<Family>(a).PartnerId);

            // Cousins, however close, stay friends.
            Entity g = Spawn(em, "Avó", 94), p1 = Spawn(em, "Tio", 95), p2 = Spawn(em, "Mãe", 96);
            Lives.SetLife(em, p1, new VillagerLife { ParentA = Id(em, g) });
            Lives.SetLife(em, p2, new VillagerLife { ParentA = Id(em, g) });
            Entity c1 = Spawn(em, "Primo", 97), c2 = Spawn(em, "Prima", 98);
            Lives.SetLife(em, c1, new VillagerLife { ParentA = Id(em, p1) });
            Lives.SetLife(em, c2, new VillagerLife { ParentB = Id(em, p2) });
            Mood(em, c1, 0.9f); Mood(em, c2, 0.9f);
            Bonds.Add(em, c1, c2, 90, 0.0);
            Families.Day(em, 4);
            Assert.IsFalse(em.HasComponent<Family>(c1), "cousins never pair");
            Assert.IsTrue(Bonds.AreFriends(em, c1, c2), "but are friends");
        }

        [Test]
        public void SendingAFriendAway_MakesBothMissTheOther_AndDeathLosesAFriend()
        {
            using var world = new World("Far from a friend");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity a = Spawn(em, "Ana", 111), b = Spawn(em, "Bia", 112), c = Spawn(em, "Caio", 113);
            Bonds.Add(em, a, b, 50, 0.0);
            Bonds.Add(em, a, c, 50, 0.0);
            Entity outpost = em.CreateEntity(typeof(Settlement), typeof(ColonyStock));
            em.SetComponentData(outpost, new Settlement { Kind = SettlementKind.Outpost, Radius = 1 });
            Lives.MoveByOrder(em, b, outpost);
            Assert.IsTrue(HasThought(em, a, ThoughtKind.FarFromFriend) && HasThought(em, b, ThoughtKind.FarFromFriend));
            Assert.AreEqual(BondRules.FarFromFriend, Thoughts.Value(ThoughtKind.FarFromFriend));
            Lives.HourThoughts(em);
            Assert.AreEqual(BondRules.FriendNearby, ValueOf(em, a, ThoughtKind.FriendNearby), "one friend left near: +3");
            Defense.Die(em, c, "de febre, sem tratamento");
            Assert.IsTrue(HasThought(em, a, ThoughtKind.LostAFriend));
            Assert.IsTrue(HasThought(em, a, ThoughtKind.Mourning), "and the village's mourning too");
        }

        static int ValueOf(EntityManager em, Entity v, ThoughtKind kind)
        {
            foreach (Thought t in em.GetBuffer<Thought>(v)) if (t.Kind == kind) return t.Value;
            return 0;
        }

        [Test]
        public void AFighterNearAFriend_FallsBackLaterThanAlone()
        {
            using var world = new World("Friend in a fight");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity guard = Spawn(em, "Guarda", 121, new float3(10, 0, 10), Profession.Guard);
            Entity friend = Spawn(em, "Amigo", 122, new float3(40, 0, 10));
            Bonds.Add(em, guard, friend, 60, 0.0);
            int alone = Lives.FightCourage(em, guard, Of(em, guard));
            Assert.AreEqual(Of(em, guard).Stats.Courage, alone);
            VillagerBody body = em.GetComponentData<VillagerBody>(friend);
            body.Position = new float3(15.5f, 0, 10.5f);
            em.SetComponentData(friend, body);
            Assert.AreEqual(alone + BondRules.FriendCourage, Lives.FightCourage(em, guard, Of(em, guard)));
        }

        // ------------------------------------------------------------------ 10, 11. family

        [Test]
        public void APartnersDeath_MourningMarkAndTenDaysBeforeANewPair()
        {
            using var world = new World("Widowed");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            SetDay(em, 5);
            Entity a = Spawn(em, "Ana", 131), b = Spawn(em, "Beto", 132), c = Spawn(em, "Caio", 133);
            em.AddComponentData(a, new Family { PartnerId = Id(em, b) });
            em.AddComponentData(b, new Family { PartnerId = Id(em, a) });
            Defense.Die(em, a, "de febre, sem tratamento");
            Assert.IsTrue(HasThought(em, b, ThoughtKind.FamilyMourning));
            Assert.AreEqual(FamilyRules.FamilyMourning, Thoughts.Value(ThoughtKind.FamilyMourning));
            Assert.IsTrue(Marks.Has(Of(em, b), VillagerMark.Mourner));
            Assert.AreEqual(MarkRules.MournerBadWeight, Marks.BadThoughtWeight(Of(em, b)), 1e-5f);
            Assert.IsFalse(em.HasComponent<Family>(b), "widowed");
            Bonds.Add(em, b, c, 80, 0.0);
            for (int day = 6; day < 5 + FamilyRules.WidowedDays; day++)
            {
                SetDay(em, day);
                Mood(em, b, 0.9f); Mood(em, c, 0.9f);
                Families.Day(em, (uint)day);
                Assert.IsFalse(em.HasComponent<Family>(b), $"day {day}: not yet");
            }
            SetDay(em, 5 + FamilyRules.WidowedDays);
            Mood(em, b, 0.9f); Mood(em, c, 0.9f);
            Families.Day(em, 99);
            Assert.IsTrue(em.HasComponent<Family>(b), "ten days on");
        }

        [Test]
        public void AnAdultSentToAPostWithoutTheFamily_IsFarFromIt()
        {
            using var world = new World("Far from family");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity a = Spawn(em, "Ana", 141), b = Spawn(em, "Beto", 142);
            em.AddComponentData(a, new Family { PartnerId = Id(em, b) });
            em.AddComponentData(b, new Family { PartnerId = Id(em, a) });
            Entity kid = Spawn(em, "Nina", 143);
            em.AddComponentData(kid, new Child());
            Lives.SetLife(em, kid, new VillagerLife { ParentA = Id(em, a), ParentB = Id(em, b) });
            Lives.HourThoughts(em);
            Assert.IsTrue(HasThought(em, a, ThoughtKind.FamilyNearby));
            Entity outpost = em.CreateEntity(typeof(Settlement), typeof(ColonyStock));
            em.SetComponentData(outpost, new Settlement { Kind = SettlementKind.Outpost, Radius = 1 });
            Lives.MoveByOrder(em, a, outpost);
            Assert.AreNotEqual(outpost, Lives.HomeEntity(em, kid), "the child stays with whoever stays");
            Lives.HourThoughts(em);
            Assert.IsTrue(HasThought(em, a, ThoughtKind.FarFromFamily));
            Assert.IsFalse(HasThought(em, a, ThoughtKind.FamilyNearby));
            Assert.AreEqual(FamilyRules.FarFromFamily, Thoughts.Value(ThoughtKind.FarFromFamily));
            // The partner goes too: the child goes along, and they are together again.
            Lives.MoveByOrder(em, b, outpost);
            Assert.AreEqual(outpost, Lives.HomeEntity(em, kid));
            Lives.HourThoughts(em);
            Assert.IsFalse(HasThought(em, a, ThoughtKind.FarFromFamily));
            Assert.IsTrue(HasThought(em, a, ThoughtKind.FamilyNearby));
        }

        // ------------------------------------------------------------------ 12. the book

        [Test]
        public void TheBook_KeepsADeadGrandparent_WithFaceAndCause_ForTheTree()
        {
            using var world = new World("Book");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity grand = Spawn(em, "Avô", 151, default, Profession.Farmer);
            Lives.GiveSurname(em, grand);
            Entity parent = Spawn(em, "Pai", 152);
            Lives.SetLife(em, parent, new VillagerLife { ParentA = Id(em, grand), Surname = Lives.Life(em, grand).Surname });
            Entity child = Spawn(em, "Neto", 153);
            Lives.SetLife(em, child, new VillagerLife { ParentA = Id(em, parent) });
            int grandId = Id(em, grand);
            uint face = Of(em, grand).VisualLook;
            ushort surname = Lives.Life(em, grand).Surname;
            Defense.Die(em, grand, "de febre, sem tratamento");

            int up = Lives.Life(em, child).ParentA;
            Assert.AreEqual(Id(em, parent), up);
            int top = Lives.Life(em, ColonyLog.Find(em, up)).ParentA;
            Assert.AreEqual(grandId, top);
            Assert.IsTrue(VillageRecord.TryGet(em, top, out RecordEntry dead));
            Assert.AreEqual("Avô", dead.Name.ToString());
            Assert.AreEqual(surname, dead.Surname);
            Assert.AreEqual(face, dead.Face, "the face to draw");
            Assert.AreEqual("de febre, sem tratamento", dead.Cause.ToString());
            Assert.AreEqual(Profession.Farmer, dead.Profession);
            Assert.IsTrue(Lives.Kin(em, Id(em, child), grandId, Lives.ById(em)), "kin through the book");
        }

        // ------------------------------------------------------------------ 13. save

        /// <summary>As GameSaveTests' game: the world streaming and the systems a save touches.</summary>
        sealed class Game : System.IDisposable
        {
            public readonly World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly SystemBase[] _managed;

            public Game(string name)
            {
                World = new World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                var construction = World.CreateSystemManaged<ConstructionSystem>();
                var stock = World.CreateSystemManaged<StockSystem>();
                var villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                var towns = World.CreateSystemManaged<TownSystem>();
                var mechanics = World.CreateSystemManaged<Hearth.Voxels.Mechanics.MechanicsSystem>();
                _managed = new SystemBase[] { construction, stock, villagers, towns, mechanics };
            }

            public void Tick()
            {
                _streaming.Update(World.Unmanaged);
                _managed[0].Update();
                _managed[1].Update();
                _managed[2].Update();
                _edit.Update(World.Unmanaged);
                _managed[3].Update();
                _managed[4].Update();
            }

            public void Dispose() => World.Dispose();
        }

        [Test]
        public void MarksSurnamesParentsBookAndTies_RoundTrip()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-lives-" + System.Guid.NewGuid().ToString("N"));
            int3 banner;
            int aId, bId, kidId, deadId;
            ushort aSurname;
            try
            {
                using (var game = new Game("Before lives save"))
                {
                    EntityManager em = game.Em;
                    VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                    VoxelWorldBootstrap.CreateWorld(em, config);
                    TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                    banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                    VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
                    game.Tick();
                    Entity colony = Colony.Ensure(em);
                    em.AddComponentData(colony, new ColonyBanner { Cell = banner });

                    Entity dead = Spawn(em, "Avó", 161, banner, Profession.Farmer);
                    Lives.GiveSurname(em, dead);
                    deadId = Id(em, dead);
                    Entity a = Spawn(em, "Ana", 162, banner, Profession.Guard), b = Spawn(em, "Beto", 163, banner);
                    Lives.GiveSurname(em, a);
                    Lives.GiveSurname(em, b);
                    aId = Id(em, a); bId = Id(em, b);
                    VillagerLife la = Lives.Life(em, a);
                    la.ParentA = deadId; la.RaidsWon = 2; la.Flags = LifeFlags.ScarFresh; la.NoPairUntilDay = 7;
                    Lives.SetLife(em, a, la);
                    aSurname = la.Surname;
                    Marks.Give(em, a, VillagerMark.Scar);
                    Marks.Give(em, a, VillagerMark.Cured);
                    Deeds.Add(em, a, DeedKind.Felled, 50);
                    Villager va = Of(em, a);
                    va.Lineage = FamilyTrait.Workshop; va.StrongLineage = true;
                    em.SetComponentData(a, va);
                    em.AddComponentData(a, new Family { PartnerId = bId });
                    em.AddComponentData(b, new Family { PartnerId = aId });
                    Bonds.Add(em, a, b, 72, 123.0);
                    Entity kid = Spawn(em, "Nina", 164, banner);
                    em.AddComponentData(kid, new Child { AgeDays = 3f });
                    Villager vk = Of(em, kid);
                    vk.Stats.SetMain(0, 5); vk.Stats.SetMain(1, 2); vk.Stats.SetMain(2, 4);
                    em.SetComponentData(kid, vk);
                    Lives.SetLife(em, kid, new VillagerLife { ParentA = aId, ParentB = bId, Surname = aSurname });
                    kidId = Id(em, kid);
                    Defense.Die(em, dead, "não resistiu aos ferimentos, sem tratamento");
                    Marks.Give(em, a, VillagerMark.Travelled); // a quarta: espera a escolha
                    GameSave.Save(em, folder);
                }

                using var loaded = new Game("After lives save");
                EntityManager restored = loaded.Em;
                GameSave.ColonyDto dto = GameSave.BeginLoad(restored, folder);
                using (var q = restored.CreateEntityQuery(typeof(VoxelWorldConfig)))
                    VoxelWorldBootstrap.RequestLoadAroundSurface(restored, q.GetSingleton<VoxelWorldConfig>(), banner.xz / 16 - 1, banner.xz / 16 + 1, 1);
                loaded.Tick();
                GameSave.RestoreColony(restored, dto);

                Entity ra = ColonyLog.Find(restored, aId), rb = ColonyLog.Find(restored, bId), rk = ColonyLog.Find(restored, kidId);
                Villager a2 = Of(restored, ra);
                Assert.IsTrue(Marks.Has(a2, VillagerMark.Scar) && Marks.Has(a2, VillagerMark.Cured) && Marks.Has(a2, VillagerMark.Mourner));
                Assert.IsTrue(VillagerTraits.HasTitle(a2, DeedKind.Felled));
                Assert.IsTrue(a2.StrongLineage);
                VillagerLife l2 = Lives.Life(restored, ra);
                Assert.AreEqual(aSurname, l2.Surname);
                Assert.AreEqual(deadId, l2.ParentA);
                Assert.AreEqual(2, l2.RaidsWon);
                Assert.IsTrue((l2.Flags & LifeFlags.ScarFresh) != 0);
                Assert.GreaterOrEqual(l2.NoPairUntilDay, 7);
                Assert.IsTrue((l2.Offered & VillagerMark.Scar) != 0);
                Assert.AreEqual(VillagerMark.Travelled, l2.Pending, "the fourth mark still waits after loading");
                Assert.AreEqual(72, Bonds.Of(restored, ra, bId));
                Assert.AreEqual(72, Bonds.Of(restored, rb, aId));
                Assert.AreEqual(123.0, restored.GetBuffer<Bond>(ra)[0].Since, 1e-9);
                VillagerLife lk = Lives.Life(restored, rk);
                Assert.AreEqual(aId, lk.ParentA);
                Assert.AreEqual(bId, lk.ParentB);
                Villager k2 = Of(restored, rk);
                Assert.AreEqual(5, k2.Stats.Mind);
                Assert.AreEqual(2, k2.Stats.Body);
                Assert.AreEqual(4, k2.Stats.Spirit);
                Assert.IsTrue(VillageRecord.TryGet(restored, deadId, out RecordEntry entry));
                Assert.AreEqual("Avó", entry.Name.ToString());
                Assert.AreEqual("não resistiu aos ferimentos, sem tratamento", entry.Cause.ToString());
                Assert.AreEqual(Profession.Farmer, entry.Profession);
                Assert.AreEqual(Lives.FullName(restored, ra), "Ana " + Lives.SurnameName(aSurname));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }

    /// <summary>H3-4 (9d): the hour of company for sixty villagers stays cheap per frame.</summary>
    public class LivesPerformanceTests
    {
        [Test]
        public void SixtyVillagers_BondsUnderTwoTenthsOfAMillisecondAFrame()
        {
            using var world = new World("Lives performance");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            var random = new Random(77);
            for (int i = 0; i < 60; i++)
            {
                // Bunched up in a small village, as many of them near each other as there can be.
                Entity v = ColonySetup.SpawnVillager(em, "Gente", new int3(random.NextInt(0, 24), 0, random.NextInt(0, 24)), Profession.Worker, 1000u + (uint)i);
                em.SetComponentData(v, new VillagerTask { Kind = i % 3 == 0 ? TaskKind.Craft : i % 3 == 1 ? TaskKind.Leisure : TaskKind.Haul });
            }
            LivesSystem lives = world.CreateSystemManaged<LivesSystem>();
            // A fast game: 6 game seconds a real second at 60 frames, so an hour every 600 frames.
            const double perFrame = 0.1;
            const int frames = 48 * 600;
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            lives.Update();
            double before = lives.TotalMs, worstHour = 0;
            for (int f = 0; f < frames; f++)
            {
                now += perFrame;
                em.SetComponentData(colony, new WorldTime { Seconds = now });
                double hourBefore = lives.LastHourMs;
                lives.Update();
                if (lives.LastHourMs != hourBefore) worstHour = math.max(worstHour, lives.LastHourMs);
            }
            double average = (lives.TotalMs - before) / frames;
            UnityEngine.Debug.Log($"Laços, 60 aldeões: {average:0.0000} ms por quadro em média; a hora mais cara {worstHour:0.00} ms.");
            Assert.Less(average, 0.2, "average per frame");
        }
    }
}
