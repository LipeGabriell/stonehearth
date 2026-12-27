using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H4-6 · Partes B, C e D na colônia (aceites 9 a 19 e 21): o dragão, as criaturas, o altar, o
    /// rito e o Mago. Num chão aberto (y 85, x 16..47, z 16..31), com o vulcão e o ninho postos à
    /// mão (Dragon.SetSite): o território cobre o chão.
    /// </summary>
    public class DragonTests
    {
        internal const int Floor = 85;
        const float Dt = 0.25f;

        internal sealed class Lair : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit, _water, _lava;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            readonly MechanicsSystem _mechanics;
            readonly LavaFireSystem _fire;
            public readonly DragonSystem Dragon;
            readonly FireMageSystem _mage;
            readonly SpellFieldSystem _spells;
            public Entity Pile;
            public static readonly int3 Nest = new int3(40, Floor, 28);

            public Lair(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                Villagers = World.CreateSystemManaged<VillagerSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _water = World.CreateSystem<WaterSimulationSystem>();
                _lava = World.CreateSystem<LavaSimulationSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                _fire = World.CreateSystemManaged<LavaFireSystem>();
                Dragon = World.CreateSystemManaged<DragonSystem>();
                _mage = World.CreateSystemManaged<FireMageSystem>();
                _spells = World.CreateSystemManaged<SpellFieldSystem>();
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(4, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                using (var q = Em.CreateEntityQuery(typeof(LavaSettings)))
                {
                    var s = q.GetSingleton<LavaSettings>();
                    s.FixedStepsPerUpdate = 1;
                    q.SetSingleton(s);
                }
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, 5, 1));
                Tick();
                for (int x = 16; x <= 47; x++)
                for (int z = 16; z <= 31; z++)
                {
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, Floor - 1, z), BlockIds.Stone);
                    for (int y = Floor; y <= 95; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                }
                Tick();
                for (int x = 16; x <= 47; x++)
                for (int z = 16; z <= 31; z++)
                for (int y = Floor - 1; y <= 95; y++)
                    VoxelWorldBootstrap.RequestWater(Em, new int3(x, y, z), 0);
                Tick();
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                SetDay(1, 8f);
                Hearth.Village.Dragon.SetSite(Em, new float2(40f, 28f), 200f, Nest, 3);
            }

            public void SetDay(int day, float hour) =>
                Em.SetComponentData(Colony.Ensure(Em), new WorldTime { Seconds = (day - 1) * (double)WorldTime.DayLength + hour * (WorldTime.DayLength / 24.0) });

            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public void Advance(double seconds)
            {
                WorldTime t = Em.GetComponentData<WorldTime>(Colony.Ensure(Em));
                t.Seconds += seconds;
                Em.SetComponentData(Colony.Ensure(Em), t);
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
                    _water.Update(World.Unmanaged);
                    _lava.Update(World.Unmanaged);
                    _mechanics.Update();
                    _fire.Update();
                    if (Dragon != null) Dragon.Update();
                    _mage.Update();
                    _spells.Update();
                    if (!_gameClock) Advance(Dt);
                }
            }

            bool _gameClock;

            /// <summary>O relógio da partida: o calendário anda só pelo StockSystem, dois segundos por segundo na tela.</summary>
            public void GameClock()
            {
                _gameClock = true;
                ColonyClock c = Em.GetComponentData<ColonyClock>(Colony.Ensure(Em));
                c.CalendarRate = WorldTime.DefaultCalendarRate;
                Em.SetComponentData(Colony.Ensure(Em), c);
            }

            public DragonData D => Hearth.Village.Dragon.State(Em);

            public void SetD(DragonData d) => Hearth.Village.Dragon.Save(Em, d);

            public void Pool(int3 at)
            {
                VoxelWorldBootstrap.RequestEdit(Em, at - new int3(0, 1, 0), BlockIds.Stone);
                VoxelWorldBootstrap.RequestEdit(Em, at, BlockIds.Air);
                Tick();
                Lava.Request(Em, at, LavaRules.Max);
                Tick();
            }

            public Entity Villager(int3 feet, Profession p = Profession.Worker) => ColonySetup.SpawnVillager(Em, "Teste", feet, p, 7);
            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);

            public void Rest(Entity v)
            {
                if (!Em.Exists(v)) return;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f; n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            public Entity Animal(float3 at)
            {
                Entity pen = Em.CreateEntity(typeof(Pen));
                Em.SetComponentData(pen, new Pen { Min = (int3)math.floor(at) - new int3(2, 0, 2), Size = new int2(5, 5), Kind = AnimalKind.Sheep });
                Entity a = Em.CreateEntity(typeof(Animal));
                Em.SetComponentData(a, new Animal { Kind = AnimalKind.Sheep, Pen = pen, Position = at, Name = 3 });
                return a;
            }

            public void Dispose()
            {
                Hearth.Village.Dragon.ForcedRoll = null;
                if (World.IsCreated) World.Dispose();
            }
        }

        // ------------------------------------------------------------------ 11 · a rotina

        /// <summary>Aceite 11: o dragão dorme 3 dias e voa no quarto; sem presa selvagem, leva um
        /// animal de cercado; com presa selvagem perto do vulcão, a presa.</summary>
        [Test]
        public void TheDragonSleepsThreeDaysAndFliesOnTheFourth_WithoutWildPreyItTakesAPenAnimal()
        {
            using var lair = new Lair("Rotina");
            EntityManager em = lair.Em;
            Entity sheep = lair.Animal(new float3(30.5f, Floor, 22.5f));
            Assert.AreEqual(DragonState.Sleeping, lair.D.State);
            for (int day = 1; day <= 3; day++)
            {
                lair.SetDay(day, 20f);
                lair.Tick();
                Assert.AreEqual(DragonState.Sleeping, lair.D.State, $"dia {day}: dormindo");
            }
            lair.SetDay(4, 12.1f);
            lair.Tick();
            Assert.AreEqual(DragonState.Flying, lair.D.State, "no quarto dia, voa");
            Assert.That(lair.D.Laps, Is.InRange(DragonRules.LapsMin, DragonRules.LapsMax));
            Assert.IsTrue(lair.D.Seen, "visto ao levantar voo");
            lair.Advance(lair.D.FlightEnds - lair.Now + 1);
            lair.Tick();
            Assert.AreEqual(DragonState.Sleeping, lair.D.State, "volta ao ninho");
            Assert.IsFalse(em.Exists(sheep), "sem presa selvagem, levou o animal do cercado");
            Assert.AreEqual(8, (int)(lair.D.NextFlight / WorldTime.DayLength) + 1, "o próximo voo é no dia 8");

            // Com presa selvagem a até 150 blocos do vulcão, leva a presa (o cercado fica).
            Entity sheep2 = lair.Animal(new float3(30.5f, Floor, 22.5f));
            DynamicBuffer<FaunaPopulation> fauna = em.HasBuffer<FaunaPopulation>(Colony.Ensure(em)) ? em.GetBuffer<FaunaPopulation>(Colony.Ensure(em)) : em.AddBuffer<FaunaPopulation>(Colony.Ensure(em));
            fauna.Add(new FaunaPopulation { Region = Regions.Of(new int2(40, 28)), Deer = 3, DeerFemales = 1 });
            lair.SetDay(8, 12.1f);
            lair.Tick();
            lair.Advance(lair.D.FlightEnds - lair.Now + 1);
            lair.Tick();
            Assert.IsTrue(em.Exists(sheep2), "com presa selvagem, o cercado fica");
            Assert.AreEqual(2, em.GetBuffer<FaunaPopulation>(Colony.Ensure(em))[0].Deer, "um cervo a menos");
        }

        // ------------------------------------------------------------------ 12 · a Ira

        /// <summary>Aceite 12: minerar 6 cristais ígneos leva a Ira a 60; no voo seguinte ele ataca o
        /// assentamento mais perto com 3 passagens de sopro que queimam madeira; uma oferenda antes
        /// disso baixa a Ira em 20 (e ele não ataca).</summary>
        [Test]
        public void SixCrystalsMined_Anger60_TheNextFlightBurnsTheNearestSettlement_AnOfferingBeforeCalmsIt()
        {
            using var lair = new Lair("Ira");
            EntityManager em = lair.Em;
            for (int i = 0; i < 6; i++) Hearth.Village.Dragon.CrystalMined(em);
            Assert.AreEqual(60f, lair.D.Ire, 1e-3f, "6 cristais: Ira 60");
            DragonData quiet = lair.D;
            quiet.NextRoutine = double.MaxValue; // a Ira não cai entre a mineração e o voo (o teste corre o relógio)
            lair.SetD(quiet);
            // A vila: o estandarte e uma parede de tábuas no meio do chão.
            em.AddComponentData(Colony.Ensure(em), new ColonyBanner { Cell = new int3(24, Floor, 24) });
            for (int x = 22; x <= 26; x++) VoxelWorldBootstrap.RequestEdit(em, new int3(x, Floor, 24), BlockIds.Planks);
            lair.Tick();
            DragonData d = lair.D;
            d.NextFlight = lair.Now;
            lair.SetD(d);
            lair.Tick();
            Assert.AreEqual(DragonState.Flying, lair.D.State);
            lair.Advance(lair.D.FlightEnds - lair.Now + 1);
            lair.Tick();
            Assert.AreEqual(DragonState.Raiding, lair.D.State, "irado: ataca");
            for (int i = 0; i < 3 * 15 * 4 + 8 && lair.D.State == DragonState.Raiding; i++) lair.Tick();
            Assert.AreEqual(DragonState.Sleeping, lair.D.State, "3 passagens e volta");
            Assert.AreEqual(30f, lair.D.Ire, 0.5f, "a Ira cai 30");
            lair.Tick(12 * 4);
            int planks = 0;
            for (int x = 22; x <= 26; x++) if (VoxelWorldBootstrap.TryGetBlock(em, new int3(x, Floor, 24), out ushort b) && b == BlockIds.Planks) planks++;
            Assert.AreEqual(0, planks, "o sopro queimou a madeira");

            // A oferenda antes do voo: Ira 60 − 20 = 40 ao voar, sem ataque.
            using var lair2 = new Lair("Oferenda");
            EntityManager em2 = lair2.Em;
            for (int i = 0; i < 6; i++) Hearth.Village.Dragon.CrystalMined(em2);
            em2.AddComponentData(Colony.Ensure(em2), new ColonyBanner { Cell = new int3(24, Floor, 24) });
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em2, PartKind.OfferingPost, new int3(34, Floor, 20), 0, out Entity post, built: true, check: false));
            Entity ewe = lair2.Animal(new float3(30.5f, Floor, 22.5f));
            Assert.IsTrue(Hearth.Village.Dragon.TieOffering(em2, post, ewe, out string why), why);
            DragonData d2 = lair2.D;
            d2.NextFlight = lair2.Now;
            lair2.SetD(d2);
            lair2.Tick();
            Assert.AreEqual(40f, lair2.D.Ire, 0.5f, "a oferenda baixa a Ira em 20");
            Assert.IsFalse(em2.HasComponent<OfferingTie>(post), "levou o animal");
            lair2.Advance(lair2.D.FlightEnds - lair2.Now + 1);
            lair2.Tick();
            Assert.AreEqual(DragonState.Sleeping, lair2.D.State, "sem ataque");
        }

        // ------------------------------------------------------------------ 13 · a balista

        /// <summary>Aceite 13: 120 de dano de balista num voo derruba o dragão por 60 s; depois levanta voo.</summary>
        [Test]
        public void A120BallistaDamageInOneFlight_BringsTheDragonDownForAMinute()
        {
            using var lair = new Lair("Balista");
            DragonData d = lair.D;
            d.NextFlight = lair.Now;
            lair.SetD(d);
            lair.Tick();
            Assert.AreEqual(DragonState.Flying, lair.D.State);
            Hearth.Village.Dragon.BallistaHit(lair.Em, 60f);
            Assert.AreEqual(DragonState.Flying, lair.D.State, "com 60, voa");
            Hearth.Village.Dragon.BallistaHit(lair.Em, 60f);
            Assert.AreEqual(DragonState.Grounded, lair.D.State, "com 120 num voo, cai");
            Assert.AreEqual(DragonRules.Health - 120f, lair.D.Health, 1e-3f);
            double fell = lair.Now;
            for (int i = 0; i < 10000 && lair.Now < fell + DragonRules.FallSeconds - 1.0; i++)
            {
                lair.Tick();
                Assert.AreEqual(DragonState.Grounded, lair.D.State, $"60 s no chão (caiu em {fell:0.00}, até {lair.D.GroundedUntil:0.00}; agora {lair.Now:0.00}, passo {i}, fazendo {lair.D.Doing})");
            }
            for (int i = 0; i < 100 && lair.Now < fell + DragonRules.FallSeconds + 1.0; i++) lair.Tick();
            Assert.AreEqual(DragonState.Flying, lair.D.State, "depois levanta voo");
        }

        // ------------------------------------------------------------------ 14 · vencido

        /// <summary>Aceite 14: com 25% de vida ele foge (2 escamas, sem crânio); preso sob teto, luta
        /// até morrer (8 escamas e o crânio, "A vila venceu o dragão" e a marca a quem lutou).</summary>
        [Test]
        public void At25PercentItFlees_TrappedItDies_DeadLeavesEightScalesAndTheSkull_FledTwo()
        {
            using (var lair = new Lair("Foge"))
            {
                Hearth.Village.Dragon.Hurt(lair.Em, DragonRules.Health * (1f - DragonRules.FleeAt) - 1f);
                Assert.AreEqual(DragonState.Sleeping, lair.D.State, "ainda acima de 25%");
                Hearth.Village.Dragon.Hurt(lair.Em, 2f);
                Assert.AreEqual(DragonState.Fled, lair.D.State, "com 25%, foge");
                Assert.AreEqual(DragonRules.ScalesFled, Ground(lair.Em, Item.DragonScale), "2 escamas");
                Assert.AreEqual(0, Ground(lair.Em, Item.DragonSkull), "sem crânio");
                Assert.IsFalse(Hearth.Village.Dragon.InTerritory(lair.Em, new float3(40, Floor, 28)), "o território acabou");
            }
            using (var lair = new Lair("Morre"))
            {
                Entity guard = lair.Villager(new int3(30, Floor, 24), Profession.Guard);
                Hearth.Village.Dragon.Fought(lair.Em, lair.Em.GetComponentData<Villager>(guard).Id);
                DragonData d = lair.D;
                d.Trapped = true;
                lair.SetD(d);
                Hearth.Village.Dragon.Hurt(lair.Em, DragonRules.Health * 0.9f);
                Assert.AreEqual(DragonState.Sleeping, lair.D.State, "preso, não foge");
                Hearth.Village.Dragon.Hurt(lair.Em, DragonRules.Health);
                Assert.AreEqual(DragonState.Dead, lair.D.State, "morre");
                Assert.AreEqual(DragonRules.ScalesDead, Ground(lair.Em, Item.DragonScale), "8 escamas");
                Assert.AreEqual(1, Ground(lair.Em, Item.DragonSkull), "e o crânio");
                Assert.IsTrue(Marks.Has(lair.Em.GetComponentData<Villager>(guard), VillagerMark.DragonSlayer), "Matador de dragão");
                bool slain = false;
                foreach (Thought t in lair.Em.GetBuffer<Thought>(guard)) slain |= t.Kind == ThoughtKind.DragonSlain;
                Assert.IsTrue(slain, "A vila venceu o dragão");
            }
        }

        static int Ground(EntityManager em, Item item)
        {
            using var q = em.CreateEntityQuery(typeof(GroundItem));
            using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
            int n = 0;
            foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
            return n;
        }

        // ------------------------------------------------------------------ 15 · roubar

        /// <summary>Aceite 15: tirar uma peça do tesouro com ele dormindo acorda-o em 15% das vezes
        /// (rolagem forçada); acordado, a Ira vai a 100. Cada peça, Ira +30.</summary>
        [Test]
        public void StealingAPieceWhileItSleeps_WakesItFifteenPercentOfTheTime()
        {
            using var lair = new Lair("Roubo");
            var random = new Random(1);
            int before = Hearth.Village.Dragon.Treasure(lair.Em).Pieces;
            Hearth.Village.Dragon.ForcedRoll = DragonRules.WakeChance + 0.01f;
            Assert.IsTrue(Hearth.Village.Dragon.Steal(lair.Em, out Item item, out bool woke, ref random));
            Assert.IsFalse(woke, "acima de 15%: dorme");
            Assert.AreEqual(Item.GoldBar, item);
            Assert.AreEqual(before - 1, Hearth.Village.Dragon.Treasure(lair.Em).Pieces, "uma peça a menos");
            Assert.AreEqual(DragonRules.IreTreasure, lair.D.Ire, 1e-3f, "Ira +30");
            Hearth.Village.Dragon.ForcedRoll = DragonRules.WakeChance - 0.01f;
            Assert.IsTrue(Hearth.Village.Dragon.Steal(lair.Em, out _, out woke, ref random));
            Assert.IsTrue(woke, "abaixo de 15%: acorda");
            Assert.AreEqual(DragonState.Awake, lair.D.State);
            Assert.AreEqual(DragonRules.MaxIre, lair.D.Ire, 1e-3f, "acordado com gente no ninho: Ira 100");
            Assert.AreEqual(0.15f, DragonRules.WakeChance, 1e-6f);
            // A ordem física: alguém entra no ninho e traz a peça.
            using var lair2 = new Lair("Roubo2");
            Hearth.Village.Dragon.ForcedRoll = 0.99f;
            Entity thief = lair2.Villager(new int3(30, Floor, 24));
            lair2.Em.AddComponent<StealOrder>(thief);
            int pieces = Hearth.Village.Dragon.Treasure(lair2.Em).Pieces;
            for (int i = 0; i < 600 && Hearth.Village.Dragon.Treasure(lair2.Em).Pieces == pieces; i++) { lair2.Rest(thief); lair2.Tick(); }
            Assert.AreEqual(pieces - 1, Hearth.Village.Dragon.Treasure(lair2.Em).Pieces, "andou até o tesouro e tirou uma peça");
        }

        // ------------------------------------------------------------------ 10 · território (lobos)

        /// <summary>Aceite 10 (os lobos): matilha não se instala no território; vencido o dragão, sim.</summary>
        [Test]
        public void NoWolfPackSettlesInTheTerritory_UntilTheDragonIsGone()
        {
            using var lair = new Lair("Lobos");
            EntityManager em = lair.Em;
            Assert.AreEqual(-1, Lairs.Add(em, Colony.Ensure(em), WildAnimalKind.Wolf, new int3(30, Floor, 24), 3, lair.Now), "no território, não");
            Assert.Greater(Lairs.Add(em, Colony.Ensure(em), WildAnimalKind.Bear, new int3(30, Floor, 24), 1, lair.Now), 0, "o urso não é afastado");
            DragonData d = lair.D;
            Hearth.Village.Dragon.Vanquish(em, ref d, died: false);
            Assert.Greater(Lairs.Add(em, Colony.Ensure(em), WildAnimalKind.Wolf, new int3(30, Floor, 24), 3, lair.Now), 0, "vencido, sim");
        }

        // ------------------------------------------------------------------ 16 · altar e rito

        /// <summary>Aceite 16: o altar só a 2 blocos de lava (um por mundo); sem traje o rito falha
        /// (sai com 20% de vida); com traje, 3 dias fazem um Mago, e só um.</summary>
        [Test]
        public void TheAltarNeedsLava_WithoutTheSuitTheRiteFails_WithItThreeDaysMakeOneMage()
        {
            using var lair = new Lair("Rito");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Assert.AreEqual(PlaceError.NeedsLava, MechanicsApi.CanPlace(em, PartKind.IgneousAltar, new int3(26, Floor, 20), 0), "longe da lava, não");
            lair.Pool(new int3(30, Floor - 1, 21));
            Assert.AreEqual(PlaceError.None, MechanicsApi.CanPlace(em, PartKind.IgneousAltar, new int3(26, Floor, 20), 0), "a 2 da lava, sim");
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.IgneousAltar, new int3(26, Floor, 20), 0, out Entity altar, built: true));
            Assert.AreEqual(PlaceError.OnePerPlace, MechanicsApi.CanPlace(em, PartKind.IgneousAltar, new int3(26, Floor, 25), 0), "um por mundo");
            lair.Stock(Item.Bread, 30);
            Entity bare = lair.Villager(new int3(22, Floor, 24));
            Assert.IsTrue(Altar.Order(em, bare, out string why), why);
            for (int i = 0; i < 800 && !em.HasComponent<RiteState>(bare); i++) { lair.Rest(bare); lair.Tick(); }
            Assert.IsTrue(em.HasComponent<RiteState>(bare), "começou o rito");
            lair.Advance(WorldTime.DayLength * MageRules.RiteFailDays + 1);
            lair.Tick(3);
            Assert.IsFalse(em.HasComponent<RiteState>(bare), "sem traje: falhou");
            Assert.LessOrEqual(em.GetComponentData<VillagerNeeds>(bare).Health, MageRules.RiteFailHealth + 0.01f, "sai com 20% de vida");
            Assert.IsFalse(FireMage.Is(em, bare));

            Entity suited = lair.Villager(new int3(22, Floor, 26), Profession.Carpenter);
            em.AddComponentData(suited, new Equipment { Suit = true });
            Assert.IsTrue(Altar.Order(em, suited, out why), why);
            for (int i = 0; i < 800 && !em.HasComponent<RiteState>(suited); i++) { lair.Rest(suited); lair.Tick(); }
            Assert.IsTrue(em.HasComponent<RiteState>(suited));
            Assert.AreEqual(Profession.Worker, em.GetComponentData<Villager>(suited).Profession, "deixou o ofício");
            lair.Advance(WorldTime.DayLength * 2);
            lair.Tick(3);
            Assert.IsFalse(FireMage.Is(em, suited), "no segundo dia, ainda não");
            lair.Advance(WorldTime.DayLength + 1);
            lair.Tick(3);
            Assert.IsTrue(FireMage.Is(em, suited), "3 dias: Mago de Fogo");
            Assert.AreEqual(Profession.FireMage, em.GetComponentData<Villager>(suited).Profession);
            Assert.IsFalse(Professions.Selectable(Profession.FireMage), "não se escolhe na ficha");
            Entity other = lair.Villager(new int3(22, Floor, 22));
            Assert.IsFalse(Altar.Order(em, other, out why), "só um Mago");
        }

        const int Square = 4; // o grupo Praça do Colocar

        /// <summary>
        /// Do menu ao Mago, sem atalho de teste: o altar pedido junto à lava, montado pelos moradores com a
        /// peça do estoque; o escolhido veste sozinho o traje que está no estoque, deixa a ferramenta do
        /// ofício e sai Mago. O altar não se põe nem se muda para longe da lava.
        /// </summary>
        [Test]
        public void FromThePlaceMenuToTheMage_TheAltarIsBuilt_TheSuitIsPutOn_AndTheRiteEnds()
        {
            using var lair = new Lair("Do menu ao Mago");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            var at = new int3(26, Floor, 20);
            CollectionAssert.Contains(PlaceCatalog.Shown(em, Square), PartKind.IgneousAltar, "no grupo Praça");
            Assert.IsNull(PlaceCatalog.Blocked(em, PartKind.IgneousAltar));
            PlaceError far = MechanicsApi.TryPlace(em, PartKind.IgneousAltar, at, 0, out _, built: false);
            StringAssert.Contains("2 blocos de lava", PlaceCatalog.Why(far, PartKind.IgneousAltar));
            lair.Pool(new int3(30, Floor - 1, 21));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.IgneousAltar, at, 0, out Entity altar, built: false));
            StringAssert.Contains("já há um altar", PlaceCatalog.Blocked(em, PartKind.IgneousAltar));
            Entity v = lair.Villager(new int3(22, Floor, 26), Profession.Carpenter);
            Assert.IsFalse(Altar.Order(em, v, out _), "por montar, não há rito");
            lair.Stock(Item.IgneousAltar, 1);
            lair.Stock(Item.SalamanderSuit, 1);
            lair.Stock(Item.Bread, 12);
            for (int i = 0; i < 1500 && !MechanicsSystem.IsBuilt(em, altar); i++) { lair.Rest(v); lair.Tick(); }
            Assert.IsTrue(MechanicsSystem.IsBuilt(em, altar), "os moradores montaram o altar");
            Assert.AreEqual(PlaceError.NeedsLava, MechanicsApi.TryMove(em, altar, new int3(40, Floor, 26), 0), "não se muda para longe da lava");
            Assert.IsTrue(Altar.Order(em, v, out string why), why);
            for (int i = 0; i < 1500 && !em.HasComponent<RiteState>(v); i++) { lair.Rest(v); lair.Tick(); }
            Assert.IsTrue(em.HasComponent<RiteState>(v), "começou o rito");
            Assert.IsTrue(em.GetComponentData<RiteState>(v).Suited, "de traje");
            Assert.AreEqual(1, Ground(em, Item.Saw) + StockpileOps.Count(em.GetBuffer<StockpileSlot>(lair.Pile), Item.Saw), "o serrote de quem era carpinteiro fica para outro");
            lair.Advance(WorldTime.DayLength * MageRules.RiteDays + 1);
            lair.Tick(3);
            Assert.IsTrue(FireMage.Is(em, v), "3 dias: Mago de Fogo");
        }

        /// <summary>Do menu à oferenda: o poste pedido, montado, o animal amarrado por ordem, e o voo o leva
        /// (Ira −20). Por montar, não amarra; fora do território, o cursor avisa.</summary>
        [Test]
        public void FromThePlaceMenuToTheOffering_ThePostIsBuilt_TheAnimalTied_AndTheDragonTakesIt()
        {
            using var lair = new Lair("Do menu à oferenda");
            EntityManager em = lair.Em;
            var at = new int3(34, Floor, 20);
            CollectionAssert.Contains(PlaceCatalog.Shown(em, Square), PartKind.OfferingPost);
            Assert.IsNull(PlaceCatalog.Warning(em, PartKind.OfferingPost, at), "dentro do território");
            StringAssert.Contains("fora do território", PlaceCatalog.Warning(em, PartKind.OfferingPost, at + new int3(900, 0, 0)));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.OfferingPost, at, 0, out Entity post, built: false));
            Entity sheep = lair.Animal(new float3(20.5f, Floor, 27.5f));
            Assert.IsFalse(Hearth.Village.Dragon.TieOffering(em, post, sheep, out string why), "por montar, não");
            StringAssert.Contains("pronto", why);
            Entity v = lair.Villager(new int3(28, Floor, 24));
            lair.Stock(Item.OfferingPost, 1);
            for (int i = 0; i < 1500 && !MechanicsSystem.IsBuilt(em, post); i++) { lair.Rest(v); lair.Tick(); }
            Assert.IsTrue(MechanicsSystem.IsBuilt(em, post), "montado");
            em.AddComponentData(v, new TieOrder { Post = post });
            LeadToThePost(lair, v, sheep, post);
            DragonData d = lair.D;
            d.Ire = 50f;
            d.NextRoutine = double.MaxValue;
            d.NextFlight = lair.Now;
            lair.SetD(d);
            lair.Tick();
            Assert.IsFalse(em.HasComponent<OfferingTie>(post), "ele a levou");
            Assert.AreEqual(50f - DragonRules.IreOffering, lair.D.Ire, 0.5f, "Ira −20");
        }

        /// <summary>O que ele está fazendo, para a mensagem de um teste que falha.</summary>
        static string Doing(EntityManager em, Entity v)
        {
            if (!em.Exists(v)) return "o aldeão não existe";
            VillagerTask t = em.GetComponentData<VillagerTask>(v);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            var s = new System.Text.StringBuilder($"{em.GetComponentData<VillagerStatus>(v).Text} · {t.Kind} passo {t.Step} · em {em.GetComponentData<VillagerBody>(v).Position} · comida {n.Food} energia {n.Energy} vida {n.Health} febre {Colds.HasFever(em, v)}");
            DynamicBuffer<ColonyMessage> log = em.GetBuffer<ColonyMessage>(Colony.Ensure(em));
            for (int i = math.max(0, log.Length - 8); i < log.Length; i++) s.Append("\n  ").Append(log[i].Text.ToString());
            return s.ToString();
        }

        /// <summary>Um passo do mundo com o rebanho andando.</summary>
        static void Step(Lair lair, Entity v, ref Random random)
        {
            lair.Rest(v);
            lair.Tick();
            Pens.Wander(lair.Em, Dt, ref random);
        }

        /// <summary>O animal vai andando ao lado de quem o leva, sem salto, do cercado ao poste.</summary>
        static void LeadToThePost(Lair lair, Entity v, Entity sheep, Entity post)
        {
            EntityManager em = lair.Em;
            var random = new Random(5);
            float3 last = em.GetComponentData<Animal>(sheep).Position;
            float walked = 0f, straight = math.distance(last, (float3)em.GetComponentData<MechanicalPart>(post).Anchor);
            for (int i = 0; i < 2500 && !em.HasComponent<OfferingTie>(post); i++)
            {
                Step(lair, v, ref random);
                if (!em.Exists(sheep)) break;
                float3 at = em.GetComponentData<Animal>(sheep).Position;
                Assert.LessOrEqual(math.distance(at.xz, last.xz), Pens.LedSpeed * Dt + 1e-3f, "anda, não salta");
                if (em.GetComponentData<Animal>(sheep).Offered) walked += math.distance(at.xz, last.xz);
                last = at;
            }
            Assert.IsTrue(em.HasComponent<OfferingTie>(post), "o animal amarrado: " + Doing(em, v) + (em.Exists(sheep) ? $" · animal em {em.GetComponentData<Animal>(sheep).Position}" : " · sem animal"));
            Assert.IsFalse(em.Exists(sheep), "saiu do cercado");
            Assert.IsFalse(em.HasComponent<TieOrder>(v), "a ordem acabou");
            Assert.Less(math.distance(last.xz, (float2)em.GetComponentData<MechanicalPart>(post).Anchor.xz), 5f, "chegou ao poste a pé");
            Assert.Greater(walked, straight * 0.5f, "andou o caminho");
        }

        /// <summary>No meio do caminho: sem quem o leve, o animal volta ao cercado; salvo e carregado, segue de
        /// onde estava, com o mesmo aldeão, até o poste.</summary>
        [Test]
        public void TheOfferingOnItsWay_GoesHomeIfLetGo_AndGoesOnAfterSaveAndLoad()
        {
            using var lair = new Lair("Oferenda a caminho");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            var random = new Random(9);
            var at = new int3(42, Floor, 20);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.OfferingPost, at, 0, out Entity post, built: true, check: false));
            Entity sheep = lair.Animal(new float3(20.5f, Floor, 27.5f));
            Entity v = lair.Villager(new int3(24, Floor, 24));
            em.AddComponentData(v, new TieOrder { Post = post });
            Assert.IsTrue(Hearth.Village.Dragon.BeingLed(em, post));
            bool Halfway(EntityManager m, Entity s) => m.GetComponentData<Animal>(s).Offered && m.GetComponentData<Animal>(s).Position.x > 27f;
            for (int i = 0; i < 2000 && !Halfway(em, sheep); i++) Step(lair, v, ref random);
            Assert.IsTrue(Halfway(em, sheep), "a caminho");
            // Largado: volta andando ao cercado.
            em.RemoveComponent<TieOrder>(v);
            Pen pen = em.GetComponentData<Pen>(em.GetComponentData<Animal>(sheep).Pen);
            for (int i = 0; i < 400 && !pen.Contains(em.GetComponentData<Animal>(sheep).Position); i++) Step(lair, v, ref random);
            Assert.IsTrue(pen.Contains(em.GetComponentData<Animal>(sheep).Position), "de volta ao cercado");
            Assert.IsFalse(em.GetComponentData<Animal>(sheep).Offered);
            // De novo, e salvo no meio.
            em.AddComponentData(v, new TieOrder { Post = post });
            for (int i = 0; i < 2000 && !Halfway(em, sheep); i++) Step(lair, v, ref random);
            float3 mid = em.GetComponentData<Animal>(sheep).Position;
            var dto = UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(UnityEngine.JsonUtility.ToJson(GameSave.Capture(em)));
            using var after = new Lair("Depois da oferenda");
            after.Dragon.Enabled = false;
            GameSave.RestoreColony(after.Em, dto);
            after.Dragon.Enabled = false;
            Entity v2 = ColonyLog.Find(after.Em, em.GetComponentData<Villager>(v).Id);
            Assert.IsTrue(after.Em.HasComponent<TieOrder>(v2), "a ordem");
            TieOrder order = after.Em.GetComponentData<TieOrder>(v2);
            Assert.IsTrue(after.Em.Exists(order.Animal) && after.Em.GetComponentData<Animal>(order.Animal).Yoke == v2, "a corda");
            Assert.AreEqual(mid.x, after.Em.GetComponentData<Animal>(order.Animal).Position.x, 1e-3f, "no lugar onde estava");
            Colony.SetClock(after.Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f }); // o save volta em pausa
            LeadToThePost(after, v2, order.Animal, order.Post);
        }

        /// <summary>O crânio: o menu diz por que não há (dragão vivo, ou fugido); morto o dragão, é montado e
        /// vale 100 no rank.</summary>
        [Test]
        public void TheSkull_SaysWhyItIsMissing_AndOnceBuiltIsWorthAHundredPoints()
        {
            using (var fled = new Lair("Fugiu"))
            {
                CollectionAssert.Contains(PlaceCatalog.Shown(fled.Em, Square), PartKind.DragonSkull);
                StringAssert.Contains("matar o dragão", PlaceCatalog.Blocked(fled.Em, PartKind.DragonSkull));
                DragonData f = fled.D;
                Hearth.Village.Dragon.Vanquish(fled.Em, ref f, died: false);
                StringAssert.Contains("fugiu", PlaceCatalog.Blocked(fled.Em, PartKind.DragonSkull));
            }
            using var lair = new Lair("Crânio");
            EntityManager em = lair.Em;
            DragonData d = lair.D;
            Hearth.Village.Dragon.Vanquish(em, ref d, died: true);
            Assert.IsNull(PlaceCatalog.Blocked(em, PartKind.DragonSkull), "morto: só o material");
            lair.Dragon.Enabled = false;
            int before = TownScore.Compute(em).FromMonuments;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.DragonSkull, new int3(28, Floor, 20), 0, out Entity skull, built: false));
            Entity v = lair.Villager(new int3(26, Floor, 24));
            lair.Stock(Item.DragonSkull, 1); // o do ninho cai longe do chão deste teste
            for (int i = 0; i < 2500 && !MechanicsSystem.IsBuilt(em, skull); i++) { lair.Rest(v); lair.Tick(); }
            Assert.IsTrue(MechanicsSystem.IsBuilt(em, skull), "montado");
            Assert.AreEqual(before + DragonRules.SkullRank, TownScore.Compute(em).FromMonuments, "+100 pontos de rank");
        }

        // ------------------------------------------------------------------ 17 a 19 · o Mago

        Entity MakeMage(Lair lair, int3 at, float brasa)
        {
            Entity v = lair.Villager(at);
            Villager who = lair.Em.GetComponentData<Villager>(v);
            who.Profession = Profession.FireMage;
            who.Experience = TradeLevels.MasterAt; // estes testes são dos poderes; os níveis estão em MagiasTests
            WorkRules.SetOwn(ref who, WorkKind.Haul, false);
            WorkRules.SetOwn(ref who, WorkKind.Build, false);
            lair.Em.SetComponentData(v, who);
            lair.Em.AddComponentData(v, new FireMage { Brasa = brasa });
            return v;
        }

        void Hold(Lair lair, Entity v, int3 at)
        {
            VillagerBody b = lair.Em.GetComponentData<VillagerBody>(v);
            b.Position = VillagerBody.Centre(at);
            lair.Em.SetComponentData(v, b);
            lair.Em.SetComponentData(v, new VillagerTask());
            lair.Rest(v);
        }

        /// <summary>Aceite 17: a Brasa só se refaz a 6 blocos de lava (ou do altar).</summary>
        [Test]
        public void TheEmberOnlyRefillsNearLava()
        {
            using var lair = new Lair("Brasa");
            lair.Dragon.Enabled = false;
            lair.Pool(new int3(30, Floor - 1, 24));
            Entity mage = MakeMage(lair, new int3(44, Floor, 24), 40f);
            for (int i = 0; i < 40; i++) { Hold(lair, mage, new int3(44, Floor, 24)); lair.Tick(); }
            Assert.AreEqual(40f, lair.Em.GetComponentData<FireMage>(mage).Brasa, 1e-3f, "longe da lava, não se refaz");
            for (int i = 0; i < 40; i++) { Hold(lair, mage, new int3(34, Floor, 24)); lair.Tick(); }
            Assert.Greater(lair.Em.GetComponentData<FireMage>(mage).Brasa, 40f, "a 4 da lava, refaz");
            Assert.AreEqual(MageRules.RefillPerHour * MageRules.NoHouseShare, FireMages.RefillPerHour(lair.Em, mage), 1e-3f, "sem casa só dele, metade");
        }

        /// <summary>Aceite 18 e 19: a bola (a lança de antes) acerta a 10 e não a 12; o muro de chamas barra o caminho dos
        /// orcs por 30 s; esfriar a lava faz basalto num raio de 4; perto do Mago o frio é 0; nenhum
        /// poder muda uma máquina, uma oficina ou uma receita.</summary>
        [Test]
        public void TheLanceReachesTen_TheWallBarsOrcsThirtySeconds_CoolingMakesBasalt_TheColdIsZeroNearTheMage_AndNoWorkshopChanges()
        {
            using var lair = new Lair("Poderes");
            lair.Dragon.Enabled = false;
            EntityManager em = lair.Em;
            Entity mage = MakeMage(lair, new int3(20, Floor, 24), MageRules.MaxBrasa);
            Hold(lair, mage, new int3(20, Floor, 24));
            int recipes = Recipes.All.Length;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Workbench, new int3(31, Floor, 23), 0, out Entity bench, built: true, check: false));
            // A bola: 10 blocos sim (uma tábua no alvo queima), 12 não.
            VoxelWorldBootstrap.RequestEdit(em, new int3(30, Floor, 24), BlockIds.Planks);
            lair.Tick();
            Assert.IsTrue(FireMages.Cast(em, mage, MagePower.Ball, new int3(30, Floor, 24), Entity.Null, lair.Now, out string why), why);
            Assert.AreEqual(MageRules.MaxBrasa - MageRules.BallCost, em.GetComponentData<FireMage>(mage).Brasa, 1e-3f, "8 de Brasa");
            lair.Tick((int)(MageRules.BallSeconds / Dt) + 1);
            Hold(lair, mage, new int3(20, Floor, 24));
            Assert.IsFalse(FireMages.Cast(em, mage, MagePower.Ball, new int3(32, Floor, 24), Entity.Null, lair.Now, out why), "a 12, longe demais");
            // O muro: o caminho de quem é barrado (os orcs) não passa por ele; depois de 30 s, passa.
            for (int z = 16; z <= 31; z++)
                for (int y = Floor; y <= Floor + 2; y++)
                    if (z != 20) VoxelWorldBootstrap.RequestEdit(em, new int3(25, y, z), BlockIds.Stone);
            lair.Tick();
            Assert.IsTrue(FireMages.Cast(em, mage, MagePower.Wall, new int3(25, Floor, 20), Entity.Null, lair.Now, out why), why);
            lair.Tick();
            var path = new List<int3>();
            VoxelReader w = VoxelReader.Create(em);
            w.Barred = true;
            Assert.IsFalse(Nav.FindPath(ref w, new int3(20, Floor, 20), new List<int3> { new int3(30, Floor, 20) }, path), "o orc não atravessa o muro");
            lair.Tick((int)(MageRules.WallSeconds / Dt) + 4);
            w = VoxelReader.Create(em);
            w.Barred = true;
            Assert.IsTrue(Nav.FindPath(ref w, new int3(20, Floor, 20), new List<int3> { new int3(30, Floor, 20) }, path), "30 s depois, passa");
            // Esfriar a lava: num raio de 4, basalto.
            lair.Pool(new int3(22, Floor - 1, 27));
            lair.Pool(new int3(23, Floor - 1, 27));
            FireMage m = em.GetComponentData<FireMage>(mage);
            m.Brasa = MageRules.MaxBrasa;
            em.SetComponentData(mage, m);
            Hold(lair, mage, new int3(20, Floor, 26));
            Assert.IsTrue(FireMages.Cast(em, mage, MagePower.Cool, new int3(22, Floor - 1, 27), Entity.Null, lair.Now, out why), why);
            lair.Tick(3);
            Assert.AreEqual(0, Lava.At(em, new int3(22, Floor - 1, 27)));
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(em, new int3(23, Floor - 1, 27), out ushort b) && b == BlockIds.Basalt, "basalto");
            // O frio a 0 perto do Mago, numa noite de inverno.
            lair.SetDay(19, 23f);
            Hold(lair, mage, new int3(40, Floor, 20));
            Assert.AreEqual(0, Frost.LevelAt(em, new int3(44, Floor, 20)), "a 4 do Mago, frio 0");
            Assert.GreaterOrEqual(Frost.LevelAt(em, new int3(20, Floor, 30)), 1, "longe dele, frio");
            // Nenhum poder mexe na oficina nem nas receitas.
            Assert.IsTrue(em.Exists(bench) && !em.HasComponent<BurningPart>(bench), "a bancada ao lado do alvo fica");
            Assert.AreEqual(recipes, Recipes.All.Length);
        }

        // ------------------------------------------------------------------ 21 · save

        /// <summary>Aceite 21: dragão em voo com Ira 70; caído; tesouro em parte roubado; rito no
        /// segundo dia; Mago com Brasa 40: tudo volta igual.</summary>
        [Test]
        public void TheDragonTheTreasureTheRiteAndTheMage_SurviveSaveAndLoad()
        {
            using var lair = new Lair("Save");
            EntityManager em = lair.Em;
            DragonData d = lair.D;
            d.State = DragonState.Flying;
            d.Ire = 70f;
            d.FlightEnds = lair.Now + 500;
            d.FlightDamage = 30f;
            lair.SetD(d);
            var random = new Random(3);
            Hearth.Village.Dragon.ForcedRoll = 0.99f;
            Hearth.Village.Dragon.Steal(em, out _, out _, ref random);
            Hearth.Village.Dragon.Steal(em, out _, out _, ref random);
            d = lair.D;
            Entity mage = MakeMage(lair, new int3(20, Floor, 24), 40f);
            Entity novice = lair.Villager(new int3(22, Floor, 24));
            em.AddComponentData(novice, new RiteState { Since = lair.Now - WorldTime.DayLength * 1.5, Altar = new int3(26, Floor, 20), Suited = true });
            string json = UnityEngine.JsonUtility.ToJson(GameSave.Capture(em));
            var dto = UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json);

            using var after = new Lair("Depois");
            after.Dragon.Enabled = false;
            GameSave.RestoreColony(after.Em, dto);
            DragonData back = after.D;
            Assert.AreEqual(DragonState.Flying, back.State, "em voo");
            Assert.AreEqual(d.Ire, back.Ire, 1e-3f, "a Ira");
            Assert.AreEqual(d.Name.ToString(), back.Name.ToString(), "o nome");
            Assert.AreEqual(30f, back.FlightDamage, 1e-3f, "o dano deste voo");
            Assert.AreEqual(Hearth.Village.Dragon.Treasure(em).Pieces, Hearth.Village.Dragon.Treasure(after.Em).Pieces, "o tesouro, peça por peça");
            Entity mage2 = ColonyLog.Find(after.Em, em.GetComponentData<Villager>(mage).Id);
            Assert.IsTrue(FireMage.Is(after.Em, mage2), "o Mago");
            Assert.AreEqual(40f, after.Em.GetComponentData<FireMage>(mage2).Brasa, 1e-3f, "Brasa 40");
            Entity novice2 = ColonyLog.Find(after.Em, em.GetComponentData<Villager>(novice).Id);
            Assert.IsTrue(after.Em.HasComponent<RiteState>(novice2), "o rito no segundo dia");
            Assert.AreEqual(em.GetComponentData<RiteState>(novice).Since, after.Em.GetComponentData<RiteState>(novice2).Since, 1e-6);

            // Caído: volta caído, com o tempo que falta.
            d = lair.D;
            d.State = DragonState.Grounded;
            d.GroundedUntil = lair.Now + 40;
            lair.SetD(d);
            var dto2 = UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(UnityEngine.JsonUtility.ToJson(GameSave.Capture(em)));
            using var after2 = new Lair("Depois2");
            after2.Dragon.Enabled = false;
            GameSave.RestoreColony(after2.Em, dto2);
            Assert.AreEqual(DragonState.Grounded, after2.D.State, "caído");
            Assert.AreEqual(d.GroundedUntil, after2.D.GroundedUntil, 1e-6);
        }
    }

    /// <summary>H4-6 · aceite 10 (as patrulhas): com o território do dragão sobre o lado do acampamento
    /// que dá para a vila, nenhum ponto de patrulha cai nele; vencido o dragão, cai.</summary>
    public class DragonTerritoryTests
    {
        TravelWorld _w;
        EntityManager Em => _w.Em;
        Entity Home => Colony.Ensure(Em);
        OrcCamp CampNow => Em.GetComponentData<OrcCamp>(Home);

        [SetUp] public void SetUp() => _w = new TravelWorld("DragonTerritory");
        [TearDown] public void TearDown() => _w?.Dispose();

        int2 CampSpot()
        {
            int side = TravelWorld.RoadHalfWidth + CampRules.CampRadius + 1;
            foreach (int2 offset in new[] { new int2(side, 0), new int2(-side, 0), new int2(side, 6), new int2(-side, 6) })
            {
                int2 at = _w.Far + offset;
                if (!TerrainGenerator.Column(at.x, at.y, _w.Context).HasWater) return _w.Yard(at); // F-001: ligado à estrada sem escalar
            }
            Assert.Fail("no dry ground beside the road's end");
            return default;
        }

        /// <summary>Uma saída da patrulha: os pontos que ela escolheu (e ela volta para casa logo).</summary>
        List<int3> Outing()
        {
            Assert.IsTrue(OrcPatrols.Party(Em, out Entity e, out PatrolParty p));
            p.ScoutDay = Em.GetComponentData<WorldTime>(Home).Day;
            p.NextOutAt = _w.Now;
            Em.SetComponentData(e, p);
            for (int i = 0; i < 20 && !OrcPatrols.Out(Em); i++) _w.Tick();
            var points = new List<int3>();
            foreach (OrcWaypoint w in Em.GetBuffer<OrcWaypoint>(e)) points.Add(w.Cell);
            if (OrcPatrols.Party(Em, out e, out p))
            {
                p.State = PatrolState.Returning;
                Em.SetComponentData(e, p);
            }
            for (int i = 0; i < 1500 && OrcPatrols.Out(Em); i++) _w.Tick();
            return points;
        }

        [Test]
        public void NoPatrolPointFallsInTheTerritory_UntilTheDragonIsGone()
        {
            _w.Village();
            Em.AddComponentData(Home, OrcCamps.Founded(CampSpot(), _w.Now));
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            for (int i = 0; i < 600 && !(CampNow.Built && OrcPatrols.Party(Em, out _, out _)); i++) _w.Tick();
            Assert.IsTrue(CampNow.Built && OrcPatrols.Party(Em, out _, out _), "the camp stands, with its patrol");
            int3 banner = Em.GetComponentData<ColonyBanner>(Home).Cell;
            float2 toVillage = math.normalizesafe((float2)(banner.xz - CampNow.Center.xz));
            float2 centre = (float2)CampNow.Center.xz + toVillage * 25f;
            Hearth.Village.Dragon.SetSite(Em, centre, 30f, new int3((int)centre.x, CampNow.Center.y, (int)centre.y));
            int outings = 0, inside = 0;
            for (int k = 0; k < 3; k++)
            {
                List<int3> points = Outing();
                if (points.Count == 0) continue;
                outings++;
                foreach (int3 p in points) if (math.distance(((float3)p).xz, centre) <= 30f) inside++;
            }
            Assert.Greater(outings, 0, "the patrol went out");
            Assert.AreEqual(0, inside, "no point in the dragon's territory");
            DragonData d = Hearth.Village.Dragon.State(Em);
            Hearth.Village.Dragon.Vanquish(Em, ref d, died: false);
            for (int k = 0; k < 4 && inside == 0; k++)
                foreach (int3 p in Outing()) if (math.distance(((float3)p).xz, centre) <= 30f) inside++;
            Assert.Greater(inside, 0, "the dragon gone, the patrol walks there again");
        }
    }
}
