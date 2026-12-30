using System.Collections.Generic;
using System.IO;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-1, the herd and the fauna: the spec's acceptance list (but for the ox on the
    /// cart and the goat, which wait for H2-2 and H4-3). Rules first on bare pens; then in a hall
    /// carved in the rock (x 16..47, z 16..31) for the pasture, the plough and the fights.</summary>
    public class HerdTests
    {
        // ------------------------------------------------------------------ bare pens

        static int Young(EntityManager em, Entity pen) => HerdCount.Of(em, pen).Young;

        static int Ground(EntityManager em, Item item)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
            foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
            return n;
        }

        static void Feed(EntityManager em, Entity pen, int grain)
        {
            Pen p = em.GetComponentData<Pen>(pen);
            p.Feed = grain;
            em.SetComponentData(pen, p);
        }

        /// <summary>Aceite 1.</summary>
        [Test]
        public void EwesAlone_HaveNoLambs_AndWithARam_EachFedEweHasOneEverySixDays_UpToTheCap()
        {
            using var world = new World("Couple");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity pen = Pens.Create(em, new int3(0, 5, 0), new int2(16, 16), AnimalKind.Sheep);
            for (uint i = 0; i < 3; i++) Pens.Add(em, pen, AnimalKind.Sheep, i + 1);
            Feed(em, pen, 10000);
            for (int day = 1; day <= 20; day++) Pens.Morning(em, day);
            Assert.AreEqual(0, Young(em, pen), "twenty days without a ram: no lamb");
            Assert.IsFalse(HerdCount.Of(em, pen).Couple, "the sheet says: no couple");

            Pens.Add(em, pen, AnimalKind.Sheep, 9u, female: false);
            for (int day = 21; day <= 25; day++) Pens.Morning(em, day);
            Assert.AreEqual(0, Young(em, pen), "five days with the ram: not yet");
            Pens.Morning(em, 26);
            Assert.AreEqual(3, Young(em, pen), "the sixth: a lamb from each ewe");
            for (int day = 27; day <= 32; day++) Pens.Morning(em, day);
            Assert.AreEqual(4 + 6, Pens.Count(em, pen), "six days on, three more");

            // A pen with no room has none.
            Entity small = Pens.Create(em, new int3(40, 5, 0), new int2(4, 4), AnimalKind.Sheep); // room for two
            Pens.Add(em, small, AnimalKind.Sheep, 1u);
            Pens.Add(em, small, AnimalKind.Sheep, 2u, female: false);
            Feed(em, small, 10000);
            for (int day = 40; day <= 70; day++) Pens.Morning(em, day);
            Assert.AreEqual(2, Pens.Count(em, small), "full: no lamb");
        }

        /// <summary>Aceite 2.</summary>
        [Test]
        public void OneRam_ForSixEwes_GivesAsManyLambsAsTwo()
        {
            using var world = new World("Rams");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity one = Pens.Create(em, new int3(0, 5, 0), new int2(16, 16), AnimalKind.Sheep);
            Entity two = Pens.Create(em, new int3(40, 5, 0), new int2(16, 16), AnimalKind.Sheep);
            foreach (Entity pen in new[] { one, two })
            {
                for (uint i = 0; i < 6; i++) Pens.Add(em, pen, AnimalKind.Sheep, i + 1);
                Pens.Add(em, pen, AnimalKind.Sheep, 50u, female: false);
                Feed(em, pen, 10000);
            }
            Pens.Add(em, two, AnimalKind.Sheep, 51u, female: false);
            for (int day = 1; day <= 10; day++) Pens.Morning(em, day);
            Assert.AreEqual(6, Pens.Count(em, one) - 7, "six lambs");
            Assert.AreEqual(Pens.Count(em, one) - 7, Pens.Count(em, two) - 8, "a second ram makes no difference");

            // A seventh ewe with one ram is not covered.
            Entity seven = Pens.Create(em, new int3(80, 5, 0), new int2(16, 16), AnimalKind.Sheep);
            for (uint i = 0; i < 7; i++) Pens.Add(em, seven, AnimalKind.Sheep, i + 1);
            Pens.Add(em, seven, AnimalKind.Sheep, 60u, female: false);
            Feed(em, seven, 10000);
            for (int day = 1; day <= 6; day++) Pens.Morning(em, day);
            Assert.AreEqual(6, Young(em, seven), "one ram covers six ewes");
        }

        /// <summary>Aceite 3.</summary>
        [Test]
        public void TwoHundredBirths_AreAboutHalfMales()
        {
            using var world = new World("Sexes");
            EntityManager em = world.EntityManager;
            // Cinco cercados (1 000 nascimentos): o sorteio usa o índice da entidade, que muda com o
            // que os outros testes deixaram no processo; com mil a conta não depende disso.
            int females = 0;
            for (int k = 0; k < 5; k++)
            {
                Entity pen = Pens.Create(em, new int3(0, 5, 20 * k), new int2(16, 16), AnimalKind.Hen);
                for (int day = 1; day <= 20; day++)
                for (int birth = 0; birth < 10; birth++)
                    if (Pens.NewbornFemale(day, pen, birth)) females++;
            }
            Assert.That(females, Is.InRange(425, 575), $"{females} females in 1000 births");
        }

        /// <summary>Aceite 4.</summary>
        [Test]
        public void TheCockLaysNoEgg_AndWithTheBroodOn_HalfTheEggsBecomeChicks()
        {
            using var world = new World("Brood");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity coop = Pens.Create(em, new int3(0, 5, 0), new int2(16, 16), AnimalKind.Hen);
            for (uint i = 0; i < 4; i++) Pens.Add(em, coop, AnimalKind.Hen, i + 1);
            Pens.Add(em, coop, AnimalKind.Hen, 9u, female: false);
            Feed(em, coop, 10000);
            Pens.Morning(em, 1);
            Assert.AreEqual(4, Ground(em, Item.Egg), "four hens, four eggs; the cock none");
            for (int day = 2; day <= 8; day++) Pens.Morning(em, day);
            Assert.AreEqual(0, Young(em, coop), "without the brood, no chicks");
            int before = Ground(em, Item.Egg);

            Pen p = em.GetComponentData<Pen>(coop);
            p.Brood = true;
            em.SetComponentData(coop, p);
            for (int day = 9; day <= 12; day++) Pens.Morning(em, day);
            Assert.AreEqual(8, Ground(em, Item.Egg) - before, "half of sixteen eggs to the stock");
            Assert.AreEqual(4, Young(em, coop), "a chick from each hen in four days");

            // With the brood on but no cock, every egg goes to the stock.
            Entity hens = Pens.Create(em, new int3(40, 5, 0), new int2(16, 16), AnimalKind.Hen);
            for (uint i = 0; i < 4; i++) Pens.Add(em, hens, AnimalKind.Hen, i + 21);
            Pen h = em.GetComponentData<Pen>(hens);
            h.Feed = 10000;
            h.Brood = true;
            em.SetComponentData(hens, h);
            using (var q = em.CreateEntityQuery(typeof(Animal)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) if (em.GetComponentData<Animal>(e).Pen == coop) em.DestroyEntity(e);
            before = Ground(em, Item.Egg);
            for (int day = 13; day <= 16; day++) Pens.Morning(em, day);
            Assert.AreEqual(16, Ground(em, Item.Egg) - before, "no cock: all sixteen eggs");
            Assert.AreEqual(0, Young(em, hens));
        }

        /// <summary>Aceite 5.</summary>
        [Test]
        public void AYoungOne_GivesNothing_AndGrowsUpInItsDays()
        {
            using var world = new World("Young");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity pen = Pens.Create(em, new int3(0, 5, 0), new int2(16, 16), AnimalKind.Sheep);
            Entity lamb = Pens.Add(em, pen, AnimalKind.Sheep, 1u, grow: (byte)HerdRules.DaysToGrow(AnimalKind.Sheep));
            Entity cattle = Pens.Create(em, new int3(40, 5, 0), new int2(16, 16), AnimalKind.Cattle);
            Entity calf = Pens.Add(em, cattle, AnimalKind.Cattle, 2u, grow: (byte)HerdRules.DaysToGrow(AnimalKind.Cattle));
            Entity chicks = Pens.Create(em, new int3(80, 5, 0), new int2(8, 8), AnimalKind.Hen);
            Entity chick = Pens.Add(em, chicks, AnimalKind.Hen, 3u, grow: (byte)HerdRules.DaysToGrow(AnimalKind.Hen));
            foreach (Entity p in new[] { pen, cattle, chicks }) Feed(em, p, 10000);
            for (int day = 1; day < HerdRules.DaysToGrow(AnimalKind.Hen); day++) Pens.Morning(em, day);
            Assert.AreEqual(0, Ground(em, Item.Egg), "a chick lays nothing");
            Assert.IsFalse(em.GetComponentData<Animal>(chick).Adult);
            Pens.Morning(em, HerdRules.DaysToGrow(AnimalKind.Hen));
            Assert.IsTrue(em.GetComponentData<Animal>(chick).Adult, "a hen in three days");
            for (int day = HerdRules.DaysToGrow(AnimalKind.Hen) + 1; day < HerdRules.DaysToGrow(AnimalKind.Sheep); day++) Pens.Morning(em, day);
            Assert.AreEqual(0f, em.GetComponentData<Animal>(lamb).Wool, "a lamb grows no wool");
            Pens.Morning(em, HerdRules.DaysToGrow(AnimalKind.Sheep));
            Assert.IsTrue(em.GetComponentData<Animal>(lamb).Adult, "a sheep in five");
            for (int day = HerdRules.DaysToGrow(AnimalKind.Sheep) + 1; day < HerdRules.DaysToGrow(AnimalKind.Cattle); day++)
            {
                Pens.Morning(em, day);
                Assert.IsFalse(em.GetComponentData<Animal>(calf).Milk, "a calf gives no milk");
            }
            Pens.Morning(em, HerdRules.DaysToGrow(AnimalKind.Cattle));
            Assert.IsTrue(em.GetComponentData<Animal>(calf).Adult, "a cow in eight");
            Pens.Morning(em, HerdRules.DaysToGrow(AnimalKind.Cattle) + 1);
            Assert.IsTrue(em.GetComponentData<Animal>(calf).Milk, "and milk from the next morning");
            Assert.AreEqual(1f, HerdCount.Of(em, pen).Load, "grown: a whole animal toward the cap");
        }

        /// <summary>Aceite 6.</summary>
        [Test]
        public void KeepingOneMale_TheSecondGoesBeforeAnyFemale_AndANamedOneNeverGoes()
        {
            using var world = new World("Keep");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity pen = Pens.Create(em, new int3(0, 5, 0), new int2(6, 6), AnimalKind.Sheep); // room for four
            Pen p = em.GetComponentData<Pen>(pen);
            p.Policy = SurplusPolicy.Slaughter;
            p.KeepMales = 1;
            em.SetComponentData(pen, p);
            Entity oldRam = Pens.Add(em, pen, AnimalKind.Sheep, 1u, female: false, born: 1);
            Entity newRam = Pens.Add(em, pen, AnimalKind.Sheep, 2u, female: false, born: 5);
            var ewes = new List<Entity>();
            for (uint i = 0; i < 3; i++) ewes.Add(Pens.Add(em, pen, AnimalKind.Sheep, 10 + i, born: 3));
            Assert.AreEqual(1, Surplus.Settle(em));
            Assert.IsFalse(em.Exists(newRam), "the second ram goes first");
            Assert.IsTrue(em.Exists(oldRam));
            foreach (Entity e in ewes) Assert.IsTrue(em.Exists(e), "no ewe goes");

            // Full again: the newest ewe has a name, so the next newest goes.
            Entity named = Pens.Add(em, pen, AnimalKind.Sheep, 20u, born: 9);
            Animal a = em.GetComponentData<Animal>(named);
            a.Name = 3;
            em.SetComponentData(named, a);
            Entity newest = Pens.Add(em, pen, AnimalKind.Sheep, 21u, born: 8);
            Assert.AreEqual(2, Surplus.Settle(em));
            Assert.IsTrue(em.Exists(named), "a named ewe stays");
            Assert.IsFalse(em.Exists(newest));
            Assert.IsTrue(em.Exists(oldRam), "the one ram kept stays");
        }

        /// <summary>Aceite 9 (the cow and the cheese; the milking walk is in the hall below).</summary>
        [Test]
        public void ACowGivesAMilkADay_MilkGoesOffInTwoDays_AndThreeMakeACheeseThatKeeps()
        {
            using var world = new World("Milk");
            EntityManager em = world.EntityManager;
            Colony.Ensure(em);
            Entity pen = Pens.Create(em, new int3(0, 5, 0), new int2(8, 8), AnimalKind.Cattle);
            Entity cow = Pens.Add(em, pen, AnimalKind.Cattle, 1u);
            Entity ox = Pens.Add(em, pen, AnimalKind.Cattle, 2u, female: false);
            Feed(em, pen, 100);
            Pens.Morning(em, 1);
            Assert.IsTrue(em.GetComponentData<Animal>(cow).Milk, "a milk waiting");
            Assert.IsFalse(em.GetComponentData<Animal>(ox).Milk, "the ox gives none");
            Assert.AreEqual(100 - 2 * HerdRules.GrainPerDay(AnimalKind.Cattle), em.GetComponentData<Pen>(pen).Feed, "two grain a head");

            Entity chest = StockpileOps.Create(em, new int3(20, 5, 0), new int2(1, 1));
            Stockpile sp = em.GetComponentData<Stockpile>(chest);
            sp.Protected = true;
            em.SetComponentData(chest, sp);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(chest), Item.Milk, 3);
            Spoilage.Day(em);
            Assert.AreEqual(3, StockpileOps.Count(em.GetBuffer<StockpileSlot>(chest), Item.Milk), "a day: still good");
            Spoilage.Day(em);
            Assert.AreEqual(0, StockpileOps.Count(em.GetBuffer<StockpileSlot>(chest), Item.Milk), "two days: gone, chest or not");

            bool recipe = false;
            foreach (RecipeDef r in Recipes.All)
                if (r.Out == Item.Cheese) { recipe = r.In1 == Item.Milk && r.N1 == 3 && r.OutCount == 1 && r.Profession == Profession.Cook; }
            Assert.IsTrue(recipe, "the cook: three milk, one cheese");
            Assert.AreEqual(0f, Spoilage.PerDay(Item.Cheese), "cheese keeps");
            Assert.Greater(ItemCatalog.FoodValue(Item.Cheese), 0f);
            Assert.Greater(ItemCatalog.FoodValue(Item.Milk), 0f);
        }

        /// <summary>Aceite 15.</summary>
        [Test]
        public void SparingTheFemales_LeavesMoreGame_UnderTheSameHunting_AndNoFemaleIsATarget()
        {
            // Twenty regions of eight rabbits (room for fifteen), half does (no terrain: the cap is given, the births are Fauna.Breed's).
            int Run(bool spare)
            {
                using var world = new World("Spare");
                EntityManager em = world.EntityManager;
                Entity colony = Colony.Ensure(em);
                const int cap = 15;
                int rabbits = 0;
                for (int i = 0; i < 20; i++)
                {
                    int2 r = new int2(i, 0);
                    Fauna.Set(em, colony, new FaunaPopulation { Region = r, Rabbits = 8, RabbitFemales = 4 }); // a region already hunted down to half
                    for (int day = 1; day <= 20; day++)
                    {
                        // The hunter goes out every day: one rabbit, a buck only when sparing the does.
                        if (spare) Fauna.TakeMale(em, colony, r, deer: false);
                        else Fauna.Take(em, colony, r, deer: false);
                        FaunaPopulation p = Fauna.Get(em, colony, r);
                        Fauna.Breed(ref p, false, cap, day);
                        Fauna.Set(em, colony, p);
                    }
                    rabbits += Fauna.Get(em, colony, r).Rabbits;
                }
                return rabbits;
            }
            int sparing = Run(true), not = Run(false);
            Assert.Greater(sparing, not, $"sparing: {sparing} rabbits; not: {not}");

            var area = new HuntingArea { Min = new int3(0), Max = new int3(10), SpareFemales = true };
            var doe = new WildAnimal { Kind = WildAnimalKind.Deer, Health = 8, Position = new float3(5, 0, 5), Female = true };
            var buck = doe;
            buck.Female = false;
            Assert.IsFalse(Hunting.IsTarget(doe, area), "a doe is never a target");
            Assert.IsTrue(Hunting.IsTarget(buck, area));
            doe.Marked = true;
            Assert.IsFalse(Hunting.IsTarget(doe, area), "not even marked");
            area.SpareFemales = false;
            Assert.IsTrue(Hunting.IsTarget(doe, area), "off: any grown animal");
        }

        /// <summary>Few males, few young: a region with no male has none.</summary>
        [Test]
        public void WildBirths_FollowTheFemales_AndNeedAMaleForEveryEight()
        {
            var p = new FaunaPopulation { Rabbits = 10, RabbitFemales = 10 };
            for (int day = 1; day <= 30; day++) Fauna.Breed(ref p, false, 15, day);
            Assert.AreEqual(10, p.Rabbits, "no buck: no young");
            p = new FaunaPopulation { Rabbits = 9, RabbitFemales = 8 };
            var q = new FaunaPopulation { Rabbits = 6, RabbitFemales = 5 };
            Fauna.Breed(ref p, false, 40, 1);
            Fauna.Breed(ref q, false, 40, 1);
            Assert.Greater(p.RabbitBirths + p.Rabbits, q.RabbitBirths + q.Rabbits, "more does, more young");
            Assert.IsTrue(new FaunaPopulation { Rabbits = 10, RabbitFemales = 9 }.FewMales(false), "one buck for nine does is few");
        }

        // ------------------------------------------------------------------ the hall

        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit;
        ConstructionSystem _construction;
        StockSystem _stockSystem;
        VillagerSystem _villagers;
        MechanicsSystem _mechanics;
        Entity _pile;

        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        const float Dt = 0.25f;

        void Hall()
        {
            Systems();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            Entity colony = Colony.Ensure(_em);
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
            _em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
            _em.SetComponentData(colony, new WorldTime { Seconds = At(1, 10f) });
            for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(_em, new int3(sx, -8, 1));
            Tick();
            for (int x = HallMin.x; x <= HallMax.x; x++)
            for (int y = HallMin.y; y <= HallMax.y; y++)
            for (int z = HallMin.z; z <= HallMax.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
            _pile = StockpileOps.Create(_em, new int3(17, Floor, 17), new int2(6, 4));
            _em.AddComponentData(colony, new ColonyBanner { Cell = new int3(17, Floor, 17) });
        }

        void Systems()
        {
            _world = new Unity.Entities.World("HerdTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _construction = _world.CreateSystemManaged<ConstructionSystem>();
            _stockSystem = _world.CreateSystemManaged<StockSystem>();
            _villagers = _world.CreateSystemManaged<VillagerSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _mechanics = _world.CreateSystemManaged<MechanicsSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_world != null && _world.IsCreated) _world.Dispose();
            _world = null;
        }

        void Tick(int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                _streaming.Update(_world.Unmanaged);
                _construction.Update();
                _stockSystem.Update();
                _villagers.Update();
                _edit.Update(_world.Unmanaged);
                _mechanics.Update();
            }
        }

        static double At(int day, float hour) => (day - 1) * WorldTime.DayLength + hour / 24.0 * WorldTime.DayLength;

        void Stock(Item item, int count) => StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(_pile), item, count);

        Entity Person(int3 feet, Profession profession) => ColonySetup.SpawnVillager(_em, "Teste", feet, profession, 7);

        void FeedAndRest(Entity v)
        {
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
        }

        ushort Block(int3 v)
        {
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(_em, v, out ushort block));
            return block;
        }

        /// <summary>A pen whose ground is grass in <paramref name="grass"/> of its cells (the rest stays rock).</summary>
        Entity GrassPen(int3 min, int2 size, int grass, AnimalKind kind)
        {
            int n = 0;
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
                if (n++ < grass) VoxelWorldBootstrap.RequestEdit(_em, min + new int3(x, -1, z), BlockIds.Grass);
            Tick();
            return Pens.Create(_em, min, size, kind);
        }

        /// <summary>Aceite 7.</summary>
        [Test]
        public void FortyEightCellsOfGrass_KeepEightSheepTenDaysWithoutGrain_AndTwelveNeedIt()
        {
            Hall();
            Entity pen = GrassPen(new int3(30, Floor, 20), new int2(8, 8), 48, AnimalKind.Sheep);
            Assert.AreEqual(8, _em.GetComponentData<Pen>(pen).Cap);
            for (uint i = 0; i < 8; i++) Pens.Add(_em, pen, AnimalKind.Sheep, i + 1);
            Feed(_em, pen, 50);
            for (int day = 1; day <= 10; day++)
            {
                Pens.Morning(_em, day);
                Tick();
                Pen p = _em.GetComponentData<Pen>(pen);
                Assert.AreEqual(0, p.GrainNeed, $"day {day}: all on grass");
                Assert.AreEqual(50, p.Feed, "the trough untouched");
                Assert.Greater(Pasture.DaysLeft(p, 8), 0f, "pasture left");
            }
            using (var q = _em.CreateEntityQuery(typeof(Animal)))
            using (var all = q.ToComponentDataArray<Animal>(Allocator.Temp))
                foreach (Animal a in all) Assert.IsTrue(a.Fed && a.Ate == 1, "grazed and fed");

            Pens.Remove(_em, pen);
            Tick();
            Entity crowded = GrassPen(new int3(30, Floor, 20), new int2(8, 8), 48, AnimalKind.Sheep);
            for (uint i = 0; i < 12; i++) Pens.Add(_em, crowded, AnimalKind.Sheep, i + 1);
            Feed(_em, crowded, 200);
            int grain = 0;
            for (int day = 1; day <= 10; day++)
            {
                Pens.Morning(_em, day);
                Tick();
                grain += _em.GetComponentData<Pen>(crowded).GrainNeed;
            }
            Assert.Greater(grain, 0, "twelve run out of grass and eat grain");
            Assert.Less(_em.GetComponentData<Pen>(crowded).Feed, 200);
        }

        /// <summary>Aceite 8.</summary>
        [Test]
        public void AGrazedCell_IsGrassAgainInFiveDays_WithThePenEmpty()
        {
            Hall();
            Entity pen = GrassPen(new int3(30, Floor, 20), new int2(2, 2), 1, AnimalKind.Sheep);
            Entity sheep = Pens.Add(_em, pen, AnimalKind.Sheep, 1u);
            int3 cell = new int3(30, Floor - 1, 20);
            Pens.Morning(_em, 1);
            Tick();
            Assert.AreEqual(HerdRules.ShornGround, Block(cell), "grazed bare");
            _em.DestroyEntity(sheep);
            for (int day = 2; day <= HerdRules.RegrowDays; day++)
            {
                Pens.Morning(_em, day);
                Tick();
                Assert.AreEqual(HerdRules.ShornGround, Block(cell), $"day {day}: still bare");
            }
            Pens.Morning(_em, 1 + HerdRules.RegrowDays);
            Tick();
            Assert.AreEqual(BlockIds.Grass, Block(cell), "five days on: grass");
        }

        /// <summary>X-003: a aba Travando com a grama comida até o fim diz "Pasto acabou" (não "0,0 dia"),
        /// e uma sobra menor que 0,1 dia, "menos de 0,1 dia".</summary>
        [Test]
        public void ThePastureLine_SaysItIsGone_NotZeroDays()
        {
            Assert.AreEqual("Pasto acabou", Bottlenecks.PastureTitle(0f));
            Assert.AreEqual("Pasto acaba em menos de 0,1 dia", Bottlenecks.PastureTitle(0.01f));
            Assert.AreEqual("Pasto acaba em 0,8 dia", Bottlenecks.PastureTitle(0.8f));
            Assert.AreEqual("Pasto acaba em 2,5 dias", Bottlenecks.PastureTitle(2.5f));

            Hall();
            Entity pen = GrassPen(new int3(30, Floor, 20), new int2(2, 2), 1, AnimalKind.Sheep);
            Pens.Add(_em, pen, AnimalKind.Sheep, 1u);
            Pens.Add(_em, pen, AnimalKind.Sheep, 2u, female: false);
            Pens.Morning(_em, 1);
            Tick();
            Assert.AreEqual(0, _em.GetComponentData<Pen>(pen).Grass, "a grama acabou");
            var stuck = new Bottlenecks();
            stuck.Refresh(_em, force: true);
            Bottleneck line = stuck.Lines.Find(l => l.Kind == BottleneckKind.PastureEnding);
            Assert.AreEqual("Pasto acabou", line.Title);
            foreach (Bottleneck l in stuck.Lines) StringAssert.DoesNotContain("0,0 dia", l.Title + " " + l.Detail);
        }

        /// <summary>Aceite 9, the walk: the shepherd milks the cow beside the pen.</summary>
        [Test]
        public void TheShepherd_MilksTheCow()
        {
            Hall();
            Entity pen = Pens.Create(_em, new int3(32, Floor, 20), new int2(6, 6), AnimalKind.Cattle);
            Entity cow = Pens.Add(_em, pen, AnimalKind.Cattle, 1u);
            Feed(_em, pen, 20);
            Pens.Morning(_em, 1);
            Assert.IsTrue(_em.GetComponentData<Animal>(cow).Milk);
            Entity shepherd = Person(new int3(26, Floor, 24), Profession.Shepherd);
            bool milked = false;
            for (int i = 0; i < 600 && !milked; i++)
            {
                FeedAndRest(shepherd);
                Tick();
                milked = !_em.GetComponentData<Animal>(cow).Milk;
            }
            Assert.IsTrue(milked, "milked");
            int milk = StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), Item.Milk) + Ground(_em, Item.Milk);
            Assert.AreEqual(1, milk, "one milk");
        }

        /// <summary>Till the field; the work a cell takes (the longest work timer seen on a tilling).</summary>
        float TillSeconds(Entity v, Entity field)
        {
            float most = 0f;
            for (int i = 0; i < 2000; i++)
            {
                FeedAndRest(v);
                Tick();
                VillagerTask t = _em.GetComponentData<VillagerTask>(v);
                if (t.Kind == TaskKind.Till && t.Step == 1) most = math.max(most, t.Timer);
                DynamicBuffer<FieldCell> cells = _em.GetBuffer<FieldCell>(field);
                bool done = true;
                for (int c = 0; c < cells.Length; c++) done &= cells[c].Stage != CropStage.Untilled;
                if (done) return most;
            }
            Assert.Fail("never tilled");
            return most;
        }

        Entity MakeField(int3 min)
        {
            for (int x = 0; x < 3; x++)
            for (int z = 0; z < 2; z++)
                VoxelWorldBootstrap.RequestEdit(_em, min + new int3(x, 0, z), BlockIds.Dirt);
            Tick();
            Entity field = _em.CreateEntity(typeof(Field), typeof(FieldCell));
            _em.SetComponentData(field, new Field { Min = min, Size = new int2(3, 2) });
            DynamicBuffer<FieldCell> cells = _em.GetBuffer<FieldCell>(field);
            cells.ResizeUninitialized(6);
            for (int i = 0; i < 6; i++) cells[i] = default;
            return field;
        }

        /// <summary>Aceite 11.</summary>
        [Test]
        public void AFarmerWithAnOxAndAPlough_TillsInAThirdOfTheTime()
        {
            Hall();
            Entity farmer = Person(new int3(30, Floor, 24), Profession.Farmer);
            float alone = TillSeconds(farmer, MakeField(new int3(36, Floor - 1, 22)));
            _em.DestroyEntity(farmer);

            Entity pen = Pens.Create(_em, new int3(26, Floor, 26), new int2(5, 5), AnimalKind.Cattle);
            Entity ox = Pens.Add(_em, pen, AnimalKind.Cattle, 1u, female: false);
            Assert.IsTrue(Ploughing.SetUse(_em, ox, OxUse.Plough));
            Assert.IsTrue(Ploughing.SetUse(_em, ox, OxUse.Cart), "the cart is on (H2-2)");
            Assert.IsTrue(Ploughing.SetUse(_em, ox, OxUse.Plough), "and back to the plough");
            Stock(Item.Plough, 1);
            Entity second = Person(new int3(30, Floor, 24), Profession.Farmer);
            Entity field = MakeField(new int3(36, Floor - 1, 18));
            for (int i = 0; i < 600 && Ploughing.OxOf(_em, second) == Entity.Null; i++) { FeedAndRest(second); Tick(); }
            Assert.AreEqual(ox, Ploughing.OxOf(_em, second), "the farmer put the ox to the plough");
            Assert.AreEqual(0, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), Item.Plough), "the plough went with it");
            float withOx = TillSeconds(second, field);
            Assert.AreEqual(alone / HerdRules.PloughSpeed, withOx, 0.05f, $"with the ox {withOx} s a cell, alone {alone} s");

            // At night the ox goes home and leaves the plough.
            var animals = _world.CreateSystemManaged<AnimalSystem>();
            _em.SetComponentData(Colony.Ensure(_em), new WorldTime { Seconds = At(1, 23f) });
            animals.Update();
            Assert.AreEqual(Entity.Null, Ploughing.OxOf(_em, second));
            Assert.AreEqual(1, Ground(_em, Item.Plough) + StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), Item.Plough), "the plough is left for the stock");
        }

        WildAnimal Wolf(float3 at) => new WildAnimal { Kind = WildAnimalKind.Wolf, Health = FaunaRules.WolfHealth, MaxHealth = FaunaRules.WolfHealth,
            Position = at, WanderTarget = at, Den = at, AtPen = 10f };

        /// <summary>Aceite 12.</summary>
        [Test]
        public void AGrownOx_AttackedByTwoWolves_IsNotTaken_ButACalfIs()
        {
            Hall();
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            Entity pen = Pens.Create(_em, new int3(36, Floor, 18), new int2(6, 6), AnimalKind.Cattle);
            Entity ox = Pens.Add(_em, pen, AnimalKind.Cattle, 1u, female: false);
            float3 at = _em.GetComponentData<Animal>(ox).Position;
            for (int i = 0; i < 2; i++) _em.SetComponentData(_em.CreateEntity(typeof(WildAnimal)), Wolf(at));
            for (int i = 0; i < 160; i++) sim.Update();
            Assert.IsTrue(_em.Exists(ox), "the ox stands");
            Assert.Less(_em.GetComponentData<Animal>(ox).Health, HerdRules.OxHealth, "bitten");
            int wolves = 0;
            using (var q = _em.CreateEntityQuery(typeof(WildAnimal)))
            using (var all = q.ToComponentDataArray<WildAnimal>(Allocator.Temp))
                foreach (WildAnimal w in all) if (w.Health > 0f) wolves++;
            Assert.Less(wolves, 2, "and it brought down a wolf at least");

            Entity calves = Pens.Create(_em, new int3(20, Floor, 26), new int2(4, 4), AnimalKind.Cattle);
            Entity calf = Pens.Add(_em, calves, AnimalKind.Cattle, 2u, grow: 8);
            float3 there = _em.GetComponentData<Animal>(calf).Position;
            for (int i = 0; i < 2; i++) _em.SetComponentData(_em.CreateEntity(typeof(WildAnimal)), Wolf(there));
            sim.Update();
            Assert.IsFalse(_em.Exists(calf), "a calf is carried off");
        }

        WildAnimal Guard(float3 at, int keeper) => new WildAnimal
        {
            Kind = WildAnimalKind.Wolf, Tamed = true, KeeperId = keeper, Health = FaunaRules.WolfHealth, MaxHealth = FaunaRules.WolfHealth,
            Position = at, WanderTarget = at, Den = at, FedDay = 1,
        };

        /// <summary>Aceite 13.</summary>
        [Test]
        public void TheGuardWolf_GoesForAWildWolfNearItsPen_IsHurt_FallsBackBelowAThird_AndMayDie()
        {
            Hall();
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            Entity pen = Pens.Create(_em, new int3(18, Floor, 26), new int2(4, 4), AnimalKind.Sheep);
            float3 post = _em.GetComponentData<Pen>(pen).Centre;
            Entity guard = _em.CreateEntity(typeof(WildAnimal));
            _em.SetComponentData(guard, Guard(post, 0));
            _em.AddBuffer<PatrolStep>(guard);
            float3 wildAt = post + new float3(12f, 0f, 0f);
            Entity wild = _em.CreateEntity(typeof(WildAnimal));
            WildAnimal w = Wolf(wildAt);
            w.AtPen = 0f;
            w.NextDecision = 1e9;
            _em.SetComponentData(wild, w);
            float start = math.distance(post.xz, wildAt.xz);
            bool hurt = false, bitBack = false;
            for (int i = 0; i < 200 && _em.Exists(guard) && _em.Exists(wild); i++)
            {
                sim.Update();
                if (!_em.Exists(guard)) break;
                WildAnimal g = _em.GetComponentData<WildAnimal>(guard);
                hurt |= g.Health < FaunaRules.WolfHealth;
                if (_em.Exists(wild)) bitBack |= _em.GetComponentData<WildAnimal>(wild).Health < FaunaRules.WolfHealth;
                if (g.Health < g.MaxHealth * FaunaRules.GuardRetreat) break;
            }
            Assert.IsTrue(hurt, "it fought and was hurt");
            Assert.IsTrue(bitBack || !_em.Exists(wild), "and it bit the wild wolf");
            Assert.Less(start, FaunaRules.GuardReach, "the wild wolf came within sixteen blocks");

            // Below a third, it falls back to its post (it has no keeper).
            WildAnimal weak = _em.GetComponentData<WildAnimal>(guard);
            weak.Health = FaunaRules.WolfHealth * FaunaRules.GuardRetreat * 0.5f;
            weak.Position = post + new float3(8f, 0f, 0f);
            _em.SetComponentData(guard, weak);
            if (_em.Exists(wild)) _em.DestroyEntity(wild);
            Entity other = _em.CreateEntity(typeof(WildAnimal));
            WildAnimal o = Wolf(post + new float3(10f, 0f, 2f));
            o.AtPen = 0f;
            o.NextDecision = 1e9;
            _em.SetComponentData(other, o);
            float before = math.distance(weak.Position.xz, post.xz);
            for (int i = 0; i < 8; i++) sim.Update();
            Assert.Less(math.distance(_em.GetComponentData<WildAnimal>(guard).Position.xz, post.xz), before, "falling back to the post");

            // And it can die.
            _em.DestroyEntity(other);
            WildAnimal last = _em.GetComponentData<WildAnimal>(guard);
            last.Health = 0.4f;
            _em.SetComponentData(guard, last);
            Entity killer = _em.CreateEntity(typeof(WildAnimal));
            WildAnimal k = Wolf(last.Position);
            k.AtPen = 0f;
            _em.SetComponentData(killer, k);
            for (int i = 0; i < 6 && _em.Exists(guard); i++) sim.Update();
            Assert.IsFalse(_em.Exists(guard), "the guard wolf died fighting");
        }

        /// <summary>Aceite 14.</summary>
        [Test]
        public void AGuardWolf_ThreeDaysWithoutMeat_Leaves_AndTheKeeperFeedsIt()
        {
            Hall();
            Entity keeper = Person(new int3(26, Floor, 24), Profession.Shepherd);
            Hearth.Village.Villager who = _em.GetComponentData<Hearth.Village.Villager>(keeper);
            who.Experience = 600;
            _em.SetComponentData(keeper, who);
            float3 post = VillagerBody.Centre(new int3(36, Floor, 24));
            Entity guard = _em.CreateEntity(typeof(WildAnimal));
            _em.SetComponentData(guard, Guard(post, who.Id));
            _em.AddBuffer<PatrolStep>(guard);
            for (int day = 2; day <= 4; day++)
            {
                Assert.IsTrue(_em.GetComponentData<WildAnimal>(guard).Tamed, $"day {day - 1}: still a guard");
                GuardWolves.Day(_em, day + 1);
            }
            Assert.IsFalse(_em.GetComponentData<WildAnimal>(guard).Tamed, "three days without meat: gone wild");

            // Another, and the keeper brings its meat.
            Entity fed = _em.CreateEntity(typeof(WildAnimal));
            _em.SetComponentData(fed, Guard(post, who.Id));
            _em.AddBuffer<PatrolStep>(fed);
            GuardWolves.Day(_em, 3);
            Assert.AreEqual(1, _em.GetComponentData<WildAnimal>(fed).DaysUnfed, "hungry");
            Stock(Item.Meat, 2);
            _em.SetComponentData(Colony.Ensure(_em), new WorldTime { Seconds = At(3, 10f) });
            for (int i = 0; i < 600 && _em.GetComponentData<WildAnimal>(fed).DaysUnfed > 0; i++) { FeedAndRest(keeper); Tick(); }
            Assert.AreEqual(0, _em.GetComponentData<WildAnimal>(fed).DaysUnfed, "fed by its keeper");
            Assert.AreEqual(1, StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), Item.Meat), "one meat");
            for (int day = 4; day <= 5; day++) GuardWolves.Day(_em, day);
            Assert.IsTrue(_em.GetComponentData<WildAnimal>(fed).Tamed, "fed: it stays");
        }

        /// <summary>Aceite 16.</summary>
        [Test]
        public void ASowWithHerCub_InSpring_GoesForWhoeverComesWithinTwenty()
        {
            Hall();
            var sim = _world.CreateSystemManaged<WildFaunaSystem>();
            Assert.AreEqual(Season.Spring, _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Season);
            float3 at = VillagerBody.Centre(new int3(20, Floor, 24));
            Entity bear = _em.CreateEntity(typeof(WildAnimal));
            var b = new WildAnimal { Kind = WildAnimalKind.Bear, Health = 24, MaxHealth = 24, Position = at, WanderTarget = at, Den = at, Female = true };
            _em.SetComponentData(bear, b);
            Person(new int3(38, Floor, 24), Profession.Worker); // eighteen blocks away
            sim.Update();
            WildAnimal sow = _em.GetComponentData<WildAnimal>(bear);
            Assert.IsTrue(sow.Cub, "a sow with her cub in spring");
            Assert.AreEqual(WildAnimalState.Hunt, sow.State, "eighteen blocks: she comes");

            b.Female = false;
            _em.SetComponentData(bear, b);
            sim.Update();
            Assert.AreNotEqual(WildAnimalState.Hunt, _em.GetComponentData<WildAnimal>(bear).State, "a boar lets them be");
        }

        // ------------------------------------------------------------------ save

        /// <summary>A pelagem dos fundadores é sorteada entre as três, em partes parecidas.</summary>
        [Test]
        public void FoundersCoats_AreDrawnAmongTheThree()
        {
            var seen = new int[HerdRules.Coats(AnimalKind.Cattle)];
            for (uint s = 1; s <= 600; s++) seen[Pens.FounderCoat(AnimalKind.Cattle, s)]++;
            foreach (int n in seen) Assert.That(n, Is.InRange(150, 250), string.Join(", ", seen));
        }

        /// <summary>O bezerro herda a pelagem do pai ou da mãe, metade de chance para cada uma, e a guarda ao crescer.</summary>
        [Test]
        public void ACalf_TakesItsMothersOrItsFathersCoat_HalfAndHalf_AndKeepsItGrown()
        {
            Hall();
            Entity pen = Pens.Create(_em, new int3(30, Floor, 20), new int2(16, 16), AnimalKind.Cattle);
            Entity bull = Pens.Add(_em, pen, AnimalKind.Cattle, 1u, female: false), cow = Pens.Add(_em, pen, AnimalKind.Cattle, 2u);
            void Coat(Entity e, byte coat) { Animal a = _em.GetComponentData<Animal>(e); a.Coat = coat; _em.SetComponentData(e, a); }
            Coat(bull, 1);
            Coat(cow, 2);
            int father = 0, mother = 0, calves = 0;
            for (int day = 1; day <= 1200; day++)
            {
                Feed(_em, pen, 100);
                Pens.Morning(_em, day);
                using var q = _em.CreateEntityQuery(typeof(Animal));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    if (e == bull || e == cow) continue;
                    Animal a = _em.GetComponentData<Animal>(e);
                    if (a.Born == day)
                    {
                        calves++;
                        Assert.That(a.Coat, Is.EqualTo(1).Or.EqualTo(2), "só a do pai ou a da mãe");
                        if (a.Coat == 1) father++; else mother++;
                        a.Name = (byte)(10 + a.Coat); // marca a pelagem com que nasceu
                        _em.SetComponentData(e, a);
                    }
                    else if (a.Adult)
                    {
                        Assert.AreEqual(a.Name - 10, a.Coat, "crescido, a mesma pelagem");
                        _em.DestroyEntity(e); // fica só o casal
                    }
                }
            }
            Assert.Greater(calves, 100);
            Assert.That(father / (float)calves, Is.InRange(0.38f, 0.62f), $"{father} do pai e {mother} da mãe");
        }

        [Test]
        public void ACalfOfTwoAlike_HasTheirCoat()
        {
            for (int birth = 0; birth < 50; birth++) Assert.AreEqual(2, Pens.NewbornCoat(2, 2, 7, new Entity { Index = 3 }, birth));
        }

        /// <summary>A zona dentro de uma cerca fechada é o cercado inteiro; aberta, ou já com cercado, não.</summary>
        [Test]
        public void AZoneInsideAClosedFence_IsTheWholeFencedGround()
        {
            Hall();
            var lo = new int3(26, Floor, 18);
            Entity last = Entity.Null;
            for (int x = 0; x <= 6; x++)
            for (int z = 0; z <= 6; z++)
                if (x == 0 || x == 6 || z == 0 || z == 6)
                    Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, x == 3 && z == 0 ? PartKind.Gate : PartKind.Fence, lo + new int3(x, 0, z), 0, out last, built: true, check: false));
            Assert.IsTrue(Zones.FencedGround(_em, lo + new int3(2, 0, 3), out int3 min, out int2 size));
            Assert.AreEqual(new int2(5, 5), size);
            Assert.AreEqual(lo + new int3(1, 0, 1), min);
            Assert.IsFalse(Zones.FencedGround(_em, lo + new int3(9, 0, 3), out _, out _), "fora da cerca");
            Assert.AreEqual(Zones.PenError.TooSmall, Zones.PenProblem(_em, min, new int2(3, 5), AnimalKind.Cattle));
            Assert.AreEqual(Zones.PenError.None, Zones.PenProblem(_em, min, size, AnimalKind.Cattle));
            Assert.AreEqual(Zones.PenError.Taken, Zones.PenProblem(_em, min, size + 1, AnimalKind.Cattle), "a cerca está no caminho");
            Assert.AreNotEqual(Entity.Null, Zones.CreatePen(_em, min, size, AnimalKind.Cattle));
            Assert.IsFalse(Zones.FencedGround(_em, lo + new int3(2, 0, 3), out _, out _), "já é um cercado");
            int3 marked = lo + new int3(10, 0, 0);
            Assert.AreEqual(Zones.PenError.None, Zones.PenProblem(_em, marked, new int2(4, 4), AnimalKind.Cattle));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Fence, marked, 0, out _, built: false, check: false));
            Assert.AreEqual(Zones.PenError.Taken, Zones.PenProblem(_em, marked, new int2(4, 4), AnimalKind.Cattle), "a cerca só marcada também está no caminho");
        }

        /// <summary>Aceite 18 (no ox on a cart: H2-2).</summary>
        [Test]
        public void HerdAndFauna_RoundTrip()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-herd-" + System.Guid.NewGuid().ToString("N"));
            int keeperId;
            int2 region = new int2(3, 4);
            int3 penMin = new int3(30, Floor, 20);
            try
            {
                Hall();
                Entity pen = GrassPen(penMin, new int2(6, 6), 36, AnimalKind.Sheep);
                Pens.Add(_em, pen, AnimalKind.Sheep, 1u, female: false, born: 0);
                Entity ewe = Pens.Add(_em, pen, AnimalKind.Sheep, 2u, born: 0);
                Pens.Add(_em, pen, AnimalKind.Sheep, 3u, grow: 3, born: 2);
                Animal e = _em.GetComponentData<Animal>(ewe);
                e.Name = 4; e.Breed = 2; e.KeeperId = 77; e.Friendship = 0.85f;
                _em.SetComponentData(ewe, e);
                Pens.Morning(_em, 1); // two cells grazed
                Tick();
                Pen p = _em.GetComponentData<Pen>(pen);
                p.KeepMales = 2; p.Feed = 5;
                _em.SetComponentData(pen, p);
                e = _em.GetComponentData<Animal>(ewe);
                e.Name = 4; e.Breed = 2; e.KeeperId = 77; e.Friendship = 0.85f;
                _em.SetComponentData(ewe, e);
                Entity cattle = Pens.Create(_em, new int3(20, Floor, 26), new int2(4, 4), AnimalKind.Cattle);
                Entity ox = Pens.Add(_em, cattle, AnimalKind.Cattle, 4u, female: false);
                Ploughing.SetUse(_em, ox, OxUse.Plough);
                Animal o = _em.GetComponentData<Animal>(ox);
                o.Health = 31f;
                o.Coat = 2;
                _em.SetComponentData(ox, o);

                Entity keeper = Person(new int3(26, Floor, 24), Profession.Shepherd);
                keeperId = _em.GetComponentData<Hearth.Village.Villager>(keeper).Id;
                Entity guard = _em.CreateEntity(typeof(WildAnimal));
                WildAnimal g = Guard(VillagerBody.Centre(new int3(36, Floor, 24)), keeperId);
                g.Health = 4f; g.DaysUnfed = 2; g.Name = 7; g.Friendship = 0.9f; g.Female = true; g.TreatedDay = 1;
                _em.SetComponentData(guard, g);

                Entity colony = Colony.Ensure(_em);
                Fauna.Set(_em, colony, new FaunaPopulation { Region = region, Rabbits = 10, RabbitFemales = 7, Deer = 4, DeerFemales = 2, RabbitBirths = 0.5f });
                _em.AddComponentData(colony, new HuntingArea { Min = new int3(16), Max = new int3(30), SpareFemales = true });
                GameSave.Save(_em, folder);
                _world.Dispose();
                _world = null;

                Systems();
                GameSave.ColonyDto dto = GameSave.BeginLoad(_em, folder);
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(_em, new int3(sx, -8, 1));
                Tick();
                GameSave.RestoreColony(_em, dto);

                Entity back = Entity.Null, cows = Entity.Null;
                using (var q = _em.CreateEntityQuery(typeof(Pen)))
                using (var pens = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity e2 in pens)
                        if (_em.GetComponentData<Pen>(e2).Kind == AnimalKind.Sheep) back = e2; else cows = e2;
                Pen r = _em.GetComponentData<Pen>(back);
                Assert.AreEqual(2, r.KeepMales);
                Assert.AreEqual(5, r.Feed);
                Assert.AreEqual(2, _em.GetBuffer<ShornCell>(back).Length, "the pasture half grazed");
                HerdCount herd = HerdCount.Of(_em, back);
                Assert.AreEqual(1, herd.Males);
                Assert.AreEqual(1, herd.Females);
                Assert.AreEqual(1, herd.Young);
                Assert.IsTrue(herd.Couple);
                bool named = false, young = false, oxBack = false;
                using (var q = _em.CreateEntityQuery(typeof(Animal)))
                using (var all = q.ToComponentDataArray<Animal>(Allocator.Temp))
                    foreach (Animal a in all)
                    {
                        if (a.Name == 4) { named = true; Assert.AreEqual(2, a.Breed); Assert.AreEqual(77, a.KeeperId); Assert.AreEqual(0.85f, a.Friendship, 1e-4f); }
                        if (!a.Adult) { young = true; Assert.AreEqual(2, a.Grow, "a day nearer grown"); Assert.AreEqual(2, a.Born); }
                        if (a.IsOx) { oxBack = true; Assert.AreEqual(OxUse.Plough, a.Use); Assert.AreEqual(31f, a.Health); Assert.AreEqual(2, a.Coat, "a mesma pelagem"); Assert.AreEqual(cows, a.Pen); }
                    }
                Assert.IsTrue(named && young && oxBack);

                WildAnimal wolf = default;
                using (var q = _em.CreateEntityQuery(typeof(WildAnimal)))
                using (var all = q.ToComponentDataArray<WildAnimal>(Allocator.Temp))
                    foreach (WildAnimal a in all) if (a.Tamed) wolf = a;
                Assert.IsTrue(wolf.Tamed, "the guard wolf is back");
                Assert.AreEqual(4f, wolf.Health, "still hurt");
                Assert.AreEqual(2, wolf.DaysUnfed, "and hungry");
                Assert.AreEqual(keeperId, wolf.KeeperId);
                Assert.AreEqual(7, wolf.Name);
                Assert.AreEqual(0.9f, wolf.Friendship, 1e-4f);
                Assert.IsTrue(wolf.Female);
                Assert.AreEqual(1, wolf.TreatedDay);

                FaunaPopulation f = Fauna.Get(_em, Colony.Ensure(_em), region);
                Assert.AreEqual(10, f.Rabbits);
                Assert.AreEqual(0.7f, f.FemaleShare(false), 1e-4f, "a region with seven in ten females");
                Assert.AreEqual(2, f.DeerFemales);
                Assert.AreEqual(0.5f, f.RabbitBirths, 1e-4f);
                Assert.IsTrue(_em.GetComponentData<HuntingArea>(Colony.Ensure(_em)).SpareFemales, "sparing the females");
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }

    /// <summary>Aceite 17: the herd's cost with forty animals in a settlement.</summary>
    public class HerdPerformanceTests
    {
        [Test]
        public void FortyAnimals_TheHerdUnderThreeTenthsOfAMillisecondAFrame()
        {
            using var world = new World("Herd performance");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 1f / 60f, TimeScale = 1f });
            var kinds = new[] { AnimalKind.Sheep, AnimalKind.Hen, AnimalKind.Cattle, AnimalKind.Sheep };
            for (int k = 0; k < kinds.Length; k++)
            {
                Entity pen = Pens.Create(em, new int3(k * 20, 5, 0), new int2(16, 16), kinds[k]);
                Pen p = em.GetComponentData<Pen>(pen);
                p.Feed = 100000;
                em.SetComponentData(pen, p);
                for (int i = 0; i < 10; i++) Pens.Add(em, pen, kinds[k], (uint)(k * 100 + i + 1), female: i != 0);
            }
            AnimalSystem animals = world.CreateSystemManaged<AnimalSystem>();
            const int frames = 6000;
            double now = WorldTime.DayLength * 0.4;
            em.SetComponentData(colony, new WorldTime { Seconds = now });
            animals.Update();
            double cpu = MedidaDeTempo.ProcessadorMs();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int f = 0; f < frames; f++)
            {
                // Two game days over the run, so the mornings are in it.
                now += WorldTime.DayLength * 2.0 / frames;
                em.SetComponentData(colony, new WorldTime { Seconds = now });
                animals.Update();
            }
            watch.Stop();
            cpu = MedidaDeTempo.ProcessadorMs() - cpu;
            double average = watch.Elapsed.TotalMilliseconds / frames;
            UnityEngine.Debug.Log($"Rebanho, 40 animais: {average:0.0000} ms por quadro em média.");
            MedidaDeTempo.Conferir("o rebanho de 40 animais por quadro", average, cpu / frames, 0.3, 0, 0, frames);
        }
    }
}
