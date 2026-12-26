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
    /// <summary>H4-2 · alquimia, num salão cavado na rocha (com teto: x 16..47, z 16..31, y -124..-113),
    /// e o elixir de visão num salão profundo gerado (aceites 1 a 13).</summary>
    public class AlchemyTests
    {
        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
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
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, -8, 1));
                Tick();
                for (int x = HallMin.x; x <= HallMax.x; x++)
                for (int y = HallMin.y; y <= HallMax.y; y++)
                for (int z = HallMin.z; z <= HallMax.z; z++)
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                Tick();
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                Em.SetComponentData(colony, new WorldTime { Seconds = 2 * (double)WorldTime.DayLength + 10f * WorldTime.DayLength / 24f });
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
                }
            }

            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);
            public int InStock(Item item) => StockpileOps.Count(Em.GetBuffer<StockpileSlot>(Pile), item);
            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;
            public void Unlock() => DeepKnowledge.Set(Em, new DeepFinds { TabletsOut = 2, TabletsIn = 2 });

            public Entity Villager(int3 feet, Profession p = Profession.Worker) => ColonySetup.SpawnVillager(Em, "Teste", feet, p, 7);

            public void Rest(Entity v)
            {
                if (!Em.Exists(v)) return;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            /// <summary>Itens no chão (o frasco que volta, por exemplo), mais o que já foi guardado.</summary>
            public int Anywhere(Item item)
            {
                int n = InStock(item);
                using var q = Em.CreateEntityQuery(typeof(GroundItem));
                using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
                using var vq = Em.CreateEntityQuery(typeof(Carrying));
                using var hands = vq.ToComponentDataArray<Carrying>(Allocator.Temp);
                foreach (Carrying c in hands) if (c.Item == item) n += c.Count;
                return n;
            }

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static int RecipeOf(Item out_) => System.Array.FindIndex(Recipes.All, r => r.Out == out_);

        // ------------------------------------------------------------------ 1 · tábua

        [Test]
        public void BeforeTheAlembicTablet_NoAlchemist_NoBench_AfterItBoth()
        {
            using var hall = new Hall("Alquimia trancada");
            EntityManager em = hall.Em;
            Assert.IsFalse(Deeds.Known(em, Profession.Alchemist), "sem a tábua, o ofício não aparece");
            Assert.IsFalse(Recipes.ForVillage(em, RecipeOf(Item.AlchemyBench)), "nem a bancada");
            Assert.IsFalse(Recipes.ForVillage(em, RecipeOf(Item.HealingPotion)));
            StringAssert.Contains("alambique", Recipes.Missing(em, RecipeOf(Item.AlchemyBench)));
            hall.Unlock();
            Assert.IsTrue(Deeds.Known(em, Profession.Alchemist));
            Assert.IsTrue(Recipes.ForVillage(em, RecipeOf(Item.AlchemyBench)));
            Assert.IsTrue(Professions.Tool(Profession.Alchemist, out Item tool) && tool == Item.Mortar, "o almofariz");
            Assert.AreEqual(Profession.Carpenter, Recipes.All[RecipeOf(Item.AlchemyBench)].Profession, "a bancada é do carpinteiro");
            Assert.AreEqual(Item.Vase, ObjectCosts.For(PartKind.AlchemyBench).Cost2, "montada com um vaso");
        }

        // ------------------------------------------------------------------ 2 · frasco

        [Test]
        public void ARecipe_TakesItsInputsAndAFlaskPerDose_WithoutFlaskItStops_AndTheExpertMakesOneMore()
        {
            using var hall = new Hall("Frascos");
            EntityManager em = hall.Em;
            hall.Unlock();
            Entity alchemist = hall.Villager(new int3(26, Floor, 24), Profession.Alchemist);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.AlchemyBench, new int3(30, Floor, 24), 0, out Entity bench, built: true, check: false));
            hall.Tick();
            VoxelReader w = VoxelReader.Create(em);
            Assert.IsFalse(Alchemy.Roofed(em, ref w, bench), "sem teto (a rocha acima não está carregada)");
            Assert.AreEqual(AlchemyRules.NoRoof, Recipes.Missing(em, RecipeOf(Item.HealingPotion)) ?? "", "a receita diz o motivo");
            // Um teto de pedra sobre a bancada.
            for (int x = 29; x <= 32; x++)
            for (int z = 23; z <= 25; z++)
                VoxelWorldBootstrap.RequestEdit(em, new int3(x, Floor + 4, z), BlockIds.Stone);
            hall.Tick();
            w = VoxelReader.Create(em);
            Assert.IsTrue(Alchemy.Roofed(em, ref w, bench), "com teto");
            hall.Stock(Item.Herbs, 4);
            hall.Stock(Item.Mushroom, 2);
            Entity order = ProductionApi.AddOrder(em, RecipeOf(Item.HealingPotion), OrderMode.Once, 1);
            for (int i = 0; i < 20; i++) { hall.Rest(alchemist); hall.Tick(); }
            Assert.AreEqual(AlchemyRules.NoFlask, em.GetComponentData<ProductionOrder>(order).Blocked.ToString(), "sem frasco: parada com o motivo");
            Assert.AreEqual(0, hall.Anywhere(Item.HealingPotion));

            hall.Stock(Item.Flask, 5);
            for (int i = 0; i < 1500 && hall.Anywhere(Item.HealingPotion) < 2; i++) { hall.Rest(alchemist); hall.Tick(); }
            Assert.AreEqual(2, hall.Anywhere(Item.HealingPotion), "2 doses");
            Assert.AreEqual(3, hall.Anywhere(Item.Flask), "1 frasco por dose");
            Assert.AreEqual(2, hall.Anywhere(Item.Herbs), "2 ervas");
            Assert.AreEqual(1, hall.Anywhere(Item.Mushroom), "1 cogumelo");

            // Especialista: uma dose a mais, um frasco a mais.
            Villager who = em.GetComponentData<Villager>(alchemist);
            who.Experience = TradeLevels.ExperiencedAt;
            em.SetComponentData(alchemist, who);
            ProductionApi.AddOrder(em, RecipeOf(Item.HealingPotion), OrderMode.Once, 1);
            for (int i = 0; i < 1500 && hall.Anywhere(Item.HealingPotion) < 5; i++) { hall.Rest(alchemist); hall.Tick(); }
            Assert.AreEqual(5, hall.Anywhere(Item.HealingPotion), "o especialista tira 3");
            Assert.AreEqual(0, hall.Anywhere(Item.Flask), "e gasta 3 frascos");

            // O frasco volta ao estoque quando a dose é usada.
            Entity drinker = hall.Villager(new int3(40, Floor, 28));
            // Ofícios: a dose de qualidade cura mais; aqui o tamanho da cura de base (a melhor peça sai primeiro).
            CraftQuality best = CraftQuality.Common;
            foreach (Piece p in Pieces.Of(em, Settlements.Village(em))) if (p.Item == Item.HealingPotion && p.Quality > best) best = p.Quality;
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(drinker);
            n.Health = 0.4f;
            em.SetComponentData(drinker, n);
            Assert.IsTrue(Alchemy.Order(em, drinker, Potion.Healing, out string why), why);
            for (int i = 0; i < 800 && hall.Anywhere(Item.Flask) == 0; i++) { hall.Rest(drinker); hall.Rest(alchemist); hall.Tick(); }
            Assert.AreEqual(1, hall.Anywhere(Item.Flask), "o frasco voltou");
            Assert.AreEqual(Mathf.Min(1f, 0.4f + AlchemyRules.HealShare * CraftQualities.Effect(best)), em.GetComponentData<VillagerNeeds>(drinker).Health, 0.02f, "+50% de vida (× a qualidade da dose)");
        }

        // ------------------------------------------------------------------ 3 · cura

        [Test]
        public void TheHealer_GivesAHealingPotionToTheFallen_WhoStandsWithHalfTheirHealth()
        {
            using var hall = new Hall("Poção de cura");
            EntityManager em = hall.Em;
            hall.Unlock();
            hall.Stock(Item.HealingPotion, 1);
            Entity healer = hall.Villager(new int3(22, Floor, 26), Profession.Healer);
            Entity down = hall.Villager(new int3(38, Floor, 24));
            Defense.KnockDown(em, down, hall.Now);
            for (int i = 0; i < 800 && em.HasComponent<KnockedOut>(down); i++) { hall.Rest(healer); hall.Tick(); }
            Assert.IsFalse(em.HasComponent<KnockedOut>(down), "levantou");
            Assert.GreaterOrEqual(em.GetComponentData<VillagerNeeds>(down).Health, AlchemyRules.HealShare - 1e-3f, "com 50%");
            Assert.AreEqual(0, hall.Anywhere(Item.HealingPotion), "a dose foi gasta");
            Assert.AreEqual(1, hall.Anywhere(Item.Flask), "e o frasco voltou");

            // Dada a quem tem vida cheia: recusada com o motivo.
            Entity full = hall.Villager(new int3(30, Floor, 20));
            hall.Stock(Item.HealingPotion, 1);
            Assert.IsFalse(Alchemy.Order(em, full, Potion.Healing, out string why));
            StringAssert.Contains("vida cheia", why);
        }

        // ------------------------------------------------------------------ 4 · tônico de febre

        [Test]
        public void TheFeverTonic_CuresInOneTreatment_AndASickPenAtOnce()
        {
            using var hall = new Hall("Tônico de febre");
            EntityManager em = hall.Em;
            hall.Unlock();
            hall.Stock(Item.FeverTonic, 2);
            Entity healer = hall.Villager(new int3(20, Floor, 24), Profession.Healer);
            Entity patient = hall.Villager(new int3(36, Floor, 24));
            int today = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            em.AddComponentData(patient, Colds.Fever(today));
            for (int i = 0; i < 800 && Colds.HasFever(em, patient); i++) { hall.Rest(healer); hall.Tick(); }
            Assert.IsFalse(Colds.HasFever(em, patient), "um tratamento só");
            Assert.AreEqual(1, hall.Anywhere(Item.FeverTonic));

            Entity pen = Pens.Create(em, new int3(32, Floor, 18), new int2(4, 4), AnimalKind.Hen);
            for (uint i = 0; i < 4; i++) Pens.Add(em, pen, AnimalKind.Hen, i + 1);
            Pens.Morning(em, today);
            Assert.IsTrue(em.GetComponentData<Pen>(pen).IsSick);
            for (int i = 0; i < 800 && em.GetComponentData<Pen>(pen).IsSick; i++) { hall.Rest(healer); hall.Tick(); }
            Assert.IsFalse(em.GetComponentData<Pen>(pen).IsSick, "o cercado sarou de uma vez, sem esperar a manhã");
            Assert.AreEqual(0, hall.Anywhere(Item.FeverTonic));
        }

        // ------------------------------------------------------------------ 5 · elixir de visão

        [Test]
        public void WithTheSightElixir_AMinerInTheDark_WorksAtTheNormalPace_ButIsStillInTheDark()
        {
            using var deep = new DeepCaveTests.Deep("Elixir de visão");
            deep.RunVillagers = false;
            deep.Create();
            EntityManager em = deep.Em;
            Entity v = ColonySetup.SpawnVillager(em, "Mineira", deep.DarkSpot(), Profession.Worker, 3);
            DeepCaveTests.Rest(em, v);
            deep.Caves.Light.Refresh(em, deep.Now, force: true);
            float dark = deep.Villagers.WorkSpeedNow(v);
            Alchemy.Apply(em, v, Potion.Sight, deep.Now, em.GetComponentData<VillagerBody>(v).Feet);
            float elixir = deep.Villagers.WorkSpeedNow(v);
            Assert.AreEqual(1f / CaveRules.DarkWork, elixir / dark, 1e-3f, "trabalha como no claro");
            VoxelReader w = deep.Reader;
            Assert.IsTrue(deep.Caves.Light.InTheDark(em, ref w, v), "fora do claro: o rastejante ainda o ataca");
        }

        // ------------------------------------------------------------------ 6, 8 · óleo e pele de pedra

        [Test]
        public void Oil_AddsOneAgainstTheLiving_NotTheSentinel_AndStoneskin_DefendsAndSlowsForTenMinutes()
        {
            using var hall = new Hall("Óleo e pele");
            EntityManager em = hall.Em;
            Entity guard = hall.Villager(new int3(30, Floor, 24), Profession.Guard);
            Alchemy.Apply(em, guard, Potion.Oil, hall.Now, new int3(30, Floor, 24));
            Assert.AreEqual(AlchemyRules.OilAttack, Alchemy.AttackBonus(em, guard, living: true), "contra orc, rastejante, lobo");
            Assert.AreEqual(0f, Alchemy.AttackBonus(em, guard, living: false), "contra a sentinela de pedra, nada");
            Assert.IsNotNull(Alchemy.CannotDrink(em, guard, Potion.Stoneskin), "um efeito por vez");

            Entity knight = hall.Villager(new int3(34, Floor, 24), Profession.Guard);
            double t0 = hall.Now;
            Alchemy.Apply(em, knight, Potion.Stoneskin, t0, new int3(34, Floor, 24));
            Assert.AreEqual(AlchemyRules.StoneskinDefense, Alchemy.DefenseBonus(em, knight));
            Assert.AreEqual(AlchemyRules.StoneskinWalk, Alchemy.WalkFactor(em, knight));
            VoxelReader w = VoxelReader.Create(em);
            Alchemy.Tick(em, knight, t0 + AlchemyRules.StoneskinSeconds - 1, ref w);
            Assert.AreEqual(AlchemyRules.StoneskinDefense, Alchemy.DefenseBonus(em, knight), "ainda nos 10 minutos");
            Alchemy.Tick(em, knight, t0 + AlchemyRules.StoneskinSeconds + 1, ref w);
            Assert.AreEqual(0f, Alchemy.DefenseBonus(em, knight), "passou");
            Assert.AreEqual(1f, Alchemy.WalkFactor(em, knight));
        }

        // ------------------------------------------------------------------ 7, 10 · vigor e um efeito por vez

        [Test]
        public void Vigor_TwentyPercentForADay_TenPercentSlowerTheNext_TwoDaysIfTakenHungOver_AndNoSleep()
        {
            using var hall = new Hall("Vigor");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(30, Floor, 24));
            double t0 = hall.Now;
            VoxelReader w = VoxelReader.Create(em);
            Alchemy.Apply(em, v, Potion.Vigor, t0, new int3(30, Floor, 24));
            Assert.AreEqual(AlchemyRules.VigorWork, Alchemy.WorkFactor(em, v, t0 + 10));
            Assert.IsTrue(Alchemy.Wakeful(em, v), "não sente sono");
            double day = WorldTime.DayLength;
            Alchemy.Tick(em, v, t0 + day + 10, ref w);
            Assert.AreEqual(AlchemyRules.HangoverWork, Alchemy.WorkFactor(em, v, t0 + day + 10), "ressaca no dia seguinte");
            Alchemy.Tick(em, v, t0 + 2 * day + 10, ref w);
            Assert.AreEqual(1f, Alchemy.WorkFactor(em, v, t0 + 2 * day + 10), "e depois nada");

            // Na ressaca: o efeito entra, e a ressaca seguinte dura 2 dias.
            Alchemy.Apply(em, v, Potion.Vigor, t0 + 2 * day + 20, new int3(30, Floor, 24)); // sem ressaca: 1 dia
            double t1 = t0 + 3 * day + 30;
            Alchemy.Tick(em, v, t1, ref w);
            Assert.IsTrue(Alchemy.InHangover(em, v, t1));
            Alchemy.Apply(em, v, Potion.Vigor, t1, new int3(30, Floor, 24));
            Assert.AreEqual(AlchemyRules.VigorWork, Alchemy.WorkFactor(em, v, t1 + 10));
            Hangover h = em.GetComponentData<Hangover>(v);
            Assert.AreEqual(2 * day, h.Until - h.From, 1, "ressaca de 2 dias");

            // A energia não cai com o vigor (o sistema de verdade).
            Entity worker = hall.Villager(new int3(40, Floor, 28));
            hall.Rest(worker);
            Alchemy.Apply(em, worker, Potion.Vigor, hall.Now, new int3(40, Floor, 28));
            float before = em.GetComponentData<VillagerNeeds>(worker).Energy;
            hall.Tick(200);
            Assert.AreEqual(before, em.GetComponentData<VillagerNeeds>(worker).Energy, 1e-4f, "sem sono");

            // Um efeito por vez: sob o elixir de visão, não bebe vigor.
            Entity seer = hall.Villager(new int3(44, Floor, 20));
            Alchemy.Apply(em, seer, Potion.Sight, hall.Now, new int3(44, Floor, 20));
            hall.Stock(Item.VigorTonic, 1);
            Assert.IsFalse(Alchemy.Order(em, seer, Potion.Vigor, out string why), "recusado");
            StringAssert.Contains("elixir de visão", why);
        }

        // ------------------------------------------------------------------ 9 · adubo

        [Test]
        public void Fertilizer_TheNextHarvestGrowsHalfAgainFaster_NotTheOneAfter_AndAFertilizedBedRefusesMore()
        {
            using var hall = new Hall("Adubo");
            EntityManager em = hall.Em;
            Entity field = em.CreateEntity(typeof(Field), typeof(FieldCell));
            em.SetComponentData(field, new Field { Min = new int3(30, Floor - 1, 20), Size = new int2(3, 6), Crop = Crop.Wheat });
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
            for (int i = 0; i < 18; i++) cells.Add(new FieldCell { Stage = CropStage.Growing });
            hall.Rest(hall.Villager(new int3(40, Floor, 28))); // o sistema dos aldeões é quem faz crescer
            Assert.AreEqual(AlchemyRules.FertilizerCells, Alchemy.Fertilize(em, field, out _), "uma dose: 9 blocos");
            Assert.AreEqual(AlchemyRules.FertilizerCells, Alchemy.Fertilize(em, field, out _), "a segunda: os outros 9");
            Assert.AreEqual(0, Alchemy.Fertilize(em, field, out string why), "já adubado: recusado");
            StringAssert.Contains("adubado", why);
            cells = em.GetBuffer<FieldCell>(field);
            FieldCell plain = cells[17];
            plain.Fertilized = false;
            cells[17] = plain;
            hall.Tick(40);
            cells = em.GetBuffer<FieldCell>(field);
            Assert.Greater(cells[17].Growth, 0f);
            Assert.AreEqual(AlchemyRules.FertilizerGrowth, cells[0].Growth / cells[17].Growth, 1e-3f, "50% mais rápido");
        }

        // ------------------------------------------------------------------ 11 · lutadores levam cura

        [Test]
        public void FightersCarryTheCure_OnTheWarning_RespectTheReserve_AndDrinkBelowThirtyPercent()
        {
            using var hall = new Hall("Lutadores com cura");
            EntityManager em = hall.Em;
            hall.Unlock();
            Alchemy.SetRule(em, Potion.Healing, PotionRule.FightersCarry);
            Alchemy.SetReserve(em, Potion.Healing, 1);
            hall.Stock(Item.HealingPotion, 2);
            Entity a = hall.Villager(new int3(30, Floor, 24), Profession.Guard);
            Entity b = hall.Villager(new int3(34, Floor, 24), Profession.Guard);
            hall.Tick(20);
            Assert.IsFalse(em.HasComponent<CarriedPotion>(a) || em.HasComponent<CarriedPotion>(b), "sem aviso, ninguém pega");
            em.AddComponentData(Colony.Ensure(em), new RaidWarning { ArriveAt = hall.Now + WorldTime.DayLength });
            for (int i = 0; i < 600; i++) { hall.Rest(a); hall.Rest(b); hall.Tick(); }
            int carried = (em.HasComponent<CarriedPotion>(a) ? 1 : 0) + (em.HasComponent<CarriedPotion>(b) ? 1 : 0);
            Assert.AreEqual(1, carried, "um pegou; o outro respeitou a reserva de 1");
            Assert.AreEqual(1, hall.InStock(Item.HealingPotion), "a reserva ficou");
            Entity bearer = em.HasComponent<CarriedPotion>(a) ? a : b;
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(bearer);
            n.Health = 0.2f;
            em.SetComponentData(bearer, n);
            for (int i = 0; i < 200 && em.HasComponent<CarriedPotion>(bearer); i++) { hall.Rest(bearer); hall.Tick(); }
            Assert.IsFalse(em.HasComponent<CarriedPotion>(bearer), "bebeu a dose");
            Assert.AreEqual(0.7f, em.GetComponentData<VillagerNeeds>(bearer).Health, 0.03f);

            // Quem leva dose e cai deixa a dose no chão.
            Alchemy.Carry(em, a, Potion.Healing, 1);
            int before = hall.Anywhere(Item.HealingPotion);
            Defense.KnockDown(em, a, hall.Now);
            Assert.IsFalse(em.HasComponent<CarriedPotion>(a));
            Assert.AreEqual(before + 1, hall.Anywhere(Item.HealingPotion), "no chão");
        }

        // ------------------------------------------------------------------ 12 · sem infusão

        [Test]
        public void TheHealersInfusion_IsGone()
        {
            Assert.IsNull(typeof(RegionalDiscovery).GetMethod("Brew"), "a infusão do curandeiro saiu");
        }

        // ------------------------------------------------------------------ 13 · save

        [Test]
        public void SaveAndLoad_KeepEffectsHangoverCarriedDoseFertilizedBedsRulesAndReserves()
        {
            string json;
            double t0;
            using (var hall = new Hall("Antes do save"))
            {
                EntityManager em = hall.Em;
                hall.Unlock();
                t0 = hall.Now;
                Entity seer = hall.Villager(new int3(30, Floor, 24));
                Alchemy.Apply(em, seer, Potion.Sight, t0, new int3(30, Floor, 24));
                Entity tired = hall.Villager(new int3(34, Floor, 24));
                Alchemy.Apply(em, tired, Potion.Vigor, t0 - WorldTime.DayLength - 10, new int3(34, Floor, 24));
                VoxelReader w = VoxelReader.Create(em);
                Alchemy.Tick(em, tired, t0, ref w);
                Assert.IsTrue(Alchemy.InHangover(em, tired, t0));
                Entity guard = hall.Villager(new int3(38, Floor, 24), Profession.Guard);
                Alchemy.Carry(em, guard, Potion.Healing, 1);
                Entity field = em.CreateEntity(typeof(Field), typeof(FieldCell));
                em.SetComponentData(field, new Field { Min = new int3(30, Floor - 1, 20), Size = new int2(3, 3), Crop = Crop.Wheat, FertilizeMarked = true });
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
                for (int i = 0; i < 9; i++) cells.Add(new FieldCell { Stage = CropStage.Growing });
                Alchemy.Fertilize(em, field, out _);
                Alchemy.SetRule(em, Potion.Stoneskin, PotionRule.MeleeNear);
                Alchemy.SetReserve(em, Potion.Fever, 3);
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Depois do save");
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            using (var q = r.CreateEntityQuery(typeof(PotionEffect)))
            using (var effects = q.ToComponentDataArray<PotionEffect>(Allocator.Temp))
            {
                Assert.AreEqual(1, effects.Length, "o elixir (o vigor já tinha passado)");
                Assert.AreEqual(Potion.Sight, effects[0].Kind);
                Assert.AreEqual(t0 + AlchemyRules.SightDays * WorldTime.DayLength, effects[0].Until, 1e-3);
            }
            using (var q = r.CreateEntityQuery(typeof(Hangover)))
                Assert.AreEqual(1, q.CalculateEntityCount(), "a ressaca pendente");
            using (var q = r.CreateEntityQuery(typeof(CarriedPotion)))
            using (var doses = q.ToComponentDataArray<CarriedPotion>(Allocator.Temp))
            {
                Assert.AreEqual(1, doses.Length);
                Assert.AreEqual(Potion.Healing, doses[0].Kind);
            }
            using (var q = r.CreateEntityQuery(typeof(Field)))
            {
                Entity f = q.GetSingletonEntity();
                Assert.IsTrue(r.GetComponentData<Field>(f).FertilizeMarked);
                int fertile = 0;
                foreach (FieldCell c in r.GetBuffer<FieldCell>(f)) if (c.Fertilized) fertile++;
                Assert.AreEqual(9, fertile, "o canteiro adubado");
            }
            Assert.AreEqual(PotionRule.MeleeNear, Alchemy.Rule(r, Potion.Stoneskin));
            Assert.AreEqual(3, Alchemy.Reserve(r, Potion.Fever));
            Assert.AreEqual(PotionRule.Healer, Alchemy.Rule(r, Potion.Healing), "a padrão ficou");
        }
    }
}
