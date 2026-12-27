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
    /// O que a H4 tinha só pela metade (LACUNAS, lote 12), num chão de pedra alto (y 85, acima da linha da neve):
    /// o pote que fere, a carroça que queima, o dragão na estrada e o boi, o passadiço com resina, a teia, e a
    /// carroça que para na nevasca com o lugar carregado.
    /// </summary>
    public class VolcanoRoadTests
    {
        const int Floor = 85;
        const float Dt = 0.25f;

        sealed class Ledge : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            public readonly TravelSystem Travel;
            public readonly DragonSystem Dragon;
            readonly SystemHandle _streaming, _edit, _lava;
            readonly List<SystemBase> _systems = new List<SystemBase>();
            public readonly Entity Pile;

            public Ledge(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _systems.Add(World.CreateSystemManaged<ConstructionSystem>());
                _systems.Add(World.CreateSystemManaged<StockSystem>());
                _systems.Add(World.CreateSystemManaged<VillagerSystem>());
                Travel = World.CreateSystemManaged<TravelSystem>();
                Travel.PlanAtOnce = true;
                _systems.Add(Travel);
                _systems.Add(World.CreateSystemManaged<MechanicsSystem>());
                _systems.Add(World.CreateSystemManaged<LavaFireSystem>());
                _systems.Add(World.CreateSystemManaged<PotFireSystem>());
                Dragon = World.CreateSystemManaged<DragonSystem>();
                _edit = World.CreateSystem<VoxelEditSystem>();
                _lava = World.CreateSystem<LavaSimulationSystem>();
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(4, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Entity colony = Colony.Ensure(Em);
                Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
                Em.AddComponentData(colony, new ColonyRules { VillagersDoTheWork = true });
                Em.SetComponentData(colony, new WorldTime { Seconds = 9.0 / 24.0 * WorldTime.DayLength });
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
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(4, 3));
            }

            public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

            public void Advance(double seconds)
            {
                WorldTime t = Em.GetComponentData<WorldTime>(Colony.Ensure(Em));
                t.Seconds += seconds;
                Em.SetComponentData(Colony.Ensure(Em), t);
            }

            /// <summary>Um quadro; o relógio anda com ele (nenhum sistema daqui o move).</summary>
            public void Tick(int times = 1)
            {
                for (int i = 0; i < times; i++)
                {
                    double before = Now;
                    _streaming.Update(World.Unmanaged);
                    foreach (SystemBase s in _systems) s.Update();
                    _edit.Update(World.Unmanaged);
                    _lava.Update(World.Unmanaged);
                    if (Now == before) Advance(Dt);
                }
            }

            public Entity Villager(int3 feet, Profession p = Profession.Worker, uint look = 7)
            {
                Entity v = ColonySetup.SpawnVillager(Em, "Teste", feet, p, look);
                Rest(v);
                return v;
            }

            public void Rest(Entity v)
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }

            public void Stock(Item item, int count) => StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(Pile), item, count);
            public int InPile(Item item) => StockpileOps.Count(Em.GetBuffer<StockpileSlot>(Pile), item);

            public void Dispose() { if (World.IsCreated) World.Dispose(); }
        }

        static float Health(EntityManager em, Entity v) => em.GetComponentData<VillagerNeeds>(v).Health;

        // ------------------------------------------------------------------ M-049

        [Test]
        public void TheFirePot_HurtsWhoeverIsThere_TwentyPercentASecond_ForThreeSeconds()
        {
            using var ledge = new Ledge("Pote");
            EntityManager em = ledge.Em;
            Entity near = ledge.Villager(new int3(31, Floor, 24)), far = ledge.Villager(new int3(40, Floor, 24), look: 8);
            Entity Orc(float x)
            {
                Entity e = em.CreateEntity(typeof(Raider));
                em.SetComponentData(e, new Raider { Health = 20f, MaxHealth = 20f, Position = new float3(x, Floor, 24.5f) });
                return e;
            }
            Entity burnt = Orc(29.5f), safe = Orc(38.5f);
            var pot = ledge.World.GetExistingSystemManaged<PotFireSystem>();
            PotFireSystem.Land(em, new int3(30, Floor, 24), ledge.Now);
            float before = Health(em, near), away = Health(em, far);
            for (int i = 0; i < 4; i++) { ledge.Advance(Dt); pot.Update(); }
            Assert.AreEqual(before - 0.2f, Health(em, near), 0.01f, "um segundo: 20%");
            Assert.AreEqual(16f, em.GetComponentData<Raider>(burnt).Health, 0.1f, "o orc também: 20% dos 20");
            for (int i = 0; i < 16; i++) { ledge.Advance(Dt); pot.Update(); }
            Assert.AreEqual(8f, em.GetComponentData<Raider>(burnt).Health, 0.1f, "três segundos: 60%, e apagou");
            Assert.AreEqual(before - 0.6f, Health(em, near), 0.01f);
            Assert.AreEqual(20f, em.GetComponentData<Raider>(safe).Health, "a oito blocos, nada");
            Assert.AreEqual(away, Health(em, far), 1e-4f);
            using var fires = em.CreateEntityQuery(typeof(PotFire));
            Assert.IsTrue(fires.IsEmpty, "o fogo apagou");
        }

        // ------------------------------------------------------------------ M-051, D-037

        [Test]
        public void ACartBesideLava_BurnsInTenSeconds_WithItsLoad_AndAnAncientDoorDoesNot()
        {
            using var ledge = new Ledge("Carroça");
            EntityManager em = ledge.Em;
            Entity cart = Hearth.Village.Carts.Make(em, new int3(30, Floor, 24)), other = Hearth.Village.Carts.Make(em, new int3(40, Floor, 24));
            Hearth.Village.Carts.Put(em, cart, Item.Stone, 5);
            VoxelWorldBootstrap.RequestEdit(em, new int3(29, Floor - 1, 24), BlockIds.Air);
            VoxelWorldBootstrap.RequestEdit(em, new int3(29, Floor - 2, 24), BlockIds.Stone);
            ledge.Tick();
            Lava.Request(em, new int3(29, Floor - 1, 24), LavaRules.Max);
            ledge.Tick(6);
            Assert.IsTrue(em.HasComponent<BurningCart>(cart), "a um bloco da lava, arde");
            Assert.IsFalse(em.HasComponent<BurningCart>(other), "a onze, não");
            ledge.Tick((int)(LavaRules.BurnSeconds / Dt) + 4);
            Assert.IsFalse(em.Exists(cart), "queimou e sumiu, com a carga");
            Assert.IsTrue(em.Exists(other));

            // O fogo do pote, do Mago e do sopro pega nela pelo mesmo caminho.
            Fire.Ignite(em, new int3(39, Floor, 24), 2, ledge.Now);
            Assert.IsTrue(em.HasComponent<BurningCart>(other));

            foreach (PartKind kind in new[] { PartKind.Door, PartKind.Gate })
            {
                Assert.IsTrue(Fire.Wooden(new MechanicalPart { Kind = kind }), "a comum queima");
                Assert.IsFalse(Fire.Wooden(new MechanicalPart { Kind = kind, OpeningStyle = PartStyles.AncientBit }), "a de madeira ancestral, não");
            }
        }

        // ------------------------------------------------------------------ M-048, M-052

        [Test]
        public void TheDragonInFlight_BurnsTheWoodAndFoodOfACartOnTheRoad_OncePerFlight_AndTheDriverRuns()
        {
            using var ledge = new Ledge("Caravana");
            EntityManager em = ledge.Em;
            Hearth.Village.Dragon.SetSite(em, new float2(30f, 24f), 200f, new int3(44, Floor, 28), 3);
            Entity cart = Hearth.Village.Carts.Make(em, new int3(18, Floor, 24));
            foreach (Item item in new[] { Item.Log, Item.Bread, Item.Stone }) Hearth.Village.Carts.Put(em, cart, item, 6);
            Entity driver = ledge.Villager(new int3(18, Floor, 24));
            Assert.IsTrue(Hearth.Village.Carts.Go(em, cart, new int3(46, Floor, 24), new List<Entity> { driver }, Entity.Null, TravelErrand.None, "o outro lado", out Entity group, out string why), why);
            for (int i = 0; i < 40 && !em.HasComponent<Travelling>(driver); i++) ledge.Tick();
            Assert.IsTrue(em.HasComponent<Travelling>(driver), "na estrada");

            ledge.Dragon.Update();
            Assert.AreEqual(6, Hearth.Village.Carts.Count(em, cart, Item.Log), "com ele dormindo, nada");
            DragonData d = Hearth.Village.Dragon.State(em);
            d.State = DragonState.Flying;
            d.Since = ledge.Now;
            d.FlightEnds = ledge.Now + 1000.0;
            d.Seen = true;
            Hearth.Village.Dragon.Save(em, d);
            ledge.Dragon.CaravanChance = 0f;
            for (int i = 0; i < 8; i++) ledge.Dragon.Update();
            Assert.AreEqual(6, Hearth.Village.Carts.Count(em, cart, Item.Log), "sem azar, passa");
            ledge.Dragon.CaravanChance = 1f;
            for (int i = 0; i < 8; i++) ledge.Dragon.Update();
            Assert.AreEqual(6, Hearth.Village.Carts.Count(em, cart, Item.Log), "uma chance por voo");

            d = Hearth.Village.Dragon.State(em);
            d.Since += 1.0; // outro voo
            Hearth.Village.Dragon.Save(em, d);
            for (int i = 0; i < 8; i++) ledge.Dragon.Update();
            Assert.AreEqual(0, Hearth.Village.Carts.Count(em, cart, Item.Log), "a madeira queimou");
            Assert.AreEqual(0, Hearth.Village.Carts.Count(em, cart, Item.Bread), "e a comida");
            Assert.AreEqual(6, Hearth.Village.Carts.Count(em, cart, Item.Stone), "a pedra, não");
            ledge.Tick(4);
            Assert.IsFalse(em.Exists(group), "o condutor largou a carroça");
            Assert.AreEqual(Entity.Null, em.GetComponentData<Cart>(cart).Group, "que ficou parada, com o resto da carga");
        }

        [Test]
        public void WithNoPrey_TheDragonTakesTheOxOfAParkedCart_ButNotFromUnderStone()
        {
            using var ledge = new Ledge("Boi");
            EntityManager em = ledge.Em;
            Hearth.Village.Dragon.SetSite(em, new float2(30f, 24f), 200f, new int3(44, Floor, 28), 3);
            var at = new int3(30, Floor, 24);
            Entity pen = em.CreateEntity(typeof(Pen));
            em.SetComponentData(pen, new Pen { Min = at, Size = new int2(4, 4), Kind = AnimalKind.Cattle });
            Entity ox = em.CreateEntity(typeof(Animal));
            em.SetComponentData(ox, new Animal { Kind = AnimalKind.Cattle, Pen = pen, Position = VillagerBody.Centre(at), Health = 1f, Use = OxUse.Cart });
            Entity cart = Hearth.Village.Carts.Make(em, at);
            Cart c = em.GetComponentData<Cart>(cart);
            c.Ox = ox;
            em.SetComponentData(cart, c);
            VoxelWorldBootstrap.RequestEdit(em, at + new int3(0, 4, 0), BlockIds.StoneBrick);
            ledge.Tick();
            DragonData d = Hearth.Village.Dragon.State(em);
            ledge.Dragon.Hunt(em, ref d);
            Assert.IsTrue(em.Exists(ox), "sob teto de pedra ele não alcança");
            VoxelWorldBootstrap.RequestEdit(em, at + new int3(0, 4, 0), BlockIds.Air);
            ledge.Tick();
            float ire = d.Ire;
            ledge.Dragon.Hunt(em, ref d);
            Assert.IsFalse(em.Exists(ox), "levou o boi");
            Assert.AreEqual(ire, d.Ire, 1e-4f, "comeu: a Ira não sobe");
            Assert.AreEqual(Entity.Null, em.GetComponentData<Cart>(cart).Ox, "a carroça ficou sem boi");
        }

        // ------------------------------------------------------------------ M-041, T-028

        [Test]
        public void InABlizzard_TheCartStopsOnColdGround_EvenWhereTheLandIsLoaded_AndGoesOnAfter()
        {
            using var ledge = new Ledge("Nevasca");
            EntityManager em = ledge.Em;
            Entity owner = em.CreateEntity(typeof(Settlement));
            em.GetBuffer<StreamAnchor>(StreamAnchors.Ensure(em)).Add(new StreamAnchor { Column = new int2(2, 1), Radius = 3, Kind = AnchorKind.Banner, Owner = owner });
            Entity cart = Hearth.Village.Carts.Make(em, new int3(18, Floor, 24));
            Entity driver = ledge.Villager(new int3(18, Floor, 24));
            Assert.IsTrue(Hearth.Village.Carts.Go(em, cart, new int3(46, Floor, 24), new List<Entity> { driver }, Entity.Null, TravelErrand.None, "o outro lado", out Entity group, out string why), why);
            for (int i = 0; i < 60 && em.GetComponentData<Cart>(cart).Cell.x < 20; i++) ledge.Tick();
            Assert.GreaterOrEqual(em.GetComponentData<Cart>(cart).Cell.x, 20, "na estrada");
            WeatherSystem.Set(em, WeatherKind.Blizzard, 12f);
            ledge.Tick(2);
            int stopped = em.GetComponentData<Cart>(cart).Cell.x;
            for (int i = 0; i < 60; i++) { ledge.Rest(driver); ledge.Tick(); }
            Assert.IsTrue(em.Exists(group), "a viagem espera");
            Assert.AreEqual(stopped, em.GetComponentData<Cart>(cart).Cell.x, "parada na nevasca");
            Assert.AreEqual(TravelState.Stopped, em.GetComponentData<TravelGroup>(group).State);
            WeatherSystem.Set(em, WeatherKind.Clear, 12f);
            for (int i = 0; i < 400 && em.Exists(group); i++) { ledge.Rest(driver); ledge.Tick(); }
            Assert.Greater(em.GetComponentData<Cart>(cart).Cell.x, 40, "passou a nevasca: chegou");
        }

        // ------------------------------------------------------------------ M-043, M-044

        [Test]
        public void ABoardwalkInTheVillage_TakesALogAndAResin_ForEachThreeBlocks()
        {
            using var ledge = new Ledge("Passadiço");
            EntityManager em = ledge.Em;
            var cells = new List<int3> { new int3(30, Floor, 24), new int3(31, Floor, 24), new int3(32, Floor, 24) };
            Assert.IsTrue(ConstructionApi.SubmitBlocks(em, cells, BlockIds.Boardwalk, out Entity site).Ok);
            var cost = new Dictionary<Item, int>();
            ConstructionApi.SiteCost(em, site, cost);
            Assert.AreEqual(1, cost[Item.Log]);
            Assert.AreEqual(1, cost[Item.Resin], "a conta da obra mostra a resina");
            Entity v = ledge.Villager(new int3(28, Floor, 24));
            ledge.Stock(Item.Log, 1);
            int Laid() { VoxelReader w = VoxelReader.Create(em); int n = 0; foreach (int3 c in cells) if (w.Block(c) == BlockIds.Boardwalk) n++; return n; }
            for (int i = 0; i < 200; i++) { ledge.Rest(v); ledge.Tick(); }
            Assert.AreEqual(0, Laid(), "sem resina, não se faz");
            Assert.AreEqual(1, ledge.InPile(Item.Log), "e a tora fica no estoque");
            ledge.Stock(Item.Resin, 1);
            for (int i = 0; i < 1200 && Laid() < 3; i++) { ledge.Rest(v); ledge.Tick(); }
            Assert.AreEqual(3, Laid(), "com uma tora e uma resina, três blocos");
            Assert.AreEqual(0, ledge.InPile(Item.Log));
            Assert.AreEqual(0, ledge.InPile(Item.Resin));
            Assert.AreEqual(0, BuildCredit.Of(em).Get(Item.Resin), "nem sobra");
        }

        [Test]
        public void AWeb_IsCutInThreeSeconds() => Assert.AreEqual(3f, CaveRules.MineSeconds(BlockIds.Web));
    }
}
