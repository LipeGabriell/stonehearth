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
    /// <summary>H4-3 · Parte A, o frio como regra: o nível de cada lugar, a roupa, o Calor, a
    /// hipotermia, o fogo, a nevasca e a tenda (aceites 1 a 6, 13 e o save).</summary>
    public class FrostTests
    {
        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        const float Dt = 0.25f;
        const double Hour = WorldTime.DayLength / 24.0;

        /// <summary>Um salão aberto na rocha (sem teto: a rocha de cima não está carregada).</summary>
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
                // Inverno, meio-dia (dia 19 é o primeiro do inverno).
                SetDay(19, 12f);
            }

            public void SetDay(int day, float hour) =>
                Em.SetComponentData(Colony.Ensure(Em), new WorldTime { Seconds = (day - 1) * (double)WorldTime.DayLength + hour * Hour });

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

            public Entity Villager(int3 feet, Profession p = Profession.Worker) => ColonySetup.SpawnVillager(Em, "Teste", feet, p, 7);

            public void Rest(Entity v)
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            /// <summary>O Calor deste aldeão, posto em value e com a última conta uma hora atrás.</summary>
            public void SetWarmth(Entity v, float value)
            {
                Warmth w = Em.HasComponent<Warmth>(v) ? Em.GetComponentData<Warmth>(v) : default;
                w.Value = value;
                w.Since = Now - Hour;
                if (Em.HasComponent<Warmth>(v)) Em.SetComponentData(v, w);
                else Em.AddComponentData(v, w);
            }

            public Warmth WarmthOf(Entity v) => Em.GetComponentData<Warmth>(v);

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        // ------------------------------------------------------------------ 1, 2 · o nível

        [Test]
        public void TheLevel_FollowsTheTable_TemperateIsAlmostAlwaysZero_TheMassifInABlizzardNightIsThree()
        {
            var summer = new FrostPlace();
            Assert.AreEqual(0, Frost.Level(summer), "vila temperada no verão: 0");
            summer.Night = true;
            Assert.AreEqual(0, Frost.Level(summer), "a noite só pesa no frio de base");
            var winterNight = new FrostPlace { Winter = true, Night = true };
            Assert.AreEqual(1, Frost.Level(winterNight), "inverno, à noite, ao relento: 1");
            winterNight.Sheltered = true;
            Assert.AreEqual(0, Frost.Level(winterNight), "sob teto: 0");
            var massif = new FrostPlace { ColdBiome = true, High = true, Winter = true, Night = true, Blizzard = true };
            Assert.AreEqual(3, Frost.Level(massif), "acima de 81, noite de inverno com nevasca: 3 (limitado)");
            massif.NearFire = true;
            Assert.AreEqual(0, Frost.Level(massif), "a até 5 blocos de fogo aceso vira 0");
            // A nevasca fora do frio de base é neve comum: +1 só pela neve.
            Assert.AreEqual(2, Frost.Level(new FrostPlace { Winter = true, Blizzard = true }));
            Assert.AreEqual(2, Frost.Level(new FrostPlace { Winter = true, Snowing = true }));
            // No bioma Frio a neve já conta (não soma de novo).
            Assert.AreEqual(2, Frost.Level(new FrostPlace { ColdBiome = true, Winter = true, Snowing = true }));
        }

        // ------------------------------------------------------------------ 3, 13 · roupa, elixir e Calor

        [Test]
        public void InLevelTwo_NakedLosesTen_WithAVestFour_WithACoatGainsTwenty_AndTheElixirAddsToTheClothes()
        {
            Assert.AreEqual(90f, Frost.Advance(100f, Frost.Felt(2, 0), false, 1, out _), 1e-4f, "sem roupa: −10 por hora");
            Assert.AreEqual(96f, Frost.Advance(100f, Frost.Felt(2, FrostRules.VestLevels), false, 1, out _), 1e-4f, "com colete: −4");
            Assert.AreEqual(70f, Frost.Advance(50f, Frost.Felt(2, FrostRules.CoatLevels), false, 1, out _), 1e-4f, "com casaco: +20");
            Assert.AreEqual(90f, Frost.Advance(50f, 0, true, 1, out _), 1e-4f, "junto ao fogo: +40");
            Assert.AreEqual(0, Frost.Felt(3, FrostRules.VestLevels + AlchemyRules.WarmthLevels), "o elixir soma com a roupa");
            Assert.AreEqual(1, Frost.Felt(3, AlchemyRules.WarmthLevels));
            Assert.AreEqual(0f, Frost.Advance(5f, 3, false, 1, out double atZero), "a 0 não passa de 0");
            Assert.AreEqual(0.75, atZero, 1e-6, "e as horas a 0 são as da hipotermia");
            Assert.AreEqual(FrostRules.ChillyWork, Frost.WorkFactor(40f));
            Assert.AreEqual(FrostRules.FreezingWork, Frost.WorkFactor(10f));
            Assert.AreEqual(WarmthBand.Hypothermia, Frost.Band(0f));
        }

        [Test]
        public void AVillager_WithAVestOrCoat_IsProtected_AndTheCoatIsNoArmour_AndTheElixirAdds()
        {
            using var hall = new Hall("Roupa");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(30, Floor, 24));
            Assert.AreEqual(0, Frost.Protection(em, v));
            em.AddComponentData(v, new Equipment { Vest = true });
            Assert.AreEqual(FrostRules.VestLevels, Frost.Protection(em, v));
            float vestDefense = Combat.Defense(Profession.Guard, em.GetComponentData<Equipment>(v));
            em.SetComponentData(v, new Equipment { Coat = true });
            Assert.AreEqual(FrostRules.CoatLevels, Frost.Protection(em, v));
            Assert.Less(Combat.Defense(Profession.Guard, em.GetComponentData<Equipment>(v)), vestDefense, "o casaco não é armadura");
            Alchemy.Apply(em, v, Potion.Warmth, hall.Now, new int3(30, Floor, 24));
            Assert.AreEqual(FrostRules.CoatLevels + AlchemyRules.WarmthLevels, Frost.Protection(em, v), "o elixir soma com a roupa");
            Assert.IsTrue(Alchemy.Of(Item.WarmthElixir, out Potion p) && p == Potion.Warmth, "o elixir fora da fileira 124..130");
            Assert.AreEqual(Item.WarmthElixir, Alchemy.ItemOf(Potion.Warmth));
            int recipe = System.Array.FindIndex(Recipes.All, r => r.Out == Item.WarmthElixir);
            Assert.IsTrue(Recipes.All[recipe].Alchemy && Recipes.All[recipe].In1 == Item.Snowflower);
            int coat = System.Array.FindIndex(Recipes.All, r => r.Out == Item.FurCoat);
            Assert.AreEqual(Profession.Tanner, Recipes.All[coat].Profession);
            Assert.AreEqual(Item.ThickPelt, Recipes.All[coat].In1);
        }

        [Test]
        public void ACold_Villager_PutsOnTheCoatFromTheStock_TheVestGoesBack()
        {
            using var hall = new Hall("Vestir");
            EntityManager em = hall.Em;
            WeatherSystem.Set(em, WeatherKind.Snow, 48f);
            Entity v = hall.Villager(new int3(28, Floor, 24));
            em.AddComponentData(v, new Equipment { Vest = true });
            hall.Stock(Item.FurCoat, 1);
            hall.Tick(2);
            hall.SetWarmth(v, 100f);
            hall.Tick(2);
            Assert.Greater(hall.WarmthOf(v).Felt, 0, $"sente frio (nível {hall.WarmthOf(v).Level})");
            for (int i = 0; i < 400 && !em.GetComponentData<Equipment>(v).Coat; i++) { hall.Rest(v); hall.Tick(); }
            Assert.IsTrue(em.GetComponentData<Equipment>(v).Coat, "vestiu o casaco");
            Assert.IsFalse(em.GetComponentData<Equipment>(v).Vest, "um por vez");
            Assert.AreEqual(0, hall.InStock(Item.FurCoat));
        }

        // ------------------------------------------------------------------ 4 · hipotermia e fogo

        [Test]
        public void AtZero_TheVillagerLosesHealth_AndGoesToTheFire_WhereTheWarmthComesBackFortyAnHour()
        {
            using var hall = new Hall("Hipotermia");
            EntityManager em = hall.Em;
            WeatherSystem.Set(em, WeatherKind.Snow, 48f);
            Entity v = hall.Villager(new int3(30, Floor, 24));
            hall.Tick(2);
            Assert.GreaterOrEqual(Frost.LevelAt(em, new int3(30, Floor, 24)), 2, "inverno e neve ao relento");
            hall.Rest(v);
            float health = em.GetComponentData<VillagerNeeds>(v).Health;
            hall.SetWarmth(v, 2f);
            hall.Tick();
            Assert.AreEqual(0f, hall.WarmthOf(v).Value, "chegou a 0");
            Assert.Less(em.GetComponentData<VillagerNeeds>(v).Health, health, "perde vida");
            // Um forno aceso no salão: vai até ele e se aquece.
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Oven, new int3(40, Floor, 24), 0, out Entity oven, built: true, check: false));
            hall.Tick();
            bool warming = false;
            for (int i = 0; i < 600 && !warming; i++)
            {
                hall.Rest(v);
                hall.Tick();
                VillagerTask t = em.GetComponentData<VillagerTask>(v);
                warming = t.Kind == TaskKind.WarmUp && t.Index == 1
                    && math.distance(em.GetComponentData<VillagerBody>(v).Position, new float3(41f, Floor, 25f)) <= FrostRules.FireReach;
            }
            Assert.IsTrue(warming, $"foi ao fogo: {em.GetComponentData<VillagerTask>(v).Kind}");
            hall.SetWarmth(v, 10f);
            hall.Tick();
            Assert.AreEqual(50f, hall.WarmthOf(v).Value, 0.5f, "junto ao fogo: +40 por hora");
            Assert.IsTrue(hall.WarmthOf(v).NearFire);
        }

        [Test]
        public void Hypothermia_UntilTheEnd_TheVillagerFallsAsWounded()
        {
            using var hall = new Hall("Caiu de frio");
            EntityManager em = hall.Em;
            WeatherSystem.Set(em, WeatherKind.Snow, 48f);
            Entity v = hall.Villager(new int3(20, Floor, 24));
            hall.Tick(2);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
            n.Health = 0.07f;
            em.SetComponentData(v, n);
            hall.SetWarmth(v, 0f);
            Warmth w = hall.WarmthOf(v);
            w.Since = hall.Now - 2 * Hour;
            em.SetComponentData(v, w);
            hall.Tick();
            Assert.IsTrue(em.HasComponent<KnockedOut>(v), "cai, como ferido");
        }

        // ------------------------------------------------------------------ 5, 6 · nevasca

        [Test]
        public void TheBlizzard_ComesOnlyInWinterAndTheShoulders_IsForetoldADayAhead_AndSlowsTheColdGround()
        {
            Assert.IsTrue(WeatherSystem.BlizzardSeason(19.5 * WorldTime.DayLength), "inverno");
            Assert.IsFalse(WeatherSystem.BlizzardSeason(9.5 * WorldTime.DayLength), "meio do verão");
            Assert.IsTrue(WeatherSystem.BlizzardSeason(17.5 * WorldTime.DayLength), "fim do outono");
            Assert.IsTrue(WeatherSystem.BlizzardSeason(24.5 * WorldTime.DayLength + 1.0 * WorldTime.DayLength), "começo da primavera");
            // Em dois anos de tempo, as nevascas: só nessas épocas, de meio dia a um dia e meio, e a
            // previsão as diz no dia (a mesma conta que o tempo fará).
            var w = new Weather { Until = 10 * Hour, Seed = 0x9E3779B9u };
            int blizzards = 0;
            var forecast = new WeatherKind[3];
            for (int guard = 0; guard < 4000 && w.Until < 48 * WorldTime.DayLength; guard++)
            {
                double start = w.Until;
                Weather before = w;
                WeatherSystem.Advance(ref w, start);
                if (w.Kind != WeatherKind.Blizzard) continue;
                blizzards++;
                Assert.IsTrue(WeatherSystem.BlizzardSeason(start), $"nevasca no dia {start / WorldTime.DayLength:0.0}");
                double hours = (w.Until - start) / Hour;
                Assert.GreaterOrEqual(hours, FrostRules.BlizzardMinHours - 1e-3);
                Assert.LessOrEqual(hours, FrostRules.BlizzardMaxHours + 1e-3);
                // Um dia antes, a previsão já a mostra (a nevasca dura 12 h ou mais: pega a luz de algum dia).
                WeatherSystem.Forecast(before, start - WorldTime.DayLength, forecast);
                bool shown = forecast[0] == WeatherKind.Blizzard || forecast[1] == WeatherKind.Blizzard || forecast[2] == WeatherKind.Blizzard;
                Assert.IsTrue(shown, $"a previsão de um dia antes mostra a nevasca do dia {start / WorldTime.DayLength:0.0}");
            }
            Assert.Greater(blizzards, 0, "alguma nevasca em dois anos");
        }

        [Test]
        public void InTheBlizzard_TheColdGroundWalksAtSixtyPercent_AndAGroupWithATentStopsAndPitchesIt()
        {
            using var hall = new Hall("Nevasca");
            EntityManager em = hall.Em;
            Entity v = hall.Villager(new int3(30, Floor, 24));
            hall.Tick(2);
            Warmth w = hall.WarmthOf(v);
            w.ColdGround = true;
            em.SetComponentData(v, w);
            WeatherSystem.Set(em, WeatherKind.Blizzard, 12f);
            hall.Tick();
            // Um grupo da vila na estrada, num trecho alto (acima de 81): para e arma a tenda.
            Entity g = em.CreateEntity(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
            em.GetBuffer<TravelStep>(g).Add(new TravelStep { Cell = new int3(30, 90, 24) });
            em.GetBuffer<TravelStep>(g).Add(new TravelStep { Cell = new int3(31, 90, 24) });
            hall.Stock(Item.Tent, 1);
            hall.Stock(Item.Log, 3);
            hall.Tick();
            Frost.PackTent(em, g);
            Assert.IsTrue(em.HasComponent<TravelTent>(g), "a tenda saiu do estoque com o grupo");
            Assert.AreEqual(FrostRules.TravelTentLogs, em.GetComponentData<TravelTent>(g).Logs);
            Assert.IsTrue(Frost.HoldsGroup(em, g, 0f, hall.Now), "a nevasca prende o grupo no frio");
            TravelTent tent = em.GetComponentData<TravelTent>(g);
            Assert.IsTrue(tent.Pitched, "armou a tenda");
            Assert.Greater(tent.FireUntil, hall.Now, "e acendeu o fogo com uma tora");
            Assert.AreEqual(FrostRules.TravelTentLogs - 1, tent.Logs);
            // Um trecho baixo e temperado não prende.
            Entity low = em.CreateEntity(typeof(TravelGroup), typeof(TravelStep), typeof(TravelMember));
            em.GetBuffer<TravelStep>(low).Add(new TravelStep { Cell = new int3(30, 20, 24) });
            bool coldBiome = TerrainGenerator.Column(30, 24, VoxelWorldBootstrap.TerrainContextOf(em)).Biome == Biome.Cold;
            Assert.AreEqual(coldBiome, Frost.HoldsGroup(em, low, 0f, hall.Now));
            // Acabou a nevasca: segue, e a tenda é desarmada.
            WeatherSystem.Set(em, WeatherKind.Clear, 12f);
            Assert.IsFalse(Frost.HoldsGroup(em, g, 0f, hall.Now));
            Assert.IsFalse(em.GetComponentData<TravelTent>(g).Pitched);
        }

        // ------------------------------------------------------------------ tenda armada

        [Test]
        public void APitchedTent_IsARoof_WithALogItIsAFireForHalfADay()
        {
            using var hall = new Hall("Tenda");
            EntityManager em = hall.Em;
            WeatherSystem.Set(em, WeatherKind.Snow, 48f);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Tent, new int3(30, Floor, 24), 0, out Entity tent, built: true, check: false));
            hall.Tick();
            int open = Frost.LevelAt(em, new int3(20, Floor, 24));
            Assert.AreEqual(math.max(0, open - 1), Frost.LevelAt(em, new int3(31, Floor, 25)), "sob a lona: teto");
            Assert.AreEqual(math.max(0, open - 1), Frost.LevelAt(em, new int3(30, Floor, 23)));
            Frost.Stoke(em, tent, hall.Now);
            Assert.AreEqual(0, Frost.LevelAt(em, new int3(31, Floor, 25)), "com a tora acesa: fogo");
            Assert.AreEqual(hall.Now + FrostRules.TentFireDays * WorldTime.DayLength, em.GetComponentData<TentFire>(tent).Until, 1e-3);
            hall.SetDay(19, 12f + 13f);
            Assert.AreEqual(math.max(0, Frost.LevelAt(em, new int3(20, Floor, 24)) - 1), Frost.LevelAt(em, new int3(31, Floor, 25)), "sem lenha, só teto");
        }

        // ------------------------------------------------------------------ save

        [Test]
        public void SaveAndLoad_KeepWarmthCoatBlizzardTentFireAndTheGroupsTent()
        {
            string json;
            double t0;
            using (var hall = new Hall("Frio antes do save"))
            {
                EntityManager em = hall.Em;
                t0 = hall.Now;
                Entity v = hall.Villager(new int3(30, Floor, 24));
                hall.Tick(2);
                em.AddComponentData(v, new Equipment { Coat = true });
                Warmth w = hall.WarmthOf(v);
                w.Value = 17f;
                w.Felt = 2;
                w.ColdGround = true;
                em.SetComponentData(v, w);
                WeatherSystem.Set(em, WeatherKind.Blizzard, 10f);
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Tent, new int3(36, Floor, 24), 0, out Entity tent, built: true, check: false));
                Frost.Stoke(em, tent, t0);
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Frio depois do save");
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            using (var q = r.CreateEntityQuery(typeof(Warmth), typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
            {
                Assert.AreEqual(1, all.Length);
                Warmth w = r.GetComponentData<Warmth>(all[0]);
                Assert.AreEqual(17f, w.Value, 1e-4f, "o Calor baixo");
                Assert.AreEqual(2, w.Felt);
                Assert.IsTrue(w.ColdGround);
                Assert.IsTrue(r.GetComponentData<Equipment>(all[0]).Coat, "o casaco");
            }
            Assert.AreEqual(WeatherKind.Blizzard, WeatherSystem.KindNow(r), "a nevasca no meio");
            using (var q = r.CreateEntityQuery(typeof(TentFire)))
            using (var fires = q.ToComponentDataArray<TentFire>(Allocator.Temp))
            {
                Assert.AreEqual(1, fires.Length, "a tenda armada, com o fogo");
                Assert.AreEqual(t0 + FrostRules.TentFireDays * WorldTime.DayLength, fires[0].Until, 1e-3);
            }
        }

        // ------------------------------------------------------------------ bordas e telas

        [Test]
        public void LakeIce_CutOverWater_ClosesAgainAfterFiveWinterDays_OnlyWinterCounts_AndItIsSaved()
        {
            string json;
            var cell = new int3(40, Floor + 1, 28);
            using (var hall = new Hall("Gelo de lago"))
            {
                EntityManager em = hall.Em;
                VoxelWorldBootstrap.RequestEdit(em, cell - new int3(0, 1, 0), BlockIds.Water);
                VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.Ice);
                VoxelWorldBootstrap.RequestEdit(em, new int3(20, Floor + 1, 28), BlockIds.Ice); // gelo sobre rocha: paredão
                VoxelWorldBootstrap.RequestEdit(em, new int3(20, Floor, 28), BlockIds.Stone);
                hall.Tick();
                VoxelReader w = VoxelReader.Create(em);
                Assert.IsTrue(LakeIce.OverWater(ref w, cell), "gelo sobre água: de lago");
                Assert.IsFalse(LakeIce.OverWater(ref w, new int3(20, Floor + 1, 28)), "gelo sobre rocha: não se refaz");
                // O salão do teste não tem gerador (bioma): a célula entra como o corte a guardaria.
                VoxelWorldBootstrap.RequestEdit(em, cell, BlockIds.Air);
                hall.Tick();
                LakeIce.Buffer(em).Add(new CutLakeIce { Cell = cell });
                w = VoxelReader.Create(em);
                LakeIce.Tick(em, ref w, winter: false, hours: 500f);
                Assert.AreEqual(0f, LakeIce.Buffer(em)[0].WinterHours, "fora do inverno não conta");
                LakeIce.Tick(em, ref w, winter: true, hours: LakeIceRules.RegrowDays * 24f - 1f);
                hall.Tick();
                Assert.AreEqual(BlockIds.Air, VoxelReader.Create(em).Block(cell), "ainda aberto");
                json = JsonUtility.ToJson(GameSave.Capture(em));
            }
            using var after = new Hall("Gelo de lago depois do save");
            EntityManager r = after.Em;
            GameSave.RestoreColony(r, JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Assert.AreEqual(1, LakeIce.Buffer(r).Length, "o corte guardado");
            Assert.AreEqual(LakeIceRules.RegrowDays * 24f - 1f, LakeIce.Buffer(r)[0].WinterHours, 1e-3f);
            VoxelReader rw = VoxelReader.Create(r);
            LakeIce.Tick(r, ref rw, winter: true, hours: 1f);
            after.Tick();
            Assert.AreEqual(BlockIds.Ice, VoxelReader.Create(r).Block(cell), "com 5 dias de inverno o gelo se fecha");
            Assert.AreEqual(0, LakeIce.Buffer(r).Length);
        }

        [Test]
        public void TheAltitudeGarden_CanGrowSnowflowers_AndKeepsItInTheSave()
        {
            using var hall = new Hall("Horto de flor-da-neve");
            EntityManager em = hall.Em;
            Entity colony = Colony.Ensure(em);
            DynamicBuffer<RegionalSite> sites = em.HasBuffer<RegionalSite>(colony) ? em.GetBuffer<RegionalSite>(colony) : em.AddBuffer<RegionalSite>(colony);
            sites.Add(new RegionalSite { Chamber = new int2(1, 1), Highland = true, Cultivated = true, Snowflower = true, Bed = new int3(30, Floor, 24) });
            sites.Add(new RegionalSite { Chamber = new int2(2, 2), Highland = true, Cultivated = true, Bed = new int3(31, Floor, 24) });
            sites.Add(new RegionalSite { Chamber = new int2(3, 3), Cultivated = true, Bed = new int3(32, Floor, 24) });
            Assert.AreEqual(BlockIds.Snowflower, RegionalDiscovery.CropOf(sites[0]));
            Assert.AreEqual(BlockIds.BerryBush, RegionalDiscovery.CropOf(sites[1]), "o horto de ervas");
            Assert.AreEqual(BlockIds.Mushroom, RegionalDiscovery.CropOf(sites[2]), "a caverna");
            string json = JsonUtility.ToJson(new SitesBox { sites = RegionalDiscovery.Capture(em, colony) });
            em.GetBuffer<RegionalSite>(colony).Clear();
            RegionalDiscovery.Restore(em, colony, JsonUtility.FromJson<SitesBox>(json).sites);
            Assert.IsTrue(em.GetBuffer<RegionalSite>(colony)[0].Snowflower, "volta do save com a flor-da-neve");
            Assert.IsFalse(em.GetBuffer<RegionalSite>(colony)[1].Snowflower);
        }

        [System.Serializable]
        class SitesBox { public RegionalDiscovery.SiteDto[] sites; }

        [Test]
        public void TheStuckPanel_SaysHowManyAreFreezing_InEachPlace()
        {
            using var hall = new Hall("Gelando no painel");
            EntityManager em = hall.Em;
            Entity a = hall.Villager(new int3(30, Floor, 24));
            Entity b = hall.Villager(new int3(32, Floor, 24));
            Entity c = hall.Villager(new int3(34, Floor, 24));
            hall.Tick(2);
            foreach (Entity v in new[] { a, b, c })
            {
                Warmth w = hall.WarmthOf(v);
                w.Value = v == c ? 60f : 10f;
                w.Since = hall.Now;
                em.SetComponentData(v, w);
            }
            var stuck = new Bottlenecks();
            stuck.Refresh(em, force: true);
            Bottleneck line = stuck.Lines.Find(l => l.Kind == BottleneckKind.Freezing);
            Assert.AreEqual("2 gelando", line.Title, "os dois abaixo de 25; o de 60 não");
            Assert.AreEqual(Settlements.Village(em), line.Place);
            Assert.IsTrue(line.Grave);
        }
    }
}
