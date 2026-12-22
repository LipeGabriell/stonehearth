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
    /// <summary>EXTRA-3, o mascote (direção a, "Companheiro", com a tabela de espécies e o lobo do
    /// Caçador que vai junto na caça): um teste por aceite. Regras em mundo vazio; o resto num salão
    /// cavado na rocha (x 16 até 16 + 16 × colunas − 1, z 16..31), como em HerdTests.</summary>
    public class PetTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit;
        ConstructionSystem _construction;
        StockSystem _stockSystem;
        VillagerSystem _villagers;
        MechanicsSystem _mechanics;
        WildFaunaSystem _sim;
        Entity _pile;

        const int Floor = -124;
        const float Dt = 0.25f;

        void Systems()
        {
            _world = new Unity.Entities.World("PetTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _construction = _world.CreateSystemManaged<ConstructionSystem>();
            _stockSystem = _world.CreateSystemManaged<StockSystem>();
            _villagers = _world.CreateSystemManaged<VillagerSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _mechanics = _world.CreateSystemManaged<MechanicsSystem>();
            _sim = _world.CreateSystemManaged<WildFaunaSystem>();
        }

        /// <summary>The hall: <paramref name="columns"/> columns of 16 long (x from 16), z 16..31, 12 high.</summary>
        void Hall(int columns = 2, float hour = 10f)
        {
            Systems();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(columns + 2, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            Entity colony = Colony.Ensure(_em);
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
            _em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
            _em.SetComponentData(colony, new WorldTime { Seconds = At(1, hour) });
            for (int sx = 1; sx <= columns; sx++) VoxelWorldBootstrap.RequestLoad(_em, new int3(sx, -8, 1));
            Tick();
            int maxX = 16 + 16 * columns - 1;
            for (int x = 16; x <= maxX; x++)
            for (int y = Floor; y <= Floor + 11; y++)
            for (int z = 16; z <= 31; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
            _pile = StockpileOps.Create(_em, new int3(17, Floor, 17), new int2(6, 4));
            _em.AddComponentData(colony, new ColonyBanner { Cell = new int3(17, Floor, 17) });
        }

        [TearDown]
        public void TearDown()
        {
            foreach (PetSpecies s in PetRules.Species) s.AdoptChance = s.Id == PetSpeciesId.Rabbit ? 0.5f : s.Id == PetSpeciesId.SnowHare ? 0.4f : s.Id == PetSpeciesId.Wolf ? 1f : s.AdoptChance;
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
                if (_em.HasComponent<ColonyBanner>(Colony.Ensure(_em))) _sim.Update();
            }
        }

        /// <summary>Only the fauna (and the clock): the owner is moved by the test.</summary>
        void FaunaTick()
        {
            _sim.Update();
            AdvanceClock();
        }

        void AdvanceClock()
        {
            Entity colony = Colony.Ensure(_em);
            WorldTime t = _em.GetComponentData<WorldTime>(colony);
            t.Seconds += Dt;
            _em.SetComponentData(colony, t);
        }

        static double At(int day, float hour) => (day - 1) * WorldTime.DayLength + hour / 24.0 * WorldTime.DayLength;

        int Today => _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Day;

        void Stock(Item item, int count) => StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(_pile), item, count);

        int InStock(Item item) => StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), item);

        Entity Person(int3 feet, Profession profession = Profession.Worker, uint look = 7) => ColonySetup.SpawnVillager(_em, "Teste", feet, profession, look);

        int IdOf(Entity v) => _em.GetComponentData<Hearth.Village.Villager>(v).Id;

        void FeedAndRest(Entity v)
        {
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
        }

        Entity Wild(WildAnimalKind kind, float3 at, float health = 8f)
        {
            Entity e = _em.CreateEntity(typeof(WildAnimal));
            _em.SetComponentData(e, new WildAnimal
            {
                Kind = kind, Health = health, MaxHealth = health, Position = at, WanderTarget = at, Den = at,
                HomeRegion = Regions.Of((int2)math.floor(at.xz)), NextDecision = 1e9,
            });
            return e;
        }

        Entity PetFor(Entity owner, WildAnimalKind kind, float3 at)
        {
            Entity e = Wild(kind, at, kind == WildAnimalKind.Wolf ? FaunaRules.WolfHealth : 8f);
            Pets.Bond(_em, e, owner, Today);
            return e;
        }

        static float3 Cell(int x, int z, int y = Floor) => VillagerBody.Centre(new int3(x, y, z));

        WildAnimal A(Entity e) => _em.GetComponentData<WildAnimal>(e);

        bool HasThought(Entity v, ThoughtKind kind, out Thought found)
        {
            found = default;
            foreach (Thought t in _em.GetBuffer<Thought>(v)) if (t.Kind == kind) { found = t; return true; }
            return false;
        }

        // ------------------------------------------------------------------ a tabela

        [Test]
        public void TheSpeciesTable_IsData_TheLitOnesHaveArt_AndTheOthersWaitSwitchedOff()
        {
            for (int i = 0; i < PetRules.Species.Length; i++)
                Assert.AreEqual(i + 1, (int)PetRules.Species[i].Id, "the row N is the id N");
            Assert.IsTrue(PetRules.Of(PetSpeciesId.Rabbit).On && PetRules.Of(PetSpeciesId.SnowHare).On && PetRules.Of(PetSpeciesId.Wolf).On);
            Assert.IsFalse(PetRules.Of(PetSpeciesId.Fox).On || PetRules.Of(PetSpeciesId.WildCat).On, "waiting for the Astra's art");
            Assert.AreEqual(PetSpeciesId.Rabbit, PetRules.For(new WildAnimal { Kind = WildAnimalKind.Rabbit }).Id);
            Assert.AreEqual(PetSpeciesId.SnowHare, PetRules.For(new WildAnimal { Kind = WildAnimalKind.Rabbit, Variant = FaunaVariant.Snow }).Id);
            Assert.AreEqual(PetSpeciesId.Wolf, PetRules.For(new WildAnimal { Kind = WildAnimalKind.Wolf, Variant = FaunaVariant.Snow }).Id);
            Assert.IsNull(PetRules.For(new WildAnimal { Kind = WildAnimalKind.Deer }), "no deer pet");
            Assert.AreEqual(1, PetRules.Of(PetSpeciesId.Rabbit).PerOwner);
            Assert.AreEqual(3, PetRules.Of(PetSpeciesId.Wolf).PerOwner, "the trapper keeps up to three wolves");
            Assert.AreEqual(PetAdopter.Trapper, PetRules.Of(PetSpeciesId.Wolf).Adopter);
        }

        // ------------------------------------------------------------------ adotar (aceites 1 e 2)

        /// <summary>Aceite 1.</summary>
        [Test]
        public void Adopting_TakesAVegetableFromTheStock_WalksToTheRabbit_AndOnlyASuccessMakesAPet()
        {
            Hall();
            PetRules.Of(PetSpeciesId.Rabbit).AdoptChance = 1f;
            Entity colony = Colony.Ensure(_em);
            Entity owner = Person(new int3(24, Floor, 24));
            Stock(Item.Turnip, 3);
            Stock(Item.Apple, 2);
            float3 at = Cell(40, 26);
            Entity rabbit = Wild(WildAnimalKind.Rabbit, at);
            int2 region = A(rabbit).HomeRegion;
            Fauna.Set(_em, colony, new FaunaPopulation { Region = region, Rabbits = 3 });
            Tick(2);
            Assert.IsTrue(Pets.RequestAdopt(_em, owner, PetSpeciesId.Rabbit, out string why), why);
            Assert.IsFalse(A(rabbit).Tamed, "the button makes no rabbit");
            Assert.AreEqual(0, Pets.Count(_em, IdOf(owner)));
            bool carried = false;
            for (int i = 0; i < 900 && !A(rabbit).Tamed; i++)
            {
                FeedAndRest(owner);
                Tick();
                Carrying c = _em.GetComponentData<Carrying>(owner);
                carried |= c.Item == Item.Turnip && c.Count > 0;
            }
            WildAnimal pet = A(rabbit);
            Assert.IsTrue(carried, "the turnip (the cheapest) went in hand");
            Assert.IsTrue(pet.Tamed && pet.Pet == (byte)PetSpeciesId.Rabbit, "a pet only on success");
            Assert.AreEqual(IdOf(owner), pet.KeeperId);
            Assert.Less(math.distance(_em.GetComponentData<VillagerBody>(owner).Position, at), 4f, "the villager walked to it");
            Assert.AreEqual(2, InStock(Item.Turnip) + (_em.GetComponentData<Carrying>(owner).Item == Item.Turnip ? _em.GetComponentData<Carrying>(owner).Count : 0), "one turnip spent");
            Assert.AreEqual(2, InStock(Item.Apple));
            Assert.AreEqual(2, Fauna.Get(_em, colony, region).Rabbits, "a rabbit less in the region");
            Assert.IsNotEmpty(Pets.NameOf(pet));
        }

        /// <summary>Aceite 2.</summary>
        [Test]
        public void ThreeMisses_TheRabbitRunsOff_NoPet_AndTheFoodGoesBackToTheStock()
        {
            Hall();
            PetRules.Of(PetSpeciesId.Rabbit).AdoptChance = 0f;
            Entity owner = Person(new int3(24, Floor, 24));
            Stock(Item.Turnip, 3);
            Entity rabbit = Wild(WildAnimalKind.Rabbit, Cell(34, 26));
            Tick(2);
            Assert.IsTrue(Pets.RequestAdopt(_em, owner, PetSpeciesId.Rabbit, out string why), why);
            int tries = 0;
            for (int i = 0; i < 1200 && (A(rabbit).Taming || InStock(Item.Turnip) < 3); i++)
            {
                FeedAndRest(owner);
                Tick();
                tries = math.max(tries, A(rabbit).AdoptTry);
            }
            Assert.AreEqual(2, tries, "two misses kept on the rabbit, the third ends it");
            Assert.IsFalse(A(rabbit).Tamed || A(rabbit).Taming, "no pet, the order is over");
            Assert.AreEqual(0, A(rabbit).AdoptBy);
            Assert.AreEqual(3, InStock(Item.Turnip), "the food back in the stock");
            Assert.AreEqual(0, Pets.Count(_em, IdOf(owner)));
        }

        [Test]
        public void TheAdoptButton_SaysWhy_WhenItCannot()
        {
            Hall();
            Entity owner = Person(new int3(24, Floor, 24));
            Tick();
            Assert.AreEqual("sem comida vegetal", Pets.AdoptBlocked(_em, owner, PetSpeciesId.Rabbit, out _));
            Stock(Item.Carrot, 1);
            Tick();
            Assert.AreEqual("sem coelho à vista", Pets.AdoptBlocked(_em, owner, PetSpeciesId.Rabbit, out _));
            Assert.AreEqual("só o caçador", Pets.AdoptBlocked(_em, owner, PetSpeciesId.Wolf, out _));
            PetFor(owner, WildAnimalKind.Rabbit, Cell(26, 24));
            Wild(WildAnimalKind.Rabbit, Cell(30, 24));
            Assert.AreEqual("já tem mascote", Pets.AdoptBlocked(_em, owner, PetSpeciesId.Rabbit, out _));
            Assert.AreEqual("sem arte ainda", Pets.AdoptBlocked(_em, owner, PetSpeciesId.Fox, out _));
        }

        // ------------------------------------------------------------------ o corpo (aceite 3)

        /// <summary>Aceite 3.</summary>
        [Test]
        public void APet_FollowsItsOwner_UpAStepOfTwo_AndSixtyBlocks_NeverMovingMoreThanAStepAFrame()
        {
            Hall(columns: 4);
            // A rise of two (x 44..59), and down again: the Natural relief's steps.
            for (int x = 44; x <= 59; x++)
            for (int z = 16; z <= 31; z++)
            {
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor, z), BlockIds.Stone);
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor + 1, z), BlockIds.Stone);
            }
            Tick();
            Entity owner = Person(new int3(18, Floor, 24));
            Entity pet = PetFor(owner, WildAnimalKind.Rabbit, Cell(17, 25));
            VoxelReader reader = VoxelReader.Create(_em);
            float3 last = A(pet).Position;
            float top = last.y, maxStep = 0f, maxRise = 0f;
            float run = PetRules.Of(PetSpeciesId.Rabbit).Speed * PetRules.RunFactor * Dt + 0.02f;
            float walk = 18.5f;
            for (int i = 0; i < 400; i++)
            {
                if (walk < 77.5f) walk = math.min(77.5f, walk + VillagerRules.WalkSpeed * Dt);
                Assert.IsTrue(Nav.TryStandNear(ref reader, new int2((int)math.floor(walk), 24), Floor + 2, 3, out int3 feet));
                VillagerBody b = _em.GetComponentData<VillagerBody>(owner);
                b.Position = new float3(walk, feet.y, 24.5f);
                b.Heading = math.PI / 2f;
                _em.SetComponentData(owner, b);
                FaunaTick();
                float3 now = A(pet).Position;
                maxStep = math.max(maxStep, math.distance(now.xz, last.xz));
                maxRise = math.max(maxRise, math.abs(now.y - last.y));
                top = math.max(top, now.y);
                last = now;
            }
            Assert.LessOrEqual(maxStep, run, "never more than a step a frame across");
            Assert.LessOrEqual(maxRise, 2.01f, "never more than a step of two up or down");
            Assert.GreaterOrEqual(top, Floor + 2, "it went up the step");
            Assert.Less(math.distance(A(pet).Position.xz, _em.GetComponentData<VillagerBody>(owner).Position.xz), 4f, "sixty blocks on, by its owner");
            Assert.Greater(A(pet).Position.x, 70f);
        }

        // ------------------------------------------------------------------ dormir e brincar (aceites 4 e 5)

        /// <summary>Aceite 4 (e a metade de 5: estar perto não dá pensamento).</summary>
        [Test]
        public void AtNight_ThePetLiesByTheBed_AndItsOwnerSleepsATenthFaster()
        {
            Hall(hour: 23f);
            Entity owner = Person(new int3(24, Floor, 22));
            Entity pet = PetFor(owner, WildAnimalKind.Rabbit, Cell(30, 22));
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(owner);
            n.Energy = 0.05f;
            n.Food = 1f;
            _em.SetComponentData(owner, n);
            // Asleep, and the pet come to lie by the bed.
            int settle = 0;
            for (int i = 0; i < 600 && settle < 40; i++)
            {
                Tick();
                bool asleep = _em.GetComponentData<VillagerBody>(owner).Sleeping;
                bool beside = math.distance(A(pet).Position.xz, _em.GetComponentData<VillagerBody>(owner).Position.xz) <= PetRules.SleepNear;
                settle = asleep && beside && A(pet).PetState == (byte)PetState.Sleep ? settle + 1 : 0;
            }
            Assert.AreEqual(40, settle, "asleep, with its pet lying by the bed");
            float Gain(int ticks, bool checkBeside)
            {
                float gain = 0f;
                for (int i = 0; i < ticks; i++)
                {
                    float e0 = _em.GetComponentData<VillagerNeeds>(owner).Energy;
                    Tick();
                    Assert.IsTrue(_em.GetComponentData<VillagerBody>(owner).Sleeping, "still asleep");
                    if (checkBeside)
                        Assert.LessOrEqual(math.distance(A(pet).Position.xz, _em.GetComponentData<VillagerBody>(owner).Position.xz), PetRules.SleepNear + 0.01f, $"tick {i}: by its owner's bed");
                    gain += _em.GetComponentData<VillagerNeeds>(owner).Energy - e0;
                }
                return gain;
            }
            float with = Gain(120, true);
            Assert.IsFalse(HasThought(owner, ThoughtKind.PlayedWithPet, out _), "being near gives no thought any more");
            Pets.Release(_em, pet);
            float without = Gain(120, false);
            Assert.AreEqual(1f + PetRules.Of(PetSpeciesId.Rabbit).SleepBonus, with / without, 0.02f, "ten per cent more rest");
        }

        /// <summary>Aceite 5.</summary>
        [Test]
        public void AtLeisure_TheOwnerPlaysTwentySeconds_ForSixHalfADay()
        {
            Hall();
            Entity owner = Person(new int3(24, Floor, 24));
            Entity pet = PetFor(owner, WildAnimalKind.Rabbit, Cell(28, 26));
            int playing = 0;
            for (int i = 0; i < 1200 && !HasThought(owner, ThoughtKind.PlayedWithPet, out _); i++)
            {
                FeedAndRest(owner);
                Tick();
                VillagerTask t = _em.GetComponentData<VillagerTask>(owner);
                if (t.Kind == TaskKind.Leisure && t.Index == Leisure.PetPlay && _em.GetComponentData<VillagerBody>(owner).Working)
                {
                    playing++;
                    Assert.AreEqual((byte)PetState.Play, A(pet).PetState, "it plays too");
                }
            }
            Assert.IsTrue(HasThought(owner, ThoughtKind.PlayedWithPet, out Thought played));
            Assert.AreEqual(PetRules.PlayMood, played.Value);
            Assert.AreEqual(6, played.Value);
            double now = _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;
            Assert.AreEqual(0.5 * WorldTime.DayLength, played.Until - now, 2.0, "half a day");
            Assert.AreEqual(PetRules.PlaySeconds / Dt, playing, 2f, "twenty seconds of play");
        }

        // ------------------------------------------------------------------ comer (aceite 6)

        /// <summary>Aceite 6.</summary>
        [Test]
        public void ThreeHungryDays_ThePetLeaves_WildAgain_AndTheOwnerFeelsMinusEightForThreeDays_AndTheOwnerFeedsIt()
        {
            Hall();
            Entity colony = Colony.Ensure(_em);
            Entity owner = Person(new int3(24, Floor, 24));
            Entity pet = PetFor(owner, WildAnimalKind.Rabbit, Cell(26, 24));
            Assert.AreEqual(1, A(pet).FedDay);
            int eat = PetRules.Of(PetSpeciesId.Rabbit).EatEveryDays;
            for (int day = 2; day < 1 + eat + PetRules.LeaveAfterDays; day++)
            {
                Pets.Day(_em, day);
                Assert.IsTrue(A(pet).Tamed, $"day {day}: still a pet");
                Assert.AreEqual(day >= 1 + eat, Pets.Hungry(A(pet), day), $"day {day}: hungry from the day it should eat");
            }
            Pets.Day(_em, 1 + eat + PetRules.LeaveAfterDays);
            Assert.IsFalse(A(pet).Tamed, "three hungry days: gone");
            Assert.AreEqual(0, A(pet).Pet);
            Assert.AreEqual(WildAnimalKind.Rabbit, A(pet).Kind, "a wild rabbit again");
            Assert.IsTrue(HasThought(owner, ThoughtKind.LostAnAnimal, out Thought lost));
            Assert.AreEqual(-8, lost.Value);
            double now = _em.GetComponentData<WorldTime>(colony).Seconds;
            Assert.AreEqual(3.0 * WorldTime.DayLength, lost.Until - now, 2.0);

            // Another, hungry, and a vegetable in the stock: its owner brings it.
            Entity fed = PetFor(owner, WildAnimalKind.Rabbit, Cell(28, 26));
            WildAnimal f = A(fed);
            f.FedDay = Today - eat;
            _em.SetComponentData(fed, f);
            Stock(Item.Berries, 2);
            for (int i = 0; i < 600 && Pets.Hungry(A(fed), Today); i++) { FeedAndRest(owner); Tick(); }
            Assert.IsFalse(Pets.Hungry(A(fed), Today), "fed by its owner");
            Assert.AreEqual(1, InStock(Item.Berries), "one berry");
        }

        // ------------------------------------------------------------------ perigo (aceite 7)

        /// <summary>Aceite 7.</summary>
        [Test]
        public void AWildWolfWithinTwelve_MakesThePetFlee_ItIsHurt_AndMayDie_AndTheOwnerMourns()
        {
            Hall();
            Entity owner = Person(new int3(24, Floor, 24));
            Entity pet = PetFor(owner, WildAnimalKind.Rabbit, Cell(26, 24));
            Entity wolf = Wild(WildAnimalKind.Wolf, Cell(36, 24), FaunaRules.WolfHealth);
            bool fled = false, hurt = false;
            for (int i = 0; i < 12 && !fled; i++)
            {
                FaunaTick();
                fled = A(pet).PetState == (byte)PetState.Flee;
            }
            Assert.IsTrue(fled, "a wolf ten blocks off: it flees");
            // Caught: bitten, it loses health and dies.
            WildAnimal w = A(wolf);
            w.Position = A(pet).Position + new float3(0.8f, 0f, 0f);
            w.WanderTarget = w.Position;
            _em.SetComponentData(wolf, w);
            for (int i = 0; i < 400 && _em.Exists(pet); i++)
            {
                FaunaTick();
                if (_em.Exists(pet)) hurt |= A(pet).Health < A(pet).MaxHealth;
                if (_em.Exists(wolf) && _em.Exists(pet))
                {
                    WildAnimal chase = A(wolf);
                    chase.Position = A(pet).Position + new float3(0.8f, 0f, 0f);
                    _em.SetComponentData(wolf, chase);
                }
            }
            Assert.IsTrue(hurt, "it was hurt");
            Assert.IsFalse(_em.Exists(pet), "and died");
            Assert.IsTrue(HasThought(owner, ThoughtKind.LostAnAnimal, out _), "its owner mourns it");
        }

        // ------------------------------------------------------------------ o dono que falta (aceite 8)

        Unity.Entities.World Bare(out EntityManager em)
        {
            var world = new Unity.Entities.World("PetRules");
            em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            em.SetComponentData(colony, new WorldTime { Seconds = At(1, 10f) });
            return world;
        }

        Entity Bare(EntityManager em, WildAnimalKind kind, Entity owner)
        {
            Entity e = em.CreateEntity(typeof(WildAnimal));
            em.SetComponentData(e, new WildAnimal { Kind = kind, Health = 8f, MaxHealth = 8f });
            Pets.Bond(em, e, owner, 1);
            return e;
        }

        /// <summary>Aceite 8.</summary>
        [Test]
        public void TheOwnerDies_ThePetGoesToThePartner_ElseTheEldestChild_ElseLeavesInThreeDays_NeverTheVillagesPet()
        {
            using var world = Bare(out EntityManager em);
            Entity owner = ColonySetup.SpawnVillager(em, "Dono", new int3(0, 5, 0), Profession.Worker, 1u);
            Entity partner = ColonySetup.SpawnVillager(em, "Par", new int3(2, 5, 0), Profession.Worker, 2u);
            int ownerId = em.GetComponentData<Hearth.Village.Villager>(owner).Id, partnerId = em.GetComponentData<Hearth.Village.Villager>(partner).Id;
            em.AddComponentData(owner, new Family { PartnerId = partnerId });
            em.AddComponentData(partner, new Family { PartnerId = ownerId });
            Entity pet = Bare(em, WildAnimalKind.Rabbit, owner);
            Lives.OnDeath(em, owner, "teste");
            em.DestroyEntity(owner);
            Assert.AreEqual(partnerId, em.GetComponentData<WildAnimal>(pet).KeeperId, "to the partner");

            // No partner: the eldest child without a pet.
            Entity mother = ColonySetup.SpawnVillager(em, "Mãe", new int3(4, 5, 0), Profession.Worker, 3u);
            int motherId = em.GetComponentData<Hearth.Village.Villager>(mother).Id;
            Entity elder = ColonySetup.SpawnVillager(em, "Mais velho", new int3(6, 5, 0), Profession.Worker, 4u);
            Entity younger = ColonySetup.SpawnVillager(em, "Mais novo", new int3(8, 5, 0), Profession.Worker, 5u);
            foreach (Entity c in new[] { elder, younger })
            {
                VillagerLife life = em.HasComponent<VillagerLife>(c) ? em.GetComponentData<VillagerLife>(c) : default;
                life.ParentA = motherId;
                if (em.HasComponent<VillagerLife>(c)) em.SetComponentData(c, life); else em.AddComponentData(c, life);
            }
            Bare(em, WildAnimalKind.Rabbit, elder); // the elder has one already
            Entity second = Bare(em, WildAnimalKind.Rabbit, mother);
            Pets.OwnerGone(em, mother);
            em.DestroyEntity(mother);
            Assert.AreEqual(em.GetComponentData<Hearth.Village.Villager>(younger).Id, em.GetComponentData<WildAnimal>(second).KeeperId, "the eldest without a pet");

            // Nobody: three days by the empty bed, then the wild; never the village's pet.
            Entity lonely = ColonySetup.SpawnVillager(em, "Só", new int3(10, 5, 0), Profession.Worker, 6u);
            Entity third = Bare(em, WildAnimalKind.Rabbit, lonely);
            Pets.OwnerGone(em, lonely);
            em.DestroyEntity(lonely);
            Assert.AreEqual(0, em.GetComponentData<WildAnimal>(third).KeeperId);
            Assert.IsTrue(em.GetComponentData<WildAnimal>(third).Tamed, "waiting");
            Pets.Day(em, 2);
            Pets.Day(em, 3);
            Assert.IsTrue(em.GetComponentData<WildAnimal>(third).Tamed, "two days: still waiting");
            Assert.AreEqual(2, em.GetComponentData<WildAnimal>(third).KeeperlessDays);
            Pets.Day(em, 4);
            Assert.IsFalse(em.GetComponentData<WildAnimal>(third).Tamed, "the third day: back to the wild");
            Assert.AreEqual(0, em.GetComponentData<WildAnimal>(third).Pet);
        }

        [Test]
        public void AnOwnerTakenByTheOrcs_AndBackWithinThreeDays_KeepsTheirPet()
        {
            using var world = Bare(out EntityManager em);
            Entity owner = ColonySetup.SpawnVillager(em, "Dono", new int3(0, 5, 0), Profession.Worker, 1u);
            Entity pet = Bare(em, WildAnimalKind.Rabbit, owner);
            em.AddComponentData(owner, new Captive());
            Pets.Day(em, 2);
            Pets.Day(em, 3);
            Assert.AreEqual(2, em.GetComponentData<WildAnimal>(pet).KeeperlessDays, "waiting for them");
            em.RemoveComponent<Captive>(owner);
            WildAnimal a = em.GetComponentData<WildAnimal>(pet);
            a.FedDay = 3;
            em.SetComponentData(pet, a);
            Pets.Day(em, 4);
            Assert.AreEqual(em.GetComponentData<Hearth.Village.Villager>(owner).Id, em.GetComponentData<WildAnimal>(pet).KeeperId, "back to them");
            Assert.AreEqual(0, em.GetComponentData<WildAnimal>(pet).KeeperlessDays);
        }

        // ------------------------------------------------------------------ a viagem (aceite 9)

        Entity Group(TravelErrand errand)
        {
            Entity g = _em.CreateEntity(typeof(TravelGroup));
            _em.SetComponentData(g, new TravelGroup { Errand = errand, Faction = TravelFaction.Village });
            return g;
        }

        /// <summary>Aceite 9.</summary>
        [Test]
        public void MovingToAPost_ThePetGoesAlongOnTheRoad_OnAnExpedition_ItStaysHome()
        {
            Hall();
            Entity owner = Person(new int3(24, Floor, 24));
            Entity pet = PetFor(owner, WildAnimalKind.Rabbit, Cell(25, 25));
            for (int i = 0; i < 8; i++) FaunaTick();
            // To a post (an errand-less move): on the road with them.
            Entity move = Group(TravelErrand.None);
            _em.AddComponentData(owner, new OnJourney { Group = move });
            _em.AddComponentData(owner, new Travelling { Group = move });
            for (int i = 0; i < 8; i++) FaunaTick();
            Assert.IsTrue(A(pet).Aboard, "on the road with its owner");
            Assert.AreEqual((byte)PetState.Aboard, A(pet).PetState);
            float3 before = A(pet).Position;
            for (int i = 0; i < 8; i++) FaunaTick();
            Assert.AreEqual(before, A(pet).Position, "off the world: not walking");
            // They come off the road at the far end: behind them, never inside them.
            VillagerBody b = _em.GetComponentData<VillagerBody>(owner);
            b.Position = Cell(40, 28);
            _em.SetComponentData(owner, b);
            _em.RemoveComponent<Travelling>(owner);
            _em.RemoveComponent<OnJourney>(owner);
            for (int i = 0; i < 8; i++) FaunaTick();
            Assert.IsFalse(A(pet).Aboard);
            float gap = math.distance(A(pet).Position.xz, b.Position.xz);
            Assert.Less(gap, 4f, "by its owner where they arrived");
            Assert.Greater(gap, 0.6f);

            // On an expedition: it stays home.
            float3 home = A(pet).Position;
            Entity trip = Group(TravelErrand.Expedition);
            _em.AddComponentData(owner, new OnJourney { Group = trip });
            _em.AddComponentData(owner, new Travelling { Group = trip });
            for (int i = 0; i < 8; i++) FaunaTick();
            Assert.IsFalse(A(pet).Aboard, "not on an expedition");
            Assert.AreEqual((byte)PetState.Home, A(pet).PetState, "it stays home");
            Assert.Less(math.distance(A(pet).Position.xz, home.xz), 3f);
        }

        // ------------------------------------------------------------------ o caçador (aceites 10 e o lobo)

        /// <summary>Aceite 10.</summary>
        [Test]
        public void TheTrappersRule_HasNoPetAnyMore()
        {
            CollectionAssert.AreEquivalent(new[] { "Release", "Meat" }, System.Enum.GetNames(typeof(CatchPolicy)));
        }

        [Test]
        public void TheTrappersWolf_IsAdoptedByTheTamingWay_UpToThree_AndIsNoGuardWolf()
        {
            Hall();
            Entity trapper = Person(new int3(20, Floor, 24), Profession.Trapper);
            Entity shepherd = Person(new int3(20, Floor, 28), Profession.Shepherd);
            Hearth.Village.Villager who = _em.GetComponentData<Hearth.Village.Villager>(trapper);
            Stock(Item.Meat, 3);
            Entity wolf = Wild(WildAnimalKind.Wolf, Cell(46, 30), FaunaRules.WolfHealth);
            Tick(2);
            Assert.AreEqual("caçador de nível 2", Pets.AdoptBlocked(_em, trapper, PetSpeciesId.Wolf, out _));
            Assert.AreEqual("só o caçador", Pets.AdoptBlocked(_em, shepherd, PetSpeciesId.Wolf, out _));
            who.Experience = 600;
            _em.SetComponentData(trapper, who);
            Assert.IsTrue(Pets.RequestAdopt(_em, trapper, PetSpeciesId.Wolf, out string why), why);
            bool taming = false;
            for (int i = 0; i < 1200 && !A(wolf).Tamed; i++)
            {
                FeedAndRest(trapper);
                FeedAndRest(shepherd);
                Tick();
                taming |= _em.GetComponentData<VillagerTask>(trapper).Kind == TaskKind.Tame;
            }
            Assert.IsTrue(taming, "by the taming way (TaskKind.Tame, meat in hand)");
            Assert.IsTrue(A(wolf).Tamed && A(wolf).Pet == (byte)PetSpeciesId.Wolf, "the trapper's wolf");
            Assert.IsFalse(GuardWolves.IsGuard(A(wolf)), "not a guard wolf");
            Assert.AreEqual(0, GuardWolves.Count(_em, who.Id), "not counted with the guards");
            PetFor(trapper, WildAnimalKind.Wolf, Cell(22, 24));
            PetFor(trapper, WildAnimalKind.Wolf, Cell(22, 26));
            Wild(WildAnimalKind.Wolf, Cell(44, 30), FaunaRules.WolfHealth);
            Assert.AreEqual(3, Pets.Count(_em, who.Id, PetSpeciesId.Wolf));
            Assert.AreEqual("já tem 3", Pets.AdoptBlocked(_em, trapper, PetSpeciesId.Wolf, out _), "three at most");
            // And a guard wolf stays a guard wolf.
            Entity guard = Wild(WildAnimalKind.Wolf, Cell(40, 20), FaunaRules.WolfHealth);
            WildAnimal g = A(guard);
            g.Tamed = true;
            _em.SetComponentData(guard, g);
            Assert.IsTrue(GuardWolves.IsGuard(A(guard)));
            Assert.IsFalse(Pets.IsPet(A(guard)));
        }

        float KillDistance(int wolves)
        {
            Hall();
            Entity trapper = Person(new int3(18, Floor, 24), Profession.Trapper);
            for (int k = 0; k < wolves; k++) PetFor(trapper, WildAnimalKind.Wolf, Cell(17, 22 + k * 2));
            float3 at = Cell(44, 24);
            Entity rabbit = Wild(WildAnimalKind.Rabbit, at);
            WildAnimal r = A(rabbit);
            r.Unafraid = true;
            _em.SetComponentData(rabbit, r);
            Tick(2);
            Assert.IsTrue(Hunting.Mark(_em, rabbit, true));
            float last = float.MaxValue;
            int most = 0;
            for (int i = 0; i < 600 && _em.Exists(rabbit) && A(rabbit).Health > 0f; i++)
            {
                FeedAndRest(trapper);
                Tick();
                last = math.distance(_em.GetComponentData<VillagerBody>(trapper).Position.xz, at.xz);
                most = math.max(most, Pets.HuntWolves(_em, trapper));
            }
            Assert.IsTrue(!_em.Exists(rabbit) || A(rabbit).Health <= 0f, "the hunt is done");
            Assert.AreEqual(wolves, most, "the wolves counted with them on the hunt");
            _world.Dispose();
            _world = null;
            return last;
        }

        [Test]
        public void TheHuntBonus_EachWolfAddsReachAndCutsTheAim_UpToThree_AndWithoutWolvesTheHuntIsAsBefore()
        {
            Assert.AreEqual(0f, PetRules.HuntReach(0));
            Assert.AreEqual(PetRules.HuntAim, PetRules.HuntAimSeconds(0), 1e-6f, "without wolves, as before");
            Assert.AreEqual(PetRules.HuntReachPerWolf, PetRules.HuntReach(1), 1e-6f);
            Assert.AreEqual(3 * PetRules.HuntReachPerWolf, PetRules.HuntReach(3), 1e-6f);
            Assert.AreEqual(PetRules.HuntReach(3), PetRules.HuntReach(5), 1e-6f, "three at most");
            Assert.AreEqual(PetRules.HuntAim * (1f - 3 * PetRules.HuntAimCutPerWolf), PetRules.HuntAimSeconds(4), 1e-6f);
            float alone = KillDistance(0);
            float pack = KillDistance(3);
            Assert.LessOrEqual(alone, Combat.BowReach + 0.5f, "alone: the bow's reach");
            Assert.Greater(pack, Combat.BowReach + 2f * PetRules.HuntReachPerWolf, "with three wolves: from further off");
        }

        [Test]
        public void TheTrappersWolves_GoAlongOnTheHunt_StayByThem_AndComeBackWithThem()
        {
            Hall();
            Entity trapper = Person(new int3(18, Floor, 24), Profession.Trapper);
            Entity a = PetFor(trapper, WildAnimalKind.Wolf, Cell(17, 22));
            Entity b = PetFor(trapper, WildAnimalKind.Wolf, Cell(17, 26));
            Entity rabbit = Wild(WildAnimalKind.Rabbit, Cell(44, 28));
            WildAnimal r = A(rabbit);
            r.Unafraid = true;
            _em.SetComponentData(rabbit, r);
            Tick(2);
            Assert.IsTrue(Hunting.Mark(_em, rabbit, true));
            bool hunted = false;
            int far = 0;
            for (int i = 0; i < 800 && (_em.Exists(rabbit) && A(rabbit).Health > 0f || i < 300); i++)
            {
                FeedAndRest(trapper);
                Tick();
                bool onHunt = _em.GetComponentData<VillagerTask>(trapper).Kind == TaskKind.Hunt;
                if (onHunt && i > 8)
                {
                    hunted |= A(a).PetState == (byte)PetState.Hunt && A(b).PetState == (byte)PetState.Hunt;
                    float3 at = _em.GetComponentData<VillagerBody>(trapper).Position;
                    foreach (Entity w in new[] { a, b })
                        if (math.distance(A(w).Position.xz, at.xz) > PetRules.HuntWolfNear + 2f) far++;
                }
            }
            Assert.IsTrue(hunted, "both on the hunt");
            Assert.Less(far, 20, "by the trapper all along");
            float3 home = _em.GetComponentData<VillagerBody>(trapper).Position;
            foreach (Entity w in new[] { a, b })
            {
                Assert.AreNotEqual((byte)PetState.Hunt, A(w).PetState, "the hunt over: a pet like any other");
                Assert.Less(math.distance(A(w).Position.xz, home.xz), PetRules.WorkWait + 4f, "and back with them");
            }
        }

        [Test]
        public void AWolfOnTheHunt_IsHurtFightingWhatBitesBack_AndMayDie()
        {
            Hall();
            Entity trapper = Person(new int3(20, Floor, 24), Profession.Trapper);
            Entity pet = PetFor(trapper, WildAnimalKind.Wolf, Cell(36, 24));
            Entity prey = Wild(WildAnimalKind.Wolf, Cell(37, 24), FaunaRules.WolfHealth);
            Tick(2);
            Assert.IsTrue(Hunting.Mark(_em, prey, true));
            bool hurt = false;
            for (int i = 0; i < 40 && _em.Exists(pet) && !hurt; i++)
            {
                FeedAndRest(trapper);
                Tick();
                hurt = _em.Exists(pet) && A(pet).Health < FaunaRules.WolfHealth;
            }
            Assert.IsTrue(hurt, "bitten by the wolf it fights");
            WildAnimal weak = A(pet);
            weak.Health = 0.4f;
            _em.SetComponentData(pet, weak);
            Entity another = Wild(WildAnimalKind.Wolf, weak.Position + new float3(0.6f, 0f, 0f), FaunaRules.WolfHealth);
            for (int i = 0; i < 40 && _em.Exists(pet); i++)
            {
                FeedAndRest(trapper);
                Tick();
                if (_em.Exists(another) && _em.Exists(pet))
                {
                    WildAnimal w = A(another);
                    w.Position = A(pet).Position + new float3(0.6f, 0f, 0f);
                    _em.SetComponentData(another, w);
                }
            }
            Assert.IsFalse(_em.Exists(pet), "it died");
            Assert.IsTrue(HasThought(trapper, ThoughtKind.LostAnAnimal, out _));
        }

        // ------------------------------------------------------------------ nomes (aceite 11)

        /// <summary>Aceite 11.</summary>
        [Test]
        public void ThirtyPets_ThirtyNames_NoneTwice()
        {
            using var world = Bare(out EntityManager em);
            var names = new HashSet<string>();
            for (int i = 0; i < PetRules.Names.Length; i++)
            {
                Entity v = ColonySetup.SpawnVillager(em, "V", new int3(i * 2, 5, 0), Profession.Worker, (uint)i + 1u);
                Entity pet = Bare(em, WildAnimalKind.Rabbit, v);
                Assert.IsTrue(names.Add(Pets.NameOf(em.GetComponentData<WildAnimal>(pet))), "never the same name while one is free");
            }
            Assert.AreEqual(PetRules.Names.Length, names.Count);
        }

        // ------------------------------------------------------------------ save (aceite 12)

        /// <summary>Aceite 12: adoção na segunda tentativa (a comida na mão), mascote com fome e fugindo,
        /// mascote sem dono no segundo dia, mascote na viagem com o dono, lobos na caça.</summary>
        [Test]
        public void Pets_RoundTrip_InEveryState()
        {
            string folder = Path.Combine(Path.GetTempPath(), "aconchego-pets-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                Hall();
                Entity adopter = Person(new int3(24, Floor, 24));
                Entity owner = Person(new int3(30, Floor, 24));
                Entity traveller = Person(new int3(34, Floor, 24));
                Entity trapper = Person(new int3(38, Floor, 24), Profession.Trapper);
                int adopterId = IdOf(adopter), ownerId = IdOf(owner), travellerId = IdOf(traveller), trapperId = IdOf(trapper);
                // Adoption at the second try, the turnip in hand.
                Entity rabbit = Wild(WildAnimalKind.Rabbit, Cell(26, 28));
                WildAnimal r = A(rabbit);
                r.Taming = true; r.AdoptBy = adopterId; r.AdoptTry = 1;
                _em.SetComponentData(rabbit, r);
                _em.SetComponentData(adopter, new Carrying { Item = Item.Turnip, Count = 1, UnitCost = 1f });
                // Hungry and fleeing.
                Entity fleeing = PetFor(owner, WildAnimalKind.Rabbit, Cell(31, 26));
                WildAnimal f = A(fleeing);
                f.PetState = (byte)PetState.Flee; f.FedDay = -2;
                _em.SetComponentData(fleeing, f);
                // Ownerless, the second day.
                Entity waiting = Wild(WildAnimalKind.Rabbit, Cell(40, 28));
                Pets.Bond(_em, waiting, owner, 1);
                WildAnimal wa = A(waiting);
                wa.KeeperId = 0; wa.KeeperlessDays = 2; wa.PetState = (byte)PetState.Home; wa.PetName = 20;
                _em.SetComponentData(waiting, wa);
                // On the road with its owner.
                Entity aboard = PetFor(traveller, WildAnimalKind.Rabbit, Cell(35, 25));
                WildAnimal ab = A(aboard);
                ab.Aboard = true; ab.PetState = (byte)PetState.Aboard;
                _em.SetComponentData(aboard, ab);
                // Two wolves on the hunt.
                Entity wolf = PetFor(trapper, WildAnimalKind.Wolf, Cell(39, 26));
                WildAnimal wo = A(wolf);
                wo.PetState = (byte)PetState.Hunt; wo.Health = 6f;
                _em.SetComponentData(wolf, wo);
                byte fleeingName = A(fleeing).PetName;
                GameSave.Save(_em, folder);
                _world.Dispose();
                _world = null;

                Systems();
                GameSave.ColonyDto dto = GameSave.BeginLoad(_em, folder);
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(_em, new int3(sx, -8, 1));
                Tick();
                GameSave.RestoreColony(_em, dto);

                var byKind = new Dictionary<string, WildAnimal>();
                using (var q = _em.CreateEntityQuery(typeof(WildAnimal)))
                using (var all = q.ToComponentDataArray<WildAnimal>(Allocator.Temp))
                    foreach (WildAnimal a in all)
                    {
                        if (a.AdoptBy == adopterId) byKind["adopting"] = a;
                        else if (a.Pet != 0 && a.KeeperId == ownerId) byKind["fleeing"] = a;
                        else if (a.Pet != 0 && a.KeeperId == 0) byKind["waiting"] = a;
                        else if (a.Pet != 0 && a.KeeperId == travellerId) byKind["aboard"] = a;
                        else if (a.Pet != 0 && a.KeeperId == trapperId) byKind["wolf"] = a;
                    }
                Assert.AreEqual(5, byKind.Count, "all of them back");
                Assert.IsTrue(byKind["adopting"].Taming && !byKind["adopting"].Tamed);
                Assert.AreEqual(1, byKind["adopting"].AdoptTry, "at the second try");
                Entity back = ColonyLog.Find(_em, adopterId);
                Assert.AreEqual(Item.Turnip, _em.GetComponentData<Carrying>(back).Item, "the food in hand");
                Assert.AreEqual((byte)PetState.Flee, byKind["fleeing"].PetState);
                Assert.AreEqual(-2, byKind["fleeing"].FedDay, "hungry");
                Assert.AreEqual(fleeingName, byKind["fleeing"].PetName);
                Assert.AreEqual(2, byKind["waiting"].KeeperlessDays, "the second day without an owner");
                Assert.IsTrue(byKind["waiting"].Tamed);
                Assert.IsTrue(byKind["aboard"].Aboard, "on the road");
                Assert.AreEqual((byte)PetState.Hunt, byKind["wolf"].PetState, "on the hunt");
                Assert.AreEqual(6f, byKind["wolf"].Health);
                Assert.AreEqual((byte)PetSpeciesId.Wolf, byKind["wolf"].Pet);

                // The waiting one leaves on its third day.
                Pets.Day(_em, 3);
                bool gone = true;
                using (var q = _em.CreateEntityQuery(typeof(WildAnimal)))
                using (var all = q.ToComponentDataArray<WildAnimal>(Allocator.Temp))
                    foreach (WildAnimal a in all) if (a.Tamed && a.Pet != 0 && a.KeeperId == 0) gone = false;
                Assert.IsTrue(gone, "the third day: gone");
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }

    /// <summary>Aceite 13: cem aldeões com cem mascotes, a conta do mascote (sem o passo da fauna, que é Burst e comum).</summary>
    public class PetPerformanceTests
    {
        [Test]
        public void AHundredPets_TheirStepUnderThreeTenthsOfAMillisecondAFrame()
        {
            using var world = new Unity.Entities.World("Pet performance");
            EntityManager em = world.EntityManager;
            world.CreateSystem<BlockRegistrySystem>();
            SystemHandle streaming = world.CreateSystem<SubchunkStreamingSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(em, config);
            Entity colony = Colony.Ensure(em);
            em.SetComponentData(colony, new WorldTime { Seconds = 400 });
            for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(em, new int3(sx, -8, 1));
            streaming.Update(world.Unmanaged);
            for (int i = 0; i < 100; i++)
            {
                float3 at = new float3(16.5f + i % 30, -124, 16.5f + i / 30 * 3);
                Entity v = ColonySetup.SpawnVillager(em, "V", (int3)math.floor(at), Profession.Worker, (uint)i + 1u);
                Entity e = em.CreateEntity(typeof(WildAnimal));
                em.SetComponentData(e, new WildAnimal { Kind = WildAnimalKind.Rabbit, Health = 8, MaxHealth = 8, Position = at + new float3(0, 0, 1.4f) });
                Pets.Bond(em, e, v, 1);
            }
            using var q = em.CreateEntityQuery(typeof(WildAnimal));
            using var entities = q.ToEntityArray(Allocator.TempJob);
            var sim = world.CreateSystemManaged<WildFaunaSystem>(); // only for its lookups
            var watch = new System.Diagnostics.Stopwatch();
            int frames = 240;
            for (int f = -60; f < frames; f++) // the first second warms up (the JIT), and is not counted
            {
                using var animals = q.ToComponentDataArray<WildAnimal>(Allocator.TempJob);
                VoxelReader reader = VoxelReader.Create(em);
                if (f >= 0) watch.Start();
                if ((f + 60) % 60 == 0) Pets.Think(em, entities, animals, 400 + f / 60.0, ref reader);
                Pets.Steer(entities, animals, sim.GetComponentLookup<VillagerBody>(true), sim.GetBufferLookup<PatrolStep>());
                watch.Stop();
                q.CopyFromComponentDataArray(animals);
            }
            double ms = watch.Elapsed.TotalMilliseconds / frames;
            UnityEngine.Debug.Log($"[Pets] 100 mascotes: {ms:0.000} ms por quadro");
            Assert.Less(ms, 0.3, "under three tenths of a millisecond a frame");
        }
    }
}
