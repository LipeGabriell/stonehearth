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
    /// <summary>EXTRA-7, as regras da compra, sem mundo: quem vende, preço, estoque, sorteio, vaga e devolução. Os
    /// números nos comentários são os do aceite da especificação.</summary>
    public class CompraDeAnimaisTests
    {
        World _world;
        EntityManager Em => _world.EntityManager;
        Entity Home => Colony.Ensure(Em);
        int Coins => Em.GetComponentData<Treasury>(Home).Coins;

        [SetUp]
        public void SetUp()
        {
            _world = new World("CompraDeAnimais");
            Em.AddComponentData(Home, new ColonyBanner { Cell = new int3(100, 5, 100) });
            SetCoins(1000);
        }

        [TearDown]
        public void TearDown() => _world.Dispose();

        void SetCoins(int n) => Em.SetComponentData(Home, new Treasury { Coins = n });

        void Later(double days)
        {
            WorldTime t = Em.GetComponentData<WorldTime>(Home);
            t.Seconds += days * WorldTime.DayLength;
            Em.SetComponentData(Home, t);
        }

        internal static Entity Town(EntityManager em, string name, TownKind kind, int2 at, bool known = true)
        {
            TownKinds.Goods g = TownKinds.GoodsOf(kind);
            Entity e = em.CreateEntity(typeof(Town), typeof(OutpostRoad), typeof(Piece));
            em.SetComponentData(e, new Town { Name = name, Known = known, Location = at, Produces1 = g.P1, Produces2 = g.P2, Wants1 = g.W1, Wants2 = g.W2, NextTrader = 1e9, NextDay = 1e9, VillageLots = -1 });
            return e;
        }

        /// <summary>O mascate desta vila, na barraca.</summary>
        static Entity Peddler(EntityManager em, Entity town)
        {
            Entity p = em.CreateEntity();
            em.AddComponentData(p, new TraderVisit { Town = town, Arrived = true, LeaveAt = 1e9 });
            Town t = em.GetComponentData<Town>(town);
            t.Trader = p;
            em.SetComponentData(town, t);
            return p;
        }

        /// <summary>Aceite 12, e a conta com o que já vem.</summary>
        [Test]
        public void AChanceDeCasal_BateComOCercado()
        {
            Assert.AreEqual(0f, new HerdOutlook().CoupleChance(1));
            Assert.AreEqual(0.5f, new HerdOutlook().CoupleChance(2), 1e-6f);
            Assert.AreEqual(0.75f, new HerdOutlook().CoupleChance(3), 1e-6f);
            Assert.AreEqual(0.75f, new HerdOutlook { Males = 1 }.CoupleChance(2), 1e-6f, "falta a fêmea");
            Assert.AreEqual(0.5f, new HerdOutlook { Females = 4 }.CoupleChance(1), 1e-6f, "falta o macho");
            Assert.AreEqual(0.5f, new HerdOutlook { ComingFemales = 1 }.CoupleChance(1), 1e-6f, "a que vem já conta");
            Assert.AreEqual(1f, new HerdOutlook { Males = 1, ComingFemales = 1 }.CoupleChance(0));
        }

        /// <summary>Aceite 7 e 13: quem vende o quê, por quanto, e o que a ficha diz sem vizinho conhecido.</summary>
        [Test]
        public void QuemVende_EPorQuanto()
        {
            Entity farmers = Town(Em, "Ribeirão do Sol", TownKind.Farmers, new int2(300, 100));
            Assert.IsTrue(AnimalTrade.Sells(Em, farmers, AnimalKind.Hen, out float markup));
            Assert.AreEqual(1f, markup);
            Assert.AreEqual(15, AnimalTrade.Price(Em, farmers, AnimalKind.Hen));
            Assert.IsTrue(AnimalTrade.Sells(Em, farmers, AnimalKind.Cattle, out _), "sem pastores no mundo, os lavradores vendem gado");
            Assert.AreEqual(180, AnimalTrade.Price(Em, farmers, AnimalKind.Cattle));
            Assert.IsFalse(AnimalTrade.Sells(Em, farmers, AnimalKind.Goat, out _), "a cabra está desligada");
            Assert.AreEqual(SellerState.Known, AnimalTrade.Seller(Em, AnimalKind.Sheep, out Entity who));
            Assert.AreEqual(farmers, who);

            Entity herders = Town(Em, "Colina dos Carneiros", TownKind.Herders, new int2(500, 100), known: false);
            Assert.IsFalse(AnimalTrade.Sells(Em, farmers, AnimalKind.Cattle, out _), "há pastores: gado é com eles");
            Assert.AreEqual(SellerState.NotMet, AnimalTrade.Seller(Em, AnimalKind.Cattle, out _));
            StringAssert.Contains("pastores", AnimalTrade.NoSeller(Em, AnimalKind.Cattle));
            StringAssert.Contains("ainda não são conhecidos", AnimalTrade.NoSeller(Em, AnimalKind.Cattle));
            Town t = Em.GetComponentData<Town>(herders);
            t.Known = true;
            Em.SetComponentData(herders, t);
            Assert.IsNull(AnimalTrade.NoSeller(Em, AnimalKind.Cattle), "achada a vila, há de quem comprar");
            Assert.AreEqual(120, AnimalTrade.Price(Em, herders, AnimalKind.Cattle));
            Assert.AreEqual(40, AnimalTrade.Price(Em, herders, AnimalKind.Sheep));
            Assert.IsFalse(AnimalTrade.Sells(Em, herders, AnimalKind.Hen, out _), "galinha é com os lavradores");

            // O tratado baixa 10%, e a cotação do que o animal dá mexe no preço.
            t.Treaty = true;
            Em.SetComponentData(herders, t);
            Assert.AreEqual(36, AnimalTrade.Price(Em, herders, AnimalKind.Sheep));
            DynamicBuffer<MarketQuote> quotes = Em.GetBuffer<MarketQuote>(Home);
            for (int i = 0; i < quotes.Length; i++)
                if (quotes[i].Item == Item.Wool) { MarketQuote q = quotes[i]; q.Price *= 1.5f; quotes[i] = q; }
            Assert.AreEqual(54, AnimalTrade.Price(Em, herders, AnimalKind.Sheep));
            Assert.AreEqual(108, AnimalTrade.Price(Em, herders, AnimalKind.Cattle), "o gado segue o leite");
        }

        [Test]
        public void SemPastoresNemLavradores_AVilaMaisPertoVendeOsTres()
        {
            Entity far = Town(Em, "Pedravale", TownKind.Miners, new int2(600, 100)), near = Town(Em, "Porto das Redes", TownKind.Fishers, new int2(300, 100));
            foreach (AnimalKind k in new[] { AnimalKind.Hen, AnimalKind.Sheep, AnimalKind.Cattle })
            {
                Assert.IsTrue(AnimalTrade.Sells(Em, near, k, out float markup), k.ToString());
                Assert.AreEqual(AnimalTradeRules.WrongTradeMarkup, markup);
                Assert.IsFalse(AnimalTrade.Sells(Em, far, k, out _), k.ToString());
            }
            Assert.AreEqual(3, AnimalTrade.SoldBy(Em, near).Count);
        }

        /// <summary>Aceite 11.</summary>
        [Test]
        public void OSorteio_FicaPertoDaMetade_EOMesmoNumeroDaSempreOMesmoSexo()
        {
            int females = 0;
            for (int i = 0; i < 400; i++)
            {
                bool f = AnimalTrade.Female((ulong)(i * 7919 + 13), new int2(300 + i, 500 - i), i % 20);
                Assert.AreEqual(f, AnimalTrade.Female((ulong)(i * 7919 + 13), new int2(300 + i, 500 - i), i % 20));
                if (f) females++;
            }
            Assert.That(females, Is.InRange(180, 220), "de 45% a 55% de fêmeas");
            var one = new HashSet<bool>();
            for (int i = 0; i < 12; i++) one.Add(AnimalTrade.Female(5, new int2(300, 100), i));
            Assert.AreEqual(2, one.Count, "numa mesma vila saem os dois");
        }

        /// <summary>Aceite 1 (a encomenda), 2 e 9.</summary>
        [Test]
        public void Encomendar_PagaNaHora_EDizOMotivoQuandoNaoDa()
        {
            Entity herders = Town(Em, "Colina dos Carneiros", TownKind.Herders, new int2(500, 100));
            Town(Em, "Ribeirão do Sol", TownKind.Farmers, new int2(300, 100));
            AnimalBlock Can(int n, out float lacking) => AnimalTrade.CanOrder(Em, herders, AnimalKind.Sheep, n, out lacking);
            Assert.AreEqual(AnimalBlock.NoPen, Can(1, out _));
            Assert.AreEqual("sem pasto", AnimalTrade.Why(AnimalBlock.NoPen, AnimalKind.Sheep, 0f));
            Pens.Create(Em, new int3(90, 5, 90), new int2(6, 8), AnimalKind.Sheep); // 6 vagas
            Assert.AreEqual(AnimalBlock.NoPeddler, Can(1, out _), "o mascate não está");
            Peddler(Em, herders);
            Assert.AreEqual(AnimalBlock.NotSold, AnimalTrade.CanOrder(Em, herders, AnimalKind.Hen, 1, out _));
            SetCoins(10);
            Assert.AreEqual(AnimalBlock.NoCoins, Can(1, out float lack));
            Assert.AreEqual("faltam 30 moedas", AnimalTrade.Why(AnimalBlock.NoCoins, AnimalKind.Sheep, lack));

            SetCoins(1000);
            Assert.IsTrue(AnimalTrade.Order(Em, herders, AnimalKind.Sheep, 3, out _));
            Assert.AreEqual(880, Coins);
            Assert.AreEqual(3, Em.GetBuffer<AnimalOrder>(herders).Length);
            HerdOutlook o = AnimalTrade.Outlook(Em, Settlements.Village(Em), AnimalKind.Sheep);
            Assert.AreEqual(3, o.ComingFemales + o.ComingMales, "o sexo já se sabe");
            Assert.AreEqual(0, o.Females + o.Males, "e ainda não são do rebanho");
            Assert.AreEqual(3, AnimalTrade.Room(Em, Settlements.Village(Em), AnimalKind.Sheep), "os que vêm ocupam vaga");

            Assert.AreEqual(1, AnimalTrade.Stock(Em, herders, AnimalKind.Sheep, out _));
            Assert.AreEqual(AnimalBlock.NoStock, Can(2, out _));
            Assert.IsTrue(AnimalTrade.Order(Em, herders, AnimalKind.Sheep, 1, out _));
            Assert.AreEqual(AnimalBlock.NoStock, Can(1, out float days));
            Assert.AreEqual("volta em 5 dias", AnimalTrade.Why(AnimalBlock.NoStock, AnimalKind.Sheep, days));
            Later(AnimalTradeRules.RestockDays + 0.01);
            Assert.AreEqual(4, AnimalTrade.Stock(Em, herders, AnimalKind.Sheep, out _), "voltaram");
            Assert.AreEqual(AnimalBlock.NoRoom, Can(3, out _), "4 a caminho num pasto de 6");
            Assert.AreEqual("sem vaga no pasto", AnimalTrade.Why(AnimalBlock.NoRoom, AnimalKind.Sheep, 0f));
            Assert.AreEqual(AnimalBlock.None, Can(2, out _));
        }

        /// <summary>O teto do assentamento (40) conta como sem vaga.</summary>
        [Test]
        public void OTetoDoAssentamento_ContaComoSemVaga()
        {
            Entity coop = Pens.Create(Em, new int3(90, 5, 90), new int2(16, 16), AnimalKind.Hen);
            for (uint i = 0; i < HerdRules.MostPerSettlement - 1; i++) Pens.Add(Em, coop, AnimalKind.Hen, i + 1);
            Pens.Create(Em, new int3(110, 5, 90), new int2(8, 8), AnimalKind.Sheep);
            Assert.AreEqual(1, AnimalTrade.Room(Em, Settlements.Village(Em), AnimalKind.Sheep));
        }

        /// <summary>O mascate traz 1 na corda a pé e 2 em caravana, e uma gaiola de 4 galinhas.</summary>
        [Test]
        public void OQueOMascateTraz_PorVisita()
        {
            Entity town = Town(Em, "Vau Claro", TownKind.Herders, new int2(500, 100));
            DynamicBuffer<AnimalOrder> orders = Em.AddBuffer<AnimalOrder>(town);
            for (int i = 0; i < 3; i++) orders.Add(new AnimalOrder { Kind = i == 1 ? AnimalKind.Cattle : AnimalKind.Sheep, Paid = 40 });
            for (int i = 0; i < 6; i++) orders.Add(new AnimalOrder { Kind = AnimalKind.Hen, Paid = 15 });
            int Aboard(AnimalKind? kind)
            {
                int n = 0;
                foreach (AnimalOrder o in Em.GetBuffer<AnimalOrder>(town)) if (o.Aboard && (kind == null || o.Kind == kind)) n++;
                return n;
            }
            AnimalTrade.Board(Em, town, caravan: false);
            Assert.AreEqual(5, Aboard(null));
            Assert.AreEqual(4, Aboard(AnimalKind.Hen));
            Assert.AreEqual(1f, AnimalTrade.AboardPace(Em, town), "uma ovelha não atrasa");
            AnimalTrade.Board(Em, town, caravan: true);
            Assert.AreEqual(1, Aboard(AnimalKind.Cattle));
            Assert.AreEqual(1, Aboard(AnimalKind.Sheep));
            Assert.AreEqual(0.9f, AnimalTrade.AboardPace(Em, town), "com gado, 90% do passo");

            // Aceite 6: a caravana perdida devolve só o que vinha com ela.
            int before = Coins;
            Assert.AreEqual(80 + 60, AnimalTrade.Refund(Em, town, aboard: true));
            Assert.AreEqual(before + 140, Coins);
            Assert.AreEqual(3, Em.GetBuffer<AnimalOrder>(town).Length, "a encomenda perdida some; as outras esperam");
        }

        /// <summary>A vila que deixa de negociar devolve a encomenda.</summary>
        [Test]
        public void VilaRival_DevolveAsMoedas()
        {
            Entity town = Town(Em, "Vau Claro", TownKind.Herders, new int2(500, 100));
            Em.AddBuffer<AnimalOrder>(town).Add(new AnimalOrder { Kind = AnimalKind.Sheep, Paid = 40 });
            var system = _world.CreateSystemManaged<AnimalTradeSystem>();
            system.Update();
            Assert.AreEqual(1000, Coins);
            Town t = Em.GetComponentData<Town>(town);
            t.Relation = DiplomacyRules.RivalsBelow - 0.1f;
            Em.SetComponentData(town, t);
            Later(0.1);
            system.Update();
            Assert.AreEqual(1040, Coins);
            Assert.AreEqual(0, Em.GetBuffer<AnimalOrder>(town).Length);
            Assert.AreEqual(AnimalBlock.Closed, AnimalTrade.CanFetch(Em, town, AnimalKind.Sheep, 1, out _));
        }

        /// <summary>Aceite 8 e 10: o primeiro cercado nasce vazio, mesmo com pastores conhecidos; e o macho comprado
        /// faz o rebanho voltar a criar.</summary>
        [Test]
        public void CercadoNovo_NasceVazio_EOCarneiroCompradoTrazCria()
        {
            Town(Em, "Colina dos Carneiros", TownKind.Herders, new int2(500, 100));
            foreach (AnimalKind k in new[] { AnimalKind.Hen, AnimalKind.Sheep, AnimalKind.Cattle })
                Assert.AreEqual(0, Pens.Count(Em, Pens.Found(Em, new int3(10 + 30 * (int)k, 5, 10), new int2(8, 8), k)), k.ToString());
            Entity pen = Pens.Create(Em, new int3(90, 5, 90), new int2(8, 8), AnimalKind.Sheep);
            Pens.Add(Em, pen, AnimalKind.Sheep, 1u);
            Pen p = Em.GetComponentData<Pen>(pen);
            p.Feed = 1000;
            Em.SetComponentData(pen, p);
            for (int day = 1; day <= 8; day++) Pens.Morning(Em, day);
            Assert.AreEqual(0, HerdCount.Of(Em, pen).Young, "sem macho, sem cria");
            Entity v = Em.CreateEntity(typeof(Villager));
            Entity ram = AnimalRoad.Make(Em, AnimalKind.Sheep, false, 0, new float3(80f, 5f, 80f), new AnimalDelivery { Stage = DeliveryStage.Tied });
            Assert.AreEqual(pen, AnimalRoad.PenFor(Em, ram));
            AnimalRoad.Lead(Em, ram, v);
            AnimalRoad.Enter(Em, v, pen);
            Assert.IsFalse(Em.HasComponent<AnimalDelivery>(ram));
            Assert.AreEqual(1, HerdCount.Of(Em, pen).Males);
            for (int day = 9; day <= 14; day++) Pens.Morning(Em, day);
            Assert.AreEqual(1, HerdCount.Of(Em, pen).Young);
        }

        /// <summary>As galinhas da mesma gaiola vão juntas, e as que não cabem ficam amarradas.</summary>
        [Test]
        public void AGaiola_VaiInteira_EOExcessoFicaAmarrado()
        {
            Entity pen = Pens.Create(Em, new int3(90, 5, 90), new int2(4, 3), AnimalKind.Hen); // 3 vagas
            Entity v = Em.CreateEntity(typeof(Villager));
            var hens = new List<Entity>();
            for (int i = 0; i < 4; i++) hens.Add(AnimalRoad.Make(Em, AnimalKind.Hen, i > 0, 0, new float3(80f + 0.2f * i, 5f, 80f), new AnimalDelivery { Stage = DeliveryStage.Tied }));
            AnimalRoad.Lead(Em, hens[0], v);
            Assert.AreEqual(4, AnimalRoad.LedBy(Em, v).Count);
            AnimalRoad.Enter(Em, v, pen);
            Assert.AreEqual(3, Pens.Count(Em, pen));
            Assert.AreEqual(0, AnimalRoad.LedBy(Em, v).Count);
            int tied = 0;
            foreach (Entity h in hens) if (Em.HasComponent<AnimalDelivery>(h)) { tied++; Assert.AreEqual(DeliveryStage.Tied, Em.GetComponentData<AnimalDelivery>(h).Stage); }
            Assert.AreEqual(1, tied);
        }

        /// <summary>O Travando: cercado vazio sem vendedor conhecido não entra; com vendedor, entra; e o amarrado sem pasto.</summary>
        [Test]
        public void Travando_SoQuandoHaOQueFazer()
        {
            Pens.Create(Em, new int3(90, 5, 90), new int2(4, 4), AnimalKind.Cattle);
            bool Has(BottleneckKind kind)
            {
                var all = new Bottlenecks();
                do all.Refresh(Em); while (all.Working);
                foreach (Bottleneck b in all.Lines) if (b.Kind == kind) return true;
                return false;
            }
            Assert.IsFalse(Has(BottleneckKind.PenNoCouple));
            Town(Em, "Colina dos Carneiros", TownKind.Herders, new int2(500, 100));
            Assert.IsTrue(Has(BottleneckKind.PenNoCouple));
            Assert.IsFalse(Has(BottleneckKind.AnimalTied));
            AnimalRoad.Make(Em, AnimalKind.Sheep, true, 0, new float3(80f, 5f, 80f), new AnimalDelivery { Stage = DeliveryStage.Tied });
            Assert.IsTrue(Has(BottleneckKind.AnimalTied));
        }
    }

    /// <summary>EXTRA-7 no mundo: o mascate e a carroça trazem os animais pela estrada de teste, alguém os leva ao
    /// cercado, os orcs os roubam, e cada estado passa pelo save.</summary>
    public class AnimaisNaEstradaTests
    {
        TravelWorld _w;
        CartSystem _carts;
        TownSystem _towns;
        AnimalSystem _animals;
        AnimalTradeSystem _trade;
        EntityManager Em => _w.Em;
        Entity Home => Colony.Ensure(Em);
        int Coins => Em.GetComponentData<Treasury>(Home).Coins;

        [SetUp]
        public void SetUp()
        {
            _w = new TravelWorld("AnimaisNaEstrada");
            _carts = _w.World.CreateSystemManaged<CartSystem>();
            _animals = _w.World.CreateSystemManaged<AnimalSystem>();
            _trade = _w.World.CreateSystemManaged<AnimalTradeSystem>();
            _w.Village();
            _towns = _w.World.CreateSystemManaged<TownSystem>();
            Em.SetComponentData(Home, new Treasury { Coins = 1000 });
        }

        [TearDown]
        public void TearDown() => _w?.Dispose();

        void Tick(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _w.Tick();
                _carts.Update();
                _trade.Update();
                _animals.Update();
                _towns.Update();
            }
        }

        Entity Herders()
        {
            for (float d = 160f; d <= 290f; d += 1f)
            {
                int3 c = _w.Along(d);
                if (math.abs(TerrainGenerator.SurfaceHeight(c.x, c.z, _w.Context) - (c.y - 1)) <= 2) return CompraDeAnimaisTests.Town(Em, "Vau Claro", TownKind.Herders, c.xz);
            }
            Assert.Fail("sem chão natural na estrada");
            return default;
        }

        /// <summary>Um pasto de 5 × 5 na faixa da estrada, dentro da vila.</summary>
        Entity Pasture(AnimalKind kind) => Pens.Create(Em, _w.Along(24f) - new int3(2, 0, 2), new int2(5, 5), kind);

        List<Entity> Coming()
        {
            var list = new List<Entity>();
            using var q = Em.CreateEntityQuery(typeof(AnimalDelivery));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(e);
            return list;
        }

        /// <summary>Aceite 1: a encomenda vem andando ao lado do mascate, fica amarrada na barraca, e só conta no
        /// rebanho depois de levada ao cercado.</summary>
        [Test]
        public void AEncomenda_VemComOMascate_EEntraNoPastoNaCorda()
        {
            Entity town = Herders(), pen = Pasture(AnimalKind.Sheep);
            Em.AddBuffer<AnimalOrder>(town).Add(new AnimalOrder { Kind = AnimalKind.Sheep, Female = true, Paid = 40 });
            Entity shepherd = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Shepherd, 73);
            Tick(4);
            Town t = Em.GetComponentData<Town>(town);
            t.NextTrader = _w.Now;
            Em.SetComponentData(town, t);
            Tick(2);
            Assert.AreEqual(0, Em.GetBuffer<AnimalOrder>(town).Length, "saiu com ele");
            Assert.AreEqual(1, Coming().Count);
            Entity ewe = Coming()[0];
            Entity trader = Em.GetComponentData<Town>(town).Trader;
            bool beside = false, tied = false, led = false;
            for (int i = 0; i < 6000 && Em.HasComponent<AnimalDelivery>(ewe); i++)
            {
                _w.Rested(shepherd);
                Tick();
                if (!Em.HasComponent<AnimalDelivery>(ewe)) break;
                DeliveryStage stage = Em.GetComponentData<AnimalDelivery>(ewe).Stage;
                if (stage == DeliveryStage.Peddler && Em.Exists(trader))
                    beside |= math.distance(Em.GetComponentData<Animal>(ewe).Position, Em.GetComponentData<VillagerBody>(trader).Position) < 2.5f;
                tied |= stage == DeliveryStage.Tied;
                led |= stage == DeliveryStage.Led;
                Assert.AreEqual(0, Pens.Count(Em, pen), "ainda não é do rebanho");
            }
            Assert.IsTrue(beside && tied && led, $"ao lado {beside}, amarrada {tied}, na corda {led}");
            Assert.IsFalse(Em.HasComponent<AnimalDelivery>(ewe), "chegou ao cercado");
            Assert.AreEqual(1, Pens.Count(Em, pen));
            Assert.IsTrue(Em.GetComponentData<Animal>(ewe).Female);
            for (int i = 0; i < 400 && !Em.GetComponentData<Pen>(pen).Contains(Em.GetComponentData<Animal>(ewe).Position); i++) Tick();
            Assert.IsTrue(Em.GetComponentData<Pen>(pen).Contains(Em.GetComponentData<Animal>(ewe).Position), "e entrou andando");
            Assert.IsFalse(Em.HasComponent<LeadingAnimals>(shepherd));
        }

        /// <summary>Aceite 3 e 4: a mesma carroça leva o pedido na ida, paga os animais ao chegar, volta a 90% do
        /// passo, e os dois entram no pasto.</summary>
        [Test]
        public void ACarroca_LevaOPedido_ETrazDuasCabecasDeGado()
        {
            Entity town = Herders(), pen = Pasture(AnimalKind.Cattle);
            Town t = Em.GetComponentData<Town>(town);
            t.RequestItem = Item.Bread; t.RequestCount = 4; t.RequestReward = 20; t.RequestUntil = 1e9;
            Em.SetComponentData(town, t);
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(2, 2));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Bread, 10);
            Entity cart = Hearth.Village.Carts.Make(Em, Hearth.Village.Carts.ParkingSpot(Em));
            Entity driver = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 73);
            Tick(4);
            Assert.AreEqual(AnimalBlock.NoRoom, AnimalTrade.CanFetch(Em, town, AnimalKind.Cattle, 3, out _), "o pasto tem 2 vagas");
            Assert.IsTrue(AnimalTrade.CanDeliverToo(Em, town));
            Assert.IsTrue(AnimalTrade.Fetch(Em, town, AnimalKind.Cattle, 2, delivers: true, out string why), why);
            Assert.AreEqual(1000, Coins, "paga só ao chegar");
            Assert.AreEqual(4, Hearth.Village.Carts.Count(Em, cart, Item.Bread));
            Assert.AreEqual(2, AnimalTrade.Outlook(Em, Settlements.Village(Em), AnimalKind.Cattle).ComingUnknown);
            Assert.AreEqual(1f, Hearth.Village.Carts.PaceFactor(Em, cart), "na ida, o passo de sempre");
            for (int i = 0; i < 6000 && AnimalRoad.WithCart(Em, cart).Count == 0; i++) { _w.Rested(driver); Tick(); }
            Assert.AreEqual(2, AnimalRoad.WithCart(Em, cart).Count, "comprados");
            Assert.AreEqual(1000 - 240 + 20, Coins, "paga o gado e recebe o pedido");
            Assert.AreEqual(0, AnimalTrade.Stock(Em, town, AnimalKind.Cattle, out _));
            Assert.AreEqual(0.9f, Hearth.Village.Carts.PaceFactor(Em, cart), 1e-5f, "volta a 90%");
            Tick(40);
            foreach (Entity e in AnimalRoad.WithCart(Em, cart))
                Assert.Less(math.distance(Em.GetComponentData<Animal>(e).Position.xz, Em.GetComponentData<VillagerBody>(driver).Position.xz), 9f, "ao lado do condutor");
            for (int i = 0; i < 12000 && Pens.Count(Em, pen) < 2; i++) { _w.Rested(driver); Tick(); }
            Assert.AreEqual(2, Pens.Count(Em, pen), "os dois no pasto");
            Assert.AreEqual(0, Coming().Count);
            Assert.IsFalse(Em.HasComponent<CartFetch>(cart));
            Assert.IsFalse(Hearth.Village.Carts.InUse(Em, cart), "a carroça está livre");
        }

        /// <summary>Buscar sem levar o pedido o deixa aberto; e chamada de volta antes de chegar, não compra nada.</summary>
        [Test]
        public void SoBuscar_DeixaOPedidoAberto_EChamadaDeVoltaNaoCompra()
        {
            Entity town = Herders();
            Pasture(AnimalKind.Sheep);
            Town t = Em.GetComponentData<Town>(town);
            t.RequestItem = Item.Sword; t.RequestCount = 4; t.RequestReward = 20; t.RequestUntil = 1e9;
            Em.SetComponentData(town, t);
            Entity cart = Hearth.Village.Carts.Make(Em, Hearth.Village.Carts.ParkingSpot(Em));
            Entity driver = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 73);
            Tick(4);
            Assert.IsTrue(AnimalTrade.Fetch(Em, town, AnimalKind.Sheep, 1, delivers: true, out string why), why);
            Assert.IsTrue(AnimalTrade.OnlyFetching(Em, cart), "sem espada no estoque, vai só buscar");
            Assert.AreEqual(AnimalBlock.CartOut, AnimalTrade.CanFetch(Em, town, AnimalKind.Sheep, 1, out _));
            for (int i = 0; i < 400; i++) { _w.Rested(driver); Tick(); }
            Assert.IsTrue(Trade.RecallCart(Em, town));
            for (int i = 0; i < 6000 && Em.GetComponentData<Town>(town).OnRoad; i++) { _w.Rested(driver); Tick(); }
            Assert.IsFalse(Em.HasComponent<CartFetch>(cart), "desistiu");
            Assert.AreEqual(1000, Coins);

            Assert.IsTrue(AnimalTrade.Fetch(Em, town, AnimalKind.Sheep, 1, delivers: false, out why), why);
            for (int i = 0; i < 6000 && AnimalRoad.WithCart(Em, cart).Count == 0; i++) { _w.Rested(driver); Tick(); }
            Assert.AreEqual(960, Coins);
            Assert.AreEqual(4, Em.GetComponentData<Town>(town).RequestCount, "o pedido continua aberto");
            Assert.AreEqual(1f, Hearth.Village.Carts.PaceFactor(Em, cart), "ovelha não atrasa");
        }

        /// <summary>Sem capim nem grão, o grupo anda na metade; com grão na carga, comem dela.</summary>
        [Test]
        public void SemComida_OGrupoAndaNaMetade()
        {
            Entity cart = Hearth.Village.Carts.Make(Em, _w.Along(60f)), g = Em.CreateEntity();
            Cart c = Em.GetComponentData<Cart>(cart);
            c.Group = g; // na estrada, sobre pedra ou areia: sem capim
            c.Cell = new int3(c.Cell.x, c.Cell.y + 40, c.Cell.z);
            Em.SetComponentData(cart, c);
            Em.AddComponentData(cart, new CartFetch { FedDay = 0, Pace = 1f });
            AnimalRoad.Make(Em, AnimalKind.Cattle, true, 0, default, new AnimalDelivery { Stage = DeliveryStage.Cart, With = cart });
            AnimalRoad.Make(Em, AnimalKind.Sheep, true, 0, default, new AnimalDelivery { Stage = DeliveryStage.Cart, With = cart, Slot = 1 });
            Hearth.Village.Carts.Put(Em, cart, Item.Grain, 4);
            AnimalRoad.Feed(Em, cart, 1);
            Assert.AreEqual(1, Hearth.Village.Carts.Count(Em, cart, Item.Grain), "2 do gado e 1 da ovelha");
            Assert.AreEqual(0.9f, AnimalRoad.CartPace(Em, cart), 1e-5f);
            AnimalRoad.Feed(Em, cart, 1);
            Assert.AreEqual(1, Hearth.Village.Carts.Count(Em, cart, Item.Grain), "uma vez por dia");
            AnimalRoad.Feed(Em, cart, 2);
            Assert.AreEqual(0.45f, AnimalRoad.CartPace(Em, cart), 1e-5f, "sem comida, na metade");
            Hearth.Village.Carts.Put(Em, cart, Item.Grain, 3);
            AnimalRoad.Feed(Em, cart, 3);
            Assert.AreEqual(0.9f, AnimalRoad.CartPace(Em, cart), 1e-5f);
        }

        /// <summary>Aceite 5 e 6: um orc livre leva a ovelha da carroça (10 de Suprimento), ou a da caravana, e então as
        /// moedas voltam.</summary>
        [Test]
        public void OsOrcs_LevamUmAnimal_DaCarrocaOuDaCaravana()
        {
            Entity town = Herders(), orc = Em.CreateEntity(typeof(Raider));
            int3 spot = _w.Along(120f);
            Entity cart = Hearth.Village.Carts.Make(Em, spot);
            Em.AddComponentData(cart, new CartFetch { Town = town, Pace = 1f });
            AnimalRoad.Make(Em, AnimalKind.Sheep, true, 0, VillagerBody.Centre(spot), new AnimalDelivery { Stage = DeliveryStage.Cart, With = cart });
            Assert.IsFalse(AnimalRoad.Steal(Em, orc, VillagerBody.Centre(_w.Along(250f))), "longe dali");
            Assert.IsTrue(AnimalRoad.Steal(Em, orc, VillagerBody.Centre(spot)));
            Assert.AreEqual(0, Coming().Count);
            Assert.AreEqual(10f, StolenAnimal.SupplyOf(Em, orc));
            Assert.IsFalse(Em.HasComponent<StolenAnimal>(orc), "entregue uma vez");
            Assert.IsFalse(AnimalRoad.Steal(Em, orc, VillagerBody.Centre(spot)), "não há mais");
            Assert.AreEqual(1000, Coins, "o que já era nosso não volta em moedas");

            Em.AddBuffer<AnimalOrder>(town).Add(new AnimalOrder { Kind = AnimalKind.Cattle, Paid = 120, Aboard = true });
            Entity g = Em.CreateEntity(typeof(NeighbourCaravan), typeof(TravelGroup), typeof(TravelStep));
            Em.SetComponentData(g, new NeighbourCaravan { Town = town });
            Em.GetBuffer<TravelStep>(g).Add(new TravelStep { Cell = spot });
            Assert.IsTrue(AnimalRoad.Steal(Em, orc, VillagerBody.Centre(spot)));
            Assert.AreEqual(1120, Coins);
            Assert.AreEqual(0, Em.GetBuffer<AnimalOrder>(town).Length);
            Assert.AreEqual(30f, StolenAnimal.SupplyOf(Em, orc));
        }

        /// <summary>Aceite 14: a encomenda, o estoque da vila, a carroça que busca, e o animal com ela, com o mascate,
        /// amarrado e na corda.</summary>
        [Test]
        public void CadaEstado_PassaPeloSave()
        {
            Entity town = Herders(), pen = Pasture(AnimalKind.Sheep);
            Em.AddBuffer<AnimalOrder>(town).Add(new AnimalOrder { Kind = AnimalKind.Cattle, Female = true, Coat = 2, Paid = 118, Aboard = true });
            Em.AddBuffer<AnimalSold>(town).Add(new AnimalSold { Kind = AnimalKind.Cattle, BackAt = _w.Now + 3 * WorldTime.DayLength });
            Em.AddComponentData(Home, new AnimalTradeLog { Bought = 7 });
            Entity cart = Hearth.Village.Carts.Make(Em, _w.Along(60f));
            Em.AddComponentData(cart, new CartFetch { Town = town, Home = Settlements.Village(Em), Delivers = true, FedDay = 4, Hungry = true, Pace = 1f });
            Em.AddBuffer<CartWish>(cart).Add(new CartWish { Kind = AnimalKind.Sheep, Count = 2 });
            Entity v = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 73);
            float3 at = VillagerBody.Centre(_w.Along(10f));
            AnimalRoad.Make(Em, AnimalKind.Cattle, false, 1, at, new AnimalDelivery { Stage = DeliveryStage.Cart, With = cart, Slot = 1 });
            AnimalRoad.Make(Em, AnimalKind.Sheep, true, 0, at, new AnimalDelivery { Stage = DeliveryStage.Peddler, With = v });
            AnimalRoad.Make(Em, AnimalKind.Sheep, false, 0, at, new AnimalDelivery { Stage = DeliveryStage.Tied });
            AnimalRoad.Make(Em, AnimalKind.Sheep, true, 0, at, new AnimalDelivery { Stage = DeliveryStage.Led, With = v });
            bool next = AnimalTrade.Female(_w.Config.Seed, Em.GetComponentData<Town>(town).Location, 7);

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            using var restored = new TravelWorld("AnimaisNaEstrada.Salvo");
            EntityManager em = restored.Em;
            GameSave.RestoreColony(em, dto);
            Entity back = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Town)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all) if (em.GetComponentData<Town>(e).Name == "Vau Claro") back = e;
            AnimalOrder order = em.GetBuffer<AnimalOrder>(back)[0];
            Assert.IsTrue(order.Kind == AnimalKind.Cattle && order.Female && order.Coat == 2 && order.Paid == 118 && order.Aboard, "a encomenda");
            Assert.AreEqual(1, AnimalTrade.Stock(em, back, AnimalKind.Cattle, out _), "o estoque da vila");
            Assert.AreEqual(7, em.GetComponentData<AnimalTradeLog>(Colony.Ensure(em)).Bought);
            Assert.AreEqual(next, AnimalTrade.Female(restored.Config.Seed, em.GetComponentData<Town>(back).Location, 7), "o próximo sorteio é o mesmo");
            Entity cart2 = Hearth.Village.Carts.All(em)[0];
            CartFetch f = em.GetComponentData<CartFetch>(cart2);
            Assert.IsTrue(f.Town == back && f.Home == Settlements.Village(em) && f.Delivers && f.FedDay == 4 && f.Hungry, "a busca");
            Assert.AreEqual(2, em.GetBuffer<CartWish>(cart2)[0].Count);
            Assert.AreEqual(0.45f, f.Pace, 1e-5f, "o passo volta com os animais");
            Assert.AreEqual(1, AnimalRoad.WithCart(em, cart2).Count);
            Assert.AreEqual(1, em.GetComponentData<Animal>(AnimalRoad.WithCart(em, cart2)[0]).Coat);
            int tied = 0, females = 0;
            using (var q = em.CreateEntityQuery(typeof(Animal), typeof(AnimalDelivery)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    if (em.GetComponentData<AnimalDelivery>(e).Stage != DeliveryStage.Tied) continue;
                    tied++;
                    if (em.GetComponentData<Animal>(e).Female) females++;
                    Assert.Less(math.distance(em.GetComponentData<Animal>(e).Position, at), 0.01f, "onde estava");
                }
            Assert.AreEqual(3, tied, "com o mascate, amarrada e na corda: esperam quem as leve");
            Assert.AreEqual(2, females);
        }
    }
}
