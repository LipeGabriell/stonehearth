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
    /// <summary>H3-2: vizinhos com moradores e diplomacia (um teste por aceite da especificação).</summary>
    public class DiplomacyTests
    {
        TravelWorld _w;
        EntityManager Em => _w.Em;
        Entity Home => Colony.Ensure(Em);
        DiplomacySystem _diplomacy;

        [SetUp]
        public void SetUp()
        {
            _w = new TravelWorld("DiplomacyTests");
            _diplomacy = _w.World.CreateSystemManaged<DiplomacySystem>();
            TownRaids.ForcedRoll = null;
            TownRaids.LossRolls = null;
            Feuds.ForcedPair = null;
        }

        [TearDown]
        public void TearDown()
        {
            TownRaids.ForcedRoll = null;
            TownRaids.LossRolls = null;
            Feuds.ForcedPair = null;
            _w?.Dispose();
        }

        double Now => _w.Now;
        const float Day = WorldTime.DayLength;

        void Tick(int n = 1)
        {
            for (int i = 0; i < n; i++)
            {
                _w.Tick();
                _diplomacy.Update();
            }
        }

        void Advance(double seconds) => _w.SetNow(Now + seconds);

        /// <summary>Uma célula da estrada de teste onde o chão gerado é o da estrada (o portão da vila cai nela).</summary>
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

        Entity Town(int2 at, int population = 60, float relation = 0.1f, string name = "Vau Claro", Temperament temper = Temperament.Cautious)
        {
            Entity town = Em.CreateEntity(typeof(Town), typeof(OutpostRoad));
            var t = new Town
            {
                Known = true, Location = at, Population = population, Relation = relation, Produces1 = Item.Bread, Produces2 = Item.Chair,
                Wants1 = Item.Log, Wants2 = Item.Stone, NextTrader = 1e9, NextDay = 1e9,
            };
            t.Name.CopyFromTruncated(name);
            Em.SetComponentData(town, t);
            Residents.Ensure(Em, town);
            TownDiplomacy d = Diplomacy.Of(Em, town);
            d.Temper = temper;
            d.Day = Em.GetComponentData<WorldTime>(Home).Day; // a conta do dia de hoje já foi feita
            Diplomacy.Set(Em, town, d);
            return town;
        }

        Town T(Entity town) => Em.GetComponentData<Town>(town);
        TownDiplomacy D(Entity town) => Diplomacy.Of(Em, town);

        void SetRelation(Entity town, float r)
        {
            Town t = T(town);
            t.Relation = r;
            Em.SetComponentData(town, t);
        }

        bool Loaded(int3 cell) => VoxelReader.Create(Em).IsLoaded(cell);

        void CameraAt(int2 xz, bool loaded) => CameraAt(xz, xz, loaded);

        void CameraAt(int2 xz, int2 look, bool loaded)
        {
            StreamAnchors.SetCamera(Em, _w.Column(xz), 3);
            xz = look;
            int3 at = new int3(xz.x, TerrainGenerator.SurfaceHeight(xz.x, xz.y, _w.Context) + 1, xz.y);
            for (int i = 0; i < 800 && Loaded(at) != loaded; i++) Tick();
            Assert.AreEqual(loaded, Loaded(at), loaded ? "the town's area loaded" : "the town's area unloaded");
            Advance(DiplomacyRules.FolkCheckSeconds + 0.5);
            Tick(2);
        }

        List<Entity> Folk(Entity town)
        {
            var list = new List<Entity>();
            TownFolk.Of(Em, town, list);
            return list;
        }

        bool Logged(string text)
        {
            foreach (ColonyMessage m in Em.GetBuffer<ColonyMessage>(Home)) if (m.Text.ToString().Contains(text)) return true;
            return false;
        }

        /// <summary>Um mascate da vila no estandarte (o comerciante que está aqui), sem andar.</summary>
        Entity TraderHere(Entity town)
        {
            Entity v = ColonySetup.SpawnVillager(Em, "Mascate", _w.Banner + new int3(2, 0, 2), Profession.Worker, 99, trader: true);
            Em.AddComponentData(v, new TraderVisit { Town = town, Person = TownResident.Next(Em.GetBuffer<TownResident>(town)), Arrived = true, LeaveAt = 1e12 });
            Town t = T(town);
            t.Trader = v;
            Em.SetComponentData(town, t);
            return v;
        }

        void NextVisit(Entity town)
        {
            DynamicBuffer<TownResident> list = Em.GetBuffer<TownResident>(town);
            int m = TownResident.Next(list);
            TownResident r = list[m];
            r.Visits++;
            list[m] = r;
        }

        // ------------------------------------------------------------------ 1: moradores à vista

        /// <summary>Aceite 1: com a câmera perto de uma vila de 4 casas, aparecem os 8 moradores; longe e de volta, os mesmos, e a população não muda.</summary>
        [Test]
        public void AFourHouseTown_ShowsItsEightResidents_TheSameOnesWhenTheCameraComesBack()
        {
            _w.Village();
            int3 gate = NaturalAlong(240, 290);
            Entity town = Town(gate.xz, population: 60);
            Town t = T(town);
            // As 4 casas erguidas (os lotes, na ordem em que se erguem).
            for (int i = 0; i < 4; i++) t.VillageLots |= 1 << ((12 + 7 * i) % 25);
            Em.SetComponentData(town, t);
            Assert.AreEqual(4, TownLots.Houses(t), "a town of 60 wants 4 houses");
            Assert.AreEqual(8, Em.GetBuffer<TownResident>(town).Length, "2 known residents a house");
            // Cenas: "Priscila" duas vezes na mesma vila. Em 40 vilas de sorteio, nenhum nome se repete.
            var names = new HashSet<string>();
            foreach (TownResident r in Em.GetBuffer<TownResident>(town)) Assert.IsTrue(names.Add(r.Name.ToString()), $"{r.Name} twice");
            for (int k = 0; k < 40; k++)
            {
                Entity other = Em.CreateEntity(typeof(Town));
                Em.SetComponentData(other, new Town { Location = new int2(31 + k * 17, 900 - k * 13), Population = 60, Produces1 = Item.Bread, Produces2 = Item.Log });
                Residents.Ensure(Em, other);
                names.Clear();
                foreach (TownResident r in Em.GetBuffer<TownResident>(other)) Assert.IsTrue(names.Add(r.Name.ToString()), $"{r.Name} twice in town {k}");
                Em.DestroyEntity(other);
            }
            CameraAt(gate.xz, true);
            List<Entity> folk = Folk(town);
            Assert.AreEqual(8, folk.Count, "all eight in the streets");
            var seen = new Dictionary<string, uint>();
            foreach (Entity v in folk)
            {
                Hearth.Village.Villager villager = Em.GetComponentData<Hearth.Village.Villager>(v);
                seen[villager.Name.ToString()] = villager.Look;
                Assert.IsTrue(villager.IsTrader, "not one of ours: no hunger, no orders");
            }
            Tick(40);
            CameraAt(_w.Banner.xz, gate.xz, false);
            Assert.AreEqual(0, Folk(town).Count, "gone with the area");
            CameraAt(gate.xz, true);
            folk = Folk(town);
            Assert.AreEqual(8, folk.Count);
            foreach (Entity v in folk)
            {
                Hearth.Village.Villager villager = Em.GetComponentData<Hearth.Village.Villager>(v);
                Assert.IsTrue(seen.TryGetValue(villager.Name.ToString(), out uint look), $"{villager.Name} was there before");
                Assert.AreEqual(look, villager.Look, "the same face");
            }
            Assert.AreEqual(60, T(town).Population, "the population is the town's number, untouched");
            // Clicar num morador: quem ele é na lista.
            Assert.GreaterOrEqual(TownFolk.Resident(Em, folk[0], out Entity of), 0);
            Assert.AreEqual(town, of);
        }

        /// <summary>Aceite 1a: cada item à venda tem seu artesão; comprar dele em 3 visitas sobe a amizade, e com 0,6 o preço cai 10%.</summary>
        [Test]
        public void EachItemHasItsMaker_ThreeVisitsOfBuyingMakeAFriend_AndAFriendSellsTenPercentCheaper()
        {
            _w.Village();
            Entity town = Town(_w.Along(250).xz);
            Em.SetComponentData(Home, new Treasury { Coins = 5000 });
            int bread = Residents.ArtisanOf(Em, town, Item.Bread), chair = Residents.ArtisanOf(Em, town, Item.Chair);
            Assert.GreaterOrEqual(bread, 0, "the baker");
            Assert.GreaterOrEqual(chair, 0, "the chair maker");
            Assert.AreEqual(Profession.Cook, Em.GetBuffer<TownResident>(town)[bread].Profession, "bread is the cook's");
            Assert.AreEqual(Profession.Carpenter, Em.GetBuffer<TownResident>(town)[chair].Profession);
            Assert.AreEqual(1, Residents.Count(Em.GetBuffer<TownResident>(town), ResidentRole.Merchant), "and a merchant");
            TraderHere(town);
            Town t = T(town);
            int price = Trade.BuyPrice(Em, town, t, Item.Bread);
            for (int visit = 0; visit < 3; visit++)
            {
                Assert.IsTrue(Trade.Buy(Em, town, Item.Bread, 1));
                Assert.IsTrue(Trade.Buy(Em, town, Item.Bread, 1), "twice in one visit counts once");
                NextVisit(town);
            }
            TownResident baker = Em.GetBuffer<TownResident>(town)[bread];
            Assert.AreEqual(3 * DiplomacyRules.ArtisanFriendshipPerVisit, baker.Friendship, 1e-4f, "+0,03 a visit with a purchase");
            Assert.AreEqual(6, baker.Bought);
            Assert.AreEqual(price, Trade.BuyPrice(Em, town, T(town), Item.Bread), "not a friend yet: same price");
            baker.Friendship = DiplomacyRules.ArtisanFriendFrom;
            DynamicBuffer<TownResident> roster = Em.GetBuffer<TownResident>(town);
            roster[bread] = baker;
            int plain = Trade.BuyPrice(Em, T(town), Item.Bread);
            Assert.AreEqual(math.max(1, (int)math.round(plain * 0.9f)), Trade.BuyPrice(Em, town, T(town), Item.Bread), "10% off with 0,6");
            Assert.AreEqual(Trade.BuyPrice(Em, T(town), Item.Chair), Trade.BuyPrice(Em, town, T(town), Item.Chair), "only that maker's item");
            Assert.AreEqual(CartRules.CaravanStacks * 2, Residents.CaravanStacks(Em, town, Item.Bread), "and the caravan brings twice as much");
        }

        /// <summary>Aceite 1b: com a rolagem forçada, um ataque mata o artesão: o diário diz o nome, o item some por 5 dias e volta com um aprendiz de nível 0.</summary>
        [Test]
        public void AnAttackKillsTheBaker_TheItemIsGoneFiveDays_AndAnApprenticeTakesOver()
        {
            _w.Village();
            Entity town = Town(_w.Along(250).xz);
            int bread = Residents.ArtisanOf(Em, town, Item.Bread);
            string baker = Em.GetBuffer<TownResident>(town)[bread].Name.ToString();
            Em.SetComponentData(Home, new Treasury { Coins = 5000 });
            TraderHere(town);
            Assert.AreEqual(1, Residents.Lose(Em, town, 1, Now, new[] { 0f }), "the roll forced: a known resident died");
            Assert.IsTrue(Logged(baker), "the diary says the name");
            Assert.IsTrue(Residents.OffTrade(Em, town, Item.Bread));
            Assert.IsFalse(Trade.Buy(Em, town, Item.Bread, 1), "no bread for sale");
            Advance(Day * 4);
            Residents.Daily(Em, town, Now);
            Assert.IsTrue(Residents.OffTrade(Em, town, Item.Bread), "still gone after 4 days");
            Advance(Day * 1.1);
            Residents.Daily(Em, town, Now);
            Assert.IsFalse(Residents.OffTrade(Em, town, Item.Bread), "back after 5");
            TownResident apprentice = Em.GetBuffer<TownResident>(town)[bread];
            Assert.AreEqual(0, apprentice.Level, "an apprentice");
            Assert.AreEqual(0f, apprentice.Friendship);
            Assert.AreNotEqual(baker, apprentice.Name.ToString(), "someone else");
            Assert.IsTrue(Trade.Buy(Em, town, Item.Bread, 1));
        }

        /// <summary>Aceite 1c: sem rivalidade não existe ordem de ataque contra um guarda vizinho; sendo rivais, ela pede confirmação, e a vila vira inimiga; presente nenhum muda a relação depois.</summary>
        [Test]
        public void AttackingANeighbour_OnlyAsRivals_AfterConfirming_AndThereIsNoWayBack()
        {
            _w.Village();
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            Entity town = Town(_w.Along(250).xz, relation: 0f);
            Entity other = Town(_w.Along(120).xz + new int2(400, 0), relation: 0.4f, name: "Outra");
            Entity guard = NeighbourCaravans.Spawn(Em, town, "Guarda", _w.Banner + new int3(4, 0, 0), Profession.Guard, 5, true, 1);
            Assert.IsFalse(War.MayAttack(Em, town), "cordial: no attack order");
            Assert.IsFalse(War.OrderAttack(Em, guard, true, out string why));
            SetRelation(town, -0.6f);
            Assert.IsTrue(War.MayAttack(Em, town), "rivals: the order is there");
            Assert.IsFalse(War.OrderAttack(Em, guard, false, out why), "first, it asks");
            StringAssert.Contains("não tem volta", why);
            Assert.IsFalse(Diplomacy.Enemy(Em, town));
            Assert.IsTrue(War.OrderAttack(Em, guard, true, out why), why);
            Assert.IsTrue(Diplomacy.Enemy(Em, town), "at war at once");
            Assert.AreEqual(-1f, T(town).Relation);
            Assert.AreEqual(0.3f, T(other).Relation, 1e-4f, "the others: −0,10, the player attacked first");
            Assert.AreEqual(0f, Diplomacy.Gift(Em, town, 500), "a present changes nothing");
            Assert.AreEqual(0f, Diplomacy.Change(Em, town, 0.5f));
            Assert.AreEqual(-1f, T(town).Relation);
            Assert.AreEqual(TownBand.War, Diplomacy.Band(Em, town));
            Assert.IsFalse(Trade.SendGift(Em, town, Item.Bread, 1, out why), "no presents either");
            // Na Pacífica, a ordem não aparece.
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Peaceful });
            Entity third = Town(_w.Along(60).xz + new int2(-400, 0), relation: -0.7f, name: "Terceira");
            Assert.IsFalse(War.MayAttack(Em, third));
        }

        /// <summary>Aceite 1d: a vila inimiga manda um bando de guerra em até 10 dias; os soldados levam pilhas; com 4 ou mais, tomam o estandarte pela regra de H1-4, e ele vai para a vila deles.</summary>
        [TestCase(0, false)]
        [TestCase(40, true)]
        public void AnEnemyWarBand_LootsPiles_AndWithFourOrMoreTakesTheBannerHome(int population, bool banner)
        {
            _w.Village();
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-4, 0, 3), new int2(2, 2));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Log, 60);
            int3 gate = NaturalAlong(150, 290);
            Entity town = Town(gate.xz, population: population, relation: -0.7f);
            War.Declare(Em, town, byUltimatum: false, Now);
            TownDiplomacy d = D(town);
            Assert.LessOrEqual(d.NextWarBand - Now, DiplomacyRules.WarBandEveryMost * Day + 1, "a band within 10 days");
            Assert.GreaterOrEqual(d.NextWarBand - Now, DiplomacyRules.WarBandEveryLeast * Day - 1);
            d.NextWarBand = Now;
            Diplomacy.Set(Em, town, d);
            War.Daily(Em, town, Now, Difficulty.Normal);
            var route = new List<int3>();
            War.Update(Em, _w.Travel, _w.Raids, Now, route);
            int size = War.BandSize(population);
            Assert.AreEqual(banner ? 4 : 2, size);
            Assert.IsTrue(War.HasBandOut(Em, town), "the band set off");
            int loot = 0;
            bool taken = false;
            for (int i = 0; i < 12000 && !(banner ? Banners.Of(Em).Place == BannerPlace.Town : loot > 0); i++)
            {
                Tick();
                using (var q = Em.CreateEntityQuery(typeof(NeighbourSoldier), typeof(Raider)))
                using (var all = q.ToComponentDataArray<Raider>(Allocator.Temp))
                    foreach (Raider r in all) loot = math.max(loot, r.LootCount);
                if (Banners.Of(Em).Place == BannerPlace.Chief) taken = true;
            }
            if (!banner)
            {
                Assert.Greater(loot, 0, "the soldiers took a pile from the stock");
                Assert.LessOrEqual(loot, OutpostRules.StackSize, "one pile");
                Assert.AreEqual(BannerPlace.Home, Banners.Of(Em).Place, "fewer than 4: they only loot");
                return;
            }
            Assert.IsTrue(taken, "four soldiers at the banner took it");
            BannerState s = Banners.Of(Em);
            Assert.AreEqual(BannerPlace.Town, s.Place, "and it went to their town: " + Banners.Summary(Em, Now));
            Assert.AreEqual(town, s.Town);
            Assert.AreEqual(Now + Combat.BannerDays * Day, s.Deadline, Day, "ten days to fetch it");
        }

        /// <summary>A regra de quem toma o estandarte (H1-4 com H3-2): o bando segura com 4 soldados ou mais a até 4 blocos.</summary>
        [Test]
        public void TheBannerRule_FourSoldiersWithinFourBlocks()
        {
            Assert.IsFalse(Banners.SoldiersTake(3));
            Assert.IsTrue(Banners.SoldiersTake(4));
            Assert.Greater(Banners.Rate(true, Banners.SoldiersTake(4), false), 0f, "up with four and nobody defending");
            Assert.AreEqual(0f, Banners.Rate(true, Banners.SoldiersTake(3), false), "held with three");
            Assert.AreEqual(0f, Banners.Rate(true, Banners.SoldiersTake(5), true), "held with a defender");
        }

        /// <summary>Aceite 1e: 10 dias de queixa ignorada sendo rivais trazem o ultimato; saindo no prazo, não há guerra.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void TenDaysOfAnIgnoredComplaint_AsRivals_BringTheUltimatum_AndLeavingInTimeKeepsThePeace(bool leave)
        {
            _w.Village();
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            int3 gate = NaturalAlong(200, 290);
            Entity town = Town(gate.xz, relation: -0.6f);
            Entity other = Town(_w.Along(60).xz + new int2(-500, 0), relation: 0.3f, name: "Outra");
            Em.GetBuffer<HarvestOrder>(Home).Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = gate + new int3(6, 0, 6) });
            TownDiplomacy d = D(town);
            d.Complaint = ComplaintState.Ignored;
            d.IgnoredSince = Now - (DiplomacyRules.UltimatumAfterDays - 1) * Day;
            Diplomacy.Set(Em, town, d);
            Land.Daily(Em, town, Now, Difficulty.Normal);
            Assert.AreEqual(ComplaintState.Ignored, D(town).Complaint, "nine days: not yet");
            Advance(Day);
            Land.Daily(Em, town, Now, Difficulty.Normal);
            Assert.AreEqual(ComplaintState.Ultimatum, D(town).Complaint, "ten days: the ultimatum");
            Assert.AreEqual(EnvoyKind.Ultimatum, D(town).EnvoyPending, "brought by an envoy");
            Entity envoy = WaitForEnvoy(town);
            Assert.AreEqual(EnvoyKind.Ultimatum, Em.GetComponentData<Envoy>(envoy).Kind);
            Assert.AreEqual(Now + DiplomacyRules.UltimatumDays * Day, D(town).UltimatumUntil, 30, "three days from when it is given");
            if (leave) Envoys.Answer(Em, envoy, EnvoyAnswer.Leave);
            else Envoys.Answer(Em, envoy, EnvoyAnswer.Ignore);
            for (int day = 0; day < 4; day++)
            {
                Advance(Day);
                Land.Daily(Em, town, Now, Difficulty.Normal);
            }
            if (leave)
            {
                int inside = 0;
                foreach (HarvestOrder o in Em.GetBuffer<HarvestOrder>(Home)) if (Land.InInterest(T(town), o.Voxel.xz)) inside++;
                Assert.AreEqual(0, inside, "the marks in their land are gone");
                Assert.IsFalse(Diplomacy.Enemy(Em, town), "left in time: no war");
                Assert.AreEqual(ComplaintState.None, D(town).Complaint);
            }
            else
            {
                Assert.IsTrue(Diplomacy.Enemy(Em, town), "stayed: war");
                Assert.AreEqual(0.3f, T(other).Relation, 1e-4f, "by ultimatum the others do not mind");
            }
        }

        static int LogsInPiles(EntityManager em)
        {
            int n = 0;
            using var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
            using var piles = q.ToEntityArray(Allocator.Temp);
            foreach (Entity p in piles) n += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), Item.Log);
            return n;
        }

        /// <summary>
        /// Lacuna M-028: na divisão, a parte não some do estoque: alguém da vila deles viaja com a
        /// carroça, vai e volta à pilha com o que leva na mão e só então a coleta conta (+0,02).
        /// Salvo no meio da busca e carregado, leva a parte certa, nenhuma tora a mais.
        /// </summary>
        [Test, Timeout(600000)]
        public void TheShare_IsFetchedByTheirCarrier_PileByPile_AlsoAcrossASave()
        {
            _w.Village();
            int3 gate = NaturalAlong(240, 290);
            Entity town = Town(gate.xz, relation: 0.1f);
            Em.GetBuffer<HarvestOrder>(Home).Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = gate + new int3(10, 0, 10) });
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(3, 3));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Log, 80);
            Tick(4);
            TownDiplomacy d = D(town);
            d.Complaint = ComplaintState.Share;
            d.ShareNext = Now;
            Diplomacy.Set(Em, town, d);
            int before = LogsInPiles(Em);
            float relation = T(town).Relation;
            Assert.IsTrue(Land.Due(Em, town, out Item item, out int due));
            Assert.AreEqual(Item.Log, item);
            Land.Daily(Em, town, Now, Difficulty.Normal);
            Assert.AreEqual(before, LogsInPiles(Em), "nada sai do estoque sem alguém vir");
            Assert.AreEqual(relation, T(town).Relation, 1e-4f, "nem conta como coleta ainda");
            Assert.IsTrue(D(town).CollectorPending, "alguém vai sair");

            Entity Collector(EntityManager em)
            {
                using var q = em.CreateEntityQuery(typeof(ShareCollector));
                return q.IsEmpty ? Entity.Null : q.GetSingletonEntity();
            }
            bool road = false;
            for (int i = 0; i < 8000; i++)
            {
                Tick();
                road |= ShareCollectors.Of(Em, town) != Entity.Null && Em.HasComponent<EnvoyTrip>(ShareCollectors.Of(Em, town));
                Entity c = Collector(Em);
                if (c != Entity.Null && Em.GetComponentData<ShareCollector>(c).Loaded > 0) break;
            }
            Assert.IsTrue(road, "veio pela estrada");
            Assert.AreEqual(Entity.Null, Envoys.OnTheWay(Em, town), "não é um enviado");
            Entity who = Collector(Em);
            Assert.AreNotEqual(Entity.Null, who, "chegou à vila");
            ShareCollector half = Em.GetComponentData<ShareCollector>(who);
            Assert.AreEqual(due, half.Due);
            Assert.Greater(half.Loaded, 0);
            Assert.Less(half.Loaded, due, "ainda no meio da busca");
            Assert.AreEqual(before, LogsInPiles(Em) + half.Loaded + Em.GetComponentData<Carrying>(who).Count, "o que saiu da pilha está com ele");

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            using var restored = new TravelWorld("DiplomacyTests.ShareRestored");
            GameSave.RestoreColony(restored.Em, dto);
            EntityManager rm = restored.Em;
            Colony.SetClock(rm, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            StreamAnchors.SetCamera(rm, restored.Column(restored.Banner.xz), 4);
            Entity again = Collector(rm);
            Assert.AreNotEqual(Entity.Null, again, "ele voltou do save");
            Assert.AreEqual(half.Loaded, rm.GetComponentData<ShareCollector>(again).Loaded, "com o que já tinha na carroça");
            for (int i = 0; i < 6000 && Collector(rm) != Entity.Null; i++) restored.Tick();
            Assert.AreEqual(Entity.Null, Collector(rm), "terminou e foi embora");
            Assert.AreEqual(before - due, LogsInPiles(rm), "levou a parte certa");
            using (var q = rm.CreateEntityQuery(typeof(Town)))
                Assert.AreEqual(relation + DiplomacyRules.ShareGain, q.GetSingleton<Town>().Relation, 1e-4f, "e a coleta contou");
        }

        /// <summary>As toras das pilhas, do chão, da mão e da carroça de quem busca a parte.</summary>
        static int LogsAnywhere(EntityManager em)
        {
            int n = LogsInPiles(em);
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in all) if (g.Item == Item.Log) n += g.Count;
            using (var q = em.CreateEntityQuery(typeof(Carrying)))
            using (var all = q.ToComponentDataArray<Carrying>(Allocator.Temp))
                foreach (Carrying c in all) if (c.Item == Item.Log) n += c.Count;
            using (var q = em.CreateEntityQuery(typeof(ShareCollector)))
            using (var all = q.ToComponentDataArray<ShareCollector>(Allocator.Temp))
                foreach (ShareCollector c in all) if (c.Item == Item.Log) n += c.Loaded;
            return n;
        }

        Entity ShareCarrier()
        {
            using var q = Em.CreateEntityQuery(typeof(ShareCollector));
            return q.IsEmpty ? Entity.Null : q.GetSingletonEntity();
        }

        /// <summary>A divisão marcada com 80 toras na vila, e quem vem buscar no meio do serviço: parte na carroça e parte na mão.</summary>
        Entity HalfCollectedShare(out Entity town, out Entity who)
        {
            _w.Village();
            int3 gate = NaturalAlong(240, 290);
            town = Town(gate.xz, relation: 0.1f);
            Em.GetBuffer<HarvestOrder>(Home).Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = gate + new int3(10, 0, 10) });
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(3, 3));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Log, 80);
            Tick(4);
            TownDiplomacy d = D(town);
            d.Complaint = ComplaintState.Share;
            d.ShareNext = Now;
            Diplomacy.Set(Em, town, d);
            Land.Daily(Em, town, Now, Difficulty.Normal);
            who = Entity.Null;
            for (int i = 0; i < 8000; i++)
            {
                Tick();
                who = ShareCarrier();
                if (who != Entity.Null && Em.GetComponentData<ShareCollector>(who).Loaded > 0 && Em.GetComponentData<Carrying>(who).Count > 0) break;
            }
            Assert.AreNotEqual(Entity.Null, who, "chegou");
            Assert.Greater(Em.GetComponentData<ShareCollector>(who).Loaded, 0, "com parte na carroça");
            Assert.Greater(Em.GetComponentData<Carrying>(who).Count, 0, "e parte na mão");
            return pile;
        }

        /// <summary>
        /// Lacuna M-028: quem busca a parte morre no meio do serviço. O que estava na carroça e na mão fica no
        /// chão, nada some nem dobra, a coleta não conta, e o morto não volta: vem outro quando o aprendiz assume, e leva a parte.
        /// </summary>
        [Test, Timeout(600000)]
        public void TheSharesCarrier_KilledHalfway_DropsTheLoad_AndAnotherComesLater()
        {
            Entity pile = HalfCollectedShare(out Entity town, out Entity who);
            int before = LogsAnywhere(Em), piles = LogsInPiles(Em);
            float relation = T(town).Relation;
            string name = Em.GetComponentData<Villager>(who).Name.ToString();
            Defense.KnockDown(Em, who, Now);
            Assert.AreEqual(before, LogsAnywhere(Em), "nada some nem dobra");
            Tick(3);
            Assert.IsFalse(Em.Exists(who), "ele se foi");
            Assert.AreEqual(before, LogsAnywhere(Em));
            Assert.AreEqual(piles, LogsInPiles(Em), "o que ele tinha está no chão, não na pilha");
            Assert.AreEqual(relation, T(town).Relation, 1e-4f, "a coleta não contou");
            Land.Daily(Em, town, Now, Difficulty.Normal);
            Assert.IsFalse(D(town).CollectorPending, "ninguém sai antes do prazo");

            // Mais toras chegam à pilha, para haver de novo uma parte inteira a levar.
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Log, 40);
            before += 40;
            Tick(2);
            Assert.AreEqual(before, LogsAnywhere(Em));
            Advance(DiplomacyRules.ShareEveryDays * WorldTime.DayLength);
            Assert.IsTrue(Land.Due(Em, town, out _, out int due));
            Land.Daily(Em, town, Now, Difficulty.Normal);
            Assert.IsTrue(D(town).CollectorPending, "três dias depois, a vila quer mandar outro");
            Tick(40);
            Assert.IsTrue(D(town).CollectorPending, "o mercador morto não volta: a vila espera o aprendiz");
            Assert.AreEqual(Entity.Null, ShareCollectors.Of(Em, town));
            Advance((DiplomacyRules.ApprenticeDays - DiplomacyRules.ShareEveryDays) * WorldTime.DayLength);
            Residents.Daily(Em, town, Now);
            for (int i = 0; i < 8000 && ShareCarrier() == Entity.Null; i++) Tick();
            Entity next = ShareCarrier();
            Assert.AreNotEqual(Entity.Null, next, "e chega");
            Assert.AreNotEqual(name, Em.GetComponentData<Villager>(next).Name.ToString(), "não é o morto");
            for (int i = 0; i < 6000 && Em.Exists(next); i++) Tick();
            Assert.IsFalse(Em.Exists(next), "terminou e foi embora");
            Assert.AreEqual(before - due, LogsAnywhere(Em), "levou a parte e nada mais");
            Assert.AreEqual(relation + DiplomacyRules.ShareGain, T(town).Relation, 1e-4f, "agora a coleta contou");
        }

        /// <summary>Lacuna M-028: a divisão acaba com ele no meio do serviço. Larga ali o que tinha e vai embora sem nada; a coleta não conta.</summary>
        [Test, Timeout(600000)]
        public void TheShareEndingHalfway_TheCarrierLeavesTheLoad_AndGoesHomeWithNothing()
        {
            HalfCollectedShare(out Entity town, out Entity who);
            int before = LogsAnywhere(Em);
            float relation = T(town).Relation;
            TownDiplomacy d = D(town);
            d.Complaint = ComplaintState.None;
            Diplomacy.Set(Em, town, d);
            Tick(2);
            Assert.AreEqual(before, LogsAnywhere(Em), "nada some nem dobra");
            Assert.AreEqual(0, Em.GetComponentData<ShareCollector>(who).Loaded, "a carroça vazia");
            Assert.AreEqual(0, Em.GetComponentData<Carrying>(who).Count, "e as mãos");
            for (int i = 0; i < 6000 && Em.Exists(who); i++) Tick();
            Assert.IsFalse(Em.Exists(who), "foi embora");
            Assert.AreEqual(before, LogsAnywhere(Em), "e as toras ficaram todas");
            Assert.AreEqual(relation, T(town).Relation, 1e-4f, "sem coleta, a relação não muda");
        }

        Entity WaitForEnvoy(Entity town)
        {
            Entity envoy = Entity.Null;
            for (int i = 0; i < 6000; i++)
            {
                Tick();
                envoy = Envoys.Waiting(Em);
                if (envoy != Entity.Null) break;
            }
            Assert.AreNotEqual(Entity.Null, envoy, "the envoy walked to the banner");
            Assert.AreEqual(town, Em.GetComponentData<Envoy>(envoy).Town);
            return envoy;
        }

        /// <summary>Aceite 1f: com os soldados caídos e a porta do chefe quebrada, a vila fica arrasada para sempre e os bandos param.</summary>
        [Test]
        public void WithItsSoldiersDownAndTheChiefsDoorBroken_TheTownIsRazedForGood()
        {
            _w.Village();
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            int3 gate = NaturalAlong(240, 290);
            Entity town = Town(gate.xz, population: 40, relation: -0.7f);
            Town t = T(town);
            t.VillageLots |= 1 << 12;
            Em.SetComponentData(town, t);
            Entity other = Town(_w.Along(60).xz + new int2(-500, 0), relation: 0.3f, name: "Outra");
            War.Declare(Em, town, false, Now);
            CameraAt(gate.xz, true);
            var route = new List<int3>();
            War.Update(Em, _w.Travel, _w.Raids, Now, route);
            int guards = 0;
            using (var q = Em.CreateEntityQuery(typeof(NeighbourSoldier)))
            using (var all = q.ToComponentDataArray<NeighbourSoldier>(Allocator.Temp))
                foreach (NeighbourSoldier s in all) if (s.Town == town && s.AtHome) guards++;
            Assert.AreEqual(War.BandSize(40), guards, "its soldiers on guard at home");
            // Todos caídos (a luta: os soldados são invasores para a gente do jogador).
            using (var q = Em.CreateEntityQuery(typeof(NeighbourSoldier), typeof(Raider)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = Em.GetComponentData<Raider>(e);
                    r.Health = 0f;
                    Em.SetComponentData(e, r);
                }
            Tick(3);
            Assert.GreaterOrEqual(D(town).SoldiersDown, guards, "each one fell");
            int3 door = War.ChiefDoor(Em, T(town));
            var reader = VoxelReader.Create(Em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, door.xz, door.y, 3, out int3 spot));
            Entity fighter = _w.Villager(spot, Profession.Guard, 11);
            for (int i = 0; i < 200 && !D(town).Destroyed; i++)
            {
                VillagerBody b = Em.GetComponentData<VillagerBody>(fighter);
                b.Position = VillagerBody.Centre(spot);
                Em.SetComponentData(fighter, b);
                _w.Rested(fighter);
                Tick();
            }
            Assert.IsTrue(D(town).Destroyed, "razed for good");
            Assert.AreEqual(0.1f, T(other).Relation, 1e-4f, "the others: −0,10 for the attack, −0,10 for the razing");
            TownDiplomacy d = D(town);
            d.NextWarBand = Now;
            Diplomacy.Set(Em, town, d);
            War.Daily(Em, town, Now, Difficulty.Normal);
            War.Update(Em, _w.Travel, _w.Raids, Now, route);
            Assert.IsFalse(War.HasBandOut(Em, town), "no more bands");
            Advance(DiplomacyRules.FolkCheckSeconds + 0.5);
            Tick(2);
            Assert.AreEqual(0, Folk(town).Count, "nobody in the streets");
        }

        // ------------------------------------------------------------------ 2 e 3: relação

        /// <summary>Aceite 2: 10 dias sem nenhum ato, a relação não sobe (e, se era positiva, desce 0,10).</summary>
        [Test]
        public void TenDaysWithoutAnything_TheRelationDoesNotRise_AndAPositiveOneDropsATenth()
        {
            _w.Village();
            Entity up = Town(_w.Along(250).xz, relation: 0.3f);
            Entity zero = Town(_w.Along(120).xz + new int2(300, 0), relation: 0f, name: "Zero");
            Entity down = Town(_w.Along(120).xz + new int2(-300, 0), relation: -0.3f, name: "Baixo");
            TownSystem towns = _w.World.CreateSystemManaged<TownSystem>();
            foreach (Entity e in new[] { up, zero, down })
            {
                Town t = T(e);
                t.NextDay = Now;
                t.NextTrader = 1e12;
                Em.SetComponentData(e, t);
            }
            for (int day = 0; day < 10; day++)
            {
                towns.Update();
                foreach (Entity e in new[] { up, zero, down })
                {
                    Town t = T(e);
                    t.RequestCount = 0; // os pedidos do dia não contam aqui
                    Em.SetComponentData(e, t);
                }
                Advance(Day);
            }
            Assert.AreEqual(0.2f, T(up).Relation, 1e-4f, "down by 0,01 a day");
            Assert.AreEqual(0f, T(zero).Relation, 1e-4f, "never up by itself");
            Assert.AreEqual(-0.2f, T(down).Relation, 1e-4f, "back towards 0");
        }

        /// <summary>Aceite 3: presente de 100 moedas de valor entregue por carroça: +0,10; com chefe orgulhoso, +0,20.</summary>
        [TestCase(Temperament.Cautious, 0.10f)]
        [TestCase(Temperament.Proud, 0.20f)]
        public void AHundredCoinPresentByCart_IsATenth_AndTwiceThatForAProudChief(Temperament temper, float gain)
        {
            _w.Village();
            _w.World.CreateSystemManaged<CartSystem>();
            CartSystem carts = _w.World.GetExistingSystemManaged<CartSystem>();
            int3 gate = NaturalAlong(160, 290);
            Entity town = Town(gate.xz, relation: 0f, temper: temper);
            Item gift = Item.Bread;
            int count = (int)math.ceil(100f / ItemCatalog.Value(gift));
            Entity pile = StockpileOps.Create(Em, _w.Banner + new int3(-3, 0, 2), new int2(2, 2));
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), gift, count);
            Hearth.Village.Carts.Make(Em, Hearth.Village.Carts.ParkingSpot(Em));
            Entity driver = _w.Villager(_w.Banner + new int3(2, 0, 0), Profession.Worker, 73);
            _w.Tick(4);
            int coins = Em.GetComponentData<Treasury>(Home).Coins;
            Assert.IsTrue(Trade.SendGift(Em, town, gift, count, out string why), why);
            for (int i = 0; i < 6000 && T(town).OnRoad; i++)
            {
                _w.Rested(driver);
                _w.Tick();
                carts.Update();
            }
            Assert.IsFalse(T(town).OnRoad, "delivered and home");
            Assert.AreEqual(coins, Em.GetComponentData<Treasury>(Home).Coins, "a present: no payment");
            int value = (int)math.round(ItemCatalog.Value(gift) * count);
            float expected = Diplomacy.GiftGain(value, temper);
            Assert.AreEqual(expected, T(town).Relation, 1e-4f);
            Assert.AreEqual(gain, Diplomacy.GiftGain(100, temper), 1e-4f, "100 coins of value");
            Assert.AreEqual(DiplomacyRules.GiftMost, Diplomacy.GiftGain(1000, Temperament.Cautious), 1e-4f, "at most 0,15 a delivery");
        }

        // ------------------------------------------------------------------ 4 e 5: terra e rivais

        /// <summary>Aceite 4: zona marcada na área de interesse: o enviado chega em até 2 dias com a queixa; pagando foro, o tesouro perde 5 por dia e a relação não cai; ignorando, cai 0,02 por dia.</summary>
        [Test]
        public void ClaimingTheirLand_BringsAnEnvoyWithinTwoDays_RentCostsFiveADay_IgnoringTwoHundredthsADay()
        {
            _w.Village();
            int3 gate = NaturalAlong(200, 290);
            Entity town = Town(gate.xz, relation: 0.2f);
            Em.SetComponentData(Home, new Treasury { Coins = 100 });
            Assert.IsTrue(Land.InInterest(T(town), gate.xz + new int2(70, 70)), "the region and the eight round it");
            Assert.IsFalse(Land.InInterest(T(town), _w.Banner.xz), "not our banner");
            Em.GetBuffer<HarvestOrder>(Home).Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = gate + new int3(6, 0, 6) });
            double marked = Now;
            Land.Daily(Em, town, Now, Difficulty.Normal);
            Assert.AreEqual(ComplaintState.Coming, D(town).Complaint, "a complaint");
            Entity envoy = WaitForEnvoy(town);
            Assert.Less(Now - marked, DiplomacyRules.ComplaintEnvoyDays * Day, "the envoy came within 2 days");
            Assert.AreEqual(ComplaintState.Open, D(town).Complaint);
            Assert.IsTrue(Logged("reclama"), "the window: their complaint");
            Assert.AreEqual(4, Envoys.Answers(Em, envoy).Count, "pay, share, leave, ignore");
            Envoys.Answer(Em, envoy, EnvoyAnswer.PayRent);
            float relation = T(town).Relation;
            for (int day = 0; day < 3; day++)
            {
                Advance(Day);
                Land.Daily(Em, town, Now, Difficulty.Normal);
            }
            Assert.AreEqual(100 - 3 * DiplomacyRules.Rent, Em.GetComponentData<Treasury>(Home).Coins, "5 a day from the treasury");
            Assert.AreEqual(relation, T(town).Relation, 1e-4f, "and the relation holds");
            Land.Answer(Em, town, EnvoyAnswer.Ignore, Now);
            for (int day = 0; day < 3; day++)
            {
                Advance(Day);
                Land.Daily(Em, town, Now, Difficulty.Normal);
            }
            Assert.AreEqual(relation - 3 * DiplomacyRules.ComplaintIgnoredPerDay, T(town).Relation, 1e-4f, "−0,02 a day ignored");
        }

        /// <summary>Aceite 5: abaixo de −0,5, a carroça do jogador é mandada de volta na borda da área de interesse, e o mascate não vem.</summary>
        [Test]
        public void BelowMinusAHalf_TheCartIsSentBackAtTheirBorder_AndThePedlarStaysAway()
        {
            _w.Village();
            _w.World.CreateSystemManaged<CartSystem>();
            int3 gate = NaturalAlong(250, 295);
            Entity town = Town(gate.xz, relation: -0.6f);
            Assert.AreEqual(TownBand.Rivals, Diplomacy.Band(Em, town));
            Town t = T(town);
            t.RequestItem = Item.Log;
            t.RequestCount = 4;
            t.RequestUntil = 1e9;
            t.NextTrader = Now;
            Em.SetComponentData(town, t);
            Assert.IsFalse(Trade.FulfilRequest(Em, town, out string why), "they buy nothing from us");
            TownSystem towns = _w.World.CreateSystemManaged<TownSystem>();
            towns.Update();
            Assert.AreEqual(Entity.Null, T(town).Trader, "no pedlar");
            // Um grupo da vila a caminho de um ponto dentro da terra deles: volta na borda.
            Entity walker = _w.Villager(_w.Banner + new int3(1, 0, 1), Profession.Worker, 31);
            Assert.IsTrue(Hearth.Village.Travel.Send(Em, new List<Entity> { walker }, gate, TravelFaction.Village, "lá", TravelErrand.Works, out Entity g, out why), why);
            bool turned = false;
            for (int i = 0; i < 6000 && Em.Exists(g); i++)
            {
                _w.Rested(walker);
                Tick();
                if (Em.Exists(g) && Em.GetComponentData<TravelGroup>(g).Homeward) { turned = true; break; }
            }
            Assert.IsTrue(turned, "sent back");
            int3 at = Em.GetBuffer<TravelStep>(g)[math.clamp((int)Em.GetComponentData<TravelGroup>(g).Progress, 0, Em.GetBuffer<TravelStep>(g).Length - 1)].Cell;
            Assert.IsTrue(Land.InInterest(T(town), at.xz), "at their border");
            Assert.IsTrue(Logged("mandou de volta"));
        }

        // ------------------------------------------------------------------ 6: aliança

        /// <summary>Aceite 6: com aviso de ataque à vila, os guardas aliados chegam em viagem e lutam.</summary>
        [Test]
        public void WithAWarningOfAttack_TheAlliesGuardsArriveAndFight()
        {
            _w.Village();
            int3 gate = NaturalAlong(200, 290);
            Entity town = Town(gate.xz, population: 100, relation: 0.9f, temper: Temperament.Generous);
            Town t = T(town);
            t.Treaty = true;
            t.TreatyDue = 1e12;
            Em.SetComponentData(town, t);
            Advance(9 * Day);
            TownDiplomacy d = D(town);
            d.Day = Em.GetComponentData<WorldTime>(Home).Day;
            d.TreatySince = Now - 8 * Day;
            Diplomacy.Set(Em, town, d);
            Assert.AreEqual(TownBand.Alliance, Diplomacy.Band(Em, town), "0,8 and a treaty a week old");
            Assert.IsTrue(Envoys.Resolve(Em, town, Proposal.Alliance, Now), "the alliance is taken");
            Assert.IsTrue(D(town).Alliance);
            Em.AddComponentData(Home, new RaidWarning { ArriveAt = Now + 600, Strength = 3 });
            Tick(2);
            int guards = 0;
            using (var q = Em.CreateEntityQuery(typeof(AllyGuard)))
                guards = q.CalculateEntityCount();
            Assert.AreEqual(NeighbourCaravans.Guards(100) - 1, guards, "their guards less one");
            Entity guard = Entity.Null;
            for (int i = 0; i < 6000; i++)
            {
                Tick();
                using var q = Em.CreateEntityQuery(typeof(AllyGuard), typeof(VillagerBody));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                    if (!Em.HasComponent<OnJourney>(e) && math.distance(Em.GetComponentData<VillagerBody>(e).Position, VillagerBody.Centre(_w.Banner)) < 40f) guard = e;
                if (guard != Entity.Null) break;
            }
            Assert.AreNotEqual(Entity.Null, guard, "they came by the road, into the village");
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            var near = VoxelReader.Create(Em);
            int3 feet = Em.GetComponentData<VillagerBody>(guard).Feet;
            if (!Nav.TryStandNear(ref near, feet.xz + new int2(2, 0), feet.y, 3, out int3 orcAt)) orcAt = feet;
            Entity orc = _w.Raids.Spawn(orcAt, RaiderKind.Raider);
            float health = Em.GetComponentData<Raider>(orc).Health;
            bool fought = false;
            for (int i = 0; i < 1200 && !fought; i++)
            {
                Tick();
                fought = !Em.Exists(orc) || Em.GetComponentData<Raider>(orc).Health < health;
            }
            Assert.IsTrue(fought, $"and fight: guard {Em.GetComponentData<VillagerTask>(guard).Kind} '{Em.GetComponentData<VillagerStatus>(guard).Text}' at {Em.GetComponentData<VillagerBody>(guard).Position}, orc at {(Em.Exists(orc) ? Em.GetComponentData<Raider>(orc).Position : default)}");
        }

        // ------------------------------------------------------------------ 7 e 8: ataque de orcs a vizinho

        void Camp(int warriors)
        {
            Em.AddComponentData(Home, OrcCamps.Founded(_w.Along(150).xz + new int2(60, 0), Now));
            OrcCamp c = Em.GetComponentData<OrcCamp>(Home);
            c.Warriors = warriors;
            c.Supply = 10f;
            c.Built = true;
            c.Center = new int3(c.Location.x, _w.Banner.y, c.Location.y);
            Em.SetComponentData(Home, c);
        }

        /// <summary>Aceite 7: ataque a vizinho sem ninguém do jogador lá, com a rolagem forçada para derrota: população −2 e Suprimento do acampamento +20.</summary>
        [Test]
        public void AnOrcRaidOnANeighbour_FarFromAnyone_ForcedToLose_TakesTwoPeople_AndFeedsTheCamp()
        {
            _w.Village();
            Camp(8);
            Entity town = Town(_w.Along(250).xz, population: 30, relation: 0.2f);
            TownRaids.ForcedRoll = 0.99f;
            Entity raid = TownRaids.Start(Em, town, 4, Now);
            Assert.AreEqual(4, TownRaids.OrcsOut(Em), "the band counts among the warriors out");
            TownRaid r = Em.GetComponentData<TownRaid>(raid);
            r.ArriveAt = Now;
            Em.SetComponentData(raid, r);
            float supply = Em.GetComponentData<OrcCamp>(Home).Supply;
            TownRaids.Update(Em, _w.Raids, Now);
            Assert.AreEqual(28, T(town).Population, "−2");
            Assert.AreEqual(supply + DiplomacyRules.OrcRaidSupply, Em.GetComponentData<OrcCamp>(Home).Supply, 1e-3f, "+20 supply");
            Assert.Greater(D(town).NoTraderUntil, Now, "no pedlar for 2 days");
            Assert.IsFalse(TownRaids.Of(Em, town, out _), "over");
            Assert.AreEqual(0.3f, TownRaids.Resist(0), 1e-4f);
            Assert.AreEqual(0.75f, TownRaids.Resist(3), 1e-4f, "30% + 15% a guard");
        }

        /// <summary>Aceite 8: ataque a vizinho com socorro que chega a tempo: a luta é com orcs e guardas reais, e a relação sobe 0,20.</summary>
        [Test]
        public void AnOrcRaidWithHelpThereInTime_IsARealFight_AndTheRelationRisesAFifth()
        {
            _w.Village();
            Camp(8);
            int3 gate = NaturalAlong(240, 290);
            Entity town = Town(gate.xz, population: 100, relation: 0.2f);
            CameraAt(gate.xz, true);
            int townGuards = 0;
            foreach (Entity v in Folk(town)) if (Em.HasComponent<NeighbourFolk>(v)) townGuards++;
            Assert.AreEqual(NeighbourCaravans.Guards(100), townGuards, "their guards are there, as people");
            // O socorro do jogador já está lá (chegou antes do bando).
            var reader = VoxelReader.Create(Em);
            for (int k = 0; k < 3; k++)
            {
                Assert.IsTrue(Nav.TryStandNear(ref reader, gate.xz + new int2(k * 2 - 2, 2), gate.y, 6, out int3 at));
                Entity v = _w.Villager(at, Profession.Knight, (uint)(40 + k));
                Em.AddComponentData(v, new TownRescue { Town = town });
            }
            Entity raid = TownRaids.Start(Em, town, 3, Now);
            TownRaid r = Em.GetComponentData<TownRaid>(raid);
            r.ArriveAt = Now + 1;
            r.HelpSent = true;
            Em.SetComponentData(raid, r);
            float relation = T(town).Relation;
            bool real = false;
            for (int i = 0; i < 4000 && TownRaids.Of(Em, town, out _); i++)
            {
                Tick();
                if (TownRaids.Of(Em, town, out TownRaid now) && now.Real) real = true;
                using var q = Em.CreateEntityQuery(typeof(TownRescue), typeof(VillagerNeeds));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity v in all) _w.Rested(v);
            }
            Assert.IsTrue(real, "the band came into the loaded town: a real fight");
            if (TownRaids.Of(Em, town, out TownRaid left))
            {
                var where = new System.Text.StringBuilder();
                using var oq = Em.CreateEntityQuery(typeof(TownRaider), typeof(Raider));
                using var orcs = oq.ToComponentDataArray<Raider>(Allocator.Temp);
                foreach (Raider o in orcs) where.Append($" orc {o.Position} hp {o.Health:0.0} {o.State} path {o.HasPath};");
                using var dq = Em.CreateEntityQuery(typeof(TownRescue), typeof(VillagerBody));
                using var ds = dq.ToComponentDataArray<VillagerBody>(Allocator.Temp);
                foreach (VillagerBody b in ds) where.Append($" rescuer {b.Position};");
                Assert.Fail("the fight is not over:" + where);
            }
            Assert.IsFalse(TownRaids.Of(Em, town, out _), "the fight is over");
            Assert.IsTrue(Logged("resistiu"), "they held");
            Assert.AreEqual(relation + DiplomacyRules.HelpInTime, T(town).Relation, 1e-3f, "+0,20 for help in time");
        }

        /// <summary>Hospedagem: a até 30 blocos de uma vila amiga (0,35), o grupo come e dorme lá; de rival, não.</summary>
        [Test]
        public void AFriendlyTownLodgesTravellers_ARivalDoesNot()
        {
            _w.Village();
            int2 at = _w.Along(250).xz;
            Entity town = Town(at, relation: DiplomacyRules.FriendsFrom);
            Assert.IsTrue(Diplomacy.Lodges(Em, at + new int2(20, 0), out Entity host));
            Assert.AreEqual(town, host);
            Assert.IsFalse(Diplomacy.Lodges(Em, at + new int2(40, 0), out _), "more than 30 blocks off");
            SetRelation(town, 0.2f);
            Assert.IsFalse(Diplomacy.Lodges(Em, at, out _), "cordial: no lodging");
            SetRelation(town, -0.6f);
            Assert.IsTrue(Diplomacy.RivalLand(Em, at, out string name), "rivals: their land is closed");
            Assert.AreEqual("Vau Claro", name);
        }

        // ------------------------------------------------------------------ 9: rixa

        /// <summary>Aceite 9: rixa: negociar com uma custa 0,05 com a outra; mediando as duas (presente e emissário), a rixa acaba.</summary>
        [Test]
        public void AFeud_TradingWithOneCostsTheOther_AndMediatingBothEndsIt()
        {
            _w.Village();
            Entity a = Town(_w.Along(250).xz, relation: 0.3f, name: "Ana");
            Entity b = Town(_w.Along(120).xz + new int2(400, 0), relation: 0.3f, name: "Bia");
            Feuds.Start(Em, a, b, Now, 0);
            Assert.AreEqual(b, D(a).FeudWith);
            Assert.IsTrue(Logged("rixa"), "said in the diary");
            Em.SetComponentData(Home, new Treasury { Coins = 500 });
            TraderHere(a);
            Assert.IsTrue(Trade.Buy(Em, a, Item.Bread, 1));
            Assert.AreEqual(0.25f, T(b).Relation, 1e-4f, "−0,05 with the other, for the visit");
            Assert.IsTrue(Trade.Buy(Em, a, Item.Bread, 1));
            Assert.AreEqual(0.25f, T(b).Relation, 1e-4f, "once a visit");
            Assert.IsFalse(Envoys.Resolve(Em, a, Proposal.Mediate, Now), "not without a present");
            Diplomacy.Gift(Em, a, DiplomacyRules.MediationGift);
            Diplomacy.Gift(Em, b, DiplomacyRules.MediationGift);
            float ra = T(a).Relation, rb = T(b).Relation;
            Assert.IsTrue(Envoys.Resolve(Em, a, Proposal.Mediate, Now));
            Assert.AreEqual(b, D(a).FeudWith, "one side mediated: still on");
            Assert.IsTrue(Envoys.Resolve(Em, b, Proposal.Mediate, Now));
            Assert.AreEqual(Entity.Null, D(a).FeudWith, "both: it is over");
            Assert.AreEqual(Entity.Null, D(b).FeudWith);
            Assert.AreEqual(ra + DiplomacyRules.MediationGain, T(a).Relation, 1e-4f);
            Assert.AreEqual(rb + DiplomacyRules.MediationGain, T(b).Relation, 1e-4f);
        }

        /// <summary>O emissário viaja de verdade: a proposta vale quando ele chega lá, e ele volta.</summary>
        [Test]
        public void TheEmissaryWalksThere_TheProposalCountsOnArrival_AndHeComesBack()
        {
            _w.Village();
            int3 gate = NaturalAlong(200, 290);
            Entity town = Town(gate.xz, relation: 0.7f);
            Entity who = _w.Villager(_w.Banner + new int3(2, 0, 1), Profession.Worker, 21);
            Assert.IsTrue(Envoys.Send(Em, town, who, Proposal.Treaty, out string why), why);
            Assert.IsFalse(T(town).Treaty, "not yet: he has to get there");
            bool signed = false, back = false;
            for (int i = 0; i < 12000 && !back; i++)
            {
                _w.Rested(who);
                Tick();
                if (T(town).Treaty) signed = true;
                if (signed && !Em.HasComponent<OnJourney>(who)) back = true;
            }
            Assert.IsTrue(signed, "the treaty was signed there");
            Assert.Greater(D(town).TreatySince, 0.0);
            Assert.IsTrue(back, "and he came home");
        }

        // ------------------------------------------------------------------ 10: save

        /// <summary>Aceite 10: ida e volta no save: moradores com amizade; vila inimiga com bando a caminho; ultimato; enviado no caminho; queixa com foro; rixa; bando a caminho de uma vila; vila arrasada.</summary>
        [Test]
        public void Diplomacy_GoesThroughTheSave()
        {
            _w.Village();
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            Camp(8);
            int3 gate = NaturalAlong(200, 290);
            Entity friend = Town(gate.xz, relation: 0.4f, name: "Amiga", temper: Temperament.Proud);
            Entity enemy = Town(_w.Along(120).xz + new int2(300, 0), population: 40, relation: -0.7f, name: "Inimiga");
            Entity rival = Town(_w.Along(60).xz + new int2(-300, 0), relation: -0.6f, name: "Rival");
            Entity ruined = Town(_w.Along(60).xz + new int2(300, 300), relation: 0f, name: "Ruína");
            // Amizade com um morador.
            DynamicBuffer<TownResident> list = Em.GetBuffer<TownResident>(friend);
            TownResident baker = list[Residents.ArtisanOf(Em, friend, Item.Bread)];
            baker.Friendship = 0.42f;
            baker.Bought = 7;
            list[Residents.ArtisanOf(Em, friend, Item.Bread)] = baker;
            // Inimiga com bando a caminho.
            War.Declare(Em, enemy, false, Now);
            TownDiplomacy d = D(enemy);
            d.NextWarBand = Now;
            d.SoldiersDown = 1;
            d.SoldiersBackAt = Now + Day;
            Diplomacy.Set(Em, enemy, d);
            Town et = T(enemy);
            et.Location = gate.xz + new int2(8, 0); // na estrada (a rota do bando)
            Em.SetComponentData(enemy, et);
            War.Daily(Em, enemy, Now, Difficulty.Normal);
            War.Update(Em, _w.Travel, _w.Raids, Now, new List<int3>());
            Assert.IsTrue(War.HasBandOut(Em, enemy));
            // Ultimato correndo com a rival.
            d = D(rival);
            d.Complaint = ComplaintState.Ultimatum;
            d.UltimatumUntil = Now + 2 * Day;
            d.IgnoredSince = Now - 11 * Day;
            Diplomacy.Set(Em, rival, d);
            // Queixa com foro e enviado a caminho, com a amiga.
            d = D(friend);
            d.Complaint = ComplaintState.Rent;
            Diplomacy.Set(Em, friend, d);
            Assert.IsTrue(Envoys.Request(Em, friend, EnvoyKind.Complaint));
            Tick();
            Assert.AreNotEqual(Entity.Null, Envoys.OnTheWay(Em, friend), "the envoy is on the road");
            // Rixa, ataque de orcs a caminho da amiga, ruína.
            Feuds.Start(Em, friend, rival, Now, 1);
            Entity raid = TownRaids.Start(Em, rival, 4, Now);
            d = D(ruined);
            d.RuinUntil = Now + 10 * Day;
            Diplomacy.Set(Em, ruined, d);
            Tick(3);

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            using var restored = new TravelWorld("DiplomacyTests.Restored");
            GameSave.RestoreColony(restored.Em, dto);
            EntityManager rm = restored.Em;
            Entity Named(string name)
            {
                using var q = rm.CreateEntityQuery(typeof(Town));
                using var all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all) if (rm.GetComponentData<Town>(e).Name.ToString() == name) return e;
                Assert.Fail(name);
                return Entity.Null;
            }
            Entity f2 = Named("Amiga"), e2 = Named("Inimiga"), r2 = Named("Rival"), u2 = Named("Ruína");
            TownResident b2 = rm.GetBuffer<TownResident>(f2)[Residents.ArtisanOf(rm, f2, Item.Bread)];
            Assert.AreEqual(baker.Name.ToString(), b2.Name.ToString(), "the residents' list");
            Assert.AreEqual(0.42f, b2.Friendship, 1e-4f, "with friendship");
            Assert.AreEqual(7, b2.Bought);
            Assert.AreEqual(Temperament.Proud, Diplomacy.Of(rm, f2).Temper);
            Assert.AreEqual(D(friend).Chief.ToString(), Diplomacy.Of(rm, f2).Chief.ToString(), "the chief");
            Assert.IsTrue(Diplomacy.Of(rm, e2).Enemy, "at war");
            Assert.AreEqual(1, Diplomacy.Of(rm, e2).SoldiersDown);
            int soldiers = 0;
            using (var q = rm.CreateEntityQuery(typeof(NeighbourSoldier), typeof(Travelling)))
            using (var all = q.ToComponentDataArray<NeighbourSoldier>(Allocator.Temp))
                foreach (NeighbourSoldier s in all) if (s.Town == e2) soldiers++;
            Assert.AreEqual(War.BandSize(40) - 1, soldiers, "the band on the road");
            Assert.AreEqual(ComplaintState.Ultimatum, Diplomacy.Of(rm, r2).Complaint);
            Assert.AreEqual(D(rival).UltimatumUntil, Diplomacy.Of(rm, r2).UltimatumUntil, 1e-3, "the ultimatum running");
            Assert.AreEqual(ComplaintState.Rent, Diplomacy.Of(rm, f2).Complaint, "rent paid");
            Assert.AreNotEqual(Entity.Null, Envoys.OnTheWay(rm, f2), "the envoy on the road");
            Assert.AreEqual(r2, Diplomacy.Of(rm, f2).FeudWith, "the feud");
            Assert.IsTrue(TownRaids.Of(rm, r2, out TownRaid back), "the orcs on their way to a town");
            Assert.AreEqual(Em.GetComponentData<TownRaid>(raid).ArriveAt, back.ArriveAt, 1e-3);
            Assert.AreEqual(D(ruined).RuinUntil, Diplomacy.Of(rm, u2).RuinUntil, 1e-3, "the ruined town");
        }
    }
}
