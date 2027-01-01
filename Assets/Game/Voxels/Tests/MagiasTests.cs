using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Lair = Hearth.Voxels.Tests.DragonTests.Lair;
using Forest = Hearth.Voxels.Tests.AncientForestTests.Forest;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-13, lote 1: o nível que libera cada magia, a experiência por uso, os três modos, a
    /// reserva, o fogo perto da vila, o preparo interrompido e o save.</summary>
    public class MagiasTests
    {
        const int Floor = DragonTests.Floor;
        const float Dt = 0.25f;

        static uint s_held;
        [OneTimeSetUp] public void Open() { s_held = Spells.Held; Spells.Held = 0; }
        [OneTimeTearDown] public void Close() => Spells.Held = s_held;

        static Entity Mage(Lair lair, int3 at, int xp, float brasa = MageRules.MaxBrasa)
        {
            Entity v = lair.Villager(at);
            Hearth.Village.Villager who = lair.Em.GetComponentData<Hearth.Village.Villager>(v);
            who.Profession = Profession.FireMage;
            who.Experience = xp;
            WorkRules.SetOwn(ref who, WorkKind.Haul, false);
            WorkRules.SetOwn(ref who, WorkKind.Build, false);
            lair.Em.SetComponentData(v, who);
            lair.Em.AddComponentData(v, new FireMage { Brasa = brasa });
            Spells.SetBook(lair.Em, v, Spellbook.New);
            lair.Rest(v);
            return v;
        }

        static Entity Druid(Lair lair, int3 at, int xp, float vigor = 100f)
        {
            Entity v = lair.Villager(at);
            Druids.Make(lair.Em, v);
            SetXp(lair.Em, v, xp);
            Druid d = lair.Em.GetComponentData<Druid>(v);
            d.Vigor = vigor;
            lair.Em.SetComponentData(v, d);
            lair.Rest(v);
            return v;
        }

        static void SetXp(EntityManager em, Entity v, int xp)
        {
            Hearth.Village.Villager who = em.GetComponentData<Hearth.Village.Villager>(v);
            who.Experience = xp;
            em.SetComponentData(v, who);
        }

        static int Xp(EntityManager em, Entity v) => em.GetComponentData<Hearth.Village.Villager>(v).Experience;

        static Entity Orc(EntityManager em, int3 at, float health = 60f)
        {
            Entity e = em.CreateEntity(typeof(Raider));
            em.SetComponentData(e, new Raider { Kind = RaiderKind.Raider, State = RaiderState.Approach, Position = VillagerBody.Centre(at), Health = health, MaxHealth = health });
            return e;
        }

        static Entity Bear(EntityManager em, int3 at)
        {
            Entity e = em.CreateEntity(typeof(WildAnimal));
            float3 p = VillagerBody.Centre(at);
            em.SetComponentData(e, new WildAnimal { Kind = WildAnimalKind.Bear, State = WildAnimalState.Hunt, Position = p, Den = p, WanderTarget = p, Health = 24f, MaxHealth = 24f });
            return e;
        }

        static void Hold(Lair lair, Entity v, int3 at)
        {
            VillagerBody b = lair.Em.GetComponentData<VillagerBody>(v);
            b.Position = VillagerBody.Centre(at);
            lair.Em.SetComponentData(v, b);
            lair.Em.SetComponentData(v, new PathState());
            lair.Rest(v);
        }

        /// <summary>Anda o mundo até a condição, com ele descansado.</summary>
        static bool Until(Lair lair, Entity v, System.Func<bool> done, int ticks = 400)
        {
            for (int i = 0; i < ticks; i++)
            {
                if (done()) return true;
                lair.Rest(v);
                lair.Tick();
            }
            return done();
        }

        // ------------------------------------------------------------------ aceite 1 · os níveis

        /// <summary>A tabela da spec, escrita à parte: quem termina o rito só tem as do nível 1, e cada nível
        /// libera exatamente as dele.</summary>
        [Test]
        public void EachLevel_FreesExactlyTheSpellsOfTheTable()
        {
            using var lair = new Lair("Níveis");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Spell[][] druid =
            {
                new[] { Spell.Grow, Spell.Calm, Spell.WolfForm }, new[] { Spell.DeerForm, Spell.Roots }, new[] { Spell.OwlForm, Spell.Flock, Spell.Thorns },
                new[] { Spell.HealLand, Spell.BearForm, Spell.OakSkin }, new[] { Spell.SpiritPack, Spell.Tempest },
            };
            Spell[][] mage =
            {
                new[] { Spell.Fireball }, new[] { Spell.FireLance, Spell.EmberStep }, new[] { Spell.FireWall, Spell.AshAegis }, new[] { Spell.CoolLava, Spell.ForgeHeart }, new[] { Spell.CallLava, Spell.Phoenix },
            };
            Entity d = Druid(lair, new int3(20, Floor, 20), 0), m = Mage(lair, new int3(24, Floor, 20), 0);
            Assert.AreEqual(0, Xp(em, d), "quem termina o rito é Aprendiz");
            foreach ((Entity who, Spell[][] table) in new[] { (d, druid), (m, mage) })
            {
                var known = new HashSet<Spell>();
                for (int level = 0; level < TradeLevels.Count; level++)
                {
                    SetXp(em, who, TradeLevels.XpAt(level));
                    known.UnionWith(table[level]);
                    foreach (SpellDef s in Spells.All)
                        if (s.Trade == em.GetComponentData<Hearth.Village.Villager>(who).Profession)
                            Assert.AreEqual(known.Contains(s.Spell), Spells.Knows(em, who, s.Spell), $"{s.Name}, {TradeLevels.Name(level)}");
                }
            }
            // A especial do Mago pede ainda ter visto o dragão no ninho.
            Spellbook book = Spells.Book(em, m);
            book.SawNest = true;
            Spells.SetBook(em, m, book);
            Assert.IsTrue(Spells.Knows(em, m, Spell.CalmDragon));
            SetXp(em, m, TradeLevels.MasterAt - 1);
            Assert.IsFalse(Spells.Knows(em, m, Spell.CalmDragon), "e o nível de Mestre");
            // O que ainda não sabe não sai por ordem.
            SetXp(em, m, 0);
            Assert.IsFalse(FireMages.Order(em, m, MagePower.Wall, new int3(28, Floor, 20), Entity.Null, out string why));
            StringAssert.Contains(TradeLevels.Name(TradeLevels.Experienced), why);
        }

        [Test]
        public void TheStartingModes_AreTheOnesOfTheSpec()
        {
            Spellbook b = Spellbook.New;
            foreach (SpellDef s in Spells.All)
                Assert.AreEqual(s.Spell is Spell.Fireball or Spell.Grow or Spell.FireLance or Spell.EmberStep or Spell.Roots or Spell.OakSkin or Spell.AshAegis ? SpellMode.Auto : SpellMode.Command, b.Mode(s.Spell), s.Name);
            Assert.AreEqual(30f, b.Reserve, 1e-3f);
            foreach (SpellDef s in Spells.All)
                foreach (SpellMode mode in new[] { SpellMode.Off, SpellMode.Auto, SpellMode.Command })
                {
                    b.Set(s.Spell, mode);
                    Assert.AreEqual(mode, b.Mode(s.Spell));
                }
        }

        [Test]
        public void TheMageWhoReachesTheDragonInTheNest_HasSeenIt()
        {
            using var lair = new Lair("Viu");
            EntityManager em = lair.Em;
            Entity m = Mage(lair, new int3(36, Floor, 26), TradeLevels.MasterAt);
            Assert.IsFalse(Spells.Knows(em, m, Spell.CalmDragon));
            Hold(lair, m, new int3(36, Floor, 26));
            lair.Tick();
            Assert.IsTrue(Spells.Knows(em, m, Spell.CalmDragon), "viu o dragão dormindo");
        }

        // ------------------------------------------------------------------ aceite 2 · os modos e a reserva

        [Test]
        public void Automatic_FiresUntilTheReserve_OnCommandWaits_AndOffRefusesTheOrder()
        {
            using var lair = new Lair("Modos");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            var at = new int3(20, Floor, 24);
            Entity m = Mage(lair, at, 0, 60f), orc = Orc(em, new int3(26, Floor, 24), 1000f);
            Spells.SetMode(em, m, Spell.Fireball, SpellMode.Command);
            for (int i = 0; i < 12; i++) { Hold(lair, m, at); lair.Tick(); }
            Assert.AreEqual(1000f, em.GetComponentData<Raider>(orc).Health, 1e-3f, "sob comando, espera a ordem");

            Spells.SetMode(em, m, Spell.Fireball, SpellMode.Auto);
            for (int i = 0; i < 200; i++) { Hold(lair, m, at); lair.Tick(); }
            float left = em.GetComponentData<FireMage>(m).Brasa;
            Assert.GreaterOrEqual(left, Spells.StartReserve, "a reserva fica");
            Assert.Less(left, Spells.StartReserve + MageRules.BallCost, "e ele gastou até ela");
            Assert.AreEqual(1000f - 3 * MageRules.BallDamage, em.GetComponentData<Raider>(orc).Health, 1e-3f, "três bolas: 60, 52, 44, 36");
            Assert.GreaterOrEqual(Xp(em, m), 3 * 8, "cada bola ensina o que custa");
            Assert.LessOrEqual(Xp(em, m), 3 * 9, "e no máximo um ponto a mais, da Curiosidade");

            // Por ordem, a reserva não segura.
            Hold(lair, m, at);
            Assert.IsTrue(FireMages.Order(em, m, MagePower.Ball, new int3(26, Floor, 24), orc, out string why), why);
            Assert.IsTrue(Until(lair, m, () => em.GetComponentData<FireMage>(m).Brasa < Spells.StartReserve), "saiu por ordem abaixo da reserva");

            // Desativada, nem por ordem.
            Spells.SetMode(em, m, Spell.Fireball, SpellMode.Off);
            Assert.IsFalse(FireMages.Order(em, m, MagePower.Ball, new int3(26, Floor, 24), orc, out why));
            Spells.SetReserve(em, m, 0f);
            float health = em.GetComponentData<Raider>(orc).Health;
            for (int i = 0; i < 20; i++) { Hold(lair, m, at); lair.Tick(); }
            Assert.AreEqual(health, em.GetComponentData<Raider>(orc).Health, 1e-3f, "nem sozinha");
        }

        // ------------------------------------------------------------------ aceite 3 · o fogo perto da vila

        [Test]
        public void NoAutomaticFire_WithVillageWoodInTheArea_ButTheOrderGoes_AndShowsWhatBurns()
        {
            using var lair = new Lair("Madeira");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            var at = new int3(20, Floor, 24);
            var there = new int3(27, Floor, 24);
            Entity m = Mage(lair, at, TradeLevels.MasterAt), orc = Orc(em, there, 1000f);
            float3 from = VillagerBody.Centre(at);
            // Uma tábua a 3 do alvo: dentro da área com a folga (raio 1 e 2 de folga).
            VoxelWorldBootstrap.RequestEdit(em, there + new int3(3, 0, 0), BlockIds.Planks);
            lair.Tick();
            Assert.IsTrue(Spells.NearVillageWood(em, Spell.Fireball, from, there));
            for (int i = 0; i < 12; i++) { Hold(lair, m, at); lair.Tick(); }
            Assert.AreEqual(1000f, em.GetComponentData<Raider>(orc).Health, 1e-3f, "não atira perto da tábua");
            // A 4, já não toca.
            VoxelWorldBootstrap.RequestEdit(em, there + new int3(3, 0, 0), BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(em, there + new int3(4, 0, 0), BlockIds.Planks);
            lair.Tick();
            Assert.IsFalse(Spells.NearVillageWood(em, Spell.Fireball, from, there));
            // Árvore em pé não é madeira da vila.
            VoxelWorldBootstrap.RequestEdit(em, there + new int3(0, 0, 2), BlockIds.Log);
            lair.Tick();
            Assert.IsFalse(Spells.NearVillageWood(em, Spell.Fireball, from, there));
            // Uma peça de madeira conta; uma de pedra, não.
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Workbench, there + new int3(-1, 0, 2), 0, out Entity bench, built: true, check: false));
            Assert.IsTrue(Spells.NearVillageWood(em, Spell.Fireball, from, there), "a bancada");
            em.DestroyEntity(bench);

            // Por ordem, sai: o alvo mostra a tábua, e ela arde.
            var burns = new List<int3>();
            VoxelWorldBootstrap.RequestEdit(em, there + new int3(0, 0, 2), BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(em, there + new int3(1, 0, 0), BlockIds.Planks);
            lair.Tick();
            Spells.WillBurn(em, Spell.Fireball, from, there, burns);
            CollectionAssert.AreEqual(new[] { there + new int3(1, 0, 0) }, burns);
            Spells.SetMode(em, m, Spell.Fireball, SpellMode.Command);
            Hold(lair, m, at);
            float before = em.GetComponentData<Raider>(orc).Health; // uma bola automática pode ter saído com a tábua a 4
            Assert.IsTrue(FireMages.Order(em, m, MagePower.Ball, there, orc, out string why), why);
            Assert.IsTrue(Until(lair, m, () => em.GetComponentData<Raider>(orc).Health < before), "a ordem sai");
            lair.Tick(2);
            Assert.IsTrue(Lava.TryState(em, out LavaState s) && s.Burning.ContainsKey(there + new int3(1, 0, 0)), "a tábua arde");
        }

        /// <summary>O muro no automático: com três orcs vindo, longe da madeira e sem cortar ninguém da vila.</summary>
        [Test]
        public void TheWall_GoesUpByItselfAgainstThree_NotAgainstTwo_NorAcrossAFriend()
        {
            using var lair = new Lair("Muro");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            var at = new int3(20, Floor, 24);
            Entity m = Mage(lair, at, TradeLevels.ExperiencedAt);
            Spells.SetMode(em, m, Spell.Fireball, SpellMode.Off);
            foreach (Spell other in new[] { Spell.FireLance, Spell.EmberStep, Spell.AshAegis }) Spells.SetMode(em, m, other, SpellMode.Off);
            Spells.SetMode(em, m, Spell.FireWall, SpellMode.Auto);
            bool Burning() => em.HasBuffer<FireWallCell>(Colony.Ensure(em)) && em.GetBuffer<FireWallCell>(Colony.Ensure(em)).Length > 0;
            void Wait(int ticks) { for (int i = 0; i < ticks; i++) { Hold(lair, m, at); lair.Tick(); } }
            Orc(em, new int3(28, Floor, 23), 500f);
            Orc(em, new int3(28, Floor, 24), 500f);
            Wait(40);
            Assert.IsFalse(Burning(), "dois não bastam");
            Orc(em, new int3(28, Floor, 25), 500f);
            Entity friend = lair.Villager(new int3(27, Floor, 22));
            for (int i = 0; i < 40; i++) { Hold(lair, friend, new int3(27, Floor, 22)); Hold(lair, m, at); lair.Tick(); }
            Assert.IsFalse(Burning(), "não corta quem está do outro lado");
            em.DestroyEntity(friend);
            Wait(60);
            Assert.IsTrue(Burning(), "três, e ninguém no caminho");
            Assert.AreEqual(MageRules.MaxBrasa - MageRules.WallCost, em.GetComponentData<FireMage>(m).Brasa, 1e-2f);
        }

        // ------------------------------------------------------------------ lote 2 · a Lança e o Passo

        [Test]
        public void TheLance_GoesThroughTheWholeLine_StopsAtAWall_AndByItselfWaitsForTwo()
        {
            using var lair = new Lair("Lança");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            var at = new int3(20, Floor, 24);
            Entity m = Mage(lair, at, TradeLevels.PractitionerAt);
            Spells.SetMode(em, m, Spell.Fireball, SpellMode.Off);
            Spells.SetMode(em, m, Spell.EmberStep, SpellMode.Off);
            Spells.SetMode(em, m, Spell.FireLance, SpellMode.Command);
            Entity near = Orc(em, new int3(26, Floor, 24), 500f), far = Orc(em, new int3(32, Floor, 24), 500f);
            Entity side = Orc(em, new int3(28, Floor, 27), 500f), beyond = Orc(em, new int3(37, Floor, 24), 500f);
            float Health(Entity e) => em.GetComponentData<Raider>(e).Health;
            Hold(lair, m, at);
            Assert.IsTrue(FireMages.Order(em, m, MagePower.Lance, new int3(26, Floor, 24), near, out string why), why);
            Assert.IsTrue(Until(lair, m, () => Health(near) < 500f), "sai");
            Assert.AreEqual(491f, Health(near), 1e-3f, "peso 1,5: 9 de dano");
            Assert.AreEqual(491f, Health(far), 1e-3f, "e atravessa");
            Assert.AreEqual(500f, Health(side), 1e-3f, "não pega quem está fora da linha");
            Assert.AreEqual(500f, Health(beyond), 1e-3f, "nem a mais de 14");
            Assert.That(Xp(em, m) - TradeLevels.PractitionerAt, Is.InRange(15, 16));

            // Uma parede de pedra no meio: ela para ali.
            for (int y = 0; y < 3; y++) for (int z = 23; z <= 25; z++) VoxelWorldBootstrap.RequestEdit(em, new int3(29, Floor + y, z), BlockIds.StoneBrick);
            lair.Tick();
            FireSpells.Lance(em, m, VillagerBody.Centre(at), new int3(26, Floor, 24));
            Assert.AreEqual(482f, Health(near), 1e-3f);
            Assert.AreEqual(491f, Health(far), 1e-3f, "a parede protege quem está atrás");
            for (int y = 0; y < 3; y++) for (int z = 23; z <= 25; z++) VoxelWorldBootstrap.RequestEdit(em, new int3(29, Floor + y, z), BlockIds.Air);
            lair.Tick();

            // Sozinha: com um só na linha, não; com dois, sim; com uma tábua no caminho, não.
            float3 from = VillagerBody.Centre(at);
            Assert.IsTrue(FireSpells.BestLance(em, from, out _), "dois na linha");
            VoxelWorldBootstrap.RequestEdit(em, new int3(27, Floor + 3, 24), BlockIds.Planks);
            lair.Tick();
            Assert.IsFalse(FireSpells.BestLance(em, from, out _), "perto da madeira da vila, não");
            VoxelWorldBootstrap.RequestEdit(em, new int3(27, Floor + 3, 24), BlockIds.Air);
            lair.Tick();
            em.DestroyEntity(far);
            Assert.IsFalse(FireSpells.BestLance(em, from, out _), "um só não paga a lança");
        }

        /// <summary>Aceite 6: nunca dentro de bloco, na lava, alto demais ou atrás de parede fechada.</summary>
        [Test]
        public void TheEmberStep_LandsOnlyOnFreeGround_OnThisSideOfAWall_AndByItselfWhenSurrounded()
        {
            using var lair = new Lair("Passo");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            var at = new int3(24, Floor, 24);
            float3 from = VillagerBody.Centre(at);
            Entity m = Mage(lair, at, TradeLevels.PractitionerAt);
            Spells.SetMode(em, m, Spell.Fireball, SpellMode.Off);
            Spells.SetMode(em, m, Spell.FireLance, SpellMode.Off);
            var to = new int3(31, Floor, 24);
            Assert.IsNull(FireSpells.CannotStep(em, from, to));
            Assert.IsNotNull(FireSpells.CannotStep(em, from, new int3(34, Floor, 24)), "a 10, longe demais");
            Assert.IsNotNull(FireSpells.CannotStep(em, from, new int3(28, Floor - 1, 24)), "dentro do chão");
            Assert.IsNotNull(FireSpells.CannotStep(em, from, new int3(28, Floor + 2, 24)), "no ar");
            lair.Pool(new int3(27, Floor - 1, 28));
            Assert.IsNotNull(FireSpells.CannotStep(em, from, new int3(27, Floor, 28)), "na lava");
            // Uma parede fechada de ponta a ponta do chão do teste.
            for (int z = 16; z <= 31; z++) for (int y = 0; y < 6; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(28, Floor + y, z), BlockIds.StoneBrick);
            lair.Tick(2);
            Assert.IsNotNull(FireSpells.CannotStep(em, from, to), "atrás da parede, não");
            Assert.IsNotNull(FireSpells.CannotStep(em, from, new int3(28, Floor, 24)), "nem dentro dela");

            // Dois orcs em cima: ele sai sozinho, para longe deles.
            Hold(lair, m, at);
            Orc(em, new int3(25, Floor, 24), 500f);
            Orc(em, new int3(24, Floor, 25), 500f);
            float3 was = from;
            Assert.IsTrue(Until(lair, m, () => math.distance(em.GetComponentData<VillagerBody>(m).Position, was) > 3f, 40), "saiu do cerco");
            int3 feet = em.GetComponentData<VillagerBody>(m).Feet;
            VoxelReader w = VoxelReader.Create(em);
            Assert.IsTrue(Nav.IsStandable(ref w, feet), "em chão firme");
            Assert.Less(feet.x, 28, "do lado de cá da parede");
            Assert.AreEqual(MageRules.MaxBrasa - FireSpells.StepCost, em.GetComponentData<FireMage>(m).Brasa, 1e-2f);
        }

        // ------------------------------------------------------------------ lote 3 · o Druida que segura o ataque

        /// <summary>O passo que o sistema dos orcs daria neste quadro.</summary>
        static void Walk(EntityManager em, Entity orc, float x)
        {
            Raider r = em.GetComponentData<Raider>(orc);
            r.Position.x += x;
            em.SetComponentData(orc, r);
        }

        static Vector X(EntityManager em, Entity orc) => new Vector { At = em.GetComponentData<Raider>(orc).Position.x, Health = em.GetComponentData<Raider>(orc).Health };

        struct Vector { public float At, Health; }

        [Test]
        public void TheRoots_HoldTheBand_SlowTheChief_AndLetGo()
        {
            using var lair = new Lair("Raízes");
            lair.GameClock();
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), TradeLevels.PractitionerAt);
            float3 centre = VillagerBody.Centre(new int3(29, Floor, 24));
            Entity a = Orc(em, new int3(29, Floor, 24), 500f), b = Orc(em, new int3(29, Floor, 25), 500f), out1 = Orc(em, new int3(29, Floor, 28), 500f), chief = Orc(em, new int3(28, Floor, 24), 500f);
            Raider c = em.GetComponentData<Raider>(chief);
            c.Kind = RaiderKind.Chief;
            em.SetComponentData(chief, c);
            // Sozinha, com dois ou mais juntos.
            Assert.IsTrue(Until(lair, d, () => X(em, a).Health < 500f, 120), "sai sozinha");
            Assert.AreEqual(497f, X(em, a).Health, 1e-3f, "peso 0,5");
            Assert.AreEqual(497f, X(em, b).Health, 1e-3f);
            Assert.AreEqual(500f, X(em, out1).Health, 1e-3f, "fora do círculo");
            Spells.SetMode(em, d, Spell.Roots, SpellMode.Off);
            float at = X(em, a).At, chiefAt = X(em, chief).At, freeAt = X(em, out1).At;
            const int held = 12; // 3 dos 4 segundos
            for (int i = 0; i < held; i++)
            {
                foreach (Entity e in new[] { a, out1, chief }) Walk(em, e, 0.1f);
                lair.Tick();
            }
            Assert.AreEqual(at, X(em, a).At, 1e-3f, "preso no lugar");
            Assert.AreEqual(chiefAt + held * 0.1f * DruidSpells.RootsSlow, X(em, chief).At, 1e-2f, "o chefe só fica lento");
            Assert.AreEqual(freeAt + held * 0.1f, X(em, out1).At, 1e-2f);
            lair.Tick(6);
            Walk(em, a, 0.5f);
            lair.Tick();
            Assert.AreEqual(at + 0.5f, X(em, a).At, 1e-3f, "passados 4 segundos, solta");
            Assert.AreEqual(100f - DruidSpells.RootsCost, em.GetComponentData<Druid>(d).Vigor, 1e-2f);
        }

        [Test]
        public void TheFlock_BlindsAndSlowsOneEnemy_AndPecksIt()
        {
            using var lair = new Lair("Revoada");
            lair.GameClock();
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), TradeLevels.ExperiencedAt);
            Spells.SetMode(em, d, Spell.Roots, SpellMode.Off);
            Entity a = Orc(em, new int3(30, Floor, 24), 500f), b = Orc(em, new int3(30, Floor, 26), 500f);
            Assert.IsFalse(Druids.Order(em, d, DruidPower.Flock, Entity.Null, new int3(30, Floor, 24), out _), "pede um inimigo");
            Assert.IsTrue(Druids.Order(em, d, DruidPower.Flock, a, default, out string why), why);
            Assert.IsTrue(Until(lair, d, () => DruidSpells.Blind(em, a), 60));
            Assert.IsFalse(DruidSpells.Blind(em, b), "um alvo só");
            float at = X(em, a).At;
            for (int i = 0; i < 8; i++) { Walk(em, a, 0.1f); lair.Tick(); }
            Assert.AreEqual(at + 0.8f * DruidSpells.FlockPace, X(em, a).At, 1e-2f, "a 60% do passo");
            lair.Tick(20);
            Assert.IsFalse(DruidSpells.Blind(em, a), "6 segundos");
            Assert.AreEqual(500f - SpellTargets.Power * DruidSpells.FlockWeight * DruidSpells.FlockSeconds, X(em, a).Health, 0.5f);
            Assert.AreEqual(500f, X(em, b).Health, 1e-3f);
        }

        [Test]
        public void TheOakSkin_ProtectsTheWounded_DoesNotAddToTheStoneskin_AndIgnoresTheReserveWhenDying()
        {
            using var lair = new Lair("Pele de carvalho");
            lair.GameClock();
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), TradeLevels.SpecialistAt, 40f), friend = lair.Villager(new int3(24, Floor, 24));
            Spells.SetMode(em, d, Spell.Roots, SpellMode.Off);
            Orc(em, new int3(26, Floor, 24), 500f);
            void Wound(float health) { VillagerNeeds n = em.GetComponentData<VillagerNeeds>(friend); n.Health = health; em.SetComponentData(friend, n); Hold(lair, friend, new int3(24, Floor, 24)); }
            float3 from = em.GetComponentData<VillagerBody>(d).Position;
            Wound(0.8f);
            Assert.IsFalse(DruidSpells.BestOak(em, from, out _, out _), "são, não precisa");
            Wound(0.45f);
            Assert.IsTrue(DruidSpells.BestOak(em, from, out Entity who, out bool dying));
            Assert.AreEqual(friend, who);
            Assert.IsFalse(dying);
            Assert.IsFalse(Spells.AutoReady(em, d, Spell.OakSkin, lair.Now, dying), "40 de Vigor menos 25: abaixo da reserva");
            Wound(0.2f);
            Assert.IsTrue(DruidSpells.BestOak(em, from, out _, out dying) && dying);
            Assert.IsTrue(Spells.AutoReady(em, d, Spell.OakSkin, lair.Now, dying), "morrendo, a reserva não vale");
            Assert.IsTrue(Druids.Order(em, d, DruidPower.OakSkin, friend, default, out string why), why);
            Assert.IsTrue(Until(lair, d, () => DruidSpells.HasOak(em, friend), 60));
            Assert.AreEqual(DruidSpells.OakDefense, Alchemy.DefenseBonus(em, friend), 1e-4f);
            // O empurrão do dragão não o tira do que fazia.
            em.AddComponent<DragonShoved>(friend);
            lair.Tick();
            Assert.IsFalse(em.HasComponent<DragonShoved>(friend));
            lair.Tick((int)(DruidSpells.OakSeconds / Dt) + 2);
            Assert.IsFalse(DruidSpells.HasOak(em, friend), "30 segundos");
            Assert.AreEqual(0f, Alchemy.DefenseBonus(em, friend), 1e-4f);
        }

        [Test]
        public void TheThorns_BlockTheOrcs_HurtWhoTouches_GiveWay_AndBurnFaster()
        {
            using var lair = new Lair("Espinheiros");
            lair.GameClock();
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), TradeLevels.ExperiencedAt);
            Spells.SetMode(em, d, Spell.Roots, SpellMode.Off);
            Assert.IsTrue(Druids.Order(em, d, DruidPower.Thorns, Entity.Null, new int3(28, Floor, 24), out string why), why);
            Assert.IsTrue(Until(lair, d, () => DruidSpells.Thorns(em).Length > 0, 60));
            Assert.AreEqual(MageRules.WallLength, DruidSpells.Thorns(em).Length);
            lair.Tick();
            VoxelReader w = VoxelReader.Create(em);
            var cell = new int3(28, Floor, 24);
            Assert.IsTrue(Nav.IsStandable(ref w, cell), "a vila passa");
            w.Barred = true;
            Assert.IsTrue(w.IsFireWall(cell), "os orcs, não");
            // Quem encosta se fere, e a moita dele cede; a outra ponta fica.
            Entity orc = Orc(em, new int3(29, Floor, 24), 500f);
            lair.Tick(8);
            Assert.AreEqual(500f - SpellTargets.Power * DruidSpells.ThornWeight * 2f, X(em, orc).Health, 0.1f, "2 segundos encostado");
            float touched = 0f, far = 0f;
            foreach (ThornCell c in DruidSpells.Thorns(em)) { if (c.Cell.Equals(cell)) touched = c.Health; if (c.Cell.z == 27) far = c.Health; }
            Assert.AreEqual(SiegeRules.WoodSeconds - 2f, touched, 0.1f);
            Assert.AreEqual(SiegeRules.WoodSeconds, far, 1e-3f);
            // O fogo a come no dobro da pressa.
            Lava.TryState(em, out LavaState lava);
            lava.Burning[new int3(28, Floor - 1, 27)] = default;
            for (int i = 0; i < 30 && DruidSpells.Thorns(em).Length == MageRules.WallLength; i++) { lava.Burning[new int3(28, Floor - 1, 27)] = default; lair.Tick(); }
            Assert.Less(DruidSpells.Thorns(em).Length, MageRules.WallLength, "a que arde cai antes do prazo");
            lair.Tick((int)(DruidSpells.ThornSeconds / Dt));
            Assert.AreEqual(0, DruidSpells.Thorns(em).Length, "25 segundos");
        }

        // ------------------------------------------------------------------ lote 4 · Égide e Coração da forja

        [Test]
        public void TheAegis_StopsThreeShots_OrOneStone_OrLastsItsTime()
        {
            using var lair = new Lair("Égide");
            lair.GameClock();
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity m = Mage(lair, new int3(20, Floor, 24), TradeLevels.ExperiencedAt), friend = lair.Villager(new int3(24, Floor, 24));
            float3 At() => em.GetComponentData<VillagerBody>(friend).Position;
            Assert.IsFalse(FireMages.Order(em, m, MagePower.Aegis, default, Entity.Null, out _), "pede alguém");
            Assert.IsTrue(FireMages.Order(em, m, MagePower.Aegis, new int3(24, Floor, 24), friend, out string why), why);
            Assert.IsTrue(Until(lair, m, () => em.HasComponent<AshAegis>(friend), 60));
            Assert.IsFalse(FireSpells.AegisStops(em, At() + new float3(4f, 0f, 0f), false), "longe dela, passa");
            for (int left = 2; left >= 0; left--)
            {
                Assert.IsTrue(FireSpells.AegisStops(em, At(), false));
                Assert.AreEqual(left, em.GetComponentData<AshAegis>(friend).Charges);
            }
            Assert.IsFalse(FireSpells.AegisStops(em, At(), false), "o quarto tiro passa");
            lair.Tick();
            Assert.IsFalse(em.HasComponent<AshAegis>(friend));
            FireSpells.Aegis(em, friend, lair.Now);
            Assert.IsTrue(FireSpells.AegisStops(em, At(), true));
            Assert.AreEqual(0, em.GetComponentData<AshAegis>(friend).Charges, "a pedra gasta as três");
            FireSpells.Aegis(em, friend, lair.Now);
            lair.Tick((int)(FireSpells.AegisSeconds / Dt) - 2);
            Assert.IsTrue(em.HasComponent<AshAegis>(friend));
            lair.Tick(4);
            Assert.IsFalse(em.HasComponent<AshAegis>(friend), "15 segundos");
        }

        [Test]
        public void TheForgeHeart_IsFaster_AndPaysHalfTheFuel_ForFourHours()
        {
            using var lair = new Lair("Coração da forja");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity m = Mage(lair, new int3(20, Floor, 24), TradeLevels.SpecialistAt);
            var at = new int3(26, Floor, 24);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Smelter, at, 0, out Entity smelter, built: true, check: false));
            lair.Tick();
            int bar = System.Array.FindIndex(Recipes.All, x => x.Station == PartKind.Smelter && x.In2 == Item.Coal && x.N2 == 1);
            RecipeDef Here() => Heat.AtStation(em, smelter, Recipes.All[bar]);
            Assert.AreEqual(1, Here().N2);
            Assert.AreEqual(0f, FireSpells.Faster(em, smelter));
            Assert.IsFalse(FireMages.Order(em, m, MagePower.Heart, new int3(22, Floor, 28), Entity.Null, out _), "pede uma forja");
            Assert.IsTrue(FireMages.Order(em, m, MagePower.Heart, at, Entity.Null, out string why), why);
            Assert.IsTrue(Until(lair, m, () => em.HasComponent<ForgeHeart>(smelter), 120));
            Assert.AreEqual(0.3f, FireSpells.Faster(em, smelter), 1e-4f);
            int paid = 0;
            for (int i = 0; i < 6; i++) { paid += Here().N2; FireSpells.Made(em, smelter); }
            Assert.AreEqual(3, paid, "seis barras, três carvões");
            Assert.AreEqual(Recipes.All[bar].N1, Here().N1, "o minério é o mesmo");
            lair.Advance(4.0 * WorldTime.DayLength / 24.0);
            lair.Tick();
            Assert.IsFalse(em.HasComponent<ForgeHeart>(smelter), "4 horas");
            Assert.AreEqual(1, Here().N2);
        }

        // ------------------------------------------------------------------ lote 5 · Alcateia e Tempestade

        [Test]
        public void ThePack_RunsToTheEnemy_BitesIt_FallsToIt_AndIsNotAnAnimal()
        {
            using var lair = new Lair("Alcateia");
            lair.GameClock();
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), TradeLevels.MasterAt);
            Spells.SetMode(em, d, Spell.Roots, SpellMode.Off);
            Entity orc = Orc(em, new int3(34, Floor, 24), 500f);
            using var wolves = em.CreateEntityQuery(typeof(SpiritWolf));
            using var animals = em.CreateEntityQuery(typeof(WildAnimal));
            int before = animals.CalculateEntityCount();
            Assert.IsTrue(Druids.Order(em, d, DruidPower.Pack, Entity.Null, new int3(23, Floor, 24), out string why), why);
            Assert.IsTrue(Until(lair, d, () => !wolves.IsEmpty, 80));
            Assert.AreEqual(3, wolves.CalculateEntityCount());
            Assert.AreEqual(before, animals.CalculateEntityCount(), "não é bicho do mundo");
            Assert.IsTrue(Until(lair, d, () => X(em, orc).Health < 490f, 80), "chegam e mordem");
            Assert.IsTrue(WildSpells.Holds(em, orc, out _, out _), "o orc para e luta com eles");
            lair.Tick(6);
            using (var pack = wolves.ToComponentDataArray<SpiritWolf>(Allocator.Temp))
                for (int i = 0; i < pack.Length; i++)
                    for (int j = i + 1; j < pack.Length; j++) Assert.Greater(math.distance(pack[i].Position, pack[j].Position), 1.2f, "cada um no seu lado");
            Assert.IsTrue(Until(lair, d, () => wolves.CalculateEntityCount() < 3, 200), "quem apanha cai");
            em.DestroyEntity(orc);
            lair.Tick((int)(WildSpells.PackSeconds / Dt));
            Assert.IsTrue(wolves.IsEmpty, "45 segundos");
        }

        [Test]
        public void TheStorm_MarksThenStrikes_EightTimes_AndPutsOutFire()
        {
            using var lair = new Lair("Tempestade");
            lair.GameClock();
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), TradeLevels.MasterAt), friend = lair.Villager(new int3(32, Floor, 25));
            Spells.SetMode(em, d, Spell.Roots, SpellMode.Off);
            Entity orc = Orc(em, new int3(32, Floor, 24), 500f), outside = Orc(em, new int3(44, Floor, 24), 500f);
            float was = em.GetComponentData<VillagerNeeds>(friend).Health;
            Lava.TryState(em, out LavaState lava);
            var fire = new int3(30, Floor - 1, 22);
            Assert.IsTrue(Druids.Order(em, d, DruidPower.Storm, Entity.Null, new int3(32, Floor, 24), out string why), why);
            using var clouds = em.CreateEntityQuery(typeof(StormCloud));
            Assert.IsTrue(Until(lair, d, () => !clouds.IsEmpty, 100));
            lava.Burning[fire] = new LavaBurning { Voxel = fire, Until = 1e9 };
            Assert.AreEqual(500f, X(em, orc).Health, "primeiro a marca");
            // Quem sai da marca não leva.
            Walk(em, orc, 4f);
            lair.Tick(4);
            Assert.AreEqual(500f, X(em, orc).Health, 1e-3f, "saiu a tempo");
            Assert.IsFalse(lava.Burning.ContainsKey(fire), "a chuva apaga");
            lair.Tick(60);
            Assert.IsTrue(clouds.IsEmpty, "12 segundos");
            Assert.AreEqual(500f - 7f * SpellTargets.Power * WildSpells.StormWeight, X(em, orc).Health, 0.1f, "os outros sete raios");
            Assert.AreEqual(500f, X(em, outside).Health, 1e-3f);
            Assert.GreaterOrEqual(em.GetComponentData<VillagerNeeds>(friend).Health, was - 0.05f, "aliado não leva raio");
        }

        // ------------------------------------------------------------------ lote 4 · o Voo da Fênix

        /// <summary>Aceite 8: fere só inimigo, na faixa de 24 por 4; cura só a vila, onde o jogador escolheu.</summary>
        [Test]
        public void ThePhoenix_BurnsTheLine_AndHealsTheVillage_WhereSheRests()
        {
            using var lair = new Lair("Fênix");
            lair.GameClock();
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            var at = new int3(18, Floor, 24);
            Entity m = Mage(lair, at, TradeLevels.MasterAt);
            foreach (Spell s in new[] { Spell.Fireball, Spell.FireLance, Spell.EmberStep, Spell.AshAegis }) Spells.SetMode(em, m, s, SpellMode.Off);
            Entity near = Orc(em, new int3(24, Floor, 25), 500f), far = Orc(em, new int3(41, Floor, 23), 500f), side = Orc(em, new int3(30, Floor, 28), 500f), beyond = Orc(em, new int3(46, Floor, 24), 500f);
            Entity inLine = lair.Villager(new int3(28, Floor, 24)), resting = lair.Villager(new int3(22, Floor, 29));
            void Health(Entity v, float h) { VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v); n.Health = h; em.SetComponentData(v, n); }
            float Of(Entity v) => em.GetComponentData<VillagerNeeds>(v).Health;
            Hold(lair, m, at);
            Assert.IsTrue(FireSpells.BestPhoenix(em, VillagerBody.Centre(at), out _, out _, out _) == false, "sozinha, só com quatro");
            FireSpells.SetRest(em, m, new int3(22, Floor, 29));
            Assert.IsTrue(FireMages.Order(em, m, MagePower.Phoenix, new int3(30, Floor, 24), Entity.Null, out string why), why);
            Health(inLine, 0.5f);
            Assert.IsTrue(Until(lair, m, () => X(em, near).Health < 500f, 60));
            Assert.Greater(Of(inLine), 0.45f, "aliado na faixa não se queima");
            Hold(lair, inLine, new int3(28, Floor, 24));
            Health(inLine, 0.5f);
            Assert.AreEqual(488f, X(em, near).Health, 0.6f, "peso 2");
            Assert.AreEqual(488f, X(em, far).Health, 0.6f);
            Assert.AreEqual(500f, X(em, side).Health, 1e-3f, "fora da faixa");
            Assert.AreEqual(500f, X(em, beyond).Health, 1e-3f, "além de 24");
            for (int i = 0; i < 60; i++)
            {
                Hold(lair, resting, new int3(22, Floor, 29));
                Hold(lair, inLine, new int3(28, Floor, 24));
                if (i < 18) Health(resting, 0.4f);
                lair.Tick();
            }
            Assert.AreEqual(488f - SpellTargets.Power * FireSpells.PhoenixBurn * FireSpells.PhoenixBurnSeconds, X(em, near).Health, 0.6f, "e queima por 4 segundos");
            Assert.That(Of(resting), Is.InRange(0.66f, 0.74f), "30% em 6 segundos");
            Assert.Less(Of(inLine), 0.56f, "longe de onde ela se desfaz, nada");
        }

        [Test]
        public void SaveAndLoad_KeepTheThornsAndTheOakSkin()
        {
            string json;
            int id;
            double until;
            using (var lair = new Lair("Antes, as que ficam"))
            {
                lair.Dragon.Enabled = false;
                EntityManager em = lair.Em;
                Entity d = Druid(lair, new int3(20, Floor, 24), TradeLevels.SpecialistAt);
                id = em.GetComponentData<Hearth.Village.Villager>(d).Id;
                DruidSpells.Cast(em, d, Spell.OakSkin, d, default, default, lair.Now);
                DruidSpells.Cast(em, d, Spell.Thorns, Entity.Null, new int3(28, Floor, 24), default, lair.Now);
                until = em.GetComponentData<OakSkin>(d).Until;
                FireSpells.Aegis(em, d, lair.Now);
                Assert.IsTrue(FireSpells.AegisStops(em, em.GetComponentData<VillagerBody>(d).Position, false));
                WildSpells.Pack(em, d, new int3(23, Floor, 24), lair.Now);
                WildSpells.Storm(em, d, VillagerBody.Centre(new int3(30, Floor, 24)), lair.Now);
                json = UnityEngine.JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Lair("Depois, as que ficam");
            after.Dragon.Enabled = false;
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Assert.AreEqual(until, r.GetComponentData<OakSkin>(ColonyLog.Find(r, id)).Until, 1e-6);
            Assert.AreEqual(MageRules.WallLength, DruidSpells.Thorns(r).Length);
            Assert.AreEqual(SiegeRules.WoodSeconds, DruidSpells.Thorns(r)[3].Health, 1e-3f);
            Assert.AreEqual(2, r.GetComponentData<AshAegis>(ColonyLog.Find(r, id)).Charges);
            using var wolves = r.CreateEntityQuery(typeof(SpiritWolf));
            Assert.AreEqual(3, wolves.CalculateEntityCount());
            using var clouds = r.CreateEntityQuery(typeof(StormCloud));
            Assert.AreEqual(ColonyLog.Find(r, id), clouds.GetSingleton<StormCloud>().By);
        }

        // ------------------------------------------------------------------ a experiência e o preparo

        [Test]
        public void TheOrder_TakesItsTime_ThenSpendsAndTeaches_AndWhatMissesTeachesAQuarter()
        {
            using var lair = new Lair("Preparo");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            var at = new int3(20, Floor, 24);
            Entity d = Druid(lair, at, 0), bear = Bear(em, new int3(23, Floor, 24));
            Assert.IsTrue(Druids.Order(em, d, DruidPower.Calm, bear, default, out string why), why);
            Assert.IsTrue(Until(lair, d, () => em.HasComponent<SpellCasting>(d)), "começa o preparo");
            Assert.AreEqual(100f, em.GetComponentData<Druid>(d).Vigor, 1e-3f, "o Vigor só sai no fim");
            int ticks = 0;
            Assert.IsTrue(Until(lair, d, () => { ticks++; return !em.HasComponent<SpellCasting>(d); }));
            Assert.AreEqual(Spells.Def(Spell.Calm).Prep, ticks * Dt, 2 * Dt, "dois segundos");
            Assert.IsTrue(Druids.Calmed(em.GetComponentData<WildAnimal>(bear), lair.Now), "acalmado");
            Assert.AreEqual(100f - ForestRules.CalmCost, em.GetComponentData<Druid>(d).Vigor, 1e-3f);
            int learned = Xp(em, d);
            Assert.That(learned, Is.InRange(20, 21), "o que custou");

            // O bicho some no meio do preparo: gasta igual e ensina um quarto.
            Entity other = Bear(em, new int3(23, Floor, 25));
            Assert.IsTrue(Druids.Order(em, d, DruidPower.Calm, other, default, out why), why);
            Assert.IsTrue(Until(lair, d, () => em.HasComponent<SpellCasting>(d)));
            em.DestroyEntity(other);
            Assert.IsTrue(Until(lair, d, () => !em.HasComponent<SpellCasting>(d)));
            Assert.AreEqual(100f - 2 * ForestRules.CalmCost, em.GetComponentData<Druid>(d).Vigor, 1e-3f);
            Assert.That(Xp(em, d) - learned, Is.InRange(5, 6), "um quarto");

            // Sem alvo, a ordem é recusada e nada sai.
            Assert.IsFalse(Druids.Order(em, d, DruidPower.Calm, Entity.Null, default, out _));
        }

        [Test]
        public void WhoFallsWhilePreparing_LosesTheSpellAndHalfTheCost()
        {
            using var lair = new Lair("Interrompido");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), 0), bear = Bear(em, new int3(23, Floor, 24));
            Assert.IsTrue(Druids.Order(em, d, DruidPower.Calm, bear, default, out string why), why);
            Assert.IsTrue(Until(lair, d, () => em.HasComponent<SpellCasting>(d)));
            em.AddComponentData(d, new KnockedOut { DiesAt = double.MaxValue });
            lair.Tick(3);
            Assert.IsFalse(em.HasComponent<SpellCasting>(d), "perdeu a magia");
            Assert.AreEqual(100f - ForestRules.CalmCost * 0.5f, em.GetComponentData<Druid>(d).Vigor, 1e-3f, "e metade do custo");
            Assert.IsFalse(Druids.Calmed(em.GetComponentData<WildAnimal>(bear), lair.Now));
            Assert.AreEqual(0, Xp(em, d), "sem aprender nada");
        }

        [Test]
        public void TheFormsTeachByTheHour_OnlyFightingOrTravelling()
        {
            using var lair = new Lair("Formas");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), 0);
            Druids.Become(em, d, DruidForm.Wolf);
            em.SetComponentData(d, new VillagerTask());
            Druids.Tick(em, d, 2f, false);
            Assert.AreEqual(0, Xp(em, d), "parado, não aprende");
            em.SetComponentData(d, new VillagerTask { Kind = TaskKind.Defend });
            for (int i = 0; i < 20; i++) Druids.Tick(em, d, 0.1f, false);
            Assert.That(Xp(em, d), Is.InRange(9, 20), "duas horas de luta: 10, com a Curiosidade por cima");
        }

        /// <summary>No ataque, a forma mais forte das que estão no automático; passado o ataque, gente de novo.</summary>
        [Test]
        public void UnderAttack_TheStrongestAutomaticForm_AndAfterwardsAPersonAgain()
        {
            using var lair = new Lair("Automáticas");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), TradeLevels.SpecialistAt);
            Spells.SetMode(em, d, Spell.WolfForm, SpellMode.Auto);
            Spells.SetMode(em, d, Spell.BearForm, SpellMode.Auto);
            Entity orc = Orc(em, new int3(44, Floor, 18), 500f);
            Assert.IsTrue(Until(lair, d, () => em.GetComponentData<Druid>(d).Form != DruidForm.Human, 80), "vira bicho");
            Assert.AreEqual(DruidForm.Bear, em.GetComponentData<Druid>(d).Form, "o urso, não o lobo");
            em.DestroyEntity(orc);
            Assert.IsTrue(Until(lair, d, () => em.GetComponentData<Druid>(d).Form == DruidForm.Human, 80), "passou: volta a ser gente");
            // Por ordem, ele fica na forma.
            Assert.IsTrue(Druids.Order(em, d, DruidPower.Wolf, Entity.Null, default, out string why), why);
            Assert.IsTrue(Until(lair, d, () => em.GetComponentData<Druid>(d).Form == DruidForm.Wolf, 80));
            lair.Tick(20);
            Assert.AreEqual(DruidForm.Wolf, em.GetComponentData<Druid>(d).Form);
        }

        [Test]
        public void TheBeastOnSomeone_IsCalmedByItself()
        {
            using var lair = new Lair("Fera");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity d = Druid(lair, new int3(20, Floor, 24), 0), bear = Bear(em, new int3(23, Floor, 24));
            Spells.SetMode(em, d, Spell.Calm, SpellMode.Auto);
            Assert.IsTrue(Until(lair, d, () => Druids.Calmed(em.GetComponentData<WildAnimal>(bear), lair.Now), 120));
            Assert.AreEqual(100f - ForestRules.CalmCost, em.GetComponentData<Druid>(d).Vigor, 1e-3f, "uma vez só");
        }

        /// <summary>O bicho acalmado para, vira e só então sai; o lobo escolhido para domar vem até o Druida e espera.</summary>
        [Test]
        public void TheCalmedBeast_StopsTurnsAndLeaves_AndTheWolfToTameComesAndWaits()
        {
            using var lair = new Lair("Sai");
            lair.GameClock();
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            em.AddComponentData(Colony.Ensure(em), new ColonyBanner { Cell = new int3(17, Floor, 30) }); // sem ela a fauna não anda
            var fauna = lair.World.CreateSystemManaged<WildFaunaSystem>();
            var at = new int3(24, Floor, 24);
            Entity d = Druid(lair, at, 0);
            Entity Wolf(int3 cell, bool taming)
            {
                Entity e = em.CreateEntity(typeof(WildAnimal));
                float3 p = VillagerBody.Centre(cell);
                em.SetComponentData(e, new WildAnimal { Kind = WildAnimalKind.Wolf, State = WildAnimalState.Hunt, Position = p, Den = p, WanderTarget = p, Heading = -math.PI / 2f, Health = 30f, MaxHealth = 30f, Taming = taming });
                return e;
            }
            float3 centre = VillagerBody.Centre(at);
            void Run(Entity e, float seconds, System.Action<WildAnimal> look = null)
            {
                for (float t = 0f; t < seconds; t += Dt)
                {
                    Hold(lair, d, at);
                    em.SetComponentData(d, new VillagerTask { Kind = TaskKind.Wander, Timer = 9999f });
                    fauna.Update();
                    lair.Tick();
                    if (em.Exists(e)) look?.Invoke(em.GetComponentData<WildAnimal>(e));
                }
            }

            Entity leaving = Wolf(new int3(28, Floor, 24), taming: false);
            float3 was = em.GetComponentData<WildAnimal>(leaving).Position;
            Druids.Calm(em, leaving, lair.Now, centre);
            Run(leaving, 1f, a => Assert.Less(math.distance(a.Position, was), 0.1f, "primeiro, parado"));
            Run(leaving, 6f);
            WildAnimal gone = em.GetComponentData<WildAnimal>(leaving);
            Assert.Greater(math.distance(gone.Position, centre), math.distance(was, centre) + 1.5f, "foi embora");
            Assert.Greater(math.sin(gone.Heading), 0.5f, "de costas para ele");
            em.DestroyEntity(leaving);

            Entity tame = Wolf(new int3(33, Floor, 24), taming: true);
            Druids.Calm(em, tame, lair.Now, centre);
            Run(tame, 10f);
            Assert.AreEqual(3.8f, math.distance(em.GetComponentData<WildAnimal>(tame).Position.xz, centre.xz), 1f, "chega perto e espera");
        }

        // ------------------------------------------------------------------ o save

        [Test]
        public void SaveAndLoad_KeepModesReserveRechargeAndTheSpecial_AndAnUnfinishedSpellCostsNothing()
        {
            string json;
            int mageId, druidId;
            double again;
            using (var lair = new Lair("Antes"))
            {
                lair.Dragon.Enabled = false;
                EntityManager em = lair.Em;
                Entity m = Mage(lair, new int3(20, Floor, 24), TradeLevels.MasterAt, 70f), d = Druid(lair, new int3(22, Floor, 24), 250, 80f);
                Spells.SetMode(em, m, Spell.Fireball, SpellMode.Off);
                Spells.SetMode(em, m, Spell.CoolLava, SpellMode.Auto);
                Spells.SetReserve(em, m, 60f);
                Spellbook book = Spells.Book(em, m);
                book.SawNest = true;
                book.Practice = 0.5f;
                Spells.SetBook(em, m, book);
                again = lair.Now + 1234.0;
                Spells.SetRecharge(em, m, Spell.CalmDragon, again);
                mageId = em.GetComponentData<Hearth.Village.Villager>(m).Id;
                druidId = em.GetComponentData<Hearth.Village.Villager>(d).Id;
                Entity bear = Bear(em, new int3(25, Floor, 24));
                Assert.IsTrue(Druids.Order(em, d, DruidPower.Calm, bear, default, out string why), why);
                Assert.IsTrue(Until(lair, d, () => em.HasComponent<SpellCasting>(d)), "no meio do preparo");
                json = UnityEngine.JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Lair("Depois");
            after.Dragon.Enabled = false;
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Entity mage = ColonyLog.Find(r, mageId), druid = ColonyLog.Find(r, druidId);
            Assert.AreEqual(SpellMode.Off, Spells.Mode(r, mage, Spell.Fireball));
            Assert.AreEqual(SpellMode.Auto, Spells.Mode(r, mage, Spell.CoolLava));
            Assert.AreEqual(SpellMode.Command, Spells.Mode(r, mage, Spell.FireWall));
            Spellbook back = Spells.Book(r, mage);
            Assert.AreEqual(60f, back.Reserve, 1e-3f);
            Assert.AreEqual(0.5f, back.Practice, 1e-3f);
            Assert.IsTrue(Spells.Knows(r, mage, Spell.CalmDragon), "a especial liberada");
            Assert.AreEqual(again, r.GetBuffer<SpellRecharge>(mage)[0].Until, 1e-6);
            Assert.AreEqual(70f, r.GetComponentData<FireMage>(mage).Brasa, 1e-3f);
            Assert.IsFalse(r.HasComponent<SpellCasting>(druid), "a magia no meio foi cancelada");
            Assert.AreEqual(80f, r.GetComponentData<Druid>(druid).Vigor, 1e-3f, "sem gastar");
            Assert.AreEqual(250, Xp(r, druid));
        }
    }
}
