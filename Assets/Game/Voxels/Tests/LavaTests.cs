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
    /// H4-6 · Parte A: a lava (aceites 1 a 7, 9 e o save dela). As formas exatas são cavadas na rocha
    /// funda (y -128..-113 é pedra em toda semente), como nos testes da água; sem colônia, o relógio
    /// da lava são os passos (1 passo = 1 s).
    /// </summary>
    public class LavaTests
    {
        Unity.Entities.World _world;
        EntityManager _em;
        SystemHandle _streaming, _edit, _water, _lava;

        static readonly int3 Deep = new int3(1, -8, 1);
        const int Floor = -124;

        [SetUp]
        public void SetUp()
        {
            _world = new Unity.Entities.World("LavaTests");
            _em = _world.EntityManager;
            _world.CreateSystem<BlockRegistrySystem>();
            _streaming = _world.CreateSystem<SubchunkStreamingSystem>();
            _edit = _world.CreateSystem<VoxelEditSystem>();
            _water = _world.CreateSystem<WaterSimulationSystem>();
            _lava = _world.CreateSystem<LavaSimulationSystem>();
            var config = VoxelWorldBootstrap.DefaultConfig(5);
            config.WorldSizeInColumns = new int2(4, 4);
            VoxelWorldBootstrap.CreateWorld(_em, config);
            SetSteps(water: 1, lava: 1);
            VoxelWorldBootstrap.RequestLoad(_em, Deep);
            VoxelWorldBootstrap.RequestLoad(_em, Deep + new int3(1, 0, 0));
            Tick();
        }

        [TearDown]
        public void TearDown()
        {
            if (_world != null && _world.IsCreated) _world.Dispose();
        }

        void SetSteps(int water, int lava)
        {
            using (var q = _em.CreateEntityQuery(typeof(WaterSettings)))
            {
                var s = q.GetSingleton<WaterSettings>();
                s.FixedStepsPerUpdate = water;
                q.SetSingleton(s);
            }
            using (var q = _em.CreateEntityQuery(typeof(LavaSettings)))
            {
                var s = q.GetSingleton<LavaSettings>();
                s.FixedStepsPerUpdate = lava;
                q.SetSingleton(s);
            }
        }

        void Tick(int times = 1)
        {
            for (int i = 0; i < times; i++)
            {
                _streaming.Update(_world.Unmanaged);
                _edit.Update(_world.Unmanaged);
                _water.Update(_world.Unmanaged);
                _lava.Update(_world.Unmanaged);
            }
        }

        void Carve(int3 min, int3 max)
        {
            for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
            for (int z = min.z; z <= max.z; z++)
                VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
        }

        ushort Block(int3 v)
        {
            Assert.IsTrue(VoxelWorldBootstrap.TryGetBlock(_em, v, out ushort b));
            return b;
        }

        byte LavaAt(int3 v) => Lava.At(_em, v);

        // ------------------------------------------------------------------ 1 · a mesma rotina

        /// <summary>Um mundo de células na memória, para rodar o passo comum sem o mundo de voxels.</summary>
        struct MemoryFluid : IFluidCells
        {
            public Dictionary<int3, int> Amounts;
            public HashSet<int3> Open;
            public bool IsOpen(int3 voxel) => Open.Contains(voxel);
            public bool IsSea(int3 voxel) => false;
            public byte Get(int3 voxel) => Amounts.TryGetValue(voxel, out int a) ? (byte)a : (byte)0;
            public void Set(int3 voxel, byte amount) { if (amount == 0) Amounts.Remove(voxel); else Amounts[voxel] = amount; }
            public void Fell(int3 p, int amount) { }
            public void IntoSea(int3 p, int amount) { }
        }

        static (int wet, int thinnest, int total) Spread(FluidRules rules)
        {
            var cells = new MemoryFluid { Amounts = new Dictionary<int3, int>(), Open = new HashSet<int3>() };
            for (int x = 0; x < 20; x++) cells.Open.Add(new int3(x, 0, 0));
            cells.Amounts[new int3(10, 0, 0)] = 64;
            using var active = new NativeParallelHashSet<int3>(64, Allocator.Temp);
            FluidStep.Wake(active, new int3(10, 0, 0));
            for (long step = 0; step < 200; step++) FluidStep.Run(ref cells, active, step, 2048, rules);
            int thinnest = int.MaxValue, total = 0;
            foreach (int a in cells.Amounts.Values) { thinnest = math.min(thinnest, a); total += a; }
            return (cells.Amounts.Count, thinnest, total);
        }

        /// <summary>Aceite 1: a lava e a água usam a mesma rotina (FluidStep), cada uma com os seus
        /// números; a mesma poça num corredor: a água se espalha fina, a lava fica grossa.</summary>
        [Test]
        public void WaterAndLava_RunTheSameStepRoutine_WithTheirOwnRules()
        {
            Assert.AreEqual(2, FluidRules.Water.MinSideDiff);
            Assert.AreEqual(12, FluidRules.Lava.MinSideDiff);
            Assert.AreEqual(1f, LavaRules.StepsPerSecond);
            Assert.AreEqual(2048, LavaRules.MaxCellsPerStep);
            Assert.AreEqual(8f, WaterSettings.Default.StepsPerSecond);
            Assert.AreEqual(16384, WaterSettings.Default.MaxCellsPerStep);
            var water = Spread(FluidRules.Water);
            var lava = Spread(FluidRules.Lava);
            Assert.AreEqual(64, water.total, "a água se conserva");
            Assert.AreEqual(64, lava.total, "a lava se conserva");
            Assert.Greater(water.wet, lava.wet, "a água se espalha por mais células");
            Assert.Greater(lava.thinnest, water.thinnest, "a lava fica mais grossa");
        }

        // ------------------------------------------------------------------ 2 · a rampa

        static int Ground(int x) => Floor + 6 - (x - 17) / 2;

        void CarveRamp(int z)
        {
            for (int x = 17; x <= 34; x++)
                for (int y = Ground(x) + 1; y <= Ground(x) + 3; y++)
                    VoxelWorldBootstrap.RequestEdit(_em, new int3(x, y, z), BlockIds.Air);
            Tick();
        }

        int Front(int z, bool lava)
        {
            int front = 0;
            for (int x = 17; x <= 34; x++)
                for (int y = Ground(x) + 1; y <= Ground(x) + 3; y++)
                {
                    byte a = lava ? LavaAt(new int3(x, y, z)) : (VoxelWorldBootstrap.TryGetWater(_em, new int3(x, y, z), out byte w) ? w : (byte)0);
                    if (a > 0) front = math.max(front, x);
                }
            return front;
        }

        /// <summary>Aceite 2: numa rampa, com uma boca no alto, a lava desce, deixa camada de 12 ou
        /// mais por onde passa e avança mais devagar que a água na mesma rampa (8 passos da água por
        /// segundo, 1 da lava).</summary>
        [Test]
        public void OnARamp_LavaGoesDown_LeavesAThickLayer_AndIsSlowerThanWater()
        {
            CarveRamp(20);
            CarveRamp(26);
            using (var q = _em.CreateEntityQuery(typeof(WaterState)))
                q.GetSingleton<WaterState>().Springs.Add(new WaterSpring { Voxel = new int3(17, Ground(17) + 1, 26), RatePerStep = 16 });
            Lava.Request(_em, new LavaRequest { Kind = LavaRequestKind.AddVent, Voxel = new int3(17, Ground(17) + 1, 20), Amount = 16, Until = -1 });
            SetSteps(water: 8, lava: 1); // um segundo de jogo por atualização
            Tick(6);
            int water6 = Front(26, false), lava6 = Front(20, true);
            Assert.Greater(water6, lava6, $"em 6 s a água vai mais longe (água {water6}, lava {lava6})");
            Tick(120);
            int lavaFront = Front(20, true);
            Assert.GreaterOrEqual(lavaFront, 23, "a lava desce a rampa");
            // A camada que fica: nas células do chão atrás da frente, 12 ou mais.
            int thick = 0, thin = 0;
            for (int x = 17; x < lavaFront - 2; x++)
            {
                byte a = LavaAt(new int3(x, Ground(x) + 1, 20));
                if (a == 0) continue;
                if (a >= LavaRules.MinSideDiff) thick++; else thin++;
            }
            Assert.Greater(thick, 0, "há camada");
            Assert.AreEqual(0, thin, "a camada atrás da frente tem 12 ou mais");
        }

        // ------------------------------------------------------------------ 3 · esfriar

        /// <summary>Aceite 3: lava rasa (12 ou menos) parada vira basalto em 1 dia, não antes; cheia
        /// parada ganha crosta em 3 dias (a lava continua por baixo); um rio raso não cresce em 20 dias.</summary>
        [Test]
        public void ThinStillLava_TurnsToBasaltInADay_FullStillLavaGrowsACrust_AndAShallowRiverNeverGrows()
        {
            var thin = new int3(20, Floor, 18);
            var full = new int3(24, Floor, 18);
            Carve(thin, thin + new int3(0, 1, 0));
            Carve(full, full + new int3(0, 2, 0));
            Lava.Request(_em, thin, LavaRules.ThinAmount);
            Lava.Request(_em, full, LavaRules.Max);
            // Um rio raso numa vala em degraus: 11 unidades não andam de lado.
            for (int x = 17; x <= 34; x++) Carve(new int3(x, Ground(x) + 1, 28), new int3(x, Ground(x) + 2, 28));
            for (int x = 17; x <= 26; x++) Lava.Request(_em, new int3(x, Ground(x) + 1, 28), VolcanoRules.RiverAmount);
            SetSteps(water: 1, lava: 60); // uma hora de lava (60 s de jogo são uma hora) por atualização
            Tick();
            int riverStart = RiverFront();
            Tick(19); // 20 horas
            Assert.AreEqual(LavaRules.ThinAmount, LavaAt(thin), "antes de 1 dia, ainda lava");
            Tick(8); // passa de 1 dia (e a edição chega)
            Assert.AreEqual(0, LavaAt(thin), "rasa e parada: esfriou");
            Assert.AreEqual(BlockIds.Basalt, Block(thin), "em basalto");
            Assert.AreEqual(LavaRules.Max, LavaAt(full), "cheia: continua lava");
            Assert.AreEqual(0, RiverCells(), "o rio raso esfriou todo");
            // Três dias: a crosta por cima da cheia.
            Tick(3 * 24 - 28 + 4);
            Assert.AreEqual(BlockIds.Crust, Block(full + new int3(0, 1, 0)), "crosta por cima");
            Assert.AreEqual(LavaRules.Max, LavaAt(full), "por baixo continua lava");
            // Vinte dias: nada além de onde o rio chegou.
            Tick(17 * 24);  // vinte dias ao todo
            Assert.LessOrEqual(BasaltFront(), riverStart, "o rio não cresce");

            int RiverFront()
            {
                int f = 0;
                for (int x = 17; x <= 34; x++) if (LavaAt(new int3(x, Ground(x) + 1, 28)) > 0) f = x;
                return f;
            }
            int RiverCells()
            {
                int n = 0;
                for (int x = 17; x <= 34; x++) if (LavaAt(new int3(x, Ground(x) + 1, 28)) > 0) n++;
                return n;
            }
            int BasaltFront()
            {
                int f = 0;
                for (int x = 17; x <= 34; x++) if (Block(new int3(x, Ground(x) + 1, 28)) == BlockIds.Basalt || LavaAt(new int3(x, Ground(x) + 1, 28)) > 0) f = x;
                return f;
            }
        }

        // ------------------------------------------------------------------ 4 · queimar

        /// <summary>Aceite 4: uma tábua a 1 bloco da lava queima em 10 s; tijolo de pedra não; uma
        /// segunda "casa" de madeira ao lado da primeira não pega fogo (o fogo não se espalha).
        /// A madeira ancestral (H4-5) fica fora de <see cref="Lava.Burns"/> (ver o teste seguinte).</summary>
        [Test]
        public void APlankBesideLava_BurnsInTenSeconds_StoneDoesNot_AndTheHouseNextDoorDoesNot()
        {
            var pit = new int3(22, Floor, 22);
            Carve(pit, pit);
            VoxelWorldBootstrap.RequestEdit(_em, pit + new int3(0, 1, 0), BlockIds.Planks);    // em cima da lava
            VoxelWorldBootstrap.RequestEdit(_em, pit + new int3(1, 1, 0), BlockIds.StoneBrick); // de lado, a 1
            Carve(new int3(25, Floor + 1, 22), new int3(25, Floor + 1, 22));
            VoxelWorldBootstrap.RequestEdit(_em, new int3(25, Floor + 1, 22), BlockIds.Planks); // a casa vizinha, a 3
            VoxelWorldBootstrap.RequestEdit(_em, new int3(24, Floor + 1, 22), BlockIds.Planks); // encostada na primeira, a 2
            Tick();
            Lava.Request(_em, pit, LavaRules.Max);
            Tick(5);
            Assert.AreEqual(BlockIds.Planks, Block(pit + new int3(0, 1, 0)), "aos 5 s ainda arde");
            Assert.IsTrue(Lava.TryState(_em, out LavaState s) && s.Burning.ContainsKey(pit + new int3(0, 1, 0)), "em chamas");
            Tick(7);
            Assert.AreEqual(BlockIds.Air, Block(pit + new int3(0, 1, 0)), "queimou em 10 s");
            Tick(30);
            Assert.AreEqual(BlockIds.StoneBrick, Block(pit + new int3(1, 1, 0)), "tijolo de pedra não queima");
            Assert.AreEqual(BlockIds.Planks, Block(new int3(24, Floor + 1, 22)), "a madeira a 2 não pega fogo");
            Assert.AreEqual(BlockIds.Planks, Block(new int3(25, Floor + 1, 22)), "a casa vizinha não queima");
            Assert.IsTrue(Lava.Burns(BlockIds.Planks) && Lava.Burns(BlockIds.Log) && Lava.Burns(BlockIds.Thatch) && Lava.Burns(BlockIds.Ladder));
            Assert.IsFalse(Lava.Burns(BlockIds.StoneBrick) || Lava.Burns(BlockIds.Basalt) || Lava.Burns(BlockIds.Obsidian));
        }

        /// <summary>H4 (H4-5 com H4-6 juntas): a madeira ancestral, de construir ou do tronco, não
        /// queima na lava; a tábua comum ao lado, sim.</summary>
        [Test]
        public void AncientWoodBesideLava_DoesNotBurn_ThePlankBesideItDoes()
        {
            var pit = new int3(22, Floor, 22);
            Carve(pit, pit);
            VoxelWorldBootstrap.RequestEdit(_em, pit + new int3(0, 1, 0), BlockIds.AncientPlanks); // em cima da lava
            VoxelWorldBootstrap.RequestEdit(_em, pit + new int3(1, 1, 0), BlockIds.AncientWood);   // de lado, a 1
            VoxelWorldBootstrap.RequestEdit(_em, pit + new int3(-1, 1, 0), BlockIds.Planks);       // a tábua comum, a 1
            Tick();
            Lava.Request(_em, pit, LavaRules.Max);
            Tick(42);
            Assert.AreEqual(BlockIds.Air, Block(pit + new int3(-1, 1, 0)), "a tábua comum queimou");
            Assert.AreEqual(BlockIds.AncientPlanks, Block(pit + new int3(0, 1, 0)), "o bloco de madeira ancestral não queima");
            Assert.AreEqual(BlockIds.AncientWood, Block(pit + new int3(1, 1, 0)), "o tronco ancestral não queima");
            Assert.IsFalse(Lava.Burns(BlockIds.AncientPlanks) || Lava.Burns(BlockIds.AncientWood));
            Assert.IsTrue(AncientForests.Fireproof(BlockIds.AncientPlanks) && AncientForests.Fireproof(BlockIds.AncientWood));
        }

        // ------------------------------------------------------------------ 5 · obsidiana

        /// <summary>Aceite 5: lava encontra água: a célula de lava vira obsidiana e a água some.</summary>
        [Test]
        public void LavaMeetingWater_BecomesObsidian_AndTheWaterIsGone()
        {
            Carve(new int3(20, Floor, 24), new int3(21, Floor, 24));
            VoxelWorldBootstrap.RequestWater(_em, new int3(21, Floor, 24), Water.Max);
            Tick();
            Lava.Request(_em, new int3(20, Floor, 24), LavaRules.Max);
            Tick(3);
            Assert.AreEqual(BlockIds.Obsidian, Block(new int3(20, Floor, 24)), "obsidiana");
            Assert.AreEqual(0, LavaAt(new int3(20, Floor, 24)));
            Assert.IsTrue(VoxelWorldBootstrap.TryGetWater(_em, new int3(21, Floor, 24), out byte w));
            Assert.AreEqual(0, w, "a água some");
        }

        // ------------------------------------------------------------------ 6 · caminho

        /// <summary>Aceite 6: célula com lava é chão proibido: nenhum caminho passa por ela.</summary>
        [Test]
        public void NoPathRunsThroughLava()
        {
            // Um corredor de 18 a 30 com uma poça de lava no meio (uma cova de um bloco, que o caminho
            // atravessaria descendo e subindo); um desvio só depois.
            Carve(new int3(18, Floor, 24), new int3(30, Floor + 3, 24));
            Carve(new int3(24, Floor - 1, 24), new int3(24, Floor - 1, 24));
            VoxelReader w = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.IsWalkable(ref w, new int3(24, Floor - 1, 24)), "sem lava, a cova é chão");
            Lava.Request(_em, new int3(24, Floor - 1, 24), LavaRules.Max);
            Tick();
            w = VoxelReader.Create(_em);
            Assert.IsFalse(Nav.IsWalkable(ref w, new int3(24, Floor - 1, 24)), "a célula de lava não é chão");
            var path = new List<int3>();
            Assert.IsFalse(Nav.FindPath(ref w, new int3(18, Floor, 24), new List<int3> { new int3(30, Floor, 24) }, path), "sem caminho pela lava");
            Carve(new int3(23, Floor, 25), new int3(25, Floor + 3, 26));
            Carve(new int3(23, Floor, 26), new int3(25, Floor + 3, 26));
            w = VoxelReader.Create(_em);
            Assert.IsTrue(Nav.FindPath(ref w, new int3(18, Floor, 24), new List<int3> { new int3(30, Floor, 24) }, path), "o desvio");
            foreach (int3 c in path) Assert.AreEqual(0, LavaAt(c), $"o caminho não pisa na lava ({c})");
        }

        // ------------------------------------------------------------------ save

        /// <summary>Aceite 21 (a parte da lava): lava escorrendo e esfriando, a boca, a madeira em
        /// chamas; salvos, carregados num mundo novo, tudo como estava.</summary>
        [Test]
        public void FlowingAndCoolingLava_AndBurningWood_SurviveSaveAndLoad()
        {
            Carve(new int3(18, Floor, 20), new int3(30, Floor + 1, 20));
            VoxelWorldBootstrap.RequestEdit(_em, new int3(31, Floor, 20), BlockIds.Planks);
            Lava.Request(_em, new LavaRequest { Kind = LavaRequestKind.AddVent, Voxel = new int3(18, Floor, 20), Amount = 16, Until = -1 });
            Tick(6);
            Assert.IsTrue(Lava.TryState(_em, out LavaState before));
            int cells = before.Cells.Count, active = before.Active.Count(), vents = before.Vents.Length;
            Assert.Greater(cells, 1, "lava escorrendo");
            var probe = new int3(19, Floor, 20);
            Assert.IsTrue(before.Cells.TryGetValue(probe, out LavaCell was));
            VolcanoSave save = VolcanoSave.Capture(_em);
            string json = UnityEngine.JsonUtility.ToJson(save);
            _world.Dispose();

            SetUp();
            VolcanoSave.Restore(_em, UnityEngine.JsonUtility.FromJson<VolcanoSave>(json));
            Assert.IsTrue(Lava.TryState(_em, out LavaState after));
            Assert.AreEqual(cells, after.Cells.Count, "as células");
            Assert.AreEqual(active, after.Active.Count(), "as ativas");
            Assert.AreEqual(vents, after.Vents.Length, "a boca");
            Assert.IsTrue(after.Cells.TryGetValue(probe, out LavaCell now));
            Assert.AreEqual(was.Amount, now.Amount);
            Assert.AreEqual(was.Fed, now.Fed, 1e-6, "desde quando recebeu lava (o que decide o esfriar)");
            Assert.AreEqual(before.Step, after.Step, "o relógio da lava");
        }
    }

    /// <summary>H4-6 · Parte A na colônia: a fornalha sem combustível (aceite 7), o calor e o traje
    /// (aceite 9), a peça de madeira que arde, o que está no chão, a linha do Travando.</summary>
    public class LavaColonyTests
    {
        const int Floor = 85;
        const float Dt = 0.25f;
        const double Hour = WorldTime.DayLength / 24.0;

        sealed class Rim : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit, _water, _lava;
            readonly ConstructionSystem _construction;
            readonly StockSystem _stock;
            public readonly VillagerSystem Villagers;
            readonly MechanicsSystem _mechanics;
            readonly LavaFireSystem _fire;
            public Entity Pile;

            public Rim(string name)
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
                // A água que havia no alto (um lago, um rio) sairia pelo chão aberto e viraria obsidiana na lava.
                for (int x = 16; x <= 47; x++)
                for (int z = 16; z <= 31; z++)
                for (int y = Floor - 1; y <= 95; y++)
                    VoxelWorldBootstrap.RequestWater(Em, new int3(x, y, z), 0);
                Tick();
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(6, 4));
                SetDay(4, 12f);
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
                    _water.Update(World.Unmanaged);
                    _lava.Update(World.Unmanaged);
                    _mechanics.Update();
                    _fire.Update();
                    WorldTime t = Em.GetComponentData<WorldTime>(Colony.Ensure(Em));
                    t.Seconds += Dt;
                    Em.SetComponentData(Colony.Ensure(Em), t);
                }
            }

            /// <summary>Uma poça de lava cheia, cavada um bloco no chão (pedra em volta).</summary>
            public void Pool(int3 at)
            {
                // Uma cova fechada: pedra embaixo (o terreno natural sob o chão pode ser vão, e a lava cairia).
                VoxelWorldBootstrap.RequestEdit(Em, at - new int3(0, 1, 0), BlockIds.Stone);
                VoxelWorldBootstrap.RequestEdit(Em, at, BlockIds.Air);
                Tick();
                Lava.Request(Em, at, LavaRules.Max);
                Tick();
            }

            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);
            public int InStock(Item item) => StockpileOps.Count(Em.GetBuffer<StockpileSlot>(Pile), item);
            public Entity Villager(int3 feet, Profession p = Profession.Worker) => ColonySetup.SpawnVillager(Em, "Teste", feet, p, 7);

            public void Rest(Entity v)
            {
                if (!Em.Exists(v)) return;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        /// <summary>Aceite 7: a fornalha a 2 blocos de lava funde sem combustível (a mesma receita, longe, espera a tora).</summary>
        [Test]
        public void ASmelterTwoBlocksFromLava_SmeltsWithoutFuel()
        {
            using var rim = new Rim("Fornalha");
            EntityManager em = rim.Em;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Smelter, new int3(34, Floor, 22), 0, out Entity smelter, built: true, check: false));
            rim.Pool(new int3(37, Floor - 1, 22)); // a fornalha ocupa x 34..35: a lava a 2 dela
            Assert.IsTrue(Heat.StationHeated(em, smelter), "junto à lava");
            int bar = System.Array.FindIndex(Recipes.All, r => r.Out == Item.IronBar);
            Assert.AreEqual(Item.Log, Recipes.All[bar].In2, "longe da lava, a barra pede uma tora");
            Assert.AreEqual(0, Heat.AtStation(em, smelter, Recipes.All[bar]).N2, "aqui, nada de combustível");
            rim.Stock(Item.IronOre, 2);
            Entity smith = rim.Villager(new int3(30, Floor, 26), Profession.Smith);
            Villager s = em.GetComponentData<Villager>(smith);
            s.Experience = TradeLevels.PractitionerAt;
            em.SetComponentData(smith, s);
            em.AddComponentData(smith, new Equipment { Suit = true });
            Entity order = ProductionApi.AddOrder(em, bar, OrderMode.Once, 1);
            for (int i = 0; i < 2000 && !em.GetComponentData<ProductionOrder>(order).Finished; i++) { rim.Rest(smith); rim.Tick(); }
            Assert.IsTrue(em.GetComponentData<ProductionOrder>(order).Finished, em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
            Assert.AreEqual(0, rim.InStock(Item.Log), "sem tora nenhuma");
        }

        /// <summary>Aceite 9 (junto à lava) e o gancho do frio (H4-3): perto da lava o frio é 0; sem o
        /// traje de salamandra o aldeão perde vida no quente e trabalha mais devagar; com ele, não.</summary>
        [Test]
        public void InTheHeat_WithoutTheSuitTheyGetHurt_WithItNot_AndTheColdIsZero()
        {
            using var rim = new Rim("Calor");
            EntityManager em = rim.Em;
            rim.SetDay(19, 23f); // noite de inverno: frio em toda parte ao relento
            rim.Pool(new int3(30, Floor - 1, 24));
            Assert.GreaterOrEqual(Frost.LevelAt(em, new int3(44, Floor, 30)), 1, "longe da lava, frio");
            Assert.AreEqual(0, Frost.LevelAt(em, new int3(31, Floor, 24)), "a até 3 da lava, frio 0");
            Assert.IsTrue(Heat.IsHot(em, new int3(32, Floor, 24)), "quente a 2");
            Assert.IsFalse(Heat.IsHot(em, new int3(40, Floor, 24)), "frio a 10");
            Entity bare = rim.Villager(new int3(32, Floor, 24));
            Entity suited = rim.Villager(new int3(28, Floor, 24));
            em.AddComponentData(suited, new Equipment { Suit = true });
            foreach (Entity v in new[] { bare, suited })
            {
                Villager who = em.GetComponentData<Villager>(v);
                WorkRules.SetOwn(ref who, WorkKind.Haul, false);
                WorkRules.SetOwn(ref who, WorkKind.Build, false);
                em.SetComponentData(v, who);
            }
            for (int i = 0; i < 40; i++)
            {
                foreach (Entity v in new[] { bare, suited })
                {
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Food = 1f; n.Energy = 1f;
                    em.SetComponentData(v, n);
                    em.SetComponentData(v, new VillagerTask());
                    VillagerBody b = em.GetComponentData<VillagerBody>(v);
                    b.Position = VillagerBody.Centre(v == bare ? new int3(32, Floor, 24) : new int3(28, Floor, 24));
                    em.SetComponentData(v, b);
                }
                rim.Tick();
            }
            Assert.Less(em.GetComponentData<VillagerNeeds>(bare).Health, 1f - 0.0005f, "sem traje, perde vida");
            Assert.AreEqual(1f, em.GetComponentData<VillagerNeeds>(suited).Health, 1e-4f, "com traje, nada");
            Assert.AreEqual(Heat.WorkFactorHot, Heat.WorkFactor(em, bare), 1e-5f, "sem traje, 20% mais devagar");
            Assert.AreEqual(1f, Heat.WorkFactor(em, suited), 1e-5f);
            int suit = System.Array.FindIndex(Recipes.All, r => r.Out == Item.SalamanderSuit);
            Assert.AreEqual(Profession.Tanner, Recipes.All[suit].Profession);
            Assert.AreEqual(Item.SalamanderHide, Recipes.All[suit].In1);
            Assert.AreEqual(3, Recipes.All[suit].N1, "3 couros de salamandra");
        }

        /// <summary>Uma peça de madeira a 1 bloco de lava arde 10 s e some sem destroço; a de pedra
        /// fica; o que estava no chão na lava some, salvo pedra e minério; a linha do Travando.</summary>
        [Test]
        public void AWoodenPieceBesideLava_BurnsAway_AStoneOneStays_AndThePanelSaysHowNear()
        {
            using var rim = new Rim("Peça");
            EntityManager em = rim.Em;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Chair, new int3(30, Floor, 24), 0, out Entity chair, built: true, check: false));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Statue, new int3(26, Floor, 24), 0, out Entity statue, built: true, check: false));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Chair, new int3(36, Floor, 24), 0, out Entity far, built: true, check: false));
            rim.Tick();
            int before = Fire.BurnedCount;
            rim.Pool(new int3(29, Floor - 1, 24));
            rim.Pool(new int3(28, Floor - 1, 24));
            var bottlenecks = new Bottlenecks();
            bottlenecks.Refresh(em, force: true);
            Assert.IsTrue(bottlenecks.Lines.Exists(l => l.Kind == BottleneckKind.LavaNear && l.Title.StartsWith("Lava a 1 bloco de cadeira")), "Lava a 1 bloco de cadeira");
            rim.Tick(8);
            Assert.IsTrue(em.Exists(chair) && em.HasComponent<BurningPart>(chair), "arde");
            rim.Tick(10 * 4 + 4);
            Assert.IsFalse(em.Exists(chair), "queimou e sumiu");
            Assert.AreEqual(Entity.Null, MechanicsApi.PartAt(em, new int3(30, Floor, 24)), "sem destroço");
            Assert.IsTrue(em.Exists(statue), "a estátua de pedra fica");
            Assert.IsTrue(em.Exists(far) && !em.HasComponent<BurningPart>(far), "a cadeira a 7 blocos não pega fogo");
            Assert.Greater(Fire.BurnedCount, before, "o ponto único do fogo foi chamado");
            // O que está no chão numa célula de lava.
            Entity log = em.CreateEntity(typeof(GroundItem));
            em.SetComponentData(log, new GroundItem { Item = Item.Log, Count = 2, Cell = new int3(29, Floor - 1, 24) });
            Entity ore = em.CreateEntity(typeof(GroundItem));
            em.SetComponentData(ore, new GroundItem { Item = Item.IronOre, Count = 2, Cell = new int3(28, Floor - 1, 24) });
            rim.Tick(3);
            Assert.IsFalse(em.Exists(log), "a tora some");
            Assert.IsTrue(em.Exists(ore), "o minério fica");
        }
    }
}
