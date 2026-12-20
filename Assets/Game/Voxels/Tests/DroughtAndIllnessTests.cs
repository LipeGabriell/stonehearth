using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>Drought and illness (H2-5), in a hall carved from the rock (x 16..47, z 16..31, y -124..-113).</summary>
    public class DroughtAndIllnessTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit, _water;
        ConstructionSystem _construction;
        StockSystem _stockSystem;
        VillagerSystem _villagers;
        MechanicsSystem _mechanics;
        Entity _pile;

        const int Floor = -124;
        static readonly int3 HallMin = new int3(16, Floor, 16);
        static readonly int3 HallMax = new int3(47, -113, 31);
        const float Dt = 0.25f;

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("DroughtAndIllnessTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _construction = _world.CreateSystemManaged<ConstructionSystem>();
            _stockSystem = _world.CreateSystemManaged<StockSystem>();
            _villagers = _world.CreateSystemManaged<VillagerSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _water = _world.CreateSystem<WaterSimulationSystem>();
            _mechanics = _world.CreateSystemManaged<MechanicsSystem>();

            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            using (var q = _em.CreateEntityQuery(typeof(WaterSettings)))
            {
                var settings = q.GetSingleton<WaterSettings>();
                settings.FixedStepsPerUpdate = 1;
                q.SetSingleton(settings);
            }
            Entity colony = Colony.Ensure(_em);
            Colony.SetClock(_em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
            _em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });

            for (int sx = 1; sx <= 2; sx++)
                VoxelWorldBootstrap.RequestLoad(_em, new int3(sx, -8, 1));
            Tick();
            for (int x = HallMin.x; x <= HallMax.x; x++)
            for (int y = HallMin.y; y <= HallMax.y; y++)
            for (int z = HallMin.z; z <= HallMax.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
            _pile = StockpileOps.Create(_em, new int3(17, Floor, 17), new int2(6, 4));
        }

        [TearDown]
        public void TearDown()
        {
            if (_world != null && _world.IsCreated)
                _world.Dispose();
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
                _water.Update(_world.Unmanaged);
                _mechanics.Update();
            }
        }

        void Stock(Item item, int count) => StockpileOps.Deposit(_em.GetBuffer<StockpileSlot>(_pile), item, count);

        int InStock(Item item) => StockpileOps.Count(_em.GetBuffer<StockpileSlot>(_pile), item);

        Entity Villager(int3 feet, Profession profession = Profession.Worker) =>
            ColonySetup.SpawnVillager(_em, "Teste", feet, profession, 7);

        void FeedAndRest(Entity v)
        {
            if (!_em.Exists(v)) return;
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v);
            n.Food = 1f;
            n.Energy = 1f;
            _em.SetComponentData(v, n);
        }

        /// <summary>The clock at an hour of a day (WorldTime.Day counts from 1).</summary>
        void At(int day, float hour) =>
            _em.SetComponentData(Colony.Ensure(_em), new WorldTime { Seconds = (day - 1) * (double)WorldTime.DayLength + hour * WorldTime.DayLength / 24f });

        int Today => _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Day;

        /// <summary>The same hour of the next day.</summary>
        void NextDay()
        {
            Entity colony = Colony.Ensure(_em);
            _em.SetComponentData(colony, new WorldTime { Seconds = _em.GetComponentData<WorldTime>(colony).Seconds + WorldTime.DayLength });
        }

        /// <summary>A closed hut (walls all round and a roof) over x0..x1, z0..z1.</summary>
        void Hut(int x0, int x1, int z0, int z1)
        {
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                bool wall = x == x0 || x == x1 || z == z0 || z == z1;
                for (int y = Floor; y <= Floor + 4; y++)
                    if (wall || y == Floor + 4) VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Stone);
            }
            Tick();
        }

        static Illness ColdUntil(double until)
        {
            Illness cold = Colds.Cold(0);
            cold.Until = until;
            return cold;
        }

        int WaterIn(int3 min, int3 max)
        {
            int total = 0;
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
                if (VoxelWorldBootstrap.TryGetWater(_em, new int3(x, y, z), out byte w)) total += w;
            return total;
        }

        // ================================================================== drought

        [Test]
        public void DrySummerDays_BringADrought_WithNoDateOnTheCalendar_AndTwoRainyDaysEndIt()
        {
            // The weather never draws a drought as a spell any more, in any season.
            var spell = new Weather { Until = 0, Seed = 0x9E3779B9u };
            for (int i = 0; i < 400; i++)
            {
                WeatherSystem.Advance(ref spell, spell.Until);
                Assert.AreNotEqual(WeatherKind.Drought, spell.Kind);
            }

            int summer = WorldTime.DaysPerSeason + 1; // the first day of summer
            var w = new Weather { Dryness = WeatherRules.StartDryness };
            WeatherSystem.Count(ref w, summer);
            for (int d = 1; d <= 7; d++) WeatherSystem.Count(ref w, summer + d); // seven dry days end
            Assert.GreaterOrEqual(w.Dryness, WeatherRules.DroughtFrom);
            Assert.IsTrue(w.Drought, "seven dry days: a drought");
            Assert.AreEqual(1f, WeatherSystem.GrowthFactor(w, 0) / WeatherSystem.DroughtGrowth, 1e-5f, "crops without water at 0.4");

            for (int d = 8; d <= 9; d++)
            {
                w.Kind = WeatherKind.Rain;
                WeatherSystem.Count(ref w, summer + d - 1);
                w.Kind = WeatherKind.Clear;
                WeatherSystem.Count(ref w, summer + d);
            }
            Assert.Less(w.Dryness, WeatherRules.DroughtUntil);
            Assert.AreEqual(30f, w.Dryness, 1e-4f);
            Assert.IsFalse(w.Drought, "two days of rain end it");

            // The forecast tells the dryness of the coming days and the day the drought starts.
            var dry = new Weather { Until = 1e9, Seed = 7u, Dryness = 50f, DayCounted = summer };
            var expected = new float[3];
            int startsOn = WeatherSystem.ForecastDryness(dry, (summer - 1) * (double)WorldTime.DayLength + 1, expected);
            Assert.AreEqual(0, startsOn);
            Assert.AreEqual(50f + WeatherRules.DrySummerDay, expected[0], 1e-4f);
        }

        [Test]
        public void Springs_AtFullDryness_RunAtThirtyPercent_AndStillWaterStaysPut()
        {
            for (int x = 18; x <= 33; x++) VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - 1, 20), BlockIds.Air);
            var pocket = new int3(40, Floor - 2, 28);
            VoxelWorldBootstrap.RequestEdit(_em, pocket, BlockIds.Air);
            Tick();
            VoxelWorldBootstrap.RequestWater(_em, pocket, Water.Max);
            Tick(3);
            Assert.AreEqual(Water.Max, WaterIn(pocket, pocket));

            WeatherRules.SetDryness(_em, 100f);
            Assert.IsTrue(WeatherRules.InDrought(_em));
            using (var q = _em.CreateEntityQuery(typeof(WaterState)))
                q.GetSingleton<WaterState>().Springs.Add(new WaterSpring { Voxel = new int3(18, Floor - 1, 20), RatePerStep = 10 });
            Tick(30);
            int delivered = WaterIn(new int3(18, Floor - 1, 20), new int3(33, Floor, 20));
            Assert.AreEqual(10 * 30 * 0.3f, delivered, 10 * 30 * 0.3f * 0.05f, "a spring gives 30% of its flow at 100");
            Assert.AreEqual(Water.Max, WaterIn(pocket, pocket), "dammed water does not go anywhere");
        }

        [Test]
        public void ADamFedChannel_KeepsAFieldGrowing_InADrought_AndTheDryFieldGrowsAtFourTenths()
        {
            At(WorldTime.DaysPerSeason + 2, 12f); // summer
            for (int x = 36; x <= 39; x++) VoxelWorldBootstrap.RequestEdit(_em, new int3(x, Floor - 1, 26), BlockIds.Air);
            Tick();
            WeatherSystem.Set(_em, WeatherKind.Drought, 72);
            using (var q = _em.CreateEntityQuery(typeof(WaterState)))
                q.GetSingleton<WaterState>().Springs.Add(new WaterSpring { Voxel = new int3(39, Floor - 1, 26), RatePerStep = 16 });

            Entity Plant(int3 ground)
            {
                Entity field = _em.CreateEntity(typeof(Field), typeof(FieldCell));
                _em.SetComponentData(field, new Field { Min = ground, Size = new int2(1, 1) });
                _em.GetBuffer<FieldCell>(field).Add(new FieldCell { Stage = CropStage.Growing });
                return field;
            }
            Villager(new int3(20, Floor, 20)); // the village's day runs with someone in it
            Entity channel = Plant(new int3(37, Floor - 1, 25));
            Entity dry = Plant(new int3(28, Floor - 1, 20));
            for (int i = 0; i < 200 && WaterIn(new int3(37, Floor - 1, 26), new int3(37, Floor - 1, 26)) < Water.Max / 2; i++) Tick();
            Assert.GreaterOrEqual(WaterIn(new int3(37, Floor - 1, 26), new int3(37, Floor - 1, 26)), Water.Max / 2, "the weakened spring still fills the channel");
            float channel0 = _em.GetBuffer<FieldCell>(channel)[0].Growth, dry0 = _em.GetBuffer<FieldCell>(dry)[0].Growth;
            Tick(40);
            float grew = _em.GetBuffer<FieldCell>(channel)[0].Growth - channel0;
            float slowed = _em.GetBuffer<FieldCell>(dry)[0].Growth - dry0;
            Assert.Greater(grew, 0f);
            Assert.AreEqual(grew * WeatherSystem.DroughtGrowth, slowed, grew * 1e-3f);
        }

        [Test]
        public void AWell_WatersAFieldForADay_AndADroughtDoublesTheDraw()
        {
            At(WorldTime.DaysPerSeason + 2, 9f); // summer morning
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Well, new int3(32, Floor, 22), 0, out Entity well));
            int3 wellAt = _em.GetComponentData<MechanicalPart>(well).Anchor;
            Entity farmer = Villager(new int3(24, Floor, 24), Profession.Farmer);
            Entity field = _em.CreateEntity(typeof(Field), typeof(FieldCell));
            _em.SetComponentData(field, new Field { Min = new int3(26, Floor - 1, 26), Size = new int2(1, 1) });
            _em.GetBuffer<FieldCell>(field).Add(new FieldCell { Stage = CropStage.Growing });

            int Draw(out bool atTheWell)
            {
                int ticks = 0;
                atTheWell = false;
                for (int i = 0; i < 1500 && _em.GetBuffer<FieldCell>(field)[0].WaterDays <= 0f; i++)
                {
                    FeedAndRest(farmer);
                    Tick();
                    VillagerTask task = _em.GetComponentData<VillagerTask>(farmer);
                    if (task.Kind != TaskKind.WaterField || task.Step != 1) continue;
                    ticks++;
                    atTheWell |= math.distance((float3)_em.GetComponentData<VillagerBody>(farmer).Feet, wellAt) < 2.5f;
                }
                return ticks;
            }

            WeatherSystem.Set(_em, WeatherKind.Drought, 72);
            int inDrought = Draw(out bool fromTheWell);
            Assert.IsTrue(fromTheWell, "the bucket comes from the well");
            FieldCell watered = _em.GetBuffer<FieldCell>(field)[0];
            Assert.AreEqual(1f, watered.WaterDays, 0.05f, "watered for a day");
            Assert.IsFalse(watered.NeedsWater);

            // Dry days without a drought: the crops still ask for water, and a bucket is quicker.
            WeatherRules.SetDryness(_em, WeatherRules.StartDryness);
            Entity colony = Colony.Ensure(_em);
            Weather w = _em.GetComponentData<Weather>(colony);
            w.LastRainEnd = _em.GetComponentData<WorldTime>(colony).Seconds - 4 * WorldTime.DayLength;
            _em.SetComponentData(colony, w);
            DynamicBuffer<FieldCell> cells = _em.GetBuffer<FieldCell>(field);
            FieldCell again = cells[0];
            again.WaterDays = 0f;
            cells[0] = again;
            int normal = Draw(out _);
            Assert.Greater(normal, 0);
            Assert.AreEqual(2f, inDrought / (float)normal, 0.4f, "twice as long to draw in a drought");
        }

        // ================================================================== illness

        [Test]
        public void AColdPasses_ToWhoeverIsNearUnderTheSameRoof_NotOutside()
        {
            float spread = IllnessRules.ColdSpreadPerHour;
            IllnessRules.ColdSpreadPerHour = 1f;
            try
            {
                Hut(38, 44, 22, 29);
                Entity sick = Villager(new int3(40, Floor, 24));
                _em.AddComponentData(sick, ColdUntil(1e9));
                Entity near = Villager(new int3(42, Floor, 24));
                Entity outside = Villager(new int3(24, Floor, 24));
                for (int i = 0; i < 12; i++) { FeedAndRest(sick); FeedAndRest(near); FeedAndRest(outside); Tick(); }
                Assert.IsTrue(_em.HasComponent<Illness>(near), "under the same roof, two blocks off: caught it");
                Assert.AreEqual(IllnessKind.Cold, _em.GetComponentData<Illness>(near).Kind);
                Assert.IsFalse(_em.HasComponent<Illness>(outside), "far off in the open: well");
            }
            finally { IllnessRules.ColdSpreadPerHour = spread; }
        }

        [Test]
        public void TheSickInAnInfirmaryBed_PassItToNobody()
        {
            float spread = IllnessRules.ColdSpreadPerHour;
            IllnessRules.ColdSpreadPerHour = 1f;
            try
            {
                Hut(38, 45, 22, 29);
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Bed, new int3(40, Floor, 25), 0, out Entity bed));
                Colds.SetInfirmary(_em, bed, true);
                At(3, 23f);
                Entity sick = Villager(new int3(39, Floor, 27));
                _em.AddComponentData(sick, ColdUntil(1e12));
                VillagerNeeds tired = _em.GetComponentData<VillagerNeeds>(sick);
                tired.Energy = 0.1f; tired.Food = 1f;
                _em.SetComponentData(sick, tired);
                for (int i = 0; i < 80 && !_em.GetComponentData<VillagerBody>(sick).Sleeping; i++) Tick();
                Assert.IsTrue(_em.GetComponentData<VillagerBody>(sick).Sleeping);
                Assert.AreEqual(bed, _em.GetComponentData<VillagerTask>(sick).Entity, "asleep in the infirmary bed");

                Entity visitor = Villager(new int3(42, Floor, 27));
                for (int i = 0; i < 40; i++) { FeedAndRest(visitor); Tick(); }
                Assert.IsFalse(_em.HasComponent<Illness>(visitor), "set apart in the infirmary, the cold goes nowhere");
            }
            finally { IllnessRules.ColdSpreadPerHour = spread; }
        }

        [Test]
        public void AColdWithNeitherTeaNorBed_TurnsToFever_ButWithTeaOrABedNever()
        {
            float chance = IllnessRules.FeverChance;
            IllnessRules.FeverChance = 1f;
            try
            {
                At(3, 10f);
                double now = _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;

                // Tea: cured at once, and immune for a while.
                Stock(Item.HerbalTea, 1);
                Entity tea = Villager(new int3(26, Floor, 22));
                _em.AddComponentData(tea, ColdUntil(now + 30));
                for (int i = 0; i < 400 && _em.HasComponent<Illness>(tea); i++) { FeedAndRest(tea); Tick(); }
                Assert.IsFalse(_em.HasComponent<Illness>(tea), "the tea cured it");
                Assert.IsTrue(_em.HasComponent<Immunity>(tea));
                Assert.AreEqual(0, InStock(Item.HerbalTea));

                // A night in a bed: the cold runs its course and goes.
                Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(_em, PartKind.Bed, new int3(36, Floor, 26), 0, out _));
                Entity rested = Villager(new int3(34, Floor, 24));
                _em.AddComponentData(rested, ColdUntil(1e12));
                VillagerNeeds tired = _em.GetComponentData<VillagerNeeds>(rested);
                tired.Energy = 0.05f; tired.Food = 1f;
                _em.SetComponentData(rested, tired);
                for (int i = 0; i < 200 && !_em.GetComponentData<Illness>(rested).SleptInBed; i++) Tick();
                Assert.IsTrue(_em.GetComponentData<Illness>(rested).SleptInBed, "slept in the bed");
                now = _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;
                Illness ending = _em.GetComponentData<Illness>(rested);
                ending.Until = now + 2;
                _em.SetComponentData(rested, ending);
                for (int i = 0; i < 40 && _em.HasComponent<Illness>(rested); i++) Tick();
                Assert.IsFalse(_em.HasComponent<Illness>(rested), "no fever after a bed");

                // Neither: a fever (the chance set to 1).
                Entity worn = Villager(new int3(24, Floor, 26));
                _em.AddComponentData(worn, ColdUntil(now + 5));
                for (int i = 0; i < 60 && !Colds.HasFever(_em, worn); i++) { FeedAndRest(worn); Tick(); }
                Assert.IsTrue(Colds.HasFever(_em, worn), "a cold with neither tea nor bed became a fever");
            }
            finally { IllnessRules.FeverChance = chance; }
        }

        [Test]
        public void AFever_KeepsThemInBed_ThreeTreatmentsBesideThemCure_AndThenNothingIsCaught()
        {
            At(3, 10f);
            Stock(Item.HerbalTea, 3);
            Entity healer = Villager(new int3(20, Floor, 24), Profession.Healer);
            Entity patient = Villager(new int3(36, Floor, 24));
            _em.AddComponentData(patient, Colds.Fever(Today));
            for (int treatment = 1; treatment <= 3; treatment++)
            {
                bool beside = false;
                for (int i = 0; i < 800 && Colds.HasFever(_em, patient) && _em.GetComponentData<Illness>(patient).HalfTreatments < treatment * 2; i++)
                {
                    FeedAndRest(healer);
                    Tick();
                    VillagerTask task = _em.GetComponentData<VillagerTask>(healer);
                    if (task.Kind == TaskKind.TreatPatient && task.Step == 3)
                        beside |= math.distance(_em.GetComponentData<VillagerBody>(healer).Position, _em.GetComponentData<VillagerBody>(patient).Position) <= 2.5f;
                    if (Colds.HasFever(_em, patient))
                        Assert.AreEqual(TaskKind.Sleep, _em.GetComponentData<VillagerTask>(patient).Kind == TaskKind.None ? TaskKind.Sleep : _em.GetComponentData<VillagerTask>(patient).Kind,
                            "with a fever: in bed, never at work");
                }
                Assert.IsTrue(beside, $"treatment {treatment}: the healer was beside them");
                if (treatment < 3)
                {
                    Assert.IsTrue(Colds.HasFever(_em, patient), $"still ill after {treatment}");
                    Assert.AreEqual(treatment * 2, _em.GetComponentData<Illness>(patient).HalfTreatments);
                    float health = _em.GetComponentData<VillagerNeeds>(patient).Health;
                    NextDay(); // once a day
                    Tick(2);
                    Assert.AreEqual(health, _em.GetComponentData<VillagerNeeds>(patient).Health, 1e-3f, "treated yesterday: no loss");
                }
            }
            Assert.IsFalse(_em.HasComponent<Illness>(patient), "three treatments cure it");
            Assert.AreEqual(0, InStock(Item.HerbalTea), "a tea each time");
            double now = _em.GetComponentData<WorldTime>(Colony.Ensure(_em)).Seconds;
            Assert.IsTrue(Colds.IsImmune(_em, patient, now + (IllnessRules.FeverImmunityDays - 0.5) * WorldTime.DayLength), "immune for ten days");

            // Out in the rain, sure to catch a cold: but not while immune.
            float chance = Colds.ChancePerHour;
            Colds.ChancePerHour = 1f;
            try
            {
                WeatherSystem.Set(_em, true, 6f);
                for (int i = 0; i < 40; i++) { FeedAndRest(patient); FeedAndRest(healer); Tick(); }
                Assert.IsFalse(_em.HasComponent<Illness>(patient), "no cold while immune");
            }
            finally { Colds.ChancePerHour = chance; }
        }

        [Test]
        public void AnUntreatedFever_TakesATenthOfTheirHealthADay_UntilTheyDie()
        {
            At(3, 10f);
            Entity patient = Villager(new int3(30, Floor, 24));
            int id = _em.GetComponentData<Hearth.Village.Villager>(patient).Id;
            _em.AddComponentData(patient, Colds.Fever(Today));
            VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(patient);
            n.Health = 0.25f;
            _em.SetComponentData(patient, n);
            Tick(4);
            Assert.AreEqual(0.25f, _em.GetComponentData<VillagerNeeds>(patient).Health, 1e-3f, "a fever does not mend");
            NextDay();
            FeedAndRest(patient);
            Tick(2);
            Assert.AreEqual(0.15f, _em.GetComponentData<VillagerNeeds>(patient).Health, 1e-3f, "a day untreated: a tenth less");
            NextDay();
            FeedAndRest(patient);
            Tick(2);
            NextDay();
            FeedAndRest(patient);
            Tick(2);
            Assert.IsFalse(_em.Exists(patient), "the fever killed them");
            Assert.AreEqual(Entity.Null, ColonyLog.Find(_em, id));
        }

        [Test]
        public void ASickPen_HealsOnlyWhenSomeoneWalksTeaToIt_AndUntreatedLosesAnAnimalADayFromTheFourth()
        {
            At(5, 10f);
            Entity pen = Pens.Create(_em, new int3(32, Floor, 20), new int2(4, 4), AnimalKind.Hen);
            for (uint i = 0; i < 4; i++) Pens.Add(_em, pen, AnimalKind.Hen, i + 1);
            Pens.Morning(_em, 1);
            Assert.IsTrue(_em.GetComponentData<Pen>(pen).IsSick, "no feed: sick");
            Pens.Morning(_em, 2);
            Pens.Morning(_em, 3);
            Assert.AreEqual(4, Pens.Count(_em, pen), "three days sick: all still there");
            Pens.Morning(_em, 4);
            Assert.AreEqual(3, Pens.Count(_em, pen), "the fourth day: one dies");
            Pens.Morning(_em, 5);
            Assert.AreEqual(2, Pens.Count(_em, pen), "and one more each day");

            Stock(Item.HerbalTea, 1);
            Entity healer = Villager(new int3(22, Floor, 26), Profession.Healer);
            bool beside = false;
            for (int i = 0; i < 800 && _em.GetComponentData<Pen>(pen).TreatedDay == 0; i++)
            {
                FeedAndRest(healer);
                Tick();
                VillagerTask task = _em.GetComponentData<VillagerTask>(healer);
                if (task.Kind == TaskKind.TreatPen && task.Step == 3)
                    beside |= math.distance((float3)_em.GetComponentData<VillagerBody>(healer).Feet, new float3(33, Floor, 21)) <= 4f;
            }
            Assert.AreEqual(5, _em.GetComponentData<Pen>(pen).TreatedDay, "treated today");
            Assert.IsTrue(beside, "by someone who walked there");
            Assert.AreEqual(0, InStock(Item.HerbalTea));
            Pens.Morning(_em, 6);
            Assert.IsFalse(_em.GetComponentData<Pen>(pen).IsSick, "well the next morning");
            Assert.AreEqual(2, Pens.Count(_em, pen), "and none lost since the tea");
        }

        [Test]
        public void SomeoneInBed_FarFromFood_IsBroughtAMeal_ByWhoeverIsFree()
        {
            At(3, 10f);
            Stock(Item.Bread, 3);
            Entity worker = Villager(new int3(24, Floor, 24));
            Entity patient = Villager(new int3(44, Floor, 29)); // far from the stock
            _em.AddComponentData(patient, Colds.Fever(Today));
            VillagerNeeds hungry = _em.GetComponentData<VillagerNeeds>(patient);
            hungry.Food = 0.1f;
            _em.SetComponentData(patient, hungry);
            bool beside = false;
            for (int i = 0; i < 600 && _em.GetComponentData<VillagerNeeds>(patient).Food < 0.2f; i++)
            {
                FeedAndRest(worker);
                Tick();
                VillagerTask task = _em.GetComponentData<VillagerTask>(worker);
                if (task.Kind == TaskKind.BringFood && task.Step == 3)
                    beside |= math.distance(_em.GetComponentData<VillagerBody>(worker).Position, _em.GetComponentData<VillagerBody>(patient).Position) <= 2.5f;
            }
            Assert.Greater(_em.GetComponentData<VillagerNeeds>(patient).Food, 0.2f, "fed in bed");
            Assert.IsTrue(beside, "the food was carried to the bed");
            Assert.AreEqual(2, InStock(Item.Bread));
            Assert.IsTrue(Colds.HasFever(_em, patient));
            Assert.AreEqual(TaskKind.Sleep, _em.GetComponentData<VillagerTask>(patient).Kind, "and still in bed");
        }

        [Test]
        public void EveryoneWithAFever_TheLeastIllGetsUpOnceADay_TreatsTheMostIll_AndGoesBackToBed()
        {
            At(3, 10f);
            Stock(Item.HerbalTea, 3);
            Entity up = Villager(new int3(24, Floor, 24));
            Entity worst = Villager(new int3(34, Floor, 26));
            Entity middle = Villager(new int3(30, Floor, 28));
            _em.AddComponentData(up, Colds.Fever(Today));
            _em.AddComponentData(worst, Colds.Fever(Today));
            _em.AddComponentData(middle, Colds.Fever(Today));
            void Health(Entity v, float h) { VillagerNeeds n = _em.GetComponentData<VillagerNeeds>(v); n.Health = h; _em.SetComponentData(v, n); }
            Health(up, 0.9f); Health(worst, 0.4f); Health(middle, 0.6f);
            int Half(Entity v) => _em.GetComponentData<Illness>(v).HalfTreatments;
            for (int i = 0; i < 800 && Half(worst) == 0; i++) { FeedAndRest(up); FeedAndRest(worst); FeedAndRest(middle); Tick(); }
            Assert.AreEqual(1, Half(worst), "the most ill was treated, to half effect");
            Assert.AreEqual(0, Half(middle));
            for (int i = 0; i < 300; i++) { FeedAndRest(up); FeedAndRest(worst); FeedAndRest(middle); Tick(); }
            Assert.AreEqual(0, Half(middle), "one thing a day");
            Assert.AreEqual(2, InStock(Item.HerbalTea));
            Assert.AreEqual(TaskKind.Sleep, _em.GetComponentData<VillagerTask>(up).Kind, "back in bed");
            Assert.IsTrue(_em.GetComponentData<VillagerBody>(up).Sleeping);

            NextDay();
            for (int i = 0; i < 800 && Half(worst) + Half(middle) < 2; i++) { FeedAndRest(up); FeedAndRest(worst); FeedAndRest(middle); Tick(); }
            Assert.AreEqual(2, Half(worst) + Half(middle), "up again the next day");
            Assert.AreEqual(1, InStock(Item.HerbalTea));
        }
    }
}
