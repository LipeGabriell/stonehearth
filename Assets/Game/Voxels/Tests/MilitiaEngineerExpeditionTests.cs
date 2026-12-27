using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>H2-6 · milícia, engenheiro e expedição (aceites das três partes). A milícia e o
    /// engenheiro num salão cavado na rocha (x 16..47, z 16..31); a expedição no mundo de viagem de BASE-2.</summary>
    public class MilitiaEngineerExpeditionTests
    {
        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        static readonly int3 Banner = new int3(24, Floor, 24);
        const float Dt = 0.25f;

        sealed class Hall : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            readonly MechanicsSystem _mechanics;
            public readonly RaidSystem Raids;
            public Entity Pile;

            public Hall(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                Villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(4, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                Em.AddComponentData(colony, new ColonyBanner { Cell = Banner });
                Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Peaceful }); // sem acampamento: só os orcs do teste
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, -8, 1));
                Tick();
                for (int x = HallMin.x; x <= HallMax.x; x++)
                for (int y = HallMin.y; y <= HallMax.y; y++)
                for (int z = HallMin.z; z <= HallMax.z; z++)
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                Tick();
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                Em.SetComponentData(colony, new WorldTime { Seconds = 2 * (double)WorldTime.DayLength + 10f * WorldTime.DayLength / 24f });
                Raids = World.CreateSystemManaged<RaidSystem>();
            }

            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _construction.Update();
                    _stock.Update();
                    Villagers.Update();
                    _edit.Update(World.Unmanaged);
                    _mechanics.Update();
                    Raids?.Update();
                }
            }

            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);
            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public void SetNow(double seconds)
            {
                Entity colony = Colony.Ensure(Em);
                WorldTime t = Em.GetComponentData<WorldTime>(colony);
                t.Seconds = seconds;
                Em.SetComponentData(colony, t);
            }

            public Entity Villager(int3 feet, Profession p = Profession.Worker)
            {
                Entity v = ColonySetup.SpawnVillager(Em, "Teste", feet, p, 7);
                Rest(v);
                return v;
            }

            /// <summary>Um morador marcado na milícia (o Teste de look 7 tem a Coragem que tiver: marca à mão).</summary>
            public Entity Militiaman(int3 feet)
            {
                Entity v = Villager(feet);
                Assert.IsTrue(Militia.Mark(Em, v, true, out string why), why);
                return v;
            }

            public void Rest(Entity v)
            {
                if (!Em.Exists(v)) return;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            public void RestAll()
            {
                using var q = Em.CreateEntityQuery(typeof(Villager));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity v in all) Rest(v);
            }

            public Entity Rack(int3 at, int spears, int slings = 0)
            {
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, PartKind.WeaponRack, at, 0, out Entity rack, built: true));
                Militia.SetRack(Em, rack, new WeaponRack { Spears = (byte)spears, Slings = (byte)slings });
                return rack;
            }

            /// <summary>Um orc parado (atordoado): só quem bate nele decide o que acontece.</summary>
            public Entity HeldOrc(int3 at)
            {
                Entity orc = Raids.Spawn(at, RaiderKind.Raider);
                Raider r = Em.GetComponentData<Raider>(orc);
                r.StunnedUntil = double.MaxValue;
                Em.SetComponentData(orc, r);
                return orc;
            }

            public int Ground(Item item)
            {
                int n = 0;
                using var q = Em.CreateEntityQuery(typeof(GroundItem));
                using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
                return n;
            }

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        // ================================================================== Parte A · milícia

        /// <summary>Aceite 1: o civil corajoso, não convocado, não luta (foge como qualquer civil); o
        /// morador novo com Coragem 50 ou mais já chega marcado.</summary>
        [Test]
        public void ABraveCivilian_NotCalledUp_DoesNotFight_AndANewBraveOneComesMarked()
        {
            using var hall = new Hall("Milícia · civil corajoso");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(30, Floor, 24));
            Villager who = em.GetComponentData<Villager>(v);
            who.Stats.Spirit = 8; // Coragem 80 e tanto
            em.SetComponentData(v, who);
            Assert.GreaterOrEqual(em.GetComponentData<Villager>(v).Stats.Courage, 80);
            Militia.OnArrived(em, v);
            Assert.IsTrue(Militia.Of(em, v).Marked, "Coragem 50 ou mais: já chega marcado");
            Assert.IsTrue(Militia.Mark(em, v, false, out _));
            Assert.IsFalse(Defense.FacesThreat(em, v), "não convocado, não encara a ameaça");
            Entity orc = hall.HeldOrc(new int3(31, Floor, 24));
            float full = em.GetComponentData<Raider>(orc).Health;
            for (int i = 0; i < 200; i++) { hall.Rest(v); hall.Tick(); }
            Assert.AreEqual(full, em.GetComponentData<Raider>(orc).Health, 1e-4f, "o civil não bateu no orc");
            Assert.IsFalse(Professions.Fights(em.GetComponentData<Villager>(v).Profession));
        }

        /// <summary>Aceite 2: com 3 marcados e 2 lanças no suporte, convocar arma 2 e deixa 1 sem arma;
        /// os 2 chegam ao ponto de reunião com a lança na mão.</summary>
        [Test]
        public void ThreeMarked_TwoSpears_TwoArmAndGoToTheRally_OneIsLeftWithout()
        {
            using var hall = new Hall("Milícia · convocar");
            EntityManager em = hall.Em;
            Entity rack = hall.Rack(new int3(36, Floor, 20), spears: 2);
            var men = new[] { hall.Militiaman(new int3(40, Floor, 26)), hall.Militiaman(new int3(41, Floor, 27)), hall.Militiaman(new int3(42, Floor, 28)) };
            hall.Tick(4);
            Assert.IsNull(Militia.CannotCall(em, Colony.Ensure(em)));
            Assert.IsTrue(Militia.Call(em, Colony.Ensure(em), out string why), why);
            Militia.Tally t = Militia.Count(em, Colony.Ensure(em));
            Assert.AreEqual(3, t.Marked);
            Assert.AreEqual(1, t.Unarmed, "o painel mostra 1 sem arma");
            bool done = false;
            for (int i = 0; i < 1500 && !done; i++)
            {
                hall.RestAll();
                hall.Tick();
                int ready = 0;
                foreach (Entity m in men)
                    if (Militia.Fights(em, m) && math.distance(em.GetComponentData<VillagerBody>(m).Position, (float3)Banner) <= VillagerSystem.HoldRadius + 1f) ready++;
                done = ready == 2;
            }
            Assert.IsTrue(done, "os dois armados chegaram ao ponto de reunião");
            int spears = 0, none = 0;
            foreach (Entity m in men)
            {
                if (Militia.Of(em, m).Weapon == MilitiaWeapon.Spear) spears++;
                if (Militia.Of(em, m).Weapon == MilitiaWeapon.None) none++;
            }
            Assert.AreEqual(2, spears, "com a lança na mão");
            Assert.AreEqual(1, none);
            Assert.AreEqual(0, Militia.RackOf(em, rack).Count, "o suporte ficou vazio");
        }

        /// <summary>Tempo até um grupo derrubar um orc parado.</summary>
        static double TimeToFell(int spearmen, bool guard)
        {
            using var hall = new Hall("Milícia · golpes");
            EntityManager em = hall.Em;
            var fighters = new List<Entity>();
            if (guard) fighters.Add(hall.Villager(new int3(30, Floor, 24), Profession.Guard));
            for (int i = 0; i < spearmen; i++)
            {
                Entity m = hall.Militiaman(new int3(30, Floor, 22 + 4 * i));
                Militiaman mm = em.GetComponentData<Militiaman>(m);
                mm.Weapon = MilitiaWeapon.Spear;
                mm.Duty = MilitiaDuty.Ready;
                em.SetComponentData(m, mm);
                fighters.Add(m);
            }
            Entity orc = hall.HeldOrc(new int3(36, Floor, 24));
            double start = hall.Now;
            for (int i = 0; i < 4000 && em.Exists(orc) && em.GetComponentData<Raider>(orc).Health > 0f; i++)
            {
                foreach (Entity f in fighters) hall.Rest(f);
                hall.Tick();
            }
            Assert.IsTrue(!em.Exists(orc) || em.GetComponentData<Raider>(orc).Health <= 0f, "o orc caiu");
            return hall.Now - start;
        }

        /// <summary>Aceite 3: dois milicianos de lança derrubam um orc comum antes de um só, e um guarda
        /// sozinho ainda é mais rápido que um miliciano.</summary>
        [Test]
        public void TwoSpearmen_FellAnOrcSoonerThanOne_AndAGuardSoonerStill()
        {
            double one = TimeToFell(1, false), two = TimeToFell(2, false), guard = TimeToFell(0, true);
            Debug.Log($"[Milícia] 1 lança {one:0.0} s, 2 lanças {two:0.0} s, 1 guarda {guard:0.0} s");
            Assert.Less(two, one, "dois derrubam antes");
            Assert.Less(guard, one, "o guarda é mais rápido que um miliciano");
            Assert.Greater(Combat.Hit(MilitiaRules.SpearAttack, 1f) * 2f, Combat.Hit(MilitiaRules.SpearAttack, 1f));
        }

        /// <summary>Aceite 4: o miliciano de funda acerta a 5 blocos e não acerta sem linha de visão.</summary>
        [Test]
        public void ASlinger_HitsFromFiveBlocks_ButNotThroughAWall()
        {
            foreach (bool wall in new[] { false, true })
            {
                using var hall = new Hall("Milícia · funda");
                EntityManager em = hall.Em;
                var at = new int3(30, Floor, 24);
                Entity m = hall.Militiaman(at);
                Militiaman mm = em.GetComponentData<Militiaman>(m);
                mm.Weapon = MilitiaWeapon.Sling;
                mm.Duty = MilitiaDuty.Ready;
                em.SetComponentData(m, mm);
                if (wall)
                {
                    for (int y = 0; y < 5; y++)
                    for (int z = 22; z <= 26; z++)
                        VoxelWorldBootstrap.RequestEdit(em, new int3(32, Floor + y, z), BlockIds.Stone);
                    hall.Tick();
                }
                Entity orc = hall.HeldOrc(new int3(34, Floor, 26)); // ~4,5 blocos
                Assert.LessOrEqual(math.distance((float3)at, (float3)new int3(34, Floor, 26)), MilitiaRules.SlingReach);
                float full = em.GetComponentData<Raider>(orc).Health;
                for (int i = 0; i < 120; i++)
                {
                    hall.Rest(m);
                    hall.Tick();
                    // Fica onde está (a regra do alcance, não o andar).
                    VillagerBody b = em.GetComponentData<VillagerBody>(m);
                    b.Position = VillagerBody.Centre(at);
                    em.SetComponentData(m, b);
                    em.SetComponentData(m, new PathState());
                }
                float health = em.Exists(orc) ? em.GetComponentData<Raider>(orc).Health : 0f;
                if (wall) Assert.AreEqual(full, health, 1e-4f, "sem linha de visão, não acerta");
                else Assert.Less(health, full, "a 5 blocos, acerta");
            }
        }

        /// <summary>Aceite 5: dispensados, todos devolvem a arma e retomam o trabalho; o suporte volta a ter as armas.
        /// Aceite 6: convocada por mais de 4 horas, aparece a "Vigília longa".</summary>
        [Test]
        public void Dismissed_TheyPutTheWeaponsBack_AndAfterFourHoursComesTheLongVigil()
        {
            using var hall = new Hall("Milícia · dispensar");
            EntityManager em = hall.Em;
            Entity colony = Colony.Ensure(em);
            Entity rack = hall.Rack(new int3(36, Floor, 20), spears: 1, slings: 1);
            var men = new[] { hall.Militiaman(new int3(40, Floor, 26)), hall.Militiaman(new int3(42, Floor, 28)) };
            Assert.IsTrue(Militia.Call(em, colony, out string why), why);
            for (int i = 0; i < 1500 && !(Militia.Fights(em, men[0]) && Militia.Fights(em, men[1])); i++) { hall.RestAll(); hall.Tick(); }
            Assert.IsTrue(Militia.Fights(em, men[0]) && Militia.Fights(em, men[1]), "armados");
            Assert.AreEqual(0, Militia.RackOf(em, rack).Count);

            // Mais de 4 horas convocada.
            hall.SetNow(hall.Now + (MilitiaRules.VigilHours + 0.2f) * WorldTime.DayLength / 24f);
            hall.Tick(2);
            foreach (Entity m in men)
                Assert.IsTrue(Thoughts.Has(em.GetBuffer<Thought>(m), ThoughtKind.LongVigil), "a Vigília longa");
            Assert.Greater(Militia.HoursCalled(em, colony), MilitiaRules.VigilHours);

            Assert.IsTrue(Militia.Dismiss(em, colony));
            for (int i = 0; i < 1500 && Militia.RackOf(em, rack).Count < 2; i++) { hall.RestAll(); hall.Tick(); }
            Assert.AreEqual(1, Militia.RackOf(em, rack).Spears, "a lança voltou ao suporte");
            Assert.AreEqual(1, Militia.RackOf(em, rack).Slings, "a funda também");
            foreach (Entity m in men)
            {
                Assert.AreEqual(MilitiaWeapon.None, Militia.Of(em, m).Weapon);
                Assert.AreEqual(MilitiaDuty.None, Militia.Of(em, m).Duty);
            }
            hall.Tick(10);
            foreach (Entity m in men)
                Assert.AreNotEqual(TaskKind.Defend, em.GetComponentData<VillagerTask>(m).Kind, "de volta ao trabalho");
            Assert.IsFalse(em.HasComponent<MilitiaCall>(colony));
        }

        /// <summary>Aceite 7: não existe mais o ofício Fundeiro; o save com funda no suporte e a
        /// milícia convocada vai e volta. E o carregador leva a lança do estoque ao suporte.</summary>
        [Test]
        public void NoSlingerTrade_AndTheMilitiaGoesThroughASave_AndHaulersStockTheRack()
        {
            Assert.AreEqual(21, Professions.Count); // H4-6: o Mago de Fogo (19); H4-5: o Druida (20)
            for (int p = 0; p < Professions.Count; p++) Assert.AreNotEqual("Fundeiro", Professions.Name((Profession)p));
            Assert.AreEqual(Profession.Weaver, Recipes.All[Recipes.Making(Item.Sling)].Profession, "a funda segue do tecelão");
            Assert.AreEqual(Profession.Carpenter, Recipes.All[Recipes.Making(Item.MilitiaSpear)].Profession);
            Assert.AreEqual(Profession.Carpenter, Recipes.All[Recipes.Making(Item.WeaponRack)].Profession);

            string json;
            int3 rackAt = new int3(36, Floor, 20);
            int armedId;
            using (var hall = new Hall("Milícia · antes do save"))
            {
                EntityManager em = hall.Em;
                Entity rack = hall.Rack(rackAt, spears: 0, slings: 0);
                hall.Stock(Item.MilitiaSpear, 1);
                hall.Stock(Item.Sling, 1);
                Entity hauler = hall.Villager(new int3(30, Floor, 26));
                Militia.Mark(em, hauler, false, out _); // só carrega
                for (int i = 0; i < 2000 && Militia.RackOf(em, rack).Count < 2; i++) { hall.RestAll(); hall.Tick(); }
                Assert.AreEqual(1, Militia.RackOf(em, rack).Spears, "o carregador levou a lança ao suporte");
                Assert.AreEqual(1, Militia.RackOf(em, rack).Slings, "e a funda");

                Entity armed = hall.Militiaman(new int3(40, Floor, 26));
                armedId = em.GetComponentData<Villager>(armed).Id;
                Assert.IsTrue(Militia.Call(em, Colony.Ensure(em), out string why), why);
                for (int i = 0; i < 1500 && !Militia.Fights(em, armed); i++) { hall.RestAll(); hall.Tick(); }
                Assert.IsTrue(Militia.Fights(em, armed));
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Milícia · depois do save");
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Entity back = ColonyLog.Find(r, armedId);
            Assert.AreNotEqual(Entity.Null, back);
            Militiaman m = r.GetComponentData<Militiaman>(back);
            Assert.IsTrue(m.Marked);
            Assert.AreEqual(MilitiaDuty.Ready, m.Duty);
            Assert.AreNotEqual(MilitiaWeapon.None, m.Weapon, "a arma na mão");
            Assert.IsTrue(r.HasComponent<MilitiaCall>(Colony.Ensure(r)), "a milícia continua convocada");
            Entity rackBack = MechanicsApi.PartAt(r, rackAt);
            Assert.AreEqual(1, Militia.RackOf(r, rackBack).Count, "a outra arma continua no suporte");
        }

        // ================================================================== Parte B · engenheiro

        static Entity Ballista(Hall hall, bool delivered)
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(hall.Em, PartKind.Ballista, new int3(34, Floor, 22), 0, out Entity b, built: false));
            if (delivered)
            {
                ObjectBuild ob = hall.Em.GetComponentData<ObjectBuild>(b);
                ob.Have1 = ob.Need1;
                ob.Have2 = ob.Need2;
                hall.Em.SetComponentData(b, ob);
            }
            return b;
        }

        /// <summary>Aceite 1: sem Engenheiro, uma balista com todo o material no lugar não é montada e mostra o motivo.</summary>
        [Test]
        public void WithoutAnEngineer_ABallistaWithItsMaterial_IsNotBuilt_AndSaysWhy()
        {
            using var hall = new Hall("Engenheiro · sem");
            EntityManager em = hall.Em;
            hall.Stock(Item.Log, 5);
            hall.Stock(Item.IronBar, 2);
            Entity ballista = Ballista(hall, delivered: false);
            Entity worker = hall.Villager(new int3(30, Floor, 26));
            for (int i = 0; i < 3000; i++) { hall.Rest(worker); hall.Tick(); }
            ObjectBuild ob = em.GetComponentData<ObjectBuild>(ballista);
            Assert.AreEqual(ob.Need1, ob.Have1, "o trabalhador trouxe as toras");
            Assert.AreEqual(ob.Need2, ob.Have2, "e o ferro");
            Assert.IsFalse(ob.Built, "mas não montou");
            Assert.AreEqual(EngineerRules.NeedsEngineer, Engineers.Waiting(em, ballista));
            Assert.AreEqual("Engenheiro", Professions.Name(Profession.Engineer));
            Assert.AreEqual(Profession.Engineer, Recipes.All[Recipes.Making(Item.Cart)].Profession, "a carroça é dele");
        }

        static double AssemblyTime(int experience, out float reach)
        {
            using var hall = new Hall("Engenheiro · montagem");
            EntityManager em = hall.Em;
            Entity ballista = Ballista(hall, delivered: true);
            Entity engineer = hall.Villager(new int3(30, Floor, 26), Profession.Engineer);
            Villager who = em.GetComponentData<Villager>(engineer);
            who.Experience = experience;
            em.SetComponentData(engineer, who);
            double started = -1, built = -1;
            for (int i = 0; i < 2000 && built < 0; i++)
            {
                hall.Rest(engineer);
                hall.Tick();
                if (started < 0 && Engineers.Of(em, ballista).Progress > 0f) started = hall.Now - Dt;
                if (MechanicsSystem.IsBuilt(em, ballista)) built = hall.Now;
            }
            Assert.Greater(built, 0, "montada");
            reach = Engineers.Reach(em, ballista);
            return built - started;
        }

        /// <summary>Aceite 2: com Engenheiro, montada em 40 s; com Engenheiro de nível 3, em 28 s e alcance 13,8.</summary>
        [Test]
        public void AnEngineer_BuildsItIn40s_AMasterIn28s_WithReach13_8()
        {
            double plain = AssemblyTime(0, out float plainReach);
            double master = AssemblyTime(TradeLevels.SpecialistAt, out float masterReach);
            Debug.Log($"[Engenheiro] iniciante {plain:0.00} s (alcance {plainReach:0.00}), mestre {master:0.00} s (alcance {masterReach:0.00})");
            Assert.AreEqual(3, EngineerRules.Rank(TradeLevels.SpecialistAt));
            Assert.AreEqual(EngineerRules.BallistaSeconds, plain, 0.6, "40 s");
            Assert.AreEqual(28.0, master, 0.6, "28 s");
            Assert.AreEqual(12f, plainReach, 1e-3f);
            Assert.AreEqual(13.8f, masterReach, 1e-3f, "12 × 1,15");
        }

        /// <summary>Aceite 3: o trabalhador não conserta máquina quebrada; o Engenheiro conserta.
        /// Aceite 4: desmontar devolve todo o material.</summary>
        [Test]
        public void OnlyTheEngineerMendsAnEngine_AndDismantlingGivesAllTheMaterialBack()
        {
            using var hall = new Hall("Engenheiro · conserto");
            EntityManager em = hall.Em;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Ballista, new int3(34, Floor, 22), 0, out Entity ballista, built: true));
            Assert.IsTrue(Wreckage.Break(em, ballista), "os orcs quebram a balista");
            hall.Stock(Item.Log, 3);
            Entity worker = hall.Villager(new int3(30, Floor, 26));
            for (int i = 0; i < 2000; i++) { hall.Rest(worker); hall.Tick(); }
            Assert.IsFalse(MechanicsSystem.IsBuilt(em, ballista), "o trabalhador não conserta");
            Assert.IsTrue(em.HasComponent<Broken>(ballista));
            Entity engineer = hall.Villager(new int3(30, Floor, 28), Profession.Engineer);
            for (int i = 0; i < 2000 && !MechanicsSystem.IsBuilt(em, ballista); i++) { hall.RestAll(); hall.Tick(); }
            Assert.IsTrue(MechanicsSystem.IsBuilt(em, ballista), "o Engenheiro conserta");
            Assert.Greater(em.GetComponentData<Villager>(engineer).Experience, 0, "e aprende com isso");

            int logs = hall.Ground(Item.Log), iron = hall.Ground(Item.IronBar);
            Assert.IsTrue(Engineers.OrderDismantle(em, ballista, true, out string why), why);
            for (int i = 0; i < 2000 && em.Exists(ballista); i++) { hall.RestAll(); hall.Tick(); }
            Assert.IsFalse(em.Exists(ballista), "desmontada");
            ObjectBuild bill = ObjectCosts.For(PartKind.Ballista);
            Assert.GreaterOrEqual(hall.Ground(Item.Log) + StockpileOps.Count(em.GetBuffer<StockpileSlot>(hall.Pile), Item.Log), logs + bill.Need1, "as toras voltaram");
            Assert.GreaterOrEqual(hall.Ground(Item.IronBar) + StockpileOps.Count(em.GetBuffer<StockpileSlot>(hall.Pile), Item.IronBar), iron + bill.Need2, "o ferro voltou");
        }

        /// <summary>Aceite 5: ida e volta no save de uma máquina meio montada e de uma com nível de mestre.</summary>
        [Test]
        public void HalfBuiltAndMasterBuiltEngines_GoThroughASave()
        {
            string json;
            var half = new int3(34, Floor, 22);
            var master = new int3(40, Floor, 22);
            using (var hall = new Hall("Engenheiro · antes do save"))
            {
                EntityManager em = hall.Em;
                Entity a = Ballista(hall, delivered: true);
                Engineers.Set(em, a, new EngineBuild { Progress = 0.5f });
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Ballista, master, 0, out Entity b, built: true));
                Engineers.Set(em, b, new EngineBuild { Progress = 1f, MasterLevel = 3 });
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Engenheiro · depois do save");
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Entity ha = MechanicsApi.PartAt(r, half), mb = MechanicsApi.PartAt(r, master);
            Assert.AreEqual(0.5f, Engineers.Of(r, ha).Progress, 1e-4f, "o progresso ficou");
            Assert.IsFalse(MechanicsSystem.IsBuilt(r, ha));
            Assert.AreEqual(3, Engineers.Of(r, mb).MasterLevel, "a mão do mestre ficou");
            Assert.AreEqual(13.8f, Engineers.Reach(r, mb), 1e-3f);
        }

        // ================================================================== Parte C · expedição

        static List<Entity> Members(TravelWorld w, Entity cartographer, params Profession[] others)
        {
            var list = new List<Entity> { cartographer };
            int i = 0;
            foreach (Profession p in others)
            {
                VoxelReader reader = VoxelReader.Create(w.Em);
                Assert.IsTrue(Nav.TryStandNear(ref reader, w.Banner.xz + new int2(-2, 2 + i++), w.Banner.y, 6, out int3 at));
                Entity v = w.Villager(at, p);
                Journeys.SetCompanion(w.Em, v, true);
                list.Add(v);
            }
            return list;
        }

        static Entity Cartographer(TravelWorld w)
        {
            VoxelReader reader = VoxelReader.Create(w.Em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, w.Banner.xz + new int2(-2, 0), w.Banner.y, 6, out int3 at));
            return w.Villager(at, Profession.Cartographer);
        }

        static Entity Party(EntityManager em)
        {
            using var q = em.CreateEntityQuery(typeof(ExpeditionParty));
            return q.IsEmpty ? Entity.Null : q.GetSingletonEntity();
        }

        /// <summary>Até a expedição acabar: sem fome nem sono, e o meio dia no destino pulado.</summary>
        static void RunExpedition(TravelWorld w, List<Entity> members, System.Func<bool> stop = null, int most = 12000)
        {
            for (int i = 0; i < most && Party(w.Em) != Entity.Null; i++)
            {
                foreach (Entity m in members) if (w.Em.Exists(m)) w.Rested(m);
                w.Tick();
                Entity p = Party(w.Em);
                if (p != Entity.Null)
                {
                    ExpeditionParty e = w.Em.GetComponentData<ExpeditionParty>(p);
                    if (e.ExploreUntil > 0 && w.Now < e.ExploreUntil - 1) w.SetNow(e.ExploreUntil - 0.5);
                }
                if (stop != null && stop()) return;
            }
        }

        /// <summary>O que um cartógrafo ou um trabalhador pode trazer.</summary>
        static readonly Item[] Finds = { Item.IronOre, Item.CopperOre, Item.SilverOre, Item.Herbs, Item.Sapling, Item.Mushroom };

        static int Piles(TravelWorld w, List<Entity> members, out List<Item> items)
        {
            items = new List<Item>();
            foreach (Entity m in members)
            {
                if (!w.Em.Exists(m)) continue;
                Carrying c = w.Em.GetComponentData<Carrying>(m);
                if (c.Count > 0) items.Add(c.Item); // a comida da estrada vai no farnel (Lunch), não na mão
            }
            return items.Count;
        }

        /// <summary>Até cada um ter buscado na pilha o que a lista do grupo manda (sem fome nem sono).</summary>
        static bool Packed(TravelWorld w, List<Entity> members, int most = 3000)
        {
            bool Any()
            {
                foreach (Entity m in members)
                    if (w.Em.Exists(m) && w.Em.HasComponent<OnJourney>(m) && TravelPacks.Packing(w.Em, w.Em.GetComponentData<OnJourney>(m).Group, m)) return true;
                return false;
            }
            for (int i = 0; i < most && Any(); i++)
            {
                foreach (Entity m in members) if (w.Em.Exists(m)) w.Rested(m);
                w.Tick();
            }
            return !Any();
        }

        /// <summary>A comida nas pilhas.</summary>
        static int FoodInPiles(EntityManager em)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles)
                foreach (Item f in ItemCatalog.Foods) n += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), f);
            return n;
        }

        /// <summary>
        /// Lacuna M-005: as provisões não saem do estoque na partida; cada um anda até a pilha e põe a
        /// sua parte no farnel antes de pegar a estrada. Salvo com eles a caminho da pilha e carregado,
        /// a busca termina com a comida certa, nenhuma a mais.
        /// </summary>
        [Test]
        public void TheProvisions_AreFetchedFromThePile_BeforeTheRoad_AlsoAcrossASave()
        {
            JourneyRules.ForceDanger = false;
            try
            {
                GameSave.ColonyDto dto;
                int cartographerId, before, need = 0;
                var ids = new List<int>();
                using (var w = new TravelWorld("Expedição · provisões"))
                {
                    w.Village();
                    Entity c = Cartographer(w);
                    cartographerId = w.Em.GetComponentData<Villager>(c).Id;
                    List<Entity> members = Members(w, c, Profession.Worker);
                    foreach (Entity m in members) ids.Add(w.Em.GetComponentData<Villager>(m).Id);
                    w.Tick(2);
                    before = FoodInPiles(w.Em);
                    Assert.IsTrue(Journeys.Send(w.Em, c, new int2(0, -1), w.FarFeet, out string why), why);
                    Assert.AreEqual(before, FoodInPiles(w.Em), "nada sai do estoque na partida");
                    Entity g = w.Em.GetComponentData<OnJourney>(c).Group;
                    foreach (TravelPack p in w.Em.GetBuffer<TravelPack>(g)) if (p.Into == PackInto.Lunch) need += p.Count;
                    int days = JourneyRules.Days(math.distance(w.Em.GetComponentData<VillagerBody>(c).Position.xz, (float2)w.FarFeet.xz));
                    Assert.AreEqual(JourneyRules.Provisions(2, days, hunter: false), need, "a lista leva as provisões de dois");
                    foreach (Entity m in members)
                        Assert.IsFalse(w.Em.HasComponent<Lunch>(m) && w.Em.GetComponentData<Lunch>(m).Count > 0, "ninguém tem o farnel ainda");
                    for (int i = 0; i < 6; i++) { foreach (Entity m in members) w.Rested(m); w.Tick(); }
                    Assert.IsFalse(w.Em.HasComponent<Travelling>(c), "ninguém pegou a estrada antes da busca");
                    dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(w.Em)));
                }
                using var r = new TravelWorld("Expedição · provisões · volta");
                GameSave.RestoreColony(r.Em, dto);
                Colony.SetClock(r.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
                StreamAnchors.SetCamera(r.Em, r.Column(r.Banner.xz), 4); // o chão da vila, onde eles andam até a pilha
                var list = new List<Entity>();
                foreach (int id in ids) list.Add(ColonyLog.Find(r.Em, id));
                int stock = FoodInPiles(r.Em);
                int carried = 0;
                foreach (Entity m in list)
                {
                    carried += r.Em.HasComponent<Lunch>(m) ? r.Em.GetComponentData<Lunch>(m).Count : 0;
                    Carrying hand = r.Em.GetComponentData<Carrying>(m);
                    if (ItemCatalog.IsFood(hand.Item)) carried += hand.Count; // no meio da busca, na mão
                }
                Assert.AreEqual(before, stock + carried, "o save não perde nem dobra comida");
                Assert.IsTrue(Packed(r, list), "depois de carregar, a busca termina");
                int food = 0;
                foreach (Entity m in list) food += r.Em.HasComponent<Lunch>(m) ? r.Em.GetComponentData<Lunch>(m).Count : 0;
                Assert.AreEqual(need, food, "o farnel com as provisões");
                Assert.AreEqual(before - need, FoodInPiles(r.Em), "e elas saíram da pilha");
                RunExpedition(r, list);
                Assert.AreEqual(Entity.Null, Party(r.Em), "e a expedição segue até o fim");
            }
            finally { JourneyRules.ForceDanger = null; }
        }

        /// <summary>Aceite 1: o cartógrafo sozinho anda até o destino (na estrada) e volta andando com a pilha na mão.
        /// Aceite 6: ninguém do grupo é contado na defesa enquanto fora.</summary>
        [Test]
        public void TheCartographerAlone_TravelsThereAndBack_WithAPileInHand()
        {
            using var w = new TravelWorld("Expedição · sozinho");
            w.Village();
            Entity c = Cartographer(w);
            Militia.Mark(w.Em, c, true, out _);
            var members = new List<Entity> { c };
            Assert.IsTrue(Journeys.Send(w.Em, c, new int2(0, -1), w.FarFeet, out string why), why);
            Assert.IsFalse(Journeys.Send(w.Em, c, new int2(0, -1), w.FarFeet, out _), "um grupo por cartógrafo");
            bool travelled = false, counted = false;
            // T-021 (BASE-4, aceite 11): as regiões por onde a rota passou.
            var passed = new HashSet<int2>();
            RunExpedition(w, members, () =>
            {
                if (Travel.InGroup(w.Em, c, out Entity g, out TravelGroup road) && !road.Homeward && w.Em.HasComponent<Travelling>(c))
                {
                    DynamicBuffer<TravelStep> steps = w.Em.GetBuffer<TravelStep>(g, true);
                    if (steps.Length > 0) passed.Add(Regions.Of(steps[math.clamp((int)road.Progress, 0, steps.Length - 1)].Cell.xz));
                }
                travelled |= w.Em.HasComponent<Travelling>(c);
                counted |= w.Em.HasComponent<Travelling>(c) && Militia.Answers(w.Em, c, Colony.Ensure(w.Em));
                return false;
            });
            Assert.IsTrue(travelled, "foi pela estrada");
            Assert.IsFalse(counted, "fora, não atende à milícia");
            Assert.AreEqual(Entity.Null, Party(w.Em), "a expedição acabou");
            Assert.IsFalse(w.Em.HasComponent<OnJourney>(c), "em casa");
            Assert.AreEqual(1, Piles(w, members, out _), "com a pilha na mão");
            Assert.IsTrue(Journeys.Known(w.Em, Colony.Ensure(w.Em), Regions.Of(w.FarFeet.xz)), "o destino ficou no mapa");
            Assert.Greater(passed.Count, 1, "passou por mais de uma região");
            foreach (int2 r in passed) Assert.IsTrue(Journeys.Known(w.Em, Colony.Ensure(w.Em), r), $"a região {r} do caminho ficou no mapa");
        }

        /// <summary>M-016: a vila perde o estandarte com a expedição fora: ela volta para o posto de pé mais perto, traz o que achou e passa a morar lá.</summary>
        [Test]
        public void TheBannerTakenWhileTheyAreOut_TheExpeditionGoesToTheNearestStandingPost()
        {
            JourneyRules.ForceDanger = false;
            try
            {
                using var w = new TravelWorld("Expedição · sem estandarte");
                w.World.CreateSystemManaged<OutpostSystem>();
                w.Village();
                Entity post = Outposts.FoundForTests(w.Em, w.FarFeet, null);
                Assert.AreNotEqual(Entity.Null, post);
                w.Tick(160);
                Entity c = Cartographer(w);
                var members = new List<Entity> { c };
                Assert.IsTrue(Journeys.Send(w.Em, c, new int2(0, -1), w.Along(180f), out string why), why);
                bool turned = false;
                RunExpedition(w, members, () =>
                {
                    if (!turned && Travel.InGroup(w.Em, c, out _, out TravelGroup t) && t.Homeward)
                    {
                        turned = true;
                        Banners.Set(w.Em, new BannerState { Place = BannerPlace.Town, Cell = w.Banner, Town = w.Em.CreateEntity(typeof(Town)) }); // sem vila que o guarde, ele voltaria sozinho
                    }
                    return false;
                });
                Assert.IsTrue(turned, "já voltava quando o estandarte caiu");
                Entity place = w.Em.GetComponentData<Outpost>(post).Place;
                Assert.AreEqual(place, Settlements.Of(w.Em, w.Em.GetComponentData<VillagerBody>(c).Position), "chegou ao posto");
                Assert.AreEqual(place, Settlements.HomeOf(w.Em, c), "e passa a morar nele");
                Assert.AreEqual(Entity.Null, Party(w.Em));
                Assert.AreEqual(1, Piles(w, members, out _), "com o que achou");
            }
            finally { JourneyRules.ForceDanger = null; }
        }

        /// <summary>Aceite 2: sem comida para o grupo, não parte, e diz quanto falta.</summary>
        [Test]
        public void WithoutFoodForTheGroup_ItDoesNotLeave_AndSaysHowMuchIsMissing()
        {
            using var w = new TravelWorld("Expedição · sem comida");
            w.Village();
            Entity c = Cartographer(w);
            Members(w, c, Profession.Worker, Profession.Farmer);
            // Esvazia a comida do estoque.
            using (var q = w.Em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles)
                    foreach (Item f in ItemCatalog.Foods) StockpileOps.Withdraw(w.Em.GetBuffer<StockpileSlot>(p), f, 999);
            w.Tick(2);
            Assert.IsFalse(Journeys.Send(w.Em, c, new int2(0, -1), w.FarFeet, out string why));
            StringAssert.Contains("faltam 3 de comida", why);
            Assert.AreEqual(Entity.Null, Party(w.Em));
            Assert.IsFalse(w.Em.HasComponent<OnJourney>(c));
        }

        /// <summary>Aceite 3: grupo com minerador e caçador volta com 3 pilhas, uma de minério e uma de
        /// couro ou carne, e levou metade das provisões.</summary>
        [Test]
        public void AMinerAndAHunter_BringThreePiles_OreAndHideOrMeat_OnHalfTheFood()
        {
            JourneyRules.ForceDanger = false;
            try
            {
                using var w = new TravelWorld("Expedição · minerador e caçador");
                w.Village();
                Entity c = Cartographer(w);
                List<Entity> members = Members(w, c, Profession.Worker, Profession.Trapper);
                Assert.IsTrue(Journeys.Send(w.Em, c, new int2(0, -1), w.FarFeet, out string why), why);
                Assert.IsTrue(Packed(w, members), "as provisões buscadas na pilha (M-005)");
                int food = 0;
                foreach (Entity m in members) food += w.Em.HasComponent<Lunch>(m) ? w.Em.GetComponentData<Lunch>(m).Count : 0;
                int days = JourneyRules.Days(math.distance(w.Em.GetComponentData<VillagerBody>(c).Position.xz, (float2)w.FarFeet.xz));
                Assert.AreEqual(JourneyRules.Provisions(3, days, hunter: true), food, "metade das provisões");
                Assert.AreEqual((3 * days + 1) / 2, food);
                RunExpedition(w, members);
                Assert.AreEqual(Entity.Null, Party(w.Em));
                Assert.AreEqual(3, Piles(w, members, out List<Item> items), "três pilhas");
                Assert.IsTrue(items.Exists(i => i == Item.IronOre || i == Item.CopperOre || i == Item.SilverOre), "uma de minério");
                Assert.IsTrue(items.Exists(i => i == Item.Hide || i == Item.Meat), "uma de couro ou carne");
            }
            finally { JourneyRules.ForceDanger = null; }
        }

        /// <summary>Aceite 4: com perigo forçado e sem lutador, um membro volta ferido e falta uma pilha;
        /// com guarda, ninguém perde pilha.</summary>
        [Test]
        public void ForcedDanger_WithoutAFighter_SomeoneIsHurtAndAPileIsLost_WithAGuardNone()
        {
            JourneyRules.ForceDanger = true;
            JourneyRules.ForceDeath = false;
            try
            {
                foreach (bool guard in new[] { false, true })
                {
                    using var w = new TravelWorld("Expedição · perigo " + guard);
                    w.Village();
                    Entity c = Cartographer(w);
                    List<Entity> members = guard ? Members(w, c, Profession.Worker, Profession.Guard) : Members(w, c, Profession.Worker);
                    Assert.IsTrue(Journeys.Send(w.Em, c, new int2(0, -1), w.FarFeet, out string why), why);
                    // Sem curar a vida: só comida e sono.
                    for (int i = 0; i < 12000 && Party(w.Em) != Entity.Null; i++)
                    {
                        foreach (Entity m in members)
                        {
                            if (!w.Em.Exists(m)) continue;
                            VillagerNeeds n = w.Em.GetComponentData<VillagerNeeds>(m);
                            n.Food = 1f; n.Energy = 1f;
                            w.Em.SetComponentData(m, n);
                        }
                        w.Tick();
                        Entity p = Party(w.Em);
                        if (p != Entity.Null && w.Em.GetComponentData<ExpeditionParty>(p).ExploreUntil > w.Now + 1)
                            w.SetNow(w.Em.GetComponentData<ExpeditionParty>(p).ExploreUntil - 0.5);
                    }
                    Assert.AreEqual(Entity.Null, Party(w.Em));
                    int bearers = guard ? 2 : 2; // cartógrafo e trabalhador trazem; o guarda não
                    int piles = Piles(w, members, out _);
                    int onGround = 0;
                    using (var q = w.Em.CreateEntityQuery(typeof(GroundItem)))
                    using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                        foreach (GroundItem g in all) if (System.Array.IndexOf(Finds, g.Item) >= 0) onGround++;
                    if (guard) Assert.AreEqual(bearers, piles + onGround, "com guarda, ninguém perde pilha");
                    else
                    {
                        Assert.AreEqual(bearers - 1, piles + onGround, "sem lutador, falta uma pilha");
                        bool hurt = false;
                        foreach (Entity m in members) hurt |= w.Em.Exists(m) && w.Em.GetComponentData<VillagerNeeds>(m).Health < 0.5f;
                        Assert.IsTrue(hurt, "um membro voltou ferido");
                    }
                }
            }
            finally { JourneyRules.ForceDanger = null; JourneyRules.ForceDeath = null; }
        }

        /// <summary>Aceite 5: com perigo forçado, sem lutador nem curandeiro, e a morte forçada, o membro não volta e a vila é avisada.</summary>
        [Test]
        public void ForcedDangerAndDeath_WithoutFighterOrHealer_TheMemberDoesNotComeBack()
        {
            JourneyRules.ForceDanger = true;
            JourneyRules.ForceDeath = true;
            try
            {
                using var w = new TravelWorld("Expedição · morte");
                w.Village();
                Entity c = Cartographer(w);
                List<Entity> members = Members(w, c, Profession.Worker);
                // O que é deles: a bússola do cartógrafo e o machado de ferro do outro.
                foreach (Entity m in members)
                {
                    // Cada um com a sua peça rara: o registro volta com ela.
                    bool worker = w.Em.GetComponentData<Villager>(m).Profession == Profession.Worker;
                    if (worker) w.Em.SetComponentData(m, new ToolGrade { IronAxe = true });
                    var maker = new Villager { Id = 900, Profession = Profession.Smith };
                    maker.Name = "Brita";
                    Pieces.Add(w.Em, m, Pieces.Made(maker, worker ? Item.IronAxe : Item.Compass, CraftQuality.Rare));
                }
                int before = 0;
                using (var q = w.Em.CreateEntityQuery(typeof(Villager))) before = q.CalculateEntityCount();
                Assert.IsTrue(Journeys.Send(w.Em, c, new int2(0, -1), w.FarFeet, out string why), why);
                RunExpedition(w, members);
                Entity survivor = members.Find(m => w.Em.Exists(m));
                Assert.AreNotEqual(Entity.Null, survivor);
                Item left = w.Em.GetComponentData<Villager>(survivor).Profession == Profession.Worker ? Item.Compass : Item.IronAxe;
                int back = 0;
                for (int i = 0; i < 200 && back == 0; i++)
                {
                    w.Tick();
                    using var q = w.Em.CreateEntityQuery(typeof(GroundItem));
                    using var ground = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                    foreach (GroundItem g in ground) if (g.Item == left) back += g.Count;
                    back += Colony.Stock(w.Em).Get(left);
                }
                Assert.AreEqual(1, back, "quem voltou trouxe o que era do morto");
                Assert.AreEqual(1, Pieces.Count(w.Em, Settlements.Village(w.Em), left), "com o registro da peça");
                Assert.AreEqual(0, Pieces.Reconcile(w.Em), "nenhum registro sobra");
                Assert.AreEqual(Entity.Null, Party(w.Em));
                using (var q = w.Em.CreateEntityQuery(typeof(Villager)))
                    Assert.AreEqual(before - 1, q.CalculateEntityCount(), "um não voltou");
                bool told = false;
                foreach (ColonyMessage msg in w.Em.GetBuffer<ColonyMessage>(Colony.Ensure(w.Em)))
                    told |= msg.Text.ToString().Contains("morreu na estrada");
                Assert.IsTrue(told, "a vila foi avisada");
            }
            finally { JourneyRules.ForceDanger = null; JourneyRules.ForceDeath = null; }
        }

        /// <summary>Aceite 7: ida e volta no save: grupo indo, grupo no destino, grupo voltando com pilhas.</summary>
        // Três idas e voltas: passa de 3 minutos com a máquina carregada (já falhava assim antes das lacunas).
        [Test, Timeout(600000)]
        public void AnExpedition_GoesThroughASave_Going_Exploring_AndComingBack()
        {
            JourneyRules.ForceDanger = false;
            try
            {
                foreach (int stage in new[] { 0, 1, 2 })
                {
                    GameSave.ColonyDto dto;
                    int cartographerId;
                    using (var w = new TravelWorld("Expedição · save " + stage))
                    {
                        w.Village();
                        Entity c = Cartographer(w);
                        cartographerId = w.Em.GetComponentData<Villager>(c).Id;
                        List<Entity> members = Members(w, c, Profession.Worker);
                        Assert.IsTrue(Journeys.Send(w.Em, c, new int2(0, -1), w.FarFeet, out string why), why);
                        RunExpedition(w, members, () =>
                        {
                            Entity p = Party(w.Em);
                            if (p == Entity.Null) return true;
                            ExpeditionParty e = w.Em.GetComponentData<ExpeditionParty>(p);
                            bool onRoad = w.Em.HasComponent<Travelling>(c);
                            Travel.InGroup(w.Em, c, out _, out TravelGroup t);
                            return stage == 0 ? onRoad && e.ExploreUntil <= 0
                                : stage == 1 ? e.ExploreUntil > 0 && !t.Homeward
                                : onRoad && t.Homeward;
                        });
                        Assert.AreNotEqual(Entity.Null, Party(w.Em), "salvo no meio");
                        dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(w.Em)));
                    }
                    using var r = new TravelWorld("Expedição · carregada " + stage);
                    GameSave.RestoreColony(r.Em, dto);
                    Colony.SetClock(r.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
                    Entity back = ColonyLog.Find(r.Em, cartographerId);
                    Assert.AreNotEqual(Entity.Null, Party(r.Em), "a expedição voltou do save");
                    Assert.IsTrue(r.Em.HasComponent<OnJourney>(back), "na estrada");
                    var list = new List<Entity> { back };
                    using (var q = r.Em.CreateEntityQuery(typeof(Villager)))
                    using (var all = q.ToEntityArray(Allocator.Temp))
                        foreach (Entity v in all) if (v != back && r.Em.HasComponent<OnJourney>(v)) list.Add(v);
                    RunExpedition(r, list);
                    Assert.AreEqual(Entity.Null, Party(r.Em), $"terminou depois do save (etapa {stage})");
                    Assert.AreEqual(2, Piles(r, list, out _), "com as duas pilhas");
                }
            }
            finally { JourneyRules.ForceDanger = null; }
        }
    }
}
