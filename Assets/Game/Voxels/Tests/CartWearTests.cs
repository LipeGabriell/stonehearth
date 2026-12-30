using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Hearth.Voxels.Tests
{
    /// <summary>EXTRA-8: o estado da carroça, a conta antes de partir, a quebra, o remendo, o conserto e as ordens.
    /// Os números nos comentários são os do aceite da spec; as telas estão em CartWearScreenTests.</summary>
    public class CartWearTests
    {
        TravelWorld _w;
        CartSystem _carts;
        OutpostSystem _posts;
        TownSystem _towns;
        EntityManager Em => _w.Em;

        [SetUp]
        public void SetUp() => Fresh("CartWearTests");

        void Fresh(string name)
        {
            _w = new TravelWorld(name);
            _carts = _w.World.CreateSystemManaged<CartSystem>();
            _posts = null;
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
                _posts?.Update();
                _towns?.Update();
            }
        }

        void Until(System.Func<bool> done, int most, string what)
        {
            for (int i = 0; i < most && !done(); i++) { Rest(); Tick(); }
            Assert.IsTrue(done(), what);
        }

        void Rest()
        {
            using var q = Em.CreateEntityQuery(typeof(Villager), typeof(VillagerNeeds));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all) _w.Rested(v);
        }

        Cart C(Entity cart) => Em.GetComponentData<Cart>(cart);

        Entity CartAt(int3 cell, float state = 100f)
        {
            Entity cart = Hearth.Village.Carts.Make(Em, cell);
            Wear(cart, state);
            return cart;
        }

        void Wear(Entity cart, float state)
        {
            Cart c = C(cart);
            c.Worn = 100f - state;
            Em.SetComponentData(cart, c);
        }

        Entity Go(Entity cart, int3 to, params Entity[] who)
        {
            Assert.IsTrue(Hearth.Village.Carts.Go(Em, cart, to, new List<Entity>(who), Entity.Null, TravelErrand.None, "a ponta", out Entity g, out string why), why);
            return g;
        }

        void Load(Entity cart, int piles) => Hearth.Village.Carts.Put(Em, cart, Item.Stone, piles * OutpostRules.StackSize);

        Entity Pile(params (Item Item, int Count)[] what)
        {
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-4, 0, 2), new int2(4, 3));
            foreach (var (item, count) in what) StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), item, count);
            return pile;
        }

        int Stock(Item item) => Colony.Stock(Em).Get(item);

        /// <summary>Tudo o que a vila tem de um item: pilhas, chão e mãos (o que ainda vai ser carregado para o estoque também).</summary>
        int All(Item item)
        {
            int n = 0;
            using (var q = Em.CreateEntityQuery(typeof(StockpileSlot)))
            using (var all = q.ToEntityArray(Allocator.Temp)) foreach (Entity e in all) n += StockpileOps.Count(Em.GetBuffer<StockpileSlot>(e), item);
            using (var q = Em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp)) foreach (GroundItem i in all) if (i.Item == item) n += i.Count;
            using (var q = Em.CreateEntityQuery(typeof(Carrying)))
            using (var all = q.ToComponentDataArray<Carrying>(Allocator.Temp)) foreach (Carrying h in all) if (h.Item == item) n += h.Count;
            return n;
        }

        static GameSave.ColonyDto Through(EntityManager em) => JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(em)));

        // ------------------------------------------------------------------ o desgaste

        /// <summary>Aceite 1, 2 e 3: a viagem gasta o que a ficha previu (1 ponto); de estrada, menos de um quarto; cheia,
        /// 1,5 vez a vazia.</summary>
        [Test, Timeout(600000)]
        public void TheTripWearsWhatTheSheetSaid_ARoadAQuarter_AFullCartHalfAsMuchAgain()
        {
            (float said, float spent) Trip(int piles, uint look)
            {
                Entity cart = CartAt(_w.Banner), v = _w.Villager(_w.Banner, Profession.Worker, look);
                if (piles > 0) Load(cart, piles);
                Entity g = Go(cart, _w.Along(280), v);
                TravelSystem.WearTrip trip = _w.Travel.WearLeft(g);
                Assert.AreEqual(-1, trip.BreakAt, "it holds");
                Until(() => Em.HasComponent<CartArrived>(cart), 6000, "it got there");
                float spent = C(cart).Worn;
                Em.DestroyEntity(cart);
                Em.DestroyEntity(v);
                return (trip.Spend, spent);
            }
            var empty = Trip(0, 70);
            var full = Trip(CartRules.Load, 71);
            var route = new List<int3>();
            Assert.IsTrue(_w.Travel.CartRouteNow(_w.Banner, _w.Along(280), route));
            foreach (int3 c in route) VoxelWorldBootstrap.RequestEdit(Em, c - new int3(0, 1, 0), BlockIds.Road);
            RoadIndex.Mark(Em);
            Tick();
            var road = Trip(0, 72);
            Debug.Log($"[Medida] EXTRA-8: 280 blocos: chão vazia {empty.spent:0.00} (previsto {empty.said:0.00}), cheia {full.spent:0.00} ({full.said:0.00}), estrada {road.spent:0.00} ({road.said:0.00})");
            Assert.Greater(empty.spent, 3.5f);
            foreach (var t in new[] { empty, full, road }) Assert.AreEqual(t.said, t.spent, 1f, "as the sheet said");
            Assert.AreEqual(1.5f, full.spent / empty.spent, 0.05f, "full");
            Assert.Less(road.spent, empty.spent * 0.25f, "on a road");
        }

        /// <summary>Aceite 11, o Pacífico e o eixo de bronze: o passo em cada faixa, e o que cada um tira do desgaste.</summary>
        [Test]
        public void WornAndFragileCartsAreSlower_AndTheBronzeAxleAndPeaceWearLess()
        {
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            Entity cart = CartAt(_w.Banner);
            float Pace(float state) { Wear(cart, state); return Hearth.Village.Carts.PaceFactor(Em, cart); }
            Assert.AreEqual(1f, Pace(100f));
            Assert.AreEqual(1f, Pace(50f));
            Assert.AreEqual(0.9f, Pace(49f), 1e-5f);
            Assert.AreEqual(0.75f, Pace(24f), 1e-5f);
            Assert.AreEqual(1f, CartCare.Strain(Em, cart), 1e-5f);
            Cart c = C(cart);
            c.Bronze = true;
            Em.SetComponentData(cart, c);
            Assert.AreEqual(CartWear.BronzeWear, CartCare.Strain(Em, cart), 1e-5f, "bronze");
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Peaceful });
            Assert.AreEqual(CartWear.BronzeWear * 0.5f, CartCare.Strain(Em, cart), 1e-5f, "peaceful");
        }

        // ------------------------------------------------------------------ a linha, a quebra, o remendo

        /// <summary>Aceite 4 e 12: a linha do posto sem estado para a viagem não parte, com o motivo; mandada assim mesmo, parte e
        /// quebra no ponto previsto. Aceite 6 e 13: a carga e o condutor ficam; o remendo pela metade passa pelo save; ela
        /// vai a 15 até a ponta mais perto; na viagem seguinte quebra de novo, sem remendo; o Engenheiro o devolve.</summary>
        [Test, Timeout(900000)]
        public void ALineShortOfState_Waits_GoesIfTold_BreaksWhereItSaid_IsPatchedOnce()
        {
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
            _w.Village();
            Pile((Item.Bread, 60));
            for (int i = 0; i < 3; i++) _w.Villager(_w.Banner + new int3(2 + i, 0, 0), Profession.Worker, (uint)(31 + i));
            Entity resident = _w.Villager(_w.FarFeet, Profession.Worker, 40);
            Entity post = Outposts.FoundForTests(Em, _w.FarFeet, new List<Entity> { resident });
            Outposts.SetFoodPerResident(Em, post, 8);
            Entity cart = Em.GetComponentData<Outpost>(post).Cart;
            Wear(cart, 1.2f);
            Until(() => C(cart).Hold == CartHold.NeedsMending, 9000, "the line sees it does not hold");
            Assert.IsTrue(CartCare.MustMend(C(cart)));
            Assert.AreEqual("precisa de conserto", Outposts.CartStatus(Em, Em.GetComponentData<Outpost>(post)));
            StringAssert.Contains("sem Engenheiro", C(cart).Why.ToString(), "and there is nobody to mend it (aceite 12)");
            for (int i = 0; i < 600; i++) { Rest(); Tick(); }
            Assert.AreEqual(Entity.Null, C(cart).Group, "it waits");

            CartCare.GoAnyway(Em, cart);
            Until(() => C(cart).Group != Entity.Null && Em.GetComponentData<TravelGroup>(C(cart).Group).Progress > 5f, 4000, "told to, it leaves");
            Entity g = C(cart).Group;
            TravelSystem.WearTrip trip = _w.Travel.WearLeft(g);
            Assert.GreaterOrEqual(trip.BreakAt, 0, "the sheet says where");
            int piles = Ambushes.Piles(Em, cart);
            Entity driver = Em.GetComponentData<TravelCart>(g).Driver;
            Until(() => C(cart).Broken, 4000, "it breaks");
            Assert.AreEqual(trip.BreakAt, (int)Em.GetComponentData<TravelGroup>(g).Progress, 1.01, "where it said");
            Assert.AreEqual(piles, Ambushes.Piles(Em, cart), "the load is still there");
            Assert.AreEqual(g, Em.GetComponentData<OnJourney>(driver).Group, "and the driver");
            MapPin pin = MapPins.GroupPin(Em, g, _w.Now);
            Assert.AreEqual("quebrada", MapPins.StateName(pin.State, pin.Stop));

            // Remendo pela metade, salvo e carregado.
            Until(() => Em.GetComponentData<TravelCart>(g).Patch > CartWear.PatchSeconds * 0.5f, 400, "half patched");
            GameSave.ColonyDto dto = Through(Em);
            using (var back = new TravelWorld("CartWearTests.Patch"))
            {
                GameSave.RestoreColony(back.Em, dto);
                Entity again = Hearth.Village.Carts.ById(back.Em, C(cart).Id);
                Cart was = C(cart), now = back.Em.GetComponentData<Cart>(again);
                Assert.IsTrue(now.Broken);
                Assert.AreEqual(was.BrokenSince, now.BrokenSince, 1e-3);
                Assert.AreEqual(Em.GetComponentData<TravelCart>(g).Patch, back.Em.GetComponentData<TravelCart>(now.Group).Patch, 1e-3f, "half a patch");
                Assert.AreEqual(was.Keep, now.Keep);
            }
            int half = Em.GetBuffer<TravelStep>(g).Length / 2;
            Until(() => !C(cart).Broken, 400, "patched");
            Assert.IsTrue(C(cart).Patched);
            Assert.AreEqual(15f, CartCare.State(C(cart)), 0.1f, "to 15");
            Assert.AreEqual(trip.BreakAt < half, Em.GetComponentData<TravelGroup>(g).Homeward, "to the nearest end");
            Until(() => C(cart).Group == Entity.Null, 4000, "it limps to an end");
            Assert.IsTrue(math.distance((float3)C(cart).Cell, (float3)_w.Banner) < 40f || math.distance((float3)C(cart).Cell, (float3)_w.FarFeet) < 40f);

            // Outra quebra, sem o Engenheiro ter passado: não há segundo remendo.
            Wear(cart, 1f);
            Until(() => { if (!C(cart).Broken && C(cart).Group == Entity.Null && !C(cart).Anyway) CartCare.GoAnyway(Em, cart); return C(cart).Broken; }, 12000, "it breaks again");
            for (int i = 0; i < (int)(CartWear.PatchSeconds * 2f / TravelWorld.Dt); i++) { Rest(); Tick(); }
            Assert.IsTrue(C(cart).Broken, "no second patch");
            CartCare.Mended(Em, cart, CartWear.FieldTo);
            Assert.IsFalse(C(cart).Patched, "the engineer gives it back");
            Assert.AreEqual(60f, CartCare.State(C(cart)), 0.1f);
        }

        // ------------------------------------------------------------------ o Engenheiro

        /// <summary>Aceite 5: parada com 55 e limite 60, o Engenheiro a põe em 100 com 2 toras; com 20, 4 toras e 1 barra de ferro. O
        /// eixo de bronze pedido entra com 1 barra. Acima do limite, ninguém mexe.</summary>
        [Test, Timeout(600000)]
        public void TheEngineerMendsTheParkedCart_WithTheLogsAndTheBar_AndPutsTheBronzeAxle()
        {
            _w.Village();
            Pile((Item.Log, 20), (Item.IronBar, 3), (Item.BronzeBar, 2));
            Entity engineer = _w.Villager(_w.Banner + new int3(2, 0, 1), Profession.Engineer, 51);
            Entity cart = CartAt(Hearth.Village.Carts.ParkingSpot(Em), 65f);
            Tick(4);
            int iron = All(Item.IronBar), bronze = All(Item.BronzeBar);
            Tick(400);
            Assert.AreEqual(65f, CartCare.State(C(cart)), 0.01f, "above the limit nobody touches it");
            int xp = Em.GetComponentData<Villager>(engineer).Experience;
            // Sem o que consertar ele vai cortar árvore, e a vila ganha toras: elas são contadas na hora de cada conserto.
            int logs = All(Item.Log);
            Wear(cart, 55f);
            Until(() => C(cart).Worn == 0f, 4000, "mended: " + Em.GetComponentData<VillagerStatus>(engineer).Text);
            Assert.AreEqual(logs - 2, All(Item.Log), "two logs");
            Assert.AreEqual(iron, All(Item.IronBar));
            Assert.Greater(Em.GetComponentData<Villager>(engineer).Experience, xp, "and learns");
            logs = All(Item.Log);
            Wear(cart, 20f);
            Until(() => C(cart).Worn == 0f, 4000, "mended again");
            Assert.AreEqual(logs - 4, All(Item.Log), "four logs");
            Assert.AreEqual(iron - 1, All(Item.IronBar), "and the axle");
            Cart c = C(cart);
            c.WantsBronze = true;
            Em.SetComponentData(cart, c);
            logs = All(Item.Log);
            Until(() => C(cart).Bronze, 4000, "the bronze axle");
            Assert.AreEqual(bronze - 1, All(Item.BronzeBar));
            Assert.AreEqual(logs, All(Item.Log), "nothing else to mend");
        }

        /// <summary>Aceite 7, 9 e 13: largada, a carroça e a carga continuam lá dez dias depois, com o pino e as pilhas; o Engenheiro vai
        /// com o material (salvo a caminho), conserta até 60 e a traz para casa.</summary>
        [Test, Timeout(900000)]
        public void LeftOnTheRoad_ItStaysWithItsLoad_AndTheEngineerMendsItThere_AndBringsItHome()
        {
            _w.Village();
            Pile((Item.Log, 8), (Item.IronBar, 2), (Item.Bread, 10));
            Entity cart = CartAt(_w.Along(150), 0.3f), driver = _w.Villager(_w.Along(150), Profession.Worker, 61);
            Load(cart, 3);
            Entity g = Go2(cart, _w.Along(290), driver);
            Until(() => C(cart).Broken, 2000, "it breaks");
            Until(() => !C(cart).Broken, 400, "patched");
            Wear(cart, 0f);
            Until(() => C(cart).Broken, 100, "and breaks for good");
            double broke = C(cart).BrokenSince;
            _w.SetNow(broke + WorldTime.DayLength * 0.9);
            Tick(4);
            Assert.AreNotEqual(Entity.Null, C(cart).Group, "less than a day: they wait");
            _w.SetNow(broke + WorldTime.DayLength + 5);
            Until(() => C(cart).Group == Entity.Null, 40, "after a day they walk home");
            Assert.IsTrue(Em.HasComponent<OnJourney>(driver) && Em.GetComponentData<TravelGroup>(Em.GetComponentData<OnJourney>(driver).Group).Homeward);
            Until(() => !Em.HasComponent<OnJourney>(driver), 6000, "home");
            _w.SetNow(broke + WorldTime.DayLength * 10);
            Tick(8);
            Assert.IsTrue(C(cart).Broken, "ten days later it is still there");
            Assert.AreEqual(3, Ambushes.Piles(Em, cart));
            var pins = new List<MapPin>();
            MapPins.Collect(Em, MapLayers.All, pins);
            MapPin pin = pins.Find(p => p.Target == cart);
            Assert.AreEqual(PinKind.Cart, pin.Kind);
            Assert.AreEqual(3, pin.Count);
            Assert.AreEqual(PinStop.Broken, pin.Stop);
            Assert.IsTrue(pin.Patched);
            Assert.AreEqual(CartOrderBlock.NoEngineer, CartCare.MenderBlocked(Em, cart));

            Entity engineer = _w.Villager(_w.Banner + new int3(2, 0, 1), Profession.Engineer, 62);
            Tick(4);
            int logs = All(Item.Log);
            Assert.IsTrue(CartCare.SendMender(Em, cart, out string why), why);
            Assert.AreEqual(CartOrderBlock.OnTheWay, CartCare.MenderBlocked(Em, cart), "one is enough");
            Entity trip = Em.GetComponentData<OnJourney>(engineer).Group;
            float left = Em.GetComponentData<TravelGroup>(trip).Progress;
            Until(() => Em.HasComponent<Travelling>(engineer) && Em.GetComponentData<TravelGroup>(trip).Progress > left + 20f, 6000, "on the way");
            Assert.AreEqual(5, Em.GetComponentData<FieldMend>(trip).Logs, "three logs and the two of the reserve");
            Assert.AreEqual(1, Em.GetComponentData<FieldMend>(trip).Iron);
            Assert.AreEqual(logs - 5, All(Item.Log), "out of the stock");
            GameSave.ColonyDto dto = Through(Em);
            using (var back = new TravelWorld("CartWearTests.Mender"))
            {
                GameSave.RestoreColony(back.Em, dto);
                Entity e = ColonyLog.Find(back.Em, Em.GetComponentData<Villager>(engineer).Id);
                FieldMend f = back.Em.GetComponentData<FieldMend>(back.Em.GetComponentData<OnJourney>(e).Group);
                Assert.AreEqual(5, f.Logs);
                Assert.AreEqual(Hearth.Village.Carts.ById(back.Em, C(cart).Id), f.Cart, "still to the same cart");
            }
            Until(() => !C(cart).Broken, 6000, "mended there");
            Assert.AreEqual(60f, CartCare.State(C(cart)), 1f);
            Assert.IsFalse(C(cart).Patched, "the reserve is back");
            Until(() => C(cart).Group == Entity.Null && Ambushes.Piles(Em, cart) == 0, 8000, "he brings it home and it is unloaded");
            Assert.Less(math.distance((float3)C(cart).Cell, (float3)_w.Banner), 40f);
        }

        /// <summary>A viagem que a carroça não aguenta, mandada assim mesmo.</summary>
        Entity Go2(Entity cart, int3 to, Entity who)
        {
            CartCare.GoAnyway(Em, cart);
            return Go(cart, to, who);
        }

        // ------------------------------------------------------------------ a carga

        /// <summary>Aceite 8: a entrega quebrada: outra carroça recebe as pilhas, uma a uma, entrega e é paga; a quebrada fica, vazia.</summary>
        [Test, Timeout(900000)]
        public void AnotherCartFetchesTheLoad_PileByPile_AndDeliversIt()
        {
            _towns = _w.World.CreateSystemManaged<TownSystem>();
            _w.Village();
            Pile((Item.Bread, 60));
            int3 at = default;
            for (float d = 200; d < 292 && at.Equals(default); d++)
            {
                int3 c = _w.Along(d);
                if (math.abs(TerrainGenerator.SurfaceHeight(c.x, c.z, _w.Context) - (c.y - 1)) <= 2) at = c;
            }
            Entity town = Em.CreateEntity(typeof(Town), typeof(OutpostRoad), typeof(TownResident), typeof(Piece));
            Em.SetComponentData(town, new Town { Name = "Vau Claro", Known = true, Location = at.xz, NextTrader = 1e9, NextDay = 1e9,
                RequestItem = Item.Bread, RequestCount = 40, RequestUntil = 1e9, RequestReward = 20, VillageLots = -1 });
            Entity cart = CartAt(Hearth.Village.Carts.ParkingSpot(Em));
            _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 73);
            _w.Villager(_w.Banner + new int3(3, 0, 0), Profession.Worker, 74);
            Tick(4);
            int coins = Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins;
            Assert.IsTrue(Trade.FulfilRequest(Em, town, out string why), why);
            Entity g = C(cart).Group;
            Until(() => Em.GetComponentData<TravelGroup>(g).Progress > 80f, 4000, "on the way");
            Cart broken = C(cart);
            broken.Patched = true; // já gastou o remendo
            broken.Worn = 100f;
            Em.SetComponentData(cart, broken);
            Until(() => C(cart).Broken, 40, "broken");
            Assert.AreEqual(CartOrderBlock.NoCart, CartCare.FetchBlocked(Em, cart, out _), "no other cart");
            Entity other = CartAt(Hearth.Village.Carts.ParkingSpot(Em));
            Assert.IsTrue(CartCare.SendForLoad(Em, cart, out why), why);
            Entity fetch = C(other).Group;
            Until(() => Em.Exists(fetch) && Em.HasComponent<LoadFetch>(fetch) && Em.GetComponentData<LoadFetch>(fetch).Moved == 1, 8000, "the first pile passes");
            Assert.AreEqual(1, Ambushes.Piles(Em, other));
            Assert.AreEqual(1, Ambushes.Piles(Em, cart), "one at a time");
            Until(() => C(other).Owner == town, 400, "it takes the delivery");
            Assert.AreEqual(Entity.Null, C(cart).Owner);
            Until(() => Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins > coins, 9000, "paid");
            Assert.AreEqual(coins + 20, Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins, "for what came");
            Until(() => !Em.GetComponentData<Town>(town).OnRoad, 9000, "and the cart is home");
            Assert.IsTrue(C(cart).Broken, "the broken one is still there");
            Assert.AreEqual(Entity.Null, C(cart).Group, "with nobody");
        }

        /// <summary>Regra 13: um grupo orc que volta ao acampamento e passa pela quebrada sozinha leva 1 pilha por orc, uma vez; o pino só
        /// sabe disso quando alguém da vila vê. E a emboscada com perda tira 20 (aceite 10).</summary>
        [Test]
        public void OrcsGoingHomeTakeAPileEach_AndThePinDoesNotKnowUntilSomeoneSees()
        {
            _w.Village();
            Entity cart = CartAt(_w.Along(180), 0f);
            Load(cart, 5);
            Cart c = C(cart);
            c.Broken = true;
            c.SeenPiles = 5;
            c.BrokenSince = _w.Now;
            Em.SetComponentData(cart, c);
            var orcs = new List<Entity> { _w.Raids.Spawn(_w.Along(172), RaiderKind.Raider), _w.Raids.Spawn(_w.Along(171), RaiderKind.Raider) };
            Assert.IsTrue(Hearth.Village.Travel.Send(Em, orcs, _w.Along(290), TravelFaction.Orcs, "o acampamento", TravelErrand.Return, out _, out string why), why);
            for (int i = 0; i < 400 && Ambushes.Piles(Em, cart) > 3; i++) Tick();
            Tick(80);
            Assert.AreEqual(3, Ambushes.Piles(Em, cart), "one each, once");
            foreach (Entity o in orcs) Assert.Greater(Em.GetComponentData<Raider>(o).LootCount, 0);
            Assert.AreEqual(5, C(cart).SeenPiles, "nobody saw");
            _w.Villager(_w.Along(184), Profession.Worker, 88);
            Tick(12);
            Assert.AreEqual(3, C(cart).SeenPiles, "someone looks");
            Entity whole = CartAt(_w.Along(20));
            CartCare.Hit(Em, whole, CartWear.AmbushWear);
            Assert.AreEqual(80f, CartCare.State(C(whole)), 0.01f);
        }

        /// <summary>Aceite 14: dez carroças na estrada: o desgaste soma centésimos de milissegundo por quadro.</summary>
        [Test]
        public void TenCartsOnTheRoad_TheWearCostsNothingAFrame()
        {
            for (int i = 0; i < 10; i++)
            {
                Entity cart = CartAt(_w.Along(20 + i * 6));
                Load(cart, 6);
                Go(cart, _w.Along(290), _w.Villager(_w.Along(20 + i * 6), Profession.Worker, (uint)(200 + i)));
            }
            Tick(20);
            var clock = new System.Diagnostics.Stopwatch();
            const int frames = 400;
            _w.Travel.WearMs = 0;
            for (int i = 0; i < frames; i++) { clock.Start(); _w.Travel.Update(); clock.Stop(); }
            double ms = clock.Elapsed.TotalMilliseconds / frames;
            double wear = _w.Travel.WearMs / frames;
            Debug.Log($"[Medida] EXTRA-8: 10 carroças na estrada: a viagem toda {ms:0.000} ms por quadro, o desgaste {wear:0.0000} ms");
            // Aqui são 4 passos por segundo de jogo; a releitura da carga (1 por segundo) pesa 15 vezes menos a 60 quadros.
            Assert.Less(wear, 0.1);
        }
    }
}
