using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H3-1: a cidade satélite e a capital. O posto fica no fim da estrada de teste, a 300 blocos do
    /// estandarte; casas, oficinas e a mesa do prefeito são postas ali na estrada. Os números nos
    /// comentários são os aceites da especificação.
    /// </summary>
    public class CityTests
    {
        TravelWorld _w;
        OutpostSystem _posts;
        CitySystem _cities;
        string _oldFolder;
        EntityManager Em => _w.Em;

        [SetUp]
        public void SetUp()
        {
            _w = new TravelWorld("CityTests");
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
            _cities = _w.World.CreateSystemManaged<CitySystem>();
            _oldFolder = Blueprints.Folder;
            Blueprints.Folder = System.IO.Path.Combine(UnityEngine.Application.temporaryCachePath, "plantas-cidade-" + System.Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            _w?.Dispose();
            try { if (System.IO.Directory.Exists(Blueprints.Folder)) System.IO.Directory.Delete(Blueprints.Folder, true); } catch (System.Exception) { }
            Blueprints.Folder = _oldFolder;
        }

        void Tick(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _w.Tick();
                _posts.Update();
                _cities.Update();
            }
        }

        int3 AtPost(int across, int back) => new int3(_w.Banner.x + across, _w.Banner.y, _w.Far.y + back);

        Outpost Get(Entity post) => Em.GetComponentData<Outpost>(post);
        City CityOf(Entity post) => Em.GetComponentData<City>(post);
        Entity Place(Entity post) => Get(post).Place;

        void Fed(IEnumerable<Entity> people)
        {
            foreach (Entity v in people)
            {
                if (!Em.Exists(v)) continue;
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
            }
        }

        Entity Pile(int3 min, int2 size, params (Item item, int count)[] goods)
        {
            Entity pile = StockpileOps.Create(Em, min, size);
            DynamicBuffer<StockpileSlot> slots = Em.GetBuffer<StockpileSlot>(pile);
            foreach ((Item item, int count) in goods) StockpileOps.Deposit(slots, item, count);
            return pile;
        }

        Entity Part(PartKind kind, int3 anchor, byte orientation = 0)
        {
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, kind, anchor, orientation, out Entity part, built: true, check: false), kind.ToString());
            return part;
        }

        /// <summary>Uma casinha fechada de tábuas (chão, paredes e teto), sem porta: um cômodo com teto.</summary>
        void Hut(int3 corner, int2 size, int height)
        {
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
            {
                bool edge = x == 0 || z == 0 || x == size.x - 1 || z == size.y - 1;
                VoxelWorldBootstrap.RequestEdit(Em, corner + new int3(x, 0, z), BlockIds.Planks);
                for (int y = 1; y <= height; y++) if (edge) VoxelWorldBootstrap.RequestEdit(Em, corner + new int3(x, y, z), BlockIds.Planks);
                VoxelWorldBootstrap.RequestEdit(Em, corner + new int3(x, height + 1, z), BlockIds.Planks);
            }
            Tick(2);
        }

        /// <summary>A vila (no nível Vila) e um posto fundado no fim da estrada, com estes moradores.</summary>
        Entity Post(int residents, out List<Entity> people, params Profession[] trades)
        {
            _w.Village();
            Carts.Make(Em, Carts.ParkingSpot(Em));
            Entity colony = Colony.Ensure(Em);
            if (Em.HasComponent<ColonyRank>(colony)) Em.SetComponentData(colony, new ColonyRank { Rank = CityRules.CharterVillageRank });
            else Em.AddComponentData(colony, new ColonyRank { Rank = CityRules.CharterVillageRank });
            Entity post = Outposts.FoundForTests(Em, _w.FarFeet, null);
            Assert.AreNotEqual(Entity.Null, post);
            Tick(160);
            people = new List<Entity>();
            for (int i = 0; i < residents; i++)
            {
                Profession p = i < trades.Length ? trades[i] : Profession.Worker;
                Entity v = _w.Villager(AtPost(2 + i % 3, 4 + i / 3), p, (uint)(11 + i));
                Settlements.SetHome(Em, v, Place(post));
                people.Add(v);
            }
            return post;
        }

        /// <summary>Uma cidade (a carta sem conferir), com o prefeito (Mente 6) e a mesa ao ar livre.</summary>
        Entity CityPost(int residents, out List<Entity> people, params Profession[] trades)
        {
            Entity post = Post(residents, out people, trades);
            Villager mayor = Em.GetComponentData<Villager>(people[0]);
            mayor.Stats.Mind = 6;
            Em.SetComponentData(people[0], mayor);
            Part(PartKind.MayorDesk, AtPost(3, 12));
            // O que é da cidade fica na cidade (a carroça não leva as toras e a pedra das obras).
            Outposts.SetRule(Em, post, Item.Log, 0, true);
            Outposts.SetRule(Em, post, Item.Stone, 0, true);
            Cities.CharterForTests(Em, post, people[0]);
            Tick(2);
            Assert.IsTrue(Cities.IsCity(Em, post));
            return post;
        }

        /// <summary>Hora do despacho (8 h ou 14 h) num dia à frente.</summary>
        void At(int day, float hour) => _w.SetNow((day - 1) * (double)WorldTime.DayLength + hour / 24.0 * WorldTime.DayLength);

        int Day => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Day;

        /// <summary>Anda até o despacho do turno de agora acabar.</summary>
        void UntilDispatched(Entity post, List<Entity> people, int frames = 3000)
        {
            int turn = Cities.Turn(Em.GetComponentData<WorldTime>(Colony.Ensure(Em)));
            for (int i = 0; i < frames && CityOf(post).LastTurn < turn; i++)
            {
                Fed(people);
                Tick();
            }
            Assert.AreEqual(turn, CityOf(post).LastTurn, "o prefeito despachou: " + Cities.DispatchProblem(Em, post) + " · " + Em.GetComponentData<VillagerStatus>(people[0]).Text);
        }

        List<string> Decisions(Entity post)
        {
            var list = new List<string>();
            foreach (CityDecision d in Em.GetBuffer<CityDecision>(post, true)) list.Add(d.Text.ToString());
            return list;
        }

        Blueprint Cabin()
        {
            var room = new RoomSpec
            {
                Corner = int3.zero, Size = new int2(6, 6), WallHeight = 4, Floor = BlockIds.Planks, Wall = BlockIds.Planks, Roof = BlockIds.Planks,
                Foundation = BlockIds.Stone, RoofStyle = RoofStyle.Flat, DoorSide = 0, Windows = false,
            };
            Blueprint bp = Blueprints.FromRooms("Cabana do teste", new[] { room });
            Blueprints.Write(bp);
            return bp;
        }

        // ------------------------------------------------------------------ 1 · a carta

        /// <summary>Aceite 1: um posto que cumpre tudo recebe a carta; tirando cada requisito, o botão
        /// apaga e diz qual falta.</summary>
        [Test]
        public void APostThatMeetsEveryRequirement_GetsTheCharter_AndMissingAnyOne_SaysWhich()
        {
            Entity post = Post(6, out List<Entity> people, Profession.Carpenter, Profession.Cook);
            // Três casas com duas camas cada, sob teto; a sede noutro cômodo, sem cama.
            var beds = new List<Entity>();
            for (int h = 0; h < 3; h++)
            {
                int3 corner = AtPost(-4, 10 + h * 8);
                Hut(corner, new int2(5, 6), 4);
                beds.Add(Part(PartKind.Bed, corner + new int3(1, 1, 1)));
                beds.Add(Part(PartKind.Bed, corner + new int3(1, 1, 3)));
            }
            int3 seat = AtPost(-4, 36);
            Hut(seat, new int2(5, 5), 3);
            Entity desk = Part(PartKind.MayorDesk, seat + new int3(1, 1, 1));
            // Duas oficinas com quem é do ofício; lavoura; comida para mais de 5 dias.
            Part(PartKind.Workbench, AtPost(2, 20));
            Part(PartKind.Oven, AtPost(2, 26));
            Entity field = Zones.CreateField(Em, AtPost(1, 44), new int2(3, 3), Crop.Wheat);
            Assert.AreNotEqual(Entity.Null, field, "a lavoura");
            Pile(AtPost(2, 1), new int2(2, 2), (Item.Bread, 200));
            Tick(4);
            Em.SetComponentData(post, new PostRecord { FoundedAt = _w.Now - 16 * WorldTime.DayLength, Deliveries = CityRules.CharterDeliveries });
            void Happy() { foreach (Entity v in people) { VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v); n.Mood = 0.8f; Em.SetComponentData(v, n); } }
            Happy();
            string why = Cities.CharterBlocked(Em, post);
            Assert.IsNull(why, string.Join(" | ", Cities.Requirements(Em, post).ConvertAll(r => $"{r.Label} {r.Ok} {r.Have}")));

            void Missing(string label, System.Action breakIt, System.Action fix)
            {
                breakIt();
                string blocked = Cities.CharterBlocked(Em, post);
                Assert.IsNotNull(blocked, label);
                StringAssert.Contains(label.ToLowerInvariant(), blocked, "diz qual falta");
                Assert.IsFalse(Cities.Grant(Em, post, people[0], out _), label);
                fix();
                Happy();
                Assert.IsNull(Cities.CharterBlocked(Em, post), "de volta: " + label);
            }
            Missing("Moradores", () => Settlements.SetHome(Em, people[5], Settlements.Village(Em)), () => Settlements.SetHome(Em, people[5], Place(post)));
            Missing("Casas", () => Em.DestroyEntity(beds[5]), () => beds[5] = Part(PartKind.Bed, AtPost(-4, 26) + new int3(1, 1, 3)));
            Missing("Comida própria", () => Zones.SetCrop(Em, field, Crop.Fallow), () => Zones.SetCrop(Em, field, Crop.Wheat));
            Missing("Trabalho", () => SetTrade(people[1], Profession.Worker), () => SetTrade(people[1], Profession.Cook));
            Missing("Entregas", () => SetDeliveries(post, CityRules.CharterDeliveries - 1), () => SetDeliveries(post, CityRules.CharterDeliveries));
            Missing("Ânimo médio", () => { foreach (Entity v in people) { VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v); n.Mood = 0.4f; Em.SetComponentData(v, n); } }, () => { });
            Missing("Idade", () => SetAge(post, 14), () => SetAge(post, 16));
            Missing("Sede", () => Em.DestroyEntity(desk), () => desk = Part(PartKind.MayorDesk, seat + new int3(1, 1, 1)));
            Missing("Vila principal", () => Em.SetComponentData(Colony.Ensure(Em), new ColonyRank { Rank = 1 }),
                () => Em.SetComponentData(Colony.Ensure(Em), new ColonyRank { Rank = CityRules.CharterVillageRank }));

            // T-005: com o caminho Expansão a carta pede 10 dias de posto em vez de 15.
            SetAge(post, 11);
            StringAssert.Contains("idade", Cities.CharterBlocked(Em, post), "11 dias, sem a Expansão");
            ColonyPaths paths = TownPaths.Of(Em);
            ColonyPaths expansion = paths;
            expansion.Chosen |= 1 << (int)TownPath.Expansion;
            TownPaths.Set(Em, expansion);
            Assert.IsNull(Cities.CharterBlocked(Em, post), "11 dias bastam com a Expansão");
            SetAge(post, 9);
            StringAssert.Contains("idade", Cities.CharterBlocked(Em, post), "9 dias, não");
            TownPaths.Set(Em, paths);
            SetAge(post, 16);

            Assert.IsTrue(Cities.Grant(Em, post, people[2], out why), why);
            Assert.AreEqual(SettlementKind.City, Em.GetComponentData<Settlement>(Place(post)).Kind);
            Assert.AreEqual(SettlementRules.CityRadius, Em.GetComponentData<Settlement>(Place(post)).Radius, "a área da cidade é maior");
            Assert.AreEqual(Em.GetComponentData<Villager>(people[2]).Id, CityOf(post).MayorId);
            Assert.AreEqual(CityRules.MostResidents, Cities.MostResidents(Em, post));
        }

        void SetTrade(Entity v, Profession p)
        {
            Villager who = Em.GetComponentData<Villager>(v);
            who.Profession = p;
            Em.SetComponentData(v, who);
        }

        void SetDeliveries(Entity post, int n)
        {
            PostRecord r = Em.GetComponentData<PostRecord>(post);
            r.Deliveries = n;
            Em.SetComponentData(post, r);
        }

        void SetAge(Entity post, float days)
        {
            PostRecord r = Em.GetComponentData<PostRecord>(post);
            r.FoundedAt = _w.Now - days * WorldTime.DayLength;
            Em.SetComponentData(post, r);
        }

        /// <summary>Aceite 1: o grupo fundador de 6 recém-chegado não recebe a carta.</summary>
        [Test]
        public void AFoundingGroupOfSixJustArrived_GetsNoCharter()
        {
            Entity post = Post(6, out List<Entity> people);
            Assert.AreEqual(0, Cities.Record(Em, post).Deliveries);
            string why = Cities.CharterBlocked(Em, post);
            Assert.IsNotNull(why);
            Assert.IsFalse(Cities.Grant(Em, post, people[0], out _));
            Assert.IsFalse(Cities.IsCity(Em, post));
        }

        // ------------------------------------------------------------------ os tetos (de teste, 22/12)

        /// <summary>O posto cresce até 12 (fundado por 2 a 6), sem mudar o que a carta pede.</summary>
        [Test]
        public void OPosto_CresceAte12_EACartaSegueEm6()
        {
            Entity post = Post(OutpostRules.MostResidents - 1, out List<Entity> people);
            Entity more = _w.Villager(_w.Banner + new int3(1, 0, 2), Profession.Worker, 70);
            Entity another = _w.Villager(_w.Banner + new int3(2, 0, 2), Profession.Worker, 71);
            Assert.AreEqual(12, OutpostRules.MostResidents);
            Assert.AreEqual(6, OutpostRules.MostFounders);
            Assert.AreEqual(6, CityRules.CharterResidents);
            Assert.IsNull(Outposts.SendBlocked(Em, post, more), "com 11, cabe mais um");
            Settlements.SetHome(Em, more, Place(post));
            StringAssert.Contains("o posto já tem 12", Outposts.SendBlocked(Em, post, another));
        }

        /// <summary>A cidade recebe imigrantes até 40, e o prefeito dela despacha com 40 moradores.</summary>
        [Test]
        public void ACidade_RecebeImigrantesAte40_EOPrefeitoDespachaCom40()
        {
            Entity post = CityPost(4, out List<Entity> people);
            Pile(AtPost(2, 1), new int2(3, 3), (Item.Bread, 400));
            for (int i = people.Count; i < CityRules.MostResidents - 1; i++)
            {
                Entity v = _w.Villager(AtPost(1 + i % 4, 14 + i / 4), Profession.Worker, (uint)(100 + i));
                Settlements.SetHome(Em, v, Place(post));
                people.Add(v);
            }
            Tick(2);
            Assert.AreEqual(39, Outposts.Headcount(Em, post));
            void Happy()
            {
                foreach (Entity v in Outposts.Residents(Em, post))
                {
                    VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                    n.Mood = 0.9f;
                    n.Food = n.Energy = 1f;
                    Em.SetComponentData(v, n);
                }
            }
            void ImmigrantsAsk()
            {
                for (int i = 0; i < 40; i++)
                {
                    City c = CityOf(post);
                    c.NextImmigrant = 0;
                    Em.SetComponentData(post, c);
                    Happy();
                    Tick();
                }
            }
            ImmigrantsAsk();
            Assert.AreEqual(40, Outposts.Headcount(Em, post), "um chega e completa os 40; o seguinte não entra");
            Entity another = _w.Villager(_w.Banner + new int3(1, 0, 2), Profession.Worker, 71);
            StringAssert.Contains("a cidade já tem 40", Outposts.SendBlocked(Em, post, another));
            Assert.AreEqual(40, Cities.Adults(Em, post).Count);

            Cities.SetDirective(Em, post, CityDirective.Defend);
            At(Day + 1, CityRules.MorningHour);
            UntilDispatched(post, Outposts.Residents(Em, post));
        }

        // ------------------------------------------------------------------ 2 e 3 · casas nos lotes

        /// <summary>Aceite 2: com Crescer e um lote com planta, morador sem cama faz o prefeito planejar
        /// a casa no despacho seguinte, e os moradores a constroem com material da cidade.</summary>
        [Test]
        public void Grow_WithALot_AResidentWithoutABed_GetsAHousePlannedAndBuiltFromTheCitysStock()
        {
            Entity post = CityPost(4, out List<Entity> people);
            Cities.SetDirective(Em, post, CityDirective.Grow);
            Blueprint bp = Cabin();
            Pile(AtPost(2, 1), new int2(3, 3), (Item.Log, 200), (Item.Stone, 100), (Item.Bread, 60));
            Entity lot = Cities.AddLot(Em, AtPost(-4, 30), bp, 0, out string why);
            Assert.AreNotEqual(Entity.Null, lot, why);
            Tick(4);
            int villageLogs = Colony.Stock(Em).Get(Item.Log);
            int cityLogs = Settlements.Stock(Em, Place(post)).Get(Item.Log);

            At(Day + 1, CityRules.MorningHour);
            UntilDispatched(post, people);
            Assert.AreEqual(1, Em.GetBuffer<CityLotSite>(lot).Length, "a casa planejada no lote");
            Assert.IsTrue(Decisions(post).Exists(d => d.Contains("casa")), string.Join(" | ", Decisions(post)));
            Entity site = Em.GetBuffer<CityLotSite>(lot)[0].Site;
            Assert.IsTrue(Em.HasBuffer<SiteFixture>(site), "com uma cama planejada");

            for (int i = 0; i < 12000 && Em.Exists(site) && Em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; i++)
            {
                Fed(people);
                Tick();
            }
            Assert.AreEqual(SiteStatus.Complete, Em.GetComponentData<ConstructionSite>(site).Status, "os moradores ergueram a casa");
            Assert.Less(Settlements.Stock(Em, Place(post)).Get(Item.Log), cityLogs, "com as toras da cidade");
            Assert.AreEqual(villageLogs, Colony.Stock(Em).Get(Item.Log), "e nada da vila");
            Tick(12);
            Assert.IsFalse(Em.Exists(lot), "lote com obra pronta deixa de ser lote");
        }

        /// <summary>Aceite 3: sem lote livre, nenhuma casa é planejada e a ficha mostra o motivo.</summary>
        [Test]
        public void WithoutAFreeLot_NoHouseIsPlanned_AndTheSheetSaysWhy()
        {
            Entity post = CityPost(4, out List<Entity> people);
            Cities.SetDirective(Em, post, CityDirective.Grow);
            Pile(AtPost(2, 1), new int2(2, 2), (Item.Log, 100), (Item.Bread, 60));
            int sites = Sites();
            At(Day + 1, CityRules.MorningHour);
            UntilDispatched(post, people);
            Assert.AreEqual(sites, Sites(), "nenhuma obra nova");
            Assert.AreEqual("sem lote para casa", Cities.LotProblem(Em, post));
        }

        int Sites()
        {
            using var q = Em.CreateEntityQuery(typeof(ConstructionSite));
            return q.CalculateEntityCount();
        }

        // ------------------------------------------------------------------ 4 · ofício a quem chega

        /// <summary>Aceite 4: imigrante na cidade com Produzir e uma serraria sem ninguém recebe o ofício
        /// da serraria, se houver ferramenta.</summary>
        [Test]
        public void Produce_ANewcomerGetsTheTradeOfTheEmptyWorkshop_IfThereIsATool()
        {
            Entity post = CityPost(3, out List<Entity> people, Profession.Farmer, Profession.Farmer, Profession.Farmer);
            Cities.SetDirective(Em, post, CityDirective.Produce);
            Part(PartKind.Workbench, AtPost(-2, 20));
            Pile(AtPost(2, 1), new int2(2, 2), (Item.Bread, 60));
            Entity newcomer = _w.Villager(AtPost(1, 8), Profession.Worker, 40);
            Settlements.SetHome(Em, newcomer, Place(post));
            people.Add(newcomer);
            Tick(4);

            // Sem serrote no estoque: ninguém recebe o ofício (o prefeito encomenda ou pede pela carroça).
            At(Day + 1, CityRules.MorningHour);
            UntilDispatched(post, people);
            Assert.IsFalse(Em.GetComponentData<ProfessionRequest>(newcomer).Pending, "sem ferramenta, sem ofício");

            Pile(AtPost(4, 1), new int2(1, 1), (Item.Saw, 1));
            Tick(4);
            At(Day, CityRules.AfternoonHour);
            UntilDispatched(post, people);
            ProfessionRequest request = Em.GetComponentData<ProfessionRequest>(newcomer);
            bool carpenter = (request.Pending && request.Wanted == Profession.Carpenter) || Em.GetComponentData<Villager>(newcomer).Profession == Profession.Carpenter;
            Assert.IsTrue(carpenter, "o ofício da serraria: " + string.Join(" | ", Decisions(post)));
        }

        // ------------------------------------------------------------------ 5 · a milícia

        /// <summary>Aceite 5: aviso de ataque à cidade: a milícia é convocada no despacho seguinte e dispensada depois.</summary>
        [Test]
        public void AnAttackWarning_TheMilitiaIsCalledAtTheNextDispatch_AndDismissedAfter()
        {
            Entity post = CityPost(4, out List<Entity> people);
            Pile(AtPost(2, 1), new int2(2, 2), (Item.Bread, 60));
            Entity rack = Part(PartKind.WeaponRack, AtPost(-3, 16));
            Militia.SetRack(Em, rack, new WeaponRack { Spears = 2 });
            Assert.IsTrue(Militia.Mark(Em, people[1], true, out string why), why);
            Assert.IsTrue(Militia.Mark(Em, people[2], true, out why), why);
            Entity colony = Colony.Ensure(Em);
            Em.AddComponentData(colony, new PostBand { Site = Get(post).Site });
            PostRaids.SetThreat(Em, post, new PostThreat { Discovered = true, ToldComing = true });
            Tick(4);
            Assert.IsFalse(Em.HasComponent<MilitiaCall>(Place(post)), "ninguém convocou ainda");

            At(Day + 1, CityRules.MorningHour);
            UntilDispatched(post, people);
            Assert.IsTrue(Em.HasComponent<MilitiaCall>(Place(post)), "convocada no despacho: " + string.Join(" | ", Decisions(post)));

            Em.RemoveComponent<PostBand>(colony);
            PostRaids.SetThreat(Em, post, new PostThreat { Discovered = true });
            At(Day, CityRules.AfternoonHour);
            UntilDispatched(post, people);
            Assert.IsFalse(Em.HasComponent<MilitiaCall>(Place(post)), "dispensada no primeiro despacho sem ameaça");
        }

        // ------------------------------------------------------------------ 6 · o que o prefeito nunca faz

        /// <summary>Aceite 6: 20 dias de cidade, e o prefeito nunca cava, derruba, corta fora de lote nem põe máquina.</summary>
        [Test]
        public void TwentyDaysOfCity_TheMayorNeverDigsDemolishesChopsOutsideALotOrPlacesAMachine()
        {
            Entity post = CityPost(5, out List<Entity> people, Profession.Worker, Profession.Carpenter);
            Cities.SetDirective(Em, post, CityDirective.Grow);
            Blueprint bp = Cabin();
            Pile(AtPost(2, 1), new int2(3, 3), (Item.Log, 300), (Item.Stone, 100), (Item.Bread, 200));
            Part(PartKind.Workbench, AtPost(-2, 44));
            Assert.AreNotEqual(Entity.Null, Cities.AddLot(Em, AtPost(-4, 22), bp, 0, out string why), why);
            Assert.AreNotEqual(Entity.Null, Cities.AddLot(Em, AtPost(-4, 30), bp, 0, out why), why);
            Tick(4);
            int machines = Count(typeof(MechanicalPart)), marks = ChopMarks();
            int day = Day, decided = 0;
            for (int d = 1; d <= 20; d++)
            {
                foreach (float hour in new[] { CityRules.MorningHour, CityRules.AfternoonHour })
                {
                    At(day + d, hour);
                    if (!Cities.IsCity(Em, post) || Cities.Mayor(Em, post) == Entity.Null) continue;
                    int turn = Cities.Turn(Em.GetComponentData<WorldTime>(Colony.Ensure(Em)));
                    for (int i = 0; i < 2000 && Cities.IsCity(Em, post) && CityOf(post).LastTurn < turn; i++) { Fed(people); Tick(); }
                    Assert.AreEqual(0, MiningOrDemolition(), $"dia {d}: nenhuma escavação nem demolição");
                    Assert.AreEqual(marks, ChopMarks(), $"dia {d}: nenhum corte fora de lote");
                    Assert.AreEqual(machines, Count(typeof(MechanicalPart)), $"dia {d}: nenhuma peça nova");
                    if (Cities.IsCity(Em, post)) decided = math.max(decided, Em.GetBuffer<CityDecision>(post).Length);
                }
            }
            Assert.Greater(decided, 0, "e ele decidiu coisas");
        }

        int Count(System.Type type)
        {
            using var q = Em.CreateEntityQuery(type);
            return q.CalculateEntityCount();
        }

        int MiningOrDemolition()
        {
            int n = 0;
            using var q = Em.CreateEntityQuery(typeof(ConstructionSite));
            using var sites = q.ToComponentDataArray<ConstructionSite>(Unity.Collections.Allocator.Temp);
            foreach (ConstructionSite s in sites) if (s.Mining) n++;
            using var d = Em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            using var all = d.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in all)
            {
                if (Em.HasComponent<BuildingSpec>(e)) continue; // as casas dos lotes
                bool onlyAir = true;
                foreach (BuildTask t in Em.GetBuffer<BuildTask>(e, true)) if (t.Block != BlockIds.Air) onlyAir = false;
                if (onlyAir && Em.GetBuffer<BuildTask>(e, true).Length > 0) n++;
            }
            return n;
        }

        /// <summary>Árvores marcadas para corte (na estrada de teste não há nenhuma: qualquer uma seria ordem nova).</summary>
        int ChopMarks()
        {
            Entity colony = Colony.Ensure(Em);
            if (!Em.HasBuffer<HarvestOrder>(colony)) return 0;
            int n = 0;
            foreach (HarvestOrder o in Em.GetBuffer<HarvestOrder>(colony, true)) if (o.Kind == HarvestKind.Tree) n++;
            return n;
        }

        // ------------------------------------------------------------------ 7 e 8 · a capital

        /// <summary>Aceite 7: a cidade ligada soma metade da pontuação dela à capital; cortando a carroça por 3 dias, deixa de somar.</summary>
        [Test]
        public void ALinkedCityAddsHalfItsScoreToTheCapital_AndThreeDaysWithoutTheCart_ItStops()
        {
            Entity post = CityPost(4, out List<Entity> people);
            Pile(AtPost(2, 1), new int2(2, 2), (Item.Bread, 40));
            for (int i = 0; i < 3; i++) _w.Villager(new int3(_w.Banner.x + 2 + i, _w.Banner.y, _w.Banner.z - 4), Profession.Worker, (uint)(60 + i));
            Tick(4);
            Cities.OnCartArrived(Em, post, true, 0, _w.Now); // a carroça da linha chegou à capital
            Assert.IsTrue(Cities.Linked(Em, post, _w.Now, out string why), why);
            Assert.IsTrue(Cities.IsCapital(Em), "a vila principal passa a ser a capital");
            TownScore own = TownScore.OfPlace(Em, Place(post));
            TownScore capital = TownScore.Compute(Em);
            Assert.Greater(own.Total, 0);
            Assert.AreEqual((int)math.floor(own.Total * CityRules.ScoreShare), capital.FromCities, "metade da cidade");
            Assert.AreEqual(3, capital.People, "a gente da cidade não conta direto na capital");

            _w.SetNow(_w.Now + (CityRules.LinkDays + 0.1) * WorldTime.DayLength);
            Assert.IsFalse(Cities.Linked(Em, post, _w.Now, out why));
            StringAssert.Contains("sem carroça", why);
            Assert.AreEqual(0, TownScore.Compute(Em).FromCities, "desligada, não soma");
        }

        /// <summary>Aceite 8: com 2 cidades ligadas e os pontos, a capital chega a Centro Regional; com 1, não.</summary>
        [Test]
        public void WithTwoLinkedCitiesAndThePoints_TheCapitalBecomesARegionalCentre_WithOneItDoesNot()
        {
            using var world = new World("Capital");
            EntityManager em = world.EntityManager;
            Entity colony = Colony.Ensure(em);
            VillageFires.SetLevel(em, FireRules.Top); // EXTRA-10: a fogueira libera os títulos
            int houses = TownRanks.From[TownRanks.RegionalCenter] / TownScore.PerHouse; // os pontos da capital sozinha
            for (int i = 0; i < houses; i++)
            {
                Entity site = em.CreateEntity(typeof(ConstructionSite));
                em.SetComponentData(site, new ConstructionSite { Status = SiteStatus.Complete, Total = 60 });
            }
            var cities = new List<Entity>();
            for (int c = 0; c < 2; c++)
            {
                var centre = new int3(1000 + c * 1000, 0, 0);
                Entity place = em.CreateEntity(typeof(Settlement), typeof(ColonyStock));
                em.SetComponentData(place, new Settlement { Centre = centre, Radius = SettlementRules.CityRadius, Kind = SettlementKind.City });
                Entity post = em.CreateEntity(typeof(Outpost), typeof(OutpostCargo), typeof(OutpostTraveller));
                em.SetComponentData(post, new Outpost { Phase = OutpostPhase.Founded, Site = centre, Place = place });
                Entity v = ColonySetup.SpawnVillager(em, "Prefeito", centre, Profession.Worker, (uint)(7 + c));
                Settlements.SetHome(em, v, place);
                em.AddComponentData(post, new City { MayorId = em.GetComponentData<Villager>(v).Id, LastLink = 1, Product = -1 });
                cities.Add(post);
            }
            City cut = em.GetComponentData<City>(cities[1]);
            cut.LastLink = 0; // nenhuma carroça ainda: não está ligada
            em.SetComponentData(cities[1], cut);

            TownRanks.Update(em);
            Assert.GreaterOrEqual(TownRanks.Of(em).Points, TownRanks.From[TownRanks.RegionalCenter], "os pontos já dão");
            Assert.AreEqual(1, Cities.LinkedCount(em));
            Assert.AreEqual(TownRanks.City, TownRanks.Of(em).Rank, "com 1 cidade ligada, não");
            StringAssert.Contains("1/2", TownRanks.RegionalRequirement(em));

            cut.LastLink = 1;
            em.SetComponentData(cities[1], cut);
            TownRanks.Update(em);
            Assert.AreEqual(TownRanks.RegionalCenter, TownRanks.Of(em).Rank, "com 2, Centro Regional");
        }

        // ------------------------------------------------------------------ 9 · o imposto

        /// <summary>Aceite 9: o imposto só entra no tesouro quando a carroça chega; saqueada, ela o perde.</summary>
        [Test]
        public void TheTaxEntersTheTreasuryOnlyWhenTheCartArrives()
        {
            Entity post = CityPost(4, out List<Entity> people);
            Pile(AtPost(2, 1), new int2(4, 4), (Item.Bread, 60), (Item.Stone, 20 * OutpostRules.BringBackStacks));
            Pile(new int3(_w.Banner.x - 3, _w.Banner.y, _w.Banner.z - 10), new int2(2, 2), (Item.Bread, 20));
            var home = new List<Entity>();
            for (int i = 0; i < 2; i++) home.Add(_w.Villager(new int3(_w.Banner.x + 2 + i, _w.Banner.y, _w.Banner.z - 4), Profession.Worker, (uint)(70 + i)));
            Outposts.SetFoodPerResident(Em, post, 0);
            Outposts.SetRule(Em, post, Item.Stone, 0, false); // a pedra vai para a capital
            City c = CityOf(post);
            c.Coffer = 30;
            c.LastLink = _w.Now;
            c.DayCounted = int.MaxValue / 2; // sem o imposto do dia no meio: só as 30 moedas
            Em.SetComponentData(post, c);
            Entity colony = Colony.Ensure(Em);
            int coins = Em.GetComponentData<Treasury>(colony).Coins;
            var all = new List<Entity>(people);
            all.AddRange(home);

            // A carroça vai buscar a pedra no posto e volta com o cofre.
            bool carried = false;
            for (int i = 0; i < 20000 && Em.GetComponentData<Treasury>(colony).Coins == coins; i++)
            {
                Fed(all);
                Tick();
                if (CityOf(post).TaxInCart > 0)
                {
                    carried = true;
                    Assert.AreEqual(coins, Em.GetComponentData<Treasury>(colony).Coins, "na carroça ainda não é do tesouro");
                }
            }
            Assert.IsTrue(carried, "o cofre foi na carroça: " + Outposts.CartStatus(Get(post)));
            Assert.AreEqual(coins + 30, Em.GetComponentData<Treasury>(colony).Coins, "na chegada, no tesouro");
            Assert.AreEqual(0, CityOf(post).Coffer);
            Assert.AreEqual(0, CityOf(post).TaxInCart);

            // Saqueada no caminho: o imposto que levava some com a carga.
            c = CityOf(post);
            c.TaxInCart = 20;
            Em.SetComponentData(post, c);
            Em.GetBuffer<OutpostCargo>(post).Add(new OutpostCargo { Item = Item.Stone, Count = 20 });
            Assert.IsTrue(Ambushes.TakePile(Em, Get(post).Cart, out _, out _));
            Assert.AreEqual(0, CityOf(post).TaxInCart, "o imposto foi com os orcs");
        }

        /// <summary>EXTRA-4: a carroça que traz o imposto, chamada de volta: o cofre volta para a cidade, e a viagem não liga.</summary>
        [Test, Timeout(600000)]
        public void TheTaxCartCalledBack_PutsTheTaxBackInTheCoffer()
        {
            Entity post = CityPost(4, out List<Entity> people);
            Pile(AtPost(2, 1), new int2(4, 4), (Item.Bread, 60), (Item.Stone, 20 * OutpostRules.BringBackStacks));
            var home = new List<Entity>();
            for (int i = 0; i < 2; i++) home.Add(_w.Villager(new int3(_w.Banner.x + 2 + i, _w.Banner.y, _w.Banner.z - 4), Profession.Worker, (uint)(70 + i)));
            Outposts.SetFoodPerResident(Em, post, 0);
            Outposts.SetRule(Em, post, Item.Stone, 0, false);
            City c = CityOf(post);
            c.Coffer = 30;
            c.LastLink = _w.Now;
            c.DayCounted = int.MaxValue / 2;
            Em.SetComponentData(post, c);
            int coins = Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins;
            var all = new List<Entity>(people);
            all.AddRange(home);
            Entity cart = Get(post).Cart;
            Entity Group() => Em.GetComponentData<Cart>(cart).Group;
            for (int i = 0; i < 20000 && !(CityOf(post).TaxInCart > 0 && Group() != Entity.Null && Em.GetComponentData<TravelGroup>(Group()).Progress > 40f); i++) { Fed(all); Tick(); }
            Assert.AreEqual(30, CityOf(post).TaxInCart, "the tax is on the road");
            Assert.AreEqual(RecallLoss.CityLine, Recalls.Loss(Em, Group(), out _));
            double link = CityOf(post).LastLink;
            Assert.IsTrue(Recalls.Order(Em, Group()));
            for (int i = 0; i < 6000 && CityOf(post).TaxInCart > 0; i++) { Fed(all); Tick(); }
            Assert.AreEqual(30, CityOf(post).Coffer, "back in the coffer");
            Assert.AreEqual(coins, Em.GetComponentData<Treasury>(Colony.Ensure(Em)).Coins, "not in the treasury");
            Assert.AreEqual(link, CityOf(post).LastLink, 1e-3, "not a link");
        }

        // ------------------------------------------------------------------ 10 · cidade infeliz

        /// <summary>Aceite 10: humor baixo por 3 dias: um morador por dia volta à capital.</summary>
        [Test]
        public void LowMoodForThreeDays_OneResidentADayGoesBackToTheCapital()
        {
            Entity post = CityPost(6, out List<Entity> people);
            Pile(AtPost(2, 1), new int2(2, 2), (Item.Bread, 80));
            Tick(2);
            double start = _w.Now;
            int Leaving() => people.Count - Outposts.Residents(Em, post).Count;
            for (int d = 1; d <= 5; d++)
            {
                foreach (Entity v in people) { VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v); n.Mood = 0.2f; Em.SetComponentData(v, n); }
                _w.SetNow(start + d * (double)WorldTime.DayLength);
                _cities.Update();
                int expected = math.max(0, d - CityRules.UnhappyDays + 1);
                Assert.AreEqual(expected, Leaving(), $"dia {d}");
            }
            Assert.IsTrue(Cities.IsCity(Em, post), "ainda é cidade (3 moradores)");
        }

        // ------------------------------------------------------------------ 11 · o save

        string Save() => UnityEngine.JsonUtility.ToJson(GameSave.Capture(Em));

        Entity Load(string json)
        {
            _w.Dispose();
            _w = new TravelWorld("CityTestsLoad");
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
            _cities = _w.World.CreateSystemManaged<CitySystem>();
            GameSave.RestoreColony(Em, UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json));
            StreamAnchors.SetCamera(Em, _w.Column(_w.Banner.xz), 4);
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            List<Entity> all = Outposts.All(Em);
            Assert.AreEqual(1, all.Count);
            return all[0];
        }

        /// <summary>Aceite 11: ida e volta no save com o prefeito no meio do despacho, um lote com a obra
        /// pela metade, o cofre com moedas e a cidade desligada.</summary>
        [Test]
        public void TheSave_KeepsTheMayorMidDispatch_ALotHalfBuilt_TheCoffer_AndAnUnlinkedCity()
        {
            Entity post = CityPost(4, out List<Entity> people);
            Cities.SetDirective(Em, post, CityDirective.Grow);
            Blueprint bp = Cabin();
            Pile(AtPost(2, 1), new int2(3, 3), (Item.Log, 200), (Item.Stone, 100), (Item.Bread, 60));
            Entity lot = Cities.AddLot(Em, AtPost(-4, 30), bp, 0, out string why);
            Assert.AreNotEqual(Entity.Null, lot, why);
            At(Day + 1, CityRules.MorningHour);
            UntilDispatched(post, people);
            Entity site = Em.GetBuffer<CityLotSite>(lot)[0].Site;
            for (int i = 0; i < 8000 && Em.GetComponentData<ConstructionSite>(site).Remaining >= Em.GetComponentData<ConstructionSite>(site).Total; i++) { Fed(people); Tick(); }
            ConstructionSite half = Em.GetComponentData<ConstructionSite>(site);
            Assert.Less(half.Remaining, half.Total, "obra começada");
            Assert.Greater(half.Remaining, 0, "e não acabada");

            // O despacho da tarde, parado no meio (uma decisão tomada de duas ou três).
            At(Day, CityRules.AfternoonHour);
            int turn = Cities.Turn(Em.GetComponentData<WorldTime>(Colony.Ensure(Em)));
            for (int i = 0; i < 3000 && !(CityOf(post).Turn == turn && CityOf(post).DecisionsTaken == 1); i++) { Fed(people); Tick(); }
            Assert.AreEqual(1, CityOf(post).DecisionsTaken, "no meio do despacho");
            City c = CityOf(post);
            c.Coffer = 37;
            c.LastLink = _w.Now - 5 * WorldTime.DayLength; // desligada
            c.Directive = CityDirective.Produce;
            Em.SetComponentData(post, c);
            int mayorId = c.MayorId;
            float progress = c.DispatchProgress;
            int notes = Em.GetBuffer<CityDecision>(post).Length;
            string json = Save();

            post = Load(json);
            Assert.IsTrue(Cities.IsCity(Em, post));
            Assert.AreEqual(SettlementKind.City, Em.GetComponentData<Settlement>(Place(post)).Kind);
            c = CityOf(post);
            Assert.AreEqual(mayorId, c.MayorId);
            Assert.AreEqual(CityDirective.Produce, c.Directive);
            Assert.AreEqual(37, c.Coffer);
            Assert.AreEqual(turn, c.Turn);
            Assert.AreEqual(1, c.DecisionsTaken, "as decisões já tomadas contadas");
            Assert.AreEqual(progress, c.DispatchProgress, 1e-3f);
            Assert.AreEqual(notes, Em.GetBuffer<CityDecision>(post).Length);
            Assert.IsFalse(Cities.Linked(Em, post, _w.Now, out _), "desligada continua desligada");
            using (var q = Em.CreateEntityQuery(typeof(CityLot)))
            {
                Assert.AreEqual(1, q.CalculateEntityCount(), "o lote");
                Entity loaded = q.GetSingletonEntity();
                Assert.AreEqual("Cabana do teste", Em.GetComponentData<CityLot>(loaded).Blueprint.ToString());
                DynamicBuffer<CityLotSite> sites = Em.GetBuffer<CityLotSite>(loaded);
                Assert.AreEqual(1, sites.Length);
                Assert.IsTrue(Em.Exists(sites[0].Site), "a obra pela metade ligada de novo ao lote");
                Assert.AreEqual(half.Total, Em.GetComponentData<ConstructionSite>(sites[0].Site).Total);
            }
        }
    }
}
