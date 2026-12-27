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
    /// <summary>
    /// H2-2: a carroça com condutor, a estrada, a rampa, a ponte, a frente de obra e a trilha. Os
    /// números nos comentários são os do aceite da especificação.
    /// </summary>
    public class CartHallTests
    {
        // ------------------------------------------------------------------ um salão fechado (paredes, fosso, água)

        /// <summary>Um salão de pedra fechado sob o chão (64 × 16, 12 de altura): nada dá a volta.</summary>
        sealed class CartHall : System.IDisposable
        {
            public const int Floor = -124, MinX = 16, MaxX = 63, MinZ = 16, MaxZ = 31, Top = -113, Z = 24, BannerX = 12 * 16 + 8;
            public readonly World World;
            public EntityManager Em => World.EntityManager;
            public readonly TravelSystem Travel;
            public readonly CartSystem Carts;
            readonly SystemHandle _streaming, _edit, _water;
            readonly SystemBase _construction, _stock, _villagers, _mechanics;
            public Entity Pile;

            public CartHall(string name, bool create = true)
            {
                World = new World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                _villagers = World.CreateSystemManaged<VillagerSystem>();
                Travel = World.CreateSystemManaged<TravelSystem>();
                Travel.PlanAtOnce = true;
                Carts = World.CreateSystemManaged<CartSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _water = World.CreateSystem<WaterSimulationSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                if (!create) return;
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(14, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Load();
                Clock();
                Entity colony = Colony.Ensure(Em);
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                // O estandarte longe do salão (a vila cobre 4 colunas em volta dele): o salão é terra de ninguém.
                Em.AddComponentData(colony, new ColonyBanner { Cell = new int3(BannerX, Floor, MinZ + 1) });
                for (int x = MinX; x <= MaxX; x++)
                for (int y = Floor; y <= Top; y++)
                for (int z = MinZ; z <= MaxZ; z++)
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                Tick();
                Pile = StockpileOps.Create(Em, new int3(MinX + 1, Floor, MinZ + 1), new int2(3, 3));
            }

            public void Load()
            {
                for (int sx = 1; sx <= 3; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, -8, 1));
                Tick();
            }

            public void Clock() => Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });

            public void Tick(int frames = 1)
            {
                for (int i = 0; i < frames; i++)
                {
                    _streaming.Update(World.Unmanaged);
                    _construction.Update();
                    _stock.Update();
                    _villagers.Update();
                    Travel.Update();
                    Carts.Update();
                    _edit.Update(World.Unmanaged);
                    _water.Update(World.Unmanaged);
                    _mechanics.Update();
                }
            }

            public Entity Villager(int3 feet, uint look)
            {
                Entity v = ColonySetup.SpawnVillager(Em, "Condutor", feet, Profession.Worker, look);
                Rest(v);
                return v;
            }

            public void Rest(Entity v)
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = math.max(n.Food, 0.9f);
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            public void Fill(int3 min, int3 max, ushort block)
            {
                for (int x = min.x; x <= max.x; x++)
                for (int y = min.y; y <= max.y; y++)
                for (int z = min.z; z <= max.z; z++)
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), block);
                Tick();
            }

            public ushort Block(int3 at) => Travel.BlockAt(at);

            public void Dispose() => World.Dispose();
        }

        static int3 At(int x, int dy = 0) => new int3(x, CartHall.Floor + dy, CartHall.Z);

        static void Apply(CartHall hall, List<PlannedVoxel> cells)
        {
            foreach (PlannedVoxel v in cells) VoxelWorldBootstrap.RequestEdit(hall.Em, v.Voxel, v.Block);
            hall.Tick();
        }

        /// <summary>Aceite 4: um paredão de 4 blocos barra a rota e marca "falta rampa" no pé dele; feita a rampa, a carroça passa (e só por passos de 1).</summary>
        [Test]
        public void AWallOfFour_MarksTheMissingRamp_AndTheRampLetsTheCartThrough()
        {
            using var hall = new CartHall("CartTests.Wall");
            hall.Fill(new int3(40, CartHall.Floor, CartHall.MinZ), new int3(CartHall.MaxX, CartHall.Floor + 3, CartHall.MaxZ), BlockIds.Stone);
            int3 from = At(20), to = At(56, 4);
            Entity cart = Hearth.Village.Carts.Make(hall.Em, from);
            Entity driver = hall.Villager(from, 61);
            Assert.IsFalse(Hearth.Village.Carts.Go(hall.Em, cart, to, new List<Entity> { driver }, Entity.Null, TravelErrand.None, "a borda", out _, out string why));
            Assert.AreEqual("falta rampa", why);
            using (var q = hall.Em.CreateEntityQuery(typeof(CartBarrier)))
            {
                Assert.AreEqual(1, q.CalculateEntityCount(), "one marker");
                CartBarrier b = q.GetSingleton<CartBarrier>();
                Assert.IsFalse(b.Bridge);
                Assert.LessOrEqual(math.abs(b.Cell.x - 39), 1, "at the foot of the wall: " + b.Cell);
            }
            Assert.IsFalse(hall.Em.HasComponent<OnJourney>(driver), "it did not set off");

            var cells = new List<PlannedVoxel>();
            Assert.IsTrue(hall.Travel.PlanRamp(At(40 - 4 * CartRules.RampRun - 1), At(44, 4), cells, out why), why);
            Apply(hall, cells);
            var route = new List<int3>();
            Assert.IsTrue(hall.Travel.CartRouteNow(from, to, route), "the ramp lets it through");
            for (int i = 0; i + 1 < route.Count; i++) Assert.LessOrEqual(math.abs(route[i + 1].y - route[i].y), 1, "steps of one");
            Assert.IsTrue(Hearth.Village.Carts.Go(hall.Em, cart, to, new List<Entity> { driver }, Entity.Null, TravelErrand.None, "a borda", out _, out why), why);
            for (int i = 0; i < 2400 && !hall.Em.HasComponent<CartArrived>(cart); i++) { hall.Rest(driver); hall.Tick(); }
            Assert.IsTrue(hall.Em.HasComponent<CartArrived>(cart), "the cart got up there");
            Assert.AreEqual(to.y, hall.Em.GetComponentData<Cart>(cart).Cell.y);
        }

        /// <summary>Cenas, defeito 2: a mesma falta de rampa avisa uma vez só (com o que fazer), por mais que se tente;
        /// feita a rampa, a marca sai sozinha e o diário diz que o caminho abriu.</summary>
        [Test]
        public void TheSameMissingRamp_IsToldOnce_AndTheMarkGoesWhenTheWayOpens()
        {
            using var hall = new CartHall("CartTests.Told");
            hall.Fill(new int3(40, CartHall.Floor, CartHall.MinZ), new int3(CartHall.MaxX, CartHall.Floor + 3, CartHall.MaxZ), BlockIds.Stone);
            int3 from = At(20), to = At(56, 4);
            Entity cart = Hearth.Village.Carts.Make(hall.Em, from);
            Entity driver = hall.Villager(from, 63);
            int Said(string part)
            {
                int n = 0;
                foreach (ColonyMessage m in hall.Em.GetBuffer<ColonyMessage>(Colony.Ensure(hall.Em))) if (m.Text.ToString().Contains(part)) n++;
                return n;
            }
            int Marks()
            {
                using var q = hall.Em.CreateEntityQuery(typeof(CartBarrier));
                return q.CalculateEntityCount();
            }
            for (int i = 0; i < 4; i++)
            {
                Assert.IsFalse(Hearth.Village.Carts.Go(hall.Em, cart, to, new List<Entity> { driver }, Entity.Null, TravelErrand.None, "a borda", out _, out string why));
                Assert.AreEqual("falta rampa", why);
                hall.Rest(driver);
                hall.Tick(4);
            }
            Assert.AreEqual(1, Said("não partiu"), "one line, however often it tries");
            Assert.AreEqual(1, Said("faça uma rampa ali"), "and what to do");
            Assert.AreEqual(1, Marks());

            var cells = new List<PlannedVoxel>();
            Assert.IsTrue(hall.Travel.PlanRamp(At(40 - 4 * CartRules.RampRun - 1), At(44, 4), cells, out string no), no);
            Apply(hall, cells);
            for (int i = 0; i < 200 && Marks() > 0; i++) hall.Tick();
            Assert.AreEqual(0, Marks(), "the mark goes by itself");
            Assert.AreEqual(1, Said("está aberto"));
        }

        /// <summary>Aceite 5 (e a recusa no cursor): um rio de 2 de fundo barra e marca "falta ponte"; a
        /// ponte com vão maior que 24 ou margens em níveis diferentes é recusada; feita a ponte, a carroça
        /// atravessa pelo tabuleiro.</summary>
        [Test]
        public void ARiverTwoDeep_MarksTheMissingBridge_AndTheCartCrossesOnTheDeck()
        {
            using var hall = new CartHall("CartTests.River");
            int3 trenchMin = new int3(36, CartHall.Floor - 2, CartHall.MinZ), trenchMax = new int3(39, CartHall.Floor - 1, CartHall.MaxZ);
            hall.Fill(trenchMin, trenchMax, BlockIds.Air);
            for (int x = trenchMin.x; x <= trenchMax.x; x++)
            for (int y = trenchMin.y; y <= trenchMax.y; y++)
            for (int z = trenchMin.z; z <= trenchMax.z; z++)
                VoxelWorldBootstrap.RequestWater(hall.Em, new int3(x, y, z), Water.Max);
            hall.Tick(4);
            int3 from = At(20), to = At(56);
            Entity cart = Hearth.Village.Carts.Make(hall.Em, from);
            Entity driver = hall.Villager(from, 62);
            Assert.IsFalse(Hearth.Village.Carts.Go(hall.Em, cart, to, new List<Entity> { driver }, Entity.Null, TravelErrand.None, "a margem", out _, out string why));
            Assert.AreEqual("falta ponte", why);

            var cells = new List<PlannedVoxel>();
            Assert.IsFalse(hall.Travel.PlanBridge(At(20), At(50), cells, out why), "a span over 24");
            StringAssert.Contains("vão maior", why);
            Assert.IsFalse(hall.Travel.PlanBridge(At(35), At(40, 2), cells, out why), "banks two apart");
            StringAssert.Contains("níveis", why);
            Assert.IsTrue(hall.Travel.PlanBridge(At(35), At(40), cells, out why), why);
            PlanCost cost = RoadWorks.Cost(cells);
            int deck = 0, piles = 0;
            foreach (PlannedVoxel v in cells) { if (v.Block == BlockIds.BridgeDeck) deck++; if (v.Block == BlockIds.BridgePile) piles++; }
            Assert.AreEqual(CartRules.BridgeWidth * 4, deck, "a deck three wide over the four blocks of water");
            Assert.Greater(piles, 0, "a pile down to the bottom");
            Assert.AreEqual((deck + 1) / 2 + (piles + 3) / 4, cost.Need(Item.Log), "a log for two of deck, one a pile");
            Apply(hall, cells);
            Assert.IsTrue(Hearth.Village.Carts.Go(hall.Em, cart, to, new List<Entity> { driver }, Entity.Null, TravelErrand.None, "a margem", out Entity group, out why), why);
            bool onDeck = false;
            var steps = hall.Em.GetBuffer<TravelStep>(group).ToNativeArray(Allocator.Temp);
            foreach (TravelStep s in steps)
                if (s.Cell.x >= 36 && s.Cell.x <= 39) { onDeck = true; Assert.AreEqual(BlockIds.BridgeDeck, hall.Block(s.Cell - new int3(0, 1, 0)), "over the deck"); }
            Assert.IsTrue(onDeck);
            for (int i = 0; i < 2400 && !hall.Em.HasComponent<CartArrived>(cart); i++) { hall.Rest(driver); hall.Tick(); }
            Assert.IsTrue(hall.Em.HasComponent<CartArrived>(cart), "across");
        }

        /// <summary>
        /// Aceite 6 (curto) e 10 (frente de obra no meio de uma ponte): a ponte marcada fora da vila
        /// ganha uma frente de obra com carroça, material e comida; salva no meio da obra, carregada,
        /// termina com o material que levou e volta.
        /// </summary>
        [Test]
        public void ACrewBuildsTheBridgeWithWhatItCarries_ThroughASaveHalfWay()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aconchego-cart-crew");
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            int3 a = At(35), b = At(40);
            var deckCells = new List<int3>();
            int logsBefore;
            try
            {
                int[] ids = new int[2];
                using (var hall = new CartHall("CartTests.CrewSave"))
                {
                    hall.Fill(new int3(36, CartHall.Floor - 2, CartHall.MinZ), new int3(39, CartHall.Floor - 1, CartHall.MaxZ), BlockIds.Air);
                    StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Log, 20);
                    StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Bread, 10);
                    Hearth.Village.Carts.Make(hall.Em, At(20));
                    ids[0] = hall.Em.GetComponentData<Villager>(hall.Villager(At(21), 63)).Id;
                    ids[1] = hall.Em.GetComponentData<Villager>(hall.Villager(At(22), 64)).Id;
                    hall.Tick(2);
                    logsBefore = Colony.Stock(hall.Em).Get(Item.Log);
                    var cells = new List<PlannedVoxel>();
                    Assert.IsTrue(hall.Travel.PlanBridge(a, b, cells, out string why), why);
                    foreach (PlannedVoxel v in cells) if (v.Block == BlockIds.BridgeDeck) deckCells.Add(v.Voxel);
                    Assert.IsFalse(RoadWorks.Owned(hall.Em, cells), "outside the village");
                    Assert.IsTrue(RoadWorks.Mark(hall.Em, RoadWorkKind.Bridge, a, b, cells, a, out Entity work, out why), why);
                    int need = RoadWorks.Cost(cells).Need(Item.Log);
                    int done = 0;
                    for (int i = 0; i < 2400 && done < 4; i++)
                    {
                        hall.Tick();
                        done = 0;
                        foreach (RoadWorkCell c in hall.Em.GetBuffer<RoadWorkCell>(work)) if (c.Done) done++;
                    }
                    Assert.GreaterOrEqual(done, 4, "the crew is at work");
                    Assert.Less(done, hall.Em.GetBuffer<RoadWorkCell>(work).Length, "half way");
                    Assert.AreEqual(logsBefore - need, Colony.Stock(hall.Em).Get(Item.Log), "the logs went on the cart");
                    GameSave.Save(hall.Em, folder);
                }
                using var loaded = new CartHall("CartTests.CrewLoad", create: false);
                GameSave.ColonyDto dto = GameSave.BeginLoad(loaded.Em, folder);
                loaded.Load();
                GameSave.RestoreColony(loaded.Em, dto);
                loaded.Clock();
                Entity w = RoadWorks.All(loaded.Em)[0];
                for (int i = 0; i < 4800 && !loaded.Em.GetComponentData<RoadWork>(w).Done; i++) loaded.Tick();
                Assert.IsTrue(loaded.Em.GetComponentData<RoadWork>(w).Done, "finished after the load");
                foreach (int3 d in deckCells) Assert.AreEqual(BlockIds.BridgeDeck, loaded.Block(d), "deck at " + d);
                Entity crewMember = ColonyLog.Find(loaded.Em, ids[0]);
                for (int i = 0; i < 2400 && loaded.Em.HasComponent<OnJourney>(crewMember); i++) loaded.Tick();
                Assert.IsFalse(loaded.Em.HasComponent<OnJourney>(crewMember), "and home again");
                Entity cart = Hearth.Village.Carts.All(loaded.Em)[0];
                Assert.IsFalse(Hearth.Village.Carts.InUse(loaded.Em, cart), "the cart is free again");
            }
            finally
            {
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }


        /// <summary>F8: uma obra fora da vila a que a carroça não chega. Nada sai do estoque nem vai ao chão, o diário
        /// diz uma vez, e a frente parte quando o terreno muda.</summary>
        [Test]
        public void ARoadWorkTheCartCannotReach_TakesNothingFromTheStock_AndGoesWhenTheGroundChanges()
        {
            using var hall = new CartHall("CartTests.NoWay");
            int3 low = new int3(36, CartHall.Floor - 2, CartHall.MinZ), high = new int3(39, CartHall.Floor - 1, CartHall.MaxZ);
            hall.Fill(low, high, BlockIds.Air); // um fosso de lado a lado
            StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Stone, 20);
            StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Bread, 10);
            Entity cart = Hearth.Village.Carts.Make(hall.Em, At(20));
            var people = new[] { hall.Villager(At(21), 63), hall.Villager(At(22), 64) };
            hall.Tick(2);
            int stone = Colony.Stock(hall.Em).Get(Item.Stone);
            var cells = new List<PlannedVoxel>();
            for (int x = 50; x < 54; x++) cells.Add(new PlannedVoxel { Voxel = At(x, -1), Block = BlockIds.Road });
            Assert.IsTrue(RoadWorks.Mark(hall.Em, RoadWorkKind.Road, At(50), At(53), cells, At(49), out Entity work, out string why), why);
            int Ground()
            {
                int n = 0;
                using var q = hall.Em.CreateEntityQuery(typeof(GroundItem));
                using var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp);
                foreach (GroundItem g in all) n += g.Count;
                return n;
            }
            int onGround = 0, told = 0;
            for (int i = 0; i < 2400; i++) // vários minutos: a frente tentava a cada 30 s
            {
                foreach (Entity v in people) hall.Rest(v);
                hall.Tick();
                onGround = math.max(onGround, Ground());
            }
            foreach (ColonyMessage m in hall.Em.GetBuffer<ColonyMessage>(Colony.Ensure(hall.Em))) if (m.Kind != MessageKind.Info && m.Text.ToString().Contains("caminho") || m.Text.ToString().Contains("não partiu")) told++;
            Assert.AreEqual(0, onGround, "nenhum material no chão");
            Assert.AreEqual(stone, Colony.Stock(hall.Em).Get(Item.Stone), "a pedra ficou no estoque");
            Assert.IsFalse(Hearth.Village.Carts.InUse(hall.Em, cart));
            Assert.LessOrEqual(told, 1, "dito uma vez só");
            hall.Fill(low, high, BlockIds.Stone);
            for (int i = 0; i < 4800 && !hall.Em.GetComponentData<RoadWork>(work).Done; i++) { foreach (Entity v in people) hall.Rest(v); hall.Tick(); }
            Assert.IsTrue(hall.Em.GetComponentData<RoadWork>(work).Done, "tapado o fosso, a frente vai e faz");
        }
    }

    /// <summary>H2-2 na estrada de teste de BASE-2 (300 blocos a partir do estandarte) e no relevo natural em volta.</summary>
    public class CartTests
    {
        TravelWorld _w;
        CartSystem _carts;
        TrailSystem _trails;
        TownSystem _towns;
        EntityManager Em => _w.Em;

        [SetUp]
        public void SetUp()
        {
            _w = new TravelWorld("CartTests");
            _carts = _w.World.CreateSystemManaged<CartSystem>();
            _trails = _w.World.CreateSystemManaged<TrailSystem>();
            _towns = null;
        }

        [TearDown]
        public void TearDown() => _w?.Dispose();

        void Tick(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _w.Tick();
                _carts.Update();
                _trails.Update();
                _towns?.Update();
            }
        }

        /// <summary>Uma viagem de carroça com um condutor de um ponto a outro: os segundos de jogo que levou.</summary>
        double Trip(int3 from, int3 to, out bool opened, uint look = 70)
        {
            Entity cart = Hearth.Village.Carts.Make(Em, from);
            Entity v = _w.Villager(from, Profession.Worker, look);
            Assert.IsTrue(Hearth.Village.Carts.Go(Em, cart, to, new List<Entity> { v }, Entity.Null, TravelErrand.None, "teste", out Entity g, out string why), why);
            double start = _w.Now;
            opened = false;
            for (int i = 0; i < 6000 && !Em.HasComponent<CartArrived>(cart); i++)
            {
                _w.Rested(v);
                Tick();
                if (Em.Exists(g) && Em.HasComponent<TravelCart>(g) && Em.GetComponentData<TravelCart>(g).Opening) opened = true;
            }
            Assert.IsTrue(Em.HasComponent<CartArrived>(cart), "it got there");
            double took = _w.Now - start;
            Em.DestroyEntity(cart);
            Em.DestroyEntity(v);
            return took;
        }

        /// <summary>Aceite 1: a mesma rota de 200 blocos leva menos tempo coberta de estrada, na proporção de 1,6 para 2,6 (10%).</summary>
        [Test]
        public void TheSameRouteOfTwoHundredBlocks_IsFasterOnRoad_InTheRatioOfTheSpeeds()
        {
            int3 from = _w.Banner, to = _w.Along(200);
            var route = new List<int3>();
            Assert.IsTrue(_w.Travel.CartRouteNow(from, to, route));
            for (int i = 0; i + 1 < route.Count; i++) Assert.LessOrEqual(math.abs(route[i + 1].y - route[i].y), 1, "level ground (aceite 9: no hoist, no ferry)");
            double natural = Trip(from, to, out _);
            foreach (int3 c in route) VoxelWorldBootstrap.RequestEdit(Em, c - new int3(0, 1, 0), BlockIds.Road);
            RoadIndex.Mark(Em);
            Tick();
            double road = Trip(from, to, out _);
            Debug.Log($"[H2-2] 200 blocos: chão {natural:0.0} s, estrada {road:0.0} s, razão {road / natural:0.000} (esperado {CartRules.NaturalSpeed / CartRules.RoadSpeed:0.000})");
            double expected = CartRules.NaturalSpeed / CartRules.RoadSpeed;
            Assert.AreEqual(expected, road / natural, expected * 0.1);
        }

        /// <summary>Aceite 2: com uma estrada dando volta e o campo em linha reta, o planejador escolhe o que chega antes.</summary>
        [TestCase(100, true)]
        [TestCase(6, false)]
        public void ThePlannerTakesWhicheverArrivesFirst(int length, bool road)
        {
            int x = _w.Banner.x, y = _w.Banner.y, z0 = _w.Banner.z - 20;
            int3 a = new int3(x, y, z0), b = new int3(x, y, z0 - length);
            // A estrada sai para o lado três blocos, corre junto e volta.
            for (int k = 1; k <= 3; k++)
            {
                VoxelWorldBootstrap.RequestEdit(Em, new int3(x + k, y - 1, z0), BlockIds.Road);
                VoxelWorldBootstrap.RequestEdit(Em, new int3(x + k, y - 1, z0 - length), BlockIds.Road);
            }
            for (int d = 0; d <= length; d++) VoxelWorldBootstrap.RequestEdit(Em, new int3(x + 3, y - 1, z0 - d), BlockIds.Road);
            RoadIndex.Mark(Em);
            Tick();
            var route = new List<int3>();
            Assert.IsTrue(_w.Travel.CartRouteNow(a, b, route));
            int onRoad = 0;
            foreach (int3 c in route) if (_w.Travel.BlockAt(c - new int3(0, 1, 0)) == BlockIds.Road) onRoad++;
            float time = _w.Travel.CartSeconds(route, out _);
            Debug.Log($"[H2-2] {length} blocos: {onRoad} células de estrada na rota escolhida, {time:0.0} s");
            if (road) Assert.Greater(onRoad, length / 2, "the road round arrives first");
            else Assert.AreEqual(0, onRoad, "straight across arrives first");
        }

        /// <summary>
        /// Aceite 3: um degrau de 2 em terra é aberto na primeira viagem (20 s parada) e não na segunda;
        /// o terreno ficou mudado. E aceite 10: salvo com a carroça parada abrindo o degrau, carregado, termina de abrir.
        /// </summary>
        [Test]
        public void AStepOfTwoInEarth_IsOpenedOnTheFirstTripOnly_AndTheOpeningGoesThroughASave()
        {
            Assert.IsTrue(FindAStep(out int3 from, out int3 to), "a way with a step of two in earth near the banner");
            var route = new List<int3>();
            _w.Travel.CartRouteNow(from, to, route);
            _w.Travel.CartSeconds(route, out int opens);
            Assert.Greater(opens, 0);
            // Salvo com a carroça parada abrindo.
            Entity cart = Hearth.Village.Carts.Make(Em, from);
            Entity v = _w.Villager(from, Profession.Worker, 71);
            Assert.IsTrue(Hearth.Village.Carts.Go(Em, cart, to, new List<Entity> { v }, Entity.Null, TravelErrand.None, "teste", out Entity g, out string why), why);
            for (int i = 0; i < 4000 && !(Em.Exists(g) && Em.GetComponentData<TravelCart>(g).Opening && Em.GetComponentData<TravelCart>(g).Work > 2f); i++)
            {
                _w.Rested(v);
                Tick();
            }
            Assert.IsTrue(Em.GetComponentData<TravelCart>(g).Opening, "stopped at the step");
            float work = Em.GetComponentData<TravelCart>(g).Work;
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            using (var restored = new TravelWorld("CartTests.OpeningRestored"))
            {
                var carts = restored.World.CreateSystemManaged<CartSystem>();
                GameSave.RestoreColony(restored.Em, dto);
                Colony.SetClock(restored.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
                Entity back = Hearth.Village.Carts.All(restored.Em)[0];
                Entity group = restored.Em.GetComponentData<Cart>(back).Group;
                Assert.IsTrue(restored.Em.Exists(group));
                Assert.IsTrue(restored.Em.GetComponentData<TravelCart>(group).Opening, "still opening after the load");
                Assert.AreEqual(work, restored.Em.GetComponentData<TravelCart>(group).Work, 0.01f);
                for (int i = 0; i < 6000 && !restored.Em.HasComponent<CartArrived>(back); i++)
                {
                    restored.Tick();
                    carts.Update();
                }
                Assert.IsTrue(restored.Em.HasComponent<CartArrived>(back), "and on after the load");
            }
            // Na sessão original: primeira viagem inteira, depois a segunda.
            for (int i = 0; i < 6000 && !Em.HasComponent<CartArrived>(cart); i++) { _w.Rested(v); Tick(); }
            Assert.IsTrue(Em.HasComponent<CartArrived>(cart));
            Em.DestroyEntity(cart);
            Em.DestroyEntity(v);
            _w.Travel.CartRouteNow(from, to, route);
            _w.Travel.CartSeconds(route, out int left);
            Assert.AreEqual(0, left, "the steps stay opened");
            double second = Trip(from, to, out bool stopped, 72);
            Assert.IsFalse(stopped, "the second trip does not stop");
            Debug.Log($"[H2-2] degrau: {opens} aberto(s); segunda viagem {second:0.0} s sem parar");
        }

        /// <summary>Um caminho curto no relevo natural perto do estandarte em que a carroça abre um degrau de 2.</summary>
        /// <summary>T-005: com o caminho Expansão o condutor abre o degrau em 13 s (20 ÷ 1,5) em vez de 20.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TheDriverOpensAStepInTwentySeconds_OrThirteenWithTheExpansionPath(bool expansion)
        {
            Assert.IsTrue(FindAStep(out int3 from, out int3 to), "a way with a step of two in earth near the banner");
            if (expansion) TownPaths.Set(Em, new ColonyPaths { Chosen = 1 << (int)TownPath.Expansion });
            Entity cart = Hearth.Village.Carts.Make(Em, from);
            Entity v = _w.Villager(from, Profession.Worker, 73);
            Assert.IsTrue(Hearth.Village.Carts.Go(Em, cart, to, new List<Entity> { v }, Entity.Null, TravelErrand.None, "teste", out Entity g, out string why), why);
            double began = -1, ended = -1;
            for (int i = 0; i < 6000 && ended < 0 && Em.Exists(g); i++)
            {
                _w.Rested(v);
                Tick();
                if (!Em.Exists(g)) break;
                bool opening = Em.GetComponentData<TravelCart>(g).Opening;
                if (opening && began < 0) began = _w.Now;
                if (!opening && began >= 0) ended = _w.Now;
            }
            Assert.Greater(ended, 0.0, "o degrau foi aberto");
            double expected = expansion ? CartRules.OpenSeconds / GovernmentRules.ExpansionWorkFactor : CartRules.OpenSeconds;
            Assert.AreEqual(expected, ended - began, 3 * TravelWorld.Dt);
        }

        bool FindAStep(out int3 from, out int3 to)
        {
            var route = new List<int3>();
            for (int r = 40; r <= 160; r += 20)
            for (int k = 0; k < 16; k++)
            {
                float angle = k * math.PI / 8f;
                int2 dir = (int2)math.round(new float2(math.cos(angle), math.sin(angle)) * 30f);
                int2 at = _w.Banner.xz + (int2)math.round(new float2(math.cos(angle), math.sin(angle)) * r);
                from = _w.Feet(at);
                to = _w.Feet(at + dir);
                if (!_w.Travel.StandsOnFoot(from) || !_w.Travel.StandsOnFoot(to)) continue;
                if (!_w.Travel.CartRouteNow(from, to, route) || route.Count > 90) continue;
                _w.Travel.CartSeconds(route, out int opens);
                if (opens > 0) return true;
            }
            from = to = default;
            return false;
        }

        /// <summary>Aceite 7: sem condutor livre, a carroça não parte e diz por quê; sem carroça livre, a entrega espera e diz por quê.</summary>
        [Test]
        public void WithoutADriver_TheCartDoesNotLeave_AndWithoutACart_TheDeliveryWaits()
        {
            _w.Village();
            Entity town = Town(NaturalAlong(160, 290));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(2, 2))), Item.Bread, 10);
            Tick(4);
            int bread = Colony.Stock(Em).Get(Item.Bread);
            Assert.IsFalse(Trade.FulfilRequest(Em, town, out string why));
            Assert.AreEqual("sem carroça livre", why);
            Entity cart = Hearth.Village.Carts.Make(Em, Hearth.Village.Carts.ParkingSpot(Em));
            Assert.IsFalse(Trade.FulfilRequest(Em, town, out why));
            StringAssert.Contains("condutor", why, "nobody to drive it");
            Assert.IsFalse(Em.GetComponentData<Town>(town).OnRoad);
            Tick();
            Assert.AreEqual(bread, Colony.Stock(Em).Get(Item.Bread), "the load stays in the stock");
            Assert.IsFalse(Hearth.Village.Carts.Go(Em, cart, _w.Along(60), null, Entity.Null, TravelErrand.None, "ali", out _, out why));
            StringAssert.Contains("condutor", why);
            StringAssert.Contains("condutor", Em.GetComponentData<Cart>(cart).Why.ToString(), "the cart shows why");
        }

        /// <summary>Uma célula da estrada de teste, entre estas distâncias, onde o chão gerado é o da estrada
        /// (a vila vizinha fica ali, e o portão dela cai na estrada).</summary>
        int3 NaturalAlong(float min, float max)
        {
            for (float d = min; d <= max; d += 1f)
            {
                int3 c = _w.Along(d);
                if (math.abs(TerrainGenerator.SurfaceHeight(c.x, c.z, _w.Context) - (c.y - 1)) <= 2) return c;
            }
            Assert.Fail($"no natural ground on the road between {min} and {max}");
            return default;
        }

        Entity Town(int3 at)
        {
            _towns ??= _w.World.CreateSystemManaged<TownSystem>();
            Entity town = Em.CreateEntity(typeof(Town), typeof(OutpostRoad), typeof(TownResident), typeof(Piece));
            Em.SetComponentData(town, new Town { Name = "Vau Claro", Known = true, Location = at.xz, NextTrader = 1e9, NextDay = 1e9,
                RequestItem = Item.Bread, RequestCount = 4, RequestUntil = 1e9, RequestReward = 20, VillageLots = -1 }); // sem casas novas no caminho
            return town;
        }

        /// <summary>
        /// A entrega de ponta a ponta, e aceite 8: a carroça leva o pedido com um condutor, a vila
        /// vizinha paga na chegada, e só então a rota de carroça entre as duas existe; antes disso o
        /// mascate vem a pé, depois vem a caravana pela rota.
        /// </summary>
        [Test]
        public void ADelivery_GoesWithADriver_IsPaid_AndOnlyThenTheNeighboursSendACaravan()
        {
            _w.Village();
            Entity town = Town(NaturalAlong(160, 290));
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(2, 2));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Bread, 10);
            Entity cart = Hearth.Village.Carts.Make(Em, Hearth.Village.Carts.ParkingSpot(Em));
            Entity driver = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 73);
            Tick(4);
            int coins = Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins;
            Assert.IsFalse(Em.GetComponentData<Town>(town).RouteReady, "no cart road yet");
            Town t = Em.GetComponentData<Town>(town);
            t.NextTrader = _w.Now;
            Em.SetComponentData(town, t);
            Tick();
            Assert.IsFalse(Em.GetComponentData<Town>(town).Visitor.Active, "before the road: no caravan (the pedlar walks)");
            t = Em.GetComponentData<Town>(town);
            if (t.Trader != Entity.Null && Em.Exists(t.Trader)) Em.DestroyEntity(t.Trader);
            t.Trader = Entity.Null;
            t.NextTrader = 1e9;
            Em.SetComponentData(town, t);

            Assert.IsTrue(Trade.FulfilRequest(Em, town, out string why), why);
            Assert.IsTrue(Em.HasComponent<OnJourney>(driver), "the driver goes with it");
            Assert.AreEqual(4, Hearth.Village.Carts.Count(Em, cart, Item.Bread), "the load is in the cart");
            bool paid = false;
            for (int i = 0; i < 6000 && Em.GetComponentData<Town>(town).OnRoad; i++)
            {
                _w.Rested(driver);
                Tick();
                if (Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins > coins) paid = true;
            }
            Assert.IsTrue(paid, "paid on arrival");
            Assert.AreEqual(coins + 20, Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins);
            Assert.IsFalse(Em.GetComponentData<Town>(town).OnRoad, "and home");
            Assert.IsFalse(Hearth.Village.Carts.InUse(Em, cart), "the cart is free again");
            Assert.IsTrue(Em.GetComponentData<Town>(town).RouteReady, "now there is a cart road between the two");

            t = Em.GetComponentData<Town>(town);
            t.NextTrader = _w.Now;
            Em.SetComponentData(town, t);
            Tick();
            Assert.IsTrue(Em.GetComponentData<Town>(town).Visitor.Active, "a caravan comes by the road");
        }

        /// <summary>Ofícios: uma lança rara feita pela Lia vai de carroça de verdade até a vizinha e chega
        /// lá com a autoria; e o saque no caminho leva a peça para os orcs.</summary>
        [Test]
        public void ARarePiece_GoesByCartToTheNeighbour_AndArrivesWithItsMaker_OrGoesWithTheLoot()
        {
            _w.Village();
            Entity town = Town(NaturalAlong(160, 290));
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(2, 2));
            // A vizinha pede lanças: só esta pilha as tem, então a peça rara vai junto (as comuns saem primeiro).
            Town ask = Em.GetComponentData<Town>(town);
            ask.RequestItem = Item.MilitiaSpear;
            Em.SetComponentData(town, ask);
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.MilitiaSpear, 4);
            Entity village = Settlements.Village(Em);
            var cook = new Hearth.Village.Villager { Id = 901, Profession = Profession.Carpenter, Experience = TradeLevels.MasterAt };
            cook.Name = "Lia";
            Pieces.Add(Em, village, Pieces.Made(cook, Item.MilitiaSpear, CraftQuality.Rare));
            Entity cart = Hearth.Village.Carts.Make(Em, Hearth.Village.Carts.ParkingSpot(Em));
            Entity driver = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 75);
            Tick(4);
            Assert.IsTrue(Trade.FulfilRequest(Em, town, out string why), why);
            Assert.AreEqual(1, Pieces.Count(Em, cart, Item.MilitiaSpear), "a lança rara foi na carroça (o estoque ficou sem lança)");
            Assert.AreEqual(0, Pieces.Count(Em, village, Item.MilitiaSpear));
            // O farnel de verdade: com fome na estrada, o condutor come o pão épico que leva, e a qualidade vale.
            for (int i = 0; i < 400 && !Em.HasComponent<Travelling>(driver); i++) { _w.Rested(driver); Tick(); }
            Assert.IsTrue(Em.HasComponent<Travelling>(driver), "na estrada");
            Em.SetComponentData(driver, new Lunch { Food = Item.Bread, Count = 1 });
            Pieces.Add(Em, driver, Pieces.Made(cook, Item.Bread, CraftQuality.Epic));
            VillagerNeeds hungry = Em.GetComponentData<VillagerNeeds>(driver);
            hungry.Food = 0.05f;
            hungry.Energy = 1f;
            Em.SetComponentData(driver, hungry);
            for (int i = 0; i < 400 && Em.GetComponentData<Lunch>(driver).Count > 0; i++) Tick();
            Assert.AreEqual(0, Em.GetComponentData<Lunch>(driver).Count, "comeu na estrada");
            Assert.AreEqual(math.min(1f, 0.05f + ItemCatalog.FoodValue(Item.Bread) * CraftQualities.Effect(CraftQuality.Epic)),
                Em.GetComponentData<VillagerNeeds>(driver).Food, 0.03f, "o pão épico sustenta mais");
            Assert.AreEqual(0, Pieces.Count(Em, driver, Item.Bread));
            for (int i = 0; i < 6000 && Em.GetComponentData<Town>(town).OnRoad; i++) { _w.Rested(driver); Tick(); }
            Assert.IsFalse(Em.GetComponentData<Town>(town).OnRoad, "entregue e de volta");
            Assert.AreEqual(1, Pieces.Count(Em, town, Item.MilitiaSpear), "a peça chegou à vizinha");
            Piece there = Pieces.Of(Em, town)[0];
            Assert.AreEqual(CraftQuality.Rare, there.Quality);
            Assert.AreEqual("Lia", there.MakerName.ToString(), "com a autoria");
            Assert.AreEqual(0, Pieces.Count(Em, cart, Item.MilitiaSpear));
            Assert.AreEqual(0, Pieces.Reconcile(Em), "nada para a conferência do dia");

            // O saque no caminho (o que o bando de estrada faz ao pegar a pilha da carroça): a peça vai com o orc.
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.MilitiaSpear, 2);
            Tick(2);
            Pieces.Add(Em, village, Pieces.Made(cook, Item.MilitiaSpear, CraftQuality.Epic));
            Assert.IsTrue(Trade.TakeFromStock(Em, Item.MilitiaSpear, 2));
            Hearth.Village.Carts.Put(Em, cart, Item.MilitiaSpear, 2);
            Assert.AreEqual(1, Pieces.Count(Em, cart, Item.MilitiaSpear));
            Assert.IsTrue(Ambushes.TakePile(Em, cart, out Item taken, out int count));
            Assert.AreEqual(Item.MilitiaSpear, taken);
            Entity orc = Em.CreateEntity(typeof(Raider), typeof(RaiderStep));
            Em.SetComponentData(orc, new Raider { Kind = RaiderKind.Raider, Health = 24f, MaxHealth = 24f, Loot = taken, LootCount = count });
            Assert.AreEqual(0, Pieces.Count(Em, cart, Item.MilitiaSpear), "saiu da carroça");
            Assert.AreEqual(1, Pieces.Count(Em, Pieces.Orcs(Em), Item.MilitiaSpear), "foi com o saque");
            Assert.AreEqual(0, Pieces.Reconcile(Em));
        }

        /// <summary>Aceite 10: a carroça cujo condutor caiu no caminho fica parada com a carga, e assim volta do save.</summary>
        [Test]
        public void ACartWithoutItsDriver_StaysOnTheRoadWithItsLoad_ThroughASave()
        {
            _w.Village();
            Entity town = Town(NaturalAlong(200, 290));
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(2, 2));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Bread, 10);
            Entity cart = Hearth.Village.Carts.Make(Em, Hearth.Village.Carts.ParkingSpot(Em));
            Entity driver = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 74);
            Tick(4);
            Assert.IsTrue(Trade.FulfilRequest(Em, town, out string why), why);
            for (int i = 0; i < 4000 && math.distance((float3)Em.GetComponentData<Cart>(cart).Cell, (float3)_w.Banner) < 120f; i++) { _w.Rested(driver); Tick(); }
            Em.DestroyEntity(driver); // caiu no caminho
            Tick(8);
            Cart stopped = Em.GetComponentData<Cart>(cart);
            Assert.AreEqual(Entity.Null, stopped.Group, "no group without its driver");
            Assert.Greater(math.distance((float3)stopped.Cell, (float3)_w.Banner), 100f, "where it stopped");
            Assert.AreEqual(4, Hearth.Village.Carts.Count(Em, cart, Item.Bread), "with its load");
            Assert.IsTrue(Em.GetComponentData<Town>(town).OnRoad, "the delivery waits");

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            using var restored = new TravelWorld("CartTests.NoDriverRestored");
            GameSave.RestoreColony(restored.Em, dto);
            Entity back = Hearth.Village.Carts.All(restored.Em)[0];
            Cart again = restored.Em.GetComponentData<Cart>(back);
            Assert.AreEqual(stopped.Cell, again.Cell);
            Assert.AreEqual(4, Hearth.Village.Carts.Count(restored.Em, back, Item.Bread));
            Assert.IsTrue(restored.Em.Exists(again.Owner) && restored.Em.HasComponent<Town>(again.Owner), "still the delivery's");
        }

        /// <summary>
        /// Lacuna M-012: o arreio feito não entra sozinho na carroça; um carregador o leva do estoque
        /// à carroça parada sem arreio e o põe. Salvo com ele a caminho e carregado, o arreio chega à
        /// carroça uma vez só.
        /// </summary>
        [Test]
        public void TheHarness_IsCarriedToTheCartBySomeone_AlsoAcrossASave()
        {
            _w.Village();
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(2, 2));
            Entity cart = Hearth.Village.Carts.Make(Em, Hearth.Village.Carts.ParkingSpot(Em));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Harness, 1);
            Tick(8);
            Assert.IsFalse(Em.GetComponentData<Cart>(cart).Harness, "sem ninguém, o arreio não entra sozinho");
            Entity v = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 75);
            int id = Em.GetComponentData<Villager>(v).Id;
            for (int i = 0; i < 1200 && Em.GetComponentData<VillagerTask>(v).Kind != TaskKind.HarnessCart; i++) { _w.Rested(v); Tick(); }
            Assert.AreEqual(TaskKind.HarnessCart, Em.GetComponentData<VillagerTask>(v).Kind, "um carregador vai levar o arreio");
            Assert.IsFalse(Em.GetComponentData<Cart>(cart).Harness, "ainda não está na carroça");

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            using var restored = new TravelWorld("CartTests.HarnessRestored");
            GameSave.RestoreColony(restored.Em, dto);
            Colony.SetClock(restored.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            StreamAnchors.SetCamera(restored.Em, restored.Column(restored.Banner.xz), 4);
            Entity back = Hearth.Village.Carts.All(restored.Em)[0];
            Entity again = ColonyLog.Find(restored.Em, id);
            for (int i = 0; i < 3000 && !restored.Em.GetComponentData<Cart>(back).Harness; i++) { restored.Rested(again); restored.Tick(); }
            Assert.IsTrue(restored.Em.GetComponentData<Cart>(back).Harness, "depois de carregar, o arreio chega à carroça");
            Assert.AreEqual(CartRules.LoadHarness, Hearth.Village.Carts.Capacity(restored.Em, back), "e ela leva mais");
            int left = 0;
            using (var q = restored.Em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles) left += StockpileOps.Count(restored.Em.GetBuffer<StockpileSlot>(p), Item.Harness);
            Carrying hand = restored.Em.GetComponentData<Carrying>(again);
            Assert.AreEqual(0, left + (hand.Item == Item.Harness ? hand.Count : 0), "um arreio só, e ele foi na carroça");
        }

        // ------------------------------------------------------------------ trilha

        /// <summary>
        /// Trilha: 40 passagens pelo mesmo bloco de grama o convertem; 6 dias sem passagem o devolvem;
        /// bloco posto pelo jogador nunca vira trilha; e um aldeão com dois caminhos escolhe o da trilha.
        /// </summary>
        [Test]
        public void FortyPassesMakeATrail_SixDaysUndoIt_PlacedBlocksNever_AndWalkersPreferIt()
        {
            int3 grass = default;
            bool found = false;
            for (int r = 30; r < 200 && !found; r += 3)
            {
                int2 xz = _w.Banner.xz + new int2(r, 0);
                int3 feet = _w.Feet(xz);
                if (_w.Travel.BlockAt(feet - new int3(0, 1, 0)) == BlockIds.Grass) { grass = feet; found = true; }
            }
            Assert.IsTrue(found, "natural grass near the banner");
            int3 placed = grass + new int3(0, 0, 3);
            placed = _w.Feet(placed.xz);
            VoxelWorldBootstrap.RequestEdit(Em, placed - new int3(0, 1, 0), BlockIds.Grass); // posto pelo jogador
            Tick();
            for (int i = 0; i < CartRules.TrailAt - 1; i++) { _trails.Step(grass, CartRules.TrailStep); _trails.Step(placed, CartRules.TrailStep); }
            Tick(8);
            Assert.AreEqual(BlockIds.Grass, _w.Travel.BlockAt(grass - new int3(0, 1, 0)), "39 passes: still grass");
            _trails.Step(grass, CartRules.TrailStep);
            _trails.Step(placed, CartRules.TrailStep);
            Tick(8);
            Assert.AreEqual(BlockIds.Trail, _w.Travel.BlockAt(grass - new int3(0, 1, 0)), "the 40th makes it a trail");
            Assert.AreEqual(BlockIds.Grass, _w.Travel.BlockAt(placed - new int3(0, 1, 0)), "a placed block never");
            _w.SetNow(_w.Now + 5 * WorldTime.DayLength);
            Tick(8);
            Assert.AreEqual(BlockIds.Trail, _w.Travel.BlockAt(grass - new int3(0, 1, 0)), "five days: still a trail (40 − 20)");
            _w.SetNow(_w.Now + WorldTime.DayLength);
            Tick(8);
            Assert.AreEqual(BlockIds.Grass, _w.Travel.BlockAt(grass - new int3(0, 1, 0)), "six days unused: grass again");

            // Dois caminhos de mesmo comprimento pela estrada de teste: o da trilha é o escolhido.
            _w.Village();
            int x = _w.Banner.x, y = _w.Banner.y, z = _w.Banner.z - 30;
            for (int d = 0; d <= 20; d++) VoxelWorldBootstrap.RequestEdit(Em, new int3(x + 1, y - 1, z - d), BlockIds.Trail);
            RoadIndex.Mark(Em);
            Tick();
            VoxelReader reader = VoxelReader.Create(Em);
            var path = new List<int3>();
            Assert.IsTrue(Nav.FindPath(ref reader, new int3(x, y, z), new List<int3> { new int3(x, y, z - 20) }, path));
            int onTrail = 0;
            foreach (int3 c in path) if (c.x == x + 1) onTrail++;
            Assert.Greater(onTrail, path.Count / 2, "the walker keeps to the trail");
            Assert.Less(NavCore.FloorFactor(BlockIds.Trail), 1f);
            Assert.Greater(NavCore.FloorFactor(BlockIds.Trail), NavCore.FloorFactor(BlockIds.Road), "half the road's gain");
        }

        /// <summary>Um passo fora do que está carregado, entre dois no mesmo pedaço carregado, não trava a conta dos outros.</summary>
        [Test]
        public void AStepOutsideTheLoadedWorld_DoesNotStopTheCounting()
        {
            _w.Village();
            Tick();
            VoxelReader reader = VoxelReader.Create(Em);
            int3 near = _w.Banner + new int3(1, 0, 0), beside = _w.Banner + new int3(2, 0, 0);
            int3 away = _w.Feet(new int2(8, 8));
            Assert.IsTrue(reader.IsLoaded(near) && reader.IsLoaded(beside), "junto do estandarte está carregado");
            Assert.IsFalse(reader.IsLoaded(away), "o canto do mundo não está");
            VoxelWorldBootstrap.RequestEdit(Em, near - new int3(0, 1, 0), BlockIds.Trail);
            VoxelWorldBootstrap.RequestEdit(Em, beside - new int3(0, 1, 0), BlockIds.Trail);
            Tick(4);
            _trails.Step(near, CartRules.TrailStep);
            _trails.Step(away, CartRules.TrailStep);
            _trails.Step(beside, CartRules.TrailStep);
            Tick(8);
            Assert.AreEqual(CartRules.TrailStep, _trails.PointsAt(near - new int3(0, 1, 0)), "o de antes");
            Assert.AreEqual(CartRules.TrailStep, _trails.PointsAt(beside - new int3(0, 1, 0)), "o de depois");
        }

        /// <summary>A trilha volta do save com os pontos de cada bloco.</summary>
        [Test]
        public void TheTrailTable_GoesThroughTheSave()
        {
            int3 feet = _w.Feet(_w.Banner.xz + new int2(40, 40));
            for (int i = 0; i < 25; i++) _trails.Step(feet, CartRules.TrailStep);
            Tick(4);
            int points = _trails.PointsAt(feet - new int3(0, 1, 0));
            Trails.TrailSave dto = JsonUtility.FromJson<Trails.TrailSave>(JsonUtility.ToJson(_trails.Capture()));
            using var restored = new TravelWorld("CartTests.TrailRestored");
            var again = restored.World.CreateSystemManaged<TrailSystem>();
            again.Restore(dto);
            Assert.AreEqual(points, again.PointsAt(feet - new int3(0, 1, 0)));
        }

        // ------------------------------------------------------------------ boi (EXTRA-1)

        /// <summary>EXTRA-1, aceite 10: carroça com boi leva 40 pilhas (48 com arreio) e anda a 90% do passo; sem pasto na parada, gasta 2 grãos por dia.</summary>
        [Test]
        public void AnOxCarriesMore_AtNinetyPercent_AndEatsTwoGrainADayOffGrass()
        {
            Em.AddComponentData(Colony.Ensure(Em), new ColonyBanner { Cell = _w.Banner }); // o sistema das carroças anda com a vila
            VoxelWorldBootstrap.RequestEdit(Em, _w.Banner - new int3(0, 1, 0), BlockIds.Stone); // sem pasto onde para
            Tick();
            Entity cart = Hearth.Village.Carts.Make(Em, _w.Banner);
            Assert.AreEqual(CartRules.Load, Hearth.Village.Carts.Capacity(Em, cart));
            Cart c = Em.GetComponentData<Cart>(cart);
            c.Harness = true;
            Em.SetComponentData(cart, c);
            Assert.AreEqual(CartRules.LoadHarness, Hearth.Village.Carts.Capacity(Em, cart));
            Entity pen = Em.CreateEntity(typeof(Pen));
            Em.SetComponentData(pen, new Pen { Min = _w.Banner + new int3(3, 0, 3), Size = new int2(4, 4), Kind = AnimalKind.Cattle });
            Entity ox = Em.CreateEntity(typeof(Animal));
            Em.SetComponentData(ox, new Animal { Kind = AnimalKind.Cattle, Female = false, Pen = pen, Position = VillagerBody.Centre(_w.Banner + new int3(1, 0, 0)), Health = 1f });
            Assert.IsTrue(Ploughing.SetUse(Em, ox, OxUse.Cart), "the cart use is on");
            Entity v = _w.Villager(_w.Banner, Profession.Worker, 75);
            Hearth.Village.Carts.Put(Em, cart, Item.Grain, 4);
            Assert.IsTrue(Hearth.Village.Carts.Go(Em, cart, _w.Along(150), new List<Entity> { v }, Entity.Null, TravelErrand.None, "teste", out Entity g, out string why), why);
            Assert.AreEqual(ox, Em.GetComponentData<Cart>(cart).Ox, "the driver put the ox to it");
            Assert.AreEqual(v, Em.GetComponentData<Animal>(ox).Yoke);
            Assert.AreEqual(HerdRules.CartLoadOxHarness, Hearth.Village.Carts.Capacity(Em, cart));
            Assert.AreEqual(HerdRules.CartPaceOx, Hearth.Village.Carts.PaceFactor(Em, cart), 1e-4f);
            Assert.Greater(Em.GetComponentData<TravelCart>(g).HoldUntil, _w.Now, "yoking takes its time");
            // Um dia depois, na estrada de pedra (sem pasto): 2 grãos da carga.
            _w.SetNow(_w.Now + WorldTime.DayLength);
            for (int i = 0; i < 8; i++) { _w.Rested(v); Tick(); }
            if (Em.Exists(g))
                Assert.AreEqual(2, Hearth.Village.Carts.Count(Em, cart, Item.Grain), "two grain eaten off the grass");
        }
    }
}

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Medida (grupo "medidas"): rotas de carroça (H2-2) do meio do berço até a borda de cada lugar
    /// da planta, nos três tamanhos: achou (segundos, degraus abertos) ou o que faltou (rampa,
    /// ponte). Responde ao "sem caminho" da carroça do posto no relevo Natural.
    /// </summary>
    public class CartMeasures
    {
        [Test, Timeout(7200000)]
        public void Measure_CartRoutes([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size)
        {
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor(12345u, size);
            using var w = new TravelWorld("CartMeasures", road: false, config: config);
            Unity.Collections.NativeArray<PlanPlace> plan = w.Context.Map.Plan;
            Assert.IsTrue(WorldPlan.TryFind(plan, PlaceKind.Cradle, out PlanPlace cradle));
            int2 middle = (int2)math.round(cradle.Centre);
            int3 start = TravelMeasures.Stand(w, middle, middle);
            var route = new List<int3>();
            int found = 0, ramp = 0, bridge = 0, places = 0;
            foreach (PlanPlace place in plan)
            {
                if (place.Kind == PlaceKind.Cradle) continue;
                places++;
                float2 back = math.normalizesafe(cradle.Centre - place.Centre);
                int3 end = TravelMeasures.Stand(w, (int2)math.round(place.Centre + back * place.Radius), middle);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                bool ok = w.Travel.CartRouteNow(start, end, route);
                double ms = clock.Elapsed.TotalMilliseconds;
                string what;
                if (ok)
                {
                    found++;
                    float seconds = w.Travel.CartSeconds(route, out int opens);
                    what = $"achou, {route.Count} células, {seconds:0} s, {opens} degraus a abrir";
                }
                else
                {
                    Entity cart = Hearth.Village.Carts.Make(w.Em, start);
                    Entity v = w.Villager(start, Profession.Worker, 80);
                    Hearth.Village.Carts.Go(w.Em, cart, end, new List<Entity> { v }, Entity.Null, TravelErrand.None, "medida", out _, out string why);
                    if (why == "falta ponte") bridge++; else ramp++;
                    what = "NÃO achou: " + why;
                    w.Em.DestroyEntity(v);
                    w.Em.DestroyEntity(cart);
                    using var q = w.Em.CreateEntityQuery(typeof(CartBarrier));
                    w.Em.DestroyEntity(q);
                }
                Debug.Log($"[MedidaCarroça] {size} {WorldPlan.Name(place.Kind)}: reta {math.distance((float2)start.xz, (float2)end.xz):0}; {what}; {ms:0} ms");
            }
            Debug.Log($"[MedidaCarroça] resumo {size}: {found} de {places} com rota de carroça; falta rampa {ramp}, falta ponte {bridge}");
        }
    }
}
