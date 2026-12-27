using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels.Construction;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// H2-4: o posto atacado, tomado e retomado. O posto na ponta da estrada dos testes de viagem
    /// (300 blocos da vila) e o acampamento ao lado da estrada, a 100 blocos do posto (ou a 200,
    /// fora do alcance). Os números nos comentários são os aceites da especificação.
    /// </summary>
    public class OutpostRaidTests
    {
        TravelWorld _w;
        OutpostSystem _posts;
        EntityManager Em => _w.Em;
        Entity Home => Colony.Ensure(Em);
        OrcCamp CampNow => Em.GetComponentData<OrcCamp>(Home);
        void SetCamp(OrcCamp camp) => Em.SetComponentData(Home, camp);
        const float Second = 1f / TravelWorld.Dt;

        [SetUp]
        public void SetUp()
        {
            _w = new TravelWorld("OutpostRaidTests");
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
        }

        [TearDown]
        public void TearDown() => _w?.Dispose();

        void Tick(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _w.Tick();
                _posts.Update();
            }
        }

        /// <summary>Uma célula da estrada no posto, tanto para o lado e tanto para trás (rumo à vila) da ponta.</summary>
        int3 AtPost(int across, int back) => new int3(_w.Banner.x + across, _w.Banner.y, _w.Far.y + back);

        int3 AtVillage(int across, int along) => new int3(_w.Banner.x + across, _w.Banner.y, _w.Banner.z - along);

        Outpost Get(Entity post) => Em.GetComponentData<Outpost>(post);

        /// <summary>Chão seco ao lado da estrada, tantos blocos da ponta rumo à vila.</summary>
        int2 CampSpot(int along)
        {
            int side = TravelWorld.RoadHalfWidth + CampRules.CampRadius + 1;
            foreach (int2 offset in new[] { new int2(side, 0), new int2(-side, 0), new int2(side, 6), new int2(-side, 6), new int2(side + 4, 0), new int2(-side - 4, 0) })
            {
                int2 at = _w.Far + new int2(0, along) + offset;
                if (!TerrainGenerator.Column(at.x, at.y, _w.Context).HasWater) return _w.Yard(at); // F-001: ligado à estrada sem escalar
            }
            Assert.Fail("sem chão seco ao lado da estrada");
            return default;
        }

        void Fed(Entity v)
        {
            if (!Em.Exists(v)) return;
            VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
            n.Food = 1f;
            n.Energy = 1f;
            Em.SetComponentData(v, n);
        }

        void Fed(List<Entity> people) { foreach (Entity v in people) Fed(v); }

        /// <summary>
        /// A vila; o posto na ponta da estrada com estes moradores (onde estão) e 12 pilhas no
        /// estoque (6 de toras, 5 de pedra, 1 de pão); e o acampamento a tantos blocos dele, de pé,
        /// com este alerta, sem batedor hoje.
        /// </summary>
        Entity Setup(int campAlong, int3[] residents, Profession job, out List<Entity> people, float alert = 0f)
        {
            _w.Village();
            Entity colony = Colony.Ensure(Em);
            DynamicBuffer<KnownRegion> known = Em.HasBuffer<KnownRegion>(colony) ? Em.GetBuffer<KnownRegion>(colony) : Em.AddBuffer<KnownRegion>(colony);
            known.Add(new KnownRegion { Region = Regions.Of(_w.Far) });
            Entity post = Outposts.FoundForTests(Em, _w.FarFeet, null);
            Assert.AreNotEqual(Entity.Null, post);
            Tick(160);
            Entity pile = StockpileOps.Create(Em, AtPost(2, 10), new int2(3, 4));
            DynamicBuffer<StockpileSlot> slots = Em.GetBuffer<StockpileSlot>(pile);
            StockpileOps.Deposit(slots, Item.Log, 120);
            StockpileOps.Deposit(slots, Item.Stone, 100);
            StockpileOps.Deposit(Em.GetBuffer<StockpileSlot>(pile), Item.Bread, 20);
            people = new List<Entity>();
            foreach (int3 at in residents)
            {
                Entity v = _w.Villager(at, job);
                Settlements.SetHome(Em, v, Get(post).Place);
                people.Add(v);
            }
            OrcCamp founded = OrcCamps.Founded(CampSpot(campAlong), _w.Now);
            founded.Alert = 0f; // sem batedor enquanto o acampamento se ergue
            Em.AddComponentData(Home, founded);
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Normal });
            for (int i = 0; i < 800 && !Standing(); i++) { Fed(people); Tick(); }
            Assert.IsTrue(Standing(), $"o acampamento está de pé (construído {CampNow.Built} em {CampNow.Center})");
            NoScout();
            OrcCamp camp = CampNow;
            camp.Alert = alert;
            SetCamp(camp);
            Tick(4);
            Assert.AreEqual(12, PostRaids.Stacks(Em, post), "12 pilhas no posto");
            return post;
        }

        bool Standing()
        {
            if (!CampNow.Built) return false;
            using var q = Em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<AtCamp>());
            return q.CalculateEntityCount() >= CampNow.Warriors && OrcPatrols.Party(Em, out _, out _);
        }

        void NoScout()
        {
            Assert.IsTrue(OrcPatrols.Party(Em, out Entity e, out PatrolParty p));
            p.ScoutDay = Em.GetComponentData<WorldTime>(Home).Day;
            Em.SetComponentData(e, p);
        }

        /// <summary>Cada morador de volta ao seu lugar e fechado numa caixa de pedra ali.</summary>
        void Lock(List<Entity> people, int3[] homes)
        {
            for (int i = 0; i < people.Count; i++)
            {
                VillagerBody b = Em.GetComponentData<VillagerBody>(people[i]);
                b.Position = VillagerBody.Centre(homes[i]);
                Em.SetComponentData(people[i], b);
                Em.SetComponentData(people[i], new PathState());
                Box(homes[i]);
            }
            Tick(2);
        }

        /// <summary>Uma caixa fechada em volta de quem está ali: "dentro de casa" (teto) e sem saída. De rocha
        /// matriz: os orcs abrem qualquer outra (22/12), e aqui o que se testa é a contagem da tomada.</summary>
        void Box(int3 feet)
        {
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            for (int y = feet.y; y <= feet.y + 3; y++)
            {
                if (dx == 0 && dz == 0 && y < feet.y + 3) continue;
                VoxelWorldBootstrap.RequestEdit(Em, new int3(feet.x + dx, y, feet.z + dz), BlockIds.Bedrock);
            }
        }

        /// <summary>Um bando de tantos orcs posto já na área do posto, a caminho do marco, como se tivesse chegado.</summary>
        List<Entity> BandAtPost(Entity post, int count)
        {
            var band = new List<Entity>();
            RaiderKind[] kinds = { RaiderKind.Raider, RaiderKind.Climber, RaiderKind.Captor, RaiderKind.Raider };
            for (int i = 0; i < count; i++)
            {
                Entity e = _w.Raids.Spawn(AtPost(-1 + i, 34), kinds[i]);
                Em.AddComponent<Warband>(e);
                Em.AddComponentData(e, new PostRaider { Site = Get(post).Site });
                Raider r = Em.GetComponentData<Raider>(e);
                r.Home = CampNow.Center;
                Em.SetComponentData(e, r);
                band.Add(e);
            }
            Em.AddComponentData(Home, new PostBand { Site = Get(post).Site });
            OrcCamp camp = CampNow;
            camp.Band = BandPhase.Out;
            SetCamp(camp);
            return band;
        }

        bool Logged(string part, out double at)
        {
            at = 0;
            using var q = Em.CreateEntityQuery(typeof(ColonyMessage));
            if (q.IsEmpty) return false;
            foreach (ColonyMessage m in Em.GetBuffer<ColonyMessage>(q.GetSingletonEntity()))
                if (m.Text.ToString().Contains(part)) { at = m.Time; return true; }
            return false;
        }

        /// <summary>Como estão o posto, os orcs e as pessoas, para uma falha.</summary>
        string State(Entity post, List<Entity> people)
        {
            Outpost p = Get(post);
            PostThreat t = PostRaids.Threat(Em, post);
            var text = new System.Text.StringBuilder($"posto {p.Phase} marco {p.Raise:0.0} site {p.Site} vazio desde {t.EmptySince:0.0} agora {_w.Now:0.0}");
            using (var q = Em.CreateEntityQuery(typeof(Raider)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity e in all)
                {
                    Raider r = Em.GetComponentData<Raider>(e);
                    if (math.distance(r.Position.xz, (float2)p.Site.xz) > 80f) continue;
                    string sees = "";
                    if (people != null)
                    {
                        VoxelReader reader = VoxelReader.Create(Em);
                        reader.Barred = true;
                        foreach (Entity v in people)
                            if (Em.Exists(v)) sees += $"{(Combat.Sees(ref reader, Em.GetComponentData<VillagerBody>(v).Position, r.Position) ? "v" : "x")}{math.distance(Em.GetComponentData<VillagerBody>(v).Position, r.Position):0.0}";
                    }
                    text.Append($" | orc {r.Kind} {r.State} {r.Position} vida {r.Health:0.0} vê {sees} atordoado {r.StunnedUntil:0} carga {r.LootCount} band {Em.HasComponent<Warband>(e)} posto {Em.HasComponent<PostRaider>(e)} guarda {Em.HasComponent<OrcGarrison>(e)} viagem {Em.HasComponent<OnJourney>(e)}/{Em.HasComponent<Travelling>(e)} gate {r.HasGate}");
                }
            if (people != null)
                foreach (Entity v in people)
                {
                    if (!Em.Exists(v)) { text.Append(" | morto"); continue; }
                    VillagerTask task = Em.GetComponentData<VillagerTask>(v);
                    text.Append($" | {Em.GetComponentData<Villager>(v).Profession} {Em.GetComponentData<VillagerBody>(v).Position} vida {Em.GetComponentData<VillagerNeeds>(v).Health:0.00} caído {Em.HasComponent<KnockedOut>(v)} viagem {Em.HasComponent<OnJourney>(v)}/{Em.HasComponent<Travelling>(v)} tarefa {task.Kind}/{task.Step} '{Em.GetComponentData<VillagerStatus>(v).Text}'");
                }
            return text.ToString();
        }

        List<Entity> With<T>() where T : unmanaged, IComponentData
        {
            var list = new List<Entity>();
            using var q = Em.CreateEntityQuery(ComponentType.ReadOnly<Raider>(), ComponentType.ReadOnly<T>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all) list.Add(e);
            return list;
        }

        int3[] Spread(int count, int back = 4)
        {
            var at = new int3[count];
            for (int i = 0; i < count; i++) at[i] = AtPost(-3 + 4 * i, back);
            return at;
        }

        // ------------------------------------------------------------------ alcance e descoberta

        /// <summary>Aceite 1: posto a 200 blocos do acampamento nunca é descoberto nem atacado (nem com alerta e pilhas para isso).</summary>
        [Test]
        public void APostOutOfReach_IsNeverFound_NorAttacked()
        {
            Entity post = Setup(200, Spread(1), Profession.Worker, out List<Entity> people, alert: 60f);
            OrcCamp camp = CampNow;
            camp.Warriors = 6;
            SetCamp(camp);
            Assert.Greater(math.distance((float2)Get(post).Site.xz, (float2)CampNow.Location), CampRules.PostReach);
            PostRaids.Discover(Em, post);
            Assert.IsFalse(PostRaids.Discovered(Em, post), "fora do alcance não se descobre");
            Assert.AreEqual(Entity.Null, PostRaids.Unknown(Em, CampNow), "nem o batedor vai até ele");
            for (int i = 0; i < 200; i++) { Fed(people); Tick(); }
            Assert.AreEqual(BandPhase.None, CampNow.Band, "nenhum bando");
            Assert.IsFalse(Em.HasComponent<PostBand>(Home));
        }

        /// <summary>Aceite 2: a 100 blocos, o posto só entra na escolha depois de o batedor ir até
        /// ele (e voltar); daí o alerta sobe 2 por dia e o bando sai para lá.</summary>
        [Test]
        public void APostInReach_IsAChoiceOnlyOnceTheScoutHasSeenIt()
        {
            Entity post = Setup(100, Spread(1), Profession.Worker, out List<Entity> people, alert: 60f);
            OrcCamp camp = CampNow;
            camp.Warriors = 6;
            camp.GrowAt = _w.Now + 100 * WorldTime.DayLength;
            SetCamp(camp);
            for (int i = 0; i < 40; i++) { Fed(people); Tick(); }
            Assert.AreEqual(BandPhase.None, CampNow.Band, "sem descobrir, nenhum bando ao posto");
            Assert.AreEqual(Entity.Null, PostRaids.Target(Em, CampNow));

            // A vila já é conhecida: o batedor de hoje vai ao posto.
            Em.AddComponentData(Home, new PostScouting { VillageSeen = true, PostNext = true });
            Assert.IsTrue(OrcPatrols.Party(Em, out Entity pe, out PatrolParty p));
            p.ScoutDay = -1;
            Em.SetComponentData(pe, p);
            WorldTime time = Em.GetComponentData<WorldTime>(Home);
            if (time.IsNight) _w.SetNow(math.floor(_w.Now / WorldTime.DayLength) * WorldTime.DayLength + WorldTime.DayLength * 0.5);
            Entity scout = Entity.Null;
            for (int i = 0; i < 40 && scout == Entity.Null; i++)
            {
                Fed(people);
                Tick();
                using var q = Em.CreateEntityQuery(typeof(OrcScout));
                if (!q.IsEmpty) scout = q.GetSingletonEntity();
            }
            Assert.AreNotEqual(Entity.Null, scout, "o batedor sai");
            Assert.Less(math.distance((float2)Em.GetComponentData<OrcScout>(scout).Spot.xz, (float2)Get(post).Site.xz), PatrolRules.ScoutReach + 4f, "rumo ao posto");
            bool looked = false;
            float nearest = float.MaxValue;
            int3 spot = Em.GetComponentData<OrcScout>(scout).Spot;
            for (int i = 0; i < 6000 && !PostRaids.Discovered(Em, post); i++)
            {
                Fed(people);
                Tick();
                if (!Em.Exists(scout) || !Em.HasComponent<OrcScout>(scout)) continue;
                looked |= Em.GetComponentData<OrcScout>(scout).Looked;
                if (!Em.HasComponent<Travelling>(scout)) nearest = math.min(nearest, math.distance(Em.GetComponentData<Raider>(scout).Position, VillagerBody.Centre(spot)));
            }
            string scoutNow = !Em.Exists(scout) ? "morto" : Em.HasComponent<OrcScout>(scout)
                ? $"spot {Em.GetComponentData<OrcScout>(scout).Spot} olhou {Em.GetComponentData<OrcScout>(scout).Looked} volta {Em.GetComponentData<OrcScout>(scout).Homeward} em {Em.GetComponentData<Raider>(scout).Position} viagem {Em.HasComponent<OnJourney>(scout)}/{Em.HasComponent<Travelling>(scout)}"
                : $"em casa {Em.HasComponent<AtCamp>(scout)} em {Em.GetComponentData<Raider>(scout).Position}";
            Assert.IsTrue(PostRaids.Discovered(Em, post), $"descoberto quando o batedor volta: olhou {looked}, chegou a {nearest:0.0} de {spot}, batedor {scoutNow}, totem {CampNow.Center}, " + State(post, people));
            Assert.IsTrue(Logged("descobriram", out _), "aviso no log");
            for (int i = 0; i < 40 && CampNow.Band == BandPhase.None; i++) { Fed(people); Tick(); }
            Assert.AreEqual(BandPhase.Gathering, CampNow.Band, "agora o bando se reúne para o posto");
            Assert.IsTrue(PostRaids.Band(Em, out PostBand band) && band.Site.Equals(Get(post).Site));
        }

        /// <summary>Aceite 3: com alerta 60 e 12 pilhas no posto descoberto, sai um bando de 3 orcs
        /// (4 com 7 guerreiros) para lá, nunca o chefe, e nenhum outro bando sai enquanto ele está
        /// fora; ele chega ao posto e o posto é avisado com pausa.</summary>
        [TestCase(6, 3)]
        [TestCase(7, 4)]
        public void ABandGoesToTheDiscoveredPost_AndNoOtherLeavesWhileItIsOut(int warriors, int size)
        {
            Entity post = Setup(100, Spread(1), Profession.Worker, out List<Entity> people, alert: 60f);
            OrcCamp camp = CampNow;
            camp.Warriors = warriors;
            camp.GrowAt = _w.Now + 100 * WorldTime.DayLength;
            SetCamp(camp);
            for (int i = 0; i < 200 && With<AtCamp>().Count < warriors + 1; i++) { Fed(people); Tick(); }
            PostThreat t = PostRaids.Threat(Em, post);
            t.Discovered = true;
            PostRaids.SetThreat(Em, post, t);
            for (int i = 0; i < 20 && CampNow.Band == BandPhase.None; i++) { Fed(people); Tick(); }
            Assert.AreEqual(BandPhase.Gathering, CampNow.Band);
            List<Entity> band = With<Warband>();
            Assert.AreEqual(size, band.Count, "o tamanho do bando");
            foreach (Entity e in band) Assert.AreNotEqual(RaiderKind.Chief, Em.GetComponentData<Raider>(e).Kind, "nunca o chefe");
            Assert.IsFalse(Em.HasComponent<RaidWarning>(Home), "a vila não é avisada");

            camp = CampNow;
            camp.DepartAt = _w.Now;
            SetCamp(camp);
            for (int i = 0; i < 20 && CampNow.Band == BandPhase.Gathering; i++) { Fed(people); Tick(); }
            Assert.AreEqual(BandPhase.Out, CampNow.Band, "saiu");
            Assert.AreEqual(size, With<PostRaider>().Count);

            // Com o alerta em 100, nenhum outro bando enquanto este está fora.
            camp = CampNow;
            camp.Alert = CampRules.MostAlert;
            camp.Supply = CampRules.MostSupply;
            SetCamp(camp);
            bool arrived = false;
            for (int i = 0; i < 3000 && !arrived; i++)
            {
                Fed(people);
                Tick();
                Assert.AreEqual(size, With<Warband>().Count, "um bando por vez");
                arrived = PostRaids.Band(Em, out PostBand b) && b.Arrived;
            }
            Assert.IsTrue(arrived, "o bando chegou ao posto");
            Assert.IsTrue(Logged("atacam", out _), "o posto foi avisado");
            Assert.IsFalse(Defense.RaidersAround(Em), "não é ataque à vila");
        }

        // ------------------------------------------------------------------ no posto

        /// <summary>Aceite 5: posto sem defesa, os moradores trancados em casa: os orcs levam uma carga
        /// cada e, com ninguém de pé e fora por 60 s, o posto é tomado: o marco cai, os moradores
        /// partem para a vila com o pensamento, 2 orcs ficam e o terceiro volta.</summary>
        [Test]
        public void AnUndefendedPost_IsLootedAndTakenAfterAMinute()
        {
            int3[] homes = Spread(2);
            Entity post = Setup(100, homes, Profession.Worker, out List<Entity> people);
            Lock(people, homes);
            List<Entity> band = BandAtPost(post, 3);
            var carried = new HashSet<Entity>();
            double arrivedAt = 0;
            for (int i = 0; i < 200 * Second && Get(post).Phase == OutpostPhase.Founded; i++)
            {
                Fed(people);
                Tick();
                if (arrivedAt == 0 && PostRaids.Band(Em, out PostBand b) && b.Arrived) arrivedAt = _w.Now;
                foreach (Entity e in band) if (Em.Exists(e) && Em.GetComponentData<Raider>(e).LootCount > 0) carried.Add(e);
            }
            Assert.AreEqual(OutpostPhase.Taken, Get(post).Phase, "tomado: " + State(post, people));
            Assert.GreaterOrEqual(_w.Now - arrivedAt, OutpostRules.TakeSeconds - 1.0, "depois de um minuto");
            Assert.AreEqual(3, carried.Count, "cada orc levou uma carga");
            Assert.AreEqual(SettlementKind.Taken, Em.GetComponentData<Settlement>(Get(post).Place).Kind, "não é mais do jogador");
            Assert.AreEqual(1, _w.CountAnchors(AnchorKind.Outpost), "a área segue viva");
            Assert.AreEqual(2, PostRaids.Garrison(Em, Get(post).Site).Count, "2 orcs de guarda");
            int going = 0;
            foreach (Entity e in band)
                if (Em.Exists(e) && Em.HasComponent<PostRaider>(e)) { going++; Assert.AreEqual(RaiderState.Flee, Em.GetComponentData<Raider>(e).State, "o resto volta"); }
            Assert.AreEqual(1, going);
            foreach (Entity v in people)
            {
                // Trancados na caixa não acham caminho: voltam a ser da vila assim mesmo.
                Assert.IsTrue(Em.HasComponent<OnJourney>(v) || Settlements.HomeOf(Em, v) == Settlements.Village(Em), "o morador volta a ser da vila");
                bool lost = false;
                foreach (Thought th in Em.GetBuffer<Thought>(v)) lost |= th.Kind == ThoughtKind.LostPost;
                Assert.IsTrue(lost, "A vila perdeu o posto");
            }
            Assert.IsTrue(Logged("tomaram", out _));
        }

        /// <summary>22/12: nem o posto nem a cidade ficam fora de alcance: murado em volta, o bando abre a
        /// muralha e chega ao estoque.</summary>
        [Test]
        public void AWalledPost_AndAWalledCity_AreReached([Values(false, true)] bool city)
        {
            Entity post = Setup(100, Spread(1, back: 6), Profession.Worker, out List<Entity> people);
            if (city)
            {
                Cities.CharterForTests(Em, post, people[0]);
                Assert.AreEqual(SettlementKind.City, Em.GetComponentData<Settlement>(Get(post).Place).Kind);
            }
            int3 middle = AtPost(0, 8);
            for (int z = -14; z <= 14; z++)
            for (int x = -14; x <= 14; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) < 13) continue;
                int2 c = middle.xz + new int2(x, z);
                int top = _w.Top(c);
                for (int y = 1; y <= 6; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(c.x, top + y, c.y), BlockIds.StoneBrick);
            }
            Tick(4);
            List<Entity> band = BandAtPost(post, 3);
            bool stole = false;
            for (int i = 0; i < 600 * Second && !stole; i++)
            {
                Fed(people);
                Tick();
                foreach (Entity e in band) stole |= Em.Exists(e) && Em.GetComponentData<Raider>(e).LootCount > 0;
            }
            Assert.IsTrue(stole, "chegaram ao estoque: " + _w.Raids.SiegeReport() + State(post, people));
        }

        /// <summary>Aceite 4: dois guardas no posto seguram três orcs (o combate é o da vila): o posto
        /// não é tomado e os orcs morrem ou fogem.</summary>
        [Test]
        public void TwoGuards_HoldThePostAgainstThree()
        {
            Entity post = Setup(100, Spread(2, back: 12), Profession.Guard, out List<Entity> people);
            List<Entity> band = BandAtPost(post, 3);
            bool over = false;
            for (int i = 0; i < 240 * Second && !over; i++)
            {
                Fed(people);
                Tick();
                Assert.AreEqual(OutpostPhase.Founded, Get(post).Phase, "não é tomado");
                over = true;
                var map = new SettlementMap();
                map.Refresh(Em);
                foreach (Entity e in band)
                    if (Em.Exists(e) && !Em.HasComponent<Travelling>(e) && Em.GetComponentData<Raider>(e).State == RaiderState.Approach
                        && map.Of(Em.GetComponentData<Raider>(e).Position) == Get(post).Place) over = false;
            }
            Assert.IsTrue(over, "nenhum orc segue atacando o posto");
            Assert.AreEqual(OutpostPhase.Founded, Get(post).Phase);
        }

        /// <summary>Tomado com os orcs de fora: o posto, a guarnição e os moradores como na tomada de verdade.</summary>
        Entity TakenPost(out List<Entity> people, out List<Entity> garrison, float alert = 0f)
        {
            int3[] homes = Spread(1);
            Entity post = Setup(100, homes, Profession.Worker, out people, alert);
            var orcs = new List<Entity>();
            for (int i = 0; i < 2; i++)
            {
                Entity e = _w.Raids.Spawn(AtPost(-1 + 2 * i, 20), RaiderKind.Raider);
                Raider r = Em.GetComponentData<Raider>(e);
                r.Home = CampNow.Center;
                Em.SetComponentData(e, r);
                orcs.Add(e);
            }
            OrcCamp camp = CampNow;
            camp.GrowAt = _w.Now + 100 * WorldTime.DayLength;
            camp.Warriors = 4;
            SetCamp(camp);
            PostRaids.Take(Em, post, _w.Now, orcs);
            Assert.AreEqual(OutpostPhase.Taken, Get(post).Phase);
            garrison = PostRaids.Garrison(Em, Get(post).Site);
            Assert.AreEqual(2, garrison.Count);
            Tick(4);
            return post;
        }

        /// <summary>Aceite 6: posto tomado com comida dá suprimento +5 por dia ao acampamento, e a guarnição come 2.</summary>
        [Test]
        public void ATakenPostWithFood_FeedsTheCamp()
        {
            Entity post = TakenPost(out List<Entity> people, out _);
            int bread = Settlements.Stock(Em, Get(post).Place).Get(Item.Bread);
            Assert.Greater(bread, 0);
            float supply = CampNow.Supply;
            double tomorrow = (math.floor(_w.Now / WorldTime.DayLength) + 1) * WorldTime.DayLength + 1.0;
            _w.SetNow(tomorrow);
            Tick(4);
            Assert.AreEqual(supply + CampRules.SupplyPerTakenDay, CampNow.Supply, 0.6f, "+5 de suprimento");
            Assert.AreEqual(bread - CampRules.GarrisonFoodPerDay, Settlements.Stock(Em, Get(post).Place).Get(Item.Bread), "a guarnição comeu 2");
        }

        /// <summary>Aceite 8: sem retomada, no sexto dia a guarnição leva uma pilha cada, quebra o que
        /// há e volta; o posto vira ruína (o aviso dos 2 dias veio antes).</summary>
        [Test]
        public void SixDaysWithoutRetaking_TheGarrisonEmptiesItAndLeavesARuin()
        {
            Entity post = TakenPost(out _, out List<Entity> garrison);
            PostThreat t = PostRaids.Threat(Em, post);
            t.TakenAt = _w.Now - (CampRules.GarrisonDays - 1f) * WorldTime.DayLength;
            PostRaids.SetThreat(Em, post, t);
            Tick(2);
            Assert.IsTrue(Logged("Faltam 2 dias", out _), "o aviso de 2 dias");
            Assert.AreEqual(OutpostPhase.Taken, Get(post).Phase);
            t = PostRaids.Threat(Em, post);
            t.TakenAt = _w.Now - CampRules.GarrisonDays * WorldTime.DayLength - 1.0;
            t.FedDay = (int)math.floor(_w.Now / WorldTime.DayLength);
            PostRaids.SetThreat(Em, post, t);
            Tick(2);
            Assert.AreEqual(OutpostPhase.Ruin, Get(post).Phase, "ruína");
            Assert.AreEqual(0, _w.CountAnchors(AnchorKind.Outpost), "sem âncora");
            foreach (Entity e in garrison)
            {
                if (!Em.Exists(e)) continue;
                Assert.IsFalse(Em.HasComponent<OrcGarrison>(e));
                Assert.Greater(Em.GetComponentData<Raider>(e).LootCount, 0, "cada um leva uma pilha");
                Assert.AreEqual(RaiderState.Flee, Em.GetComponentData<Raider>(e).State, "e volta");
            }
            Assert.IsTrue(Logged("esvaziaram", out _));
        }

        /// <summary>Aceite 7: três guardas da vila retomam o posto: derrubam a guarnição, um deles
        /// ergue o marco, e o posto volta com o estoque que sobrou; com "ficam como moradores", eles
        /// passam a morar lá.</summary>
        [Test]
        public void ThreeGuards_RetakeThePost_AndStayAsResidents()
        {
            Entity post = TakenPost(out List<Entity> people, out _);
            int logs = Settlements.Stock(Em, Get(post).Place).Get(Item.Log);
            var guards = new List<Entity>();
            for (int i = 0; i < 3; i++) guards.Add(_w.Villager(AtVillage(2 + i, 4), Profession.Guard));
            Tick(2);
            Assert.IsNull(PostRaids.ReliefBlocked(Em, post));
            Assert.IsTrue(PostRaids.Send(Em, post, guards, stay: true, out string why), why);
            for (int i = 0; i < 1200 * Second && Get(post).Phase == OutpostPhase.Taken; i++)
            {
                Fed(guards);
                Fed(people);
                Tick();
            }
            if (Get(post).Phase != OutpostPhase.Founded)
            {
                string before = State(post, guards);
                Tick(8);
                Assert.Fail("não retomado: " + before + " || 2 s depois: " + State(post, guards));
            }
            Assert.AreEqual(SettlementKind.Outpost, Em.GetComponentData<Settlement>(Get(post).Place).Kind);
            Assert.AreEqual(0, PostRaids.Garrison(Em, Get(post).Site).Count, "sem guarnição");
            Assert.AreEqual(logs, Settlements.Stock(Em, Get(post).Place).Get(Item.Log), "o estoque que sobrou");
            int living = 0;
            foreach (Entity v in guards)
                if (Em.Exists(v) && Settlements.HomeOf(Em, v) == Get(post).Place) living++;
            Assert.Greater(living, 0, "quem ficou mora lá");
            Assert.IsTrue(Logged("retomado", out _));
        }

        /// <summary>Aceite 9: um vigia em torre no posto avista o bando na estrada e avisa (com pausa)
        /// antes de o primeiro orc entrar na área, que é quando o posto sem vigia é avisado.</summary>
        [Test]
        public void ALookoutAtThePost_WarnsBeforeTheBandIsThere()
        {
            Entity post = Setup(100, Spread(1, back: 6), Profession.Archer, out List<Entity> people);
            Entity archer = people[0];
            int3 watch = Em.GetComponentData<VillagerBody>(archer).Feet;
            Assert.IsTrue(Lookouts.Toggle(Em, watch, out bool added) && added, "um posto de vigia ali");
            Em.SetComponentData(archer, new VillagerTask { Kind = TaskKind.Lookout, Step = 2, Target = watch, Timer = 100000f });
            Assert.IsTrue(Lookouts.OnWatch(Em, archer, out _));
            var band = new List<Entity>();
            for (int i = 0; i < 3; i++)
            {
                Entity e = _w.Raids.Spawn(AtPost(0, 110 + i), RaiderKind.Raider);
                Em.AddComponent<Warband>(e);
                Em.AddComponentData(e, new PostRaider { Site = Get(post).Site });
                band.Add(e);
            }
            Assert.IsTrue(Travel.Send(Em, band, _w.FarFeet, TravelFaction.Orcs, Outposts.Name(Em, post), TravelErrand.Raid, out Entity group, out string why), why);
            Em.AddComponentData(Home, new PostBand { Site = Get(post).Site });
            OrcCamp camp = CampNow;
            camp.Band = BandPhase.Out;
            SetCamp(camp);
            double seen = 0, attacked = 0;
            bool onRoadWhenSeen = false;
            for (int i = 0; i < 3000 && attacked == 0; i++)
            {
                Fed(people);
                _w.Tick();
                // De vigia lá em cima (o que o vigia faz não é o que se testa aqui).
                VillagerBody body = Em.GetComponentData<VillagerBody>(archer);
                body.Position = VillagerBody.Centre(watch);
                Em.SetComponentData(archer, body);
                Em.SetComponentData(archer, new VillagerTask { Kind = TaskKind.Lookout, Step = 2, Target = watch, Timer = 100000f });
                _posts.Update();
                if (seen == 0 && Logged("avistou", out seen))
                {
                    onRoadWhenSeen = true;
                    foreach (Entity e in band) onRoadWhenSeen &= !Em.Exists(e) || Em.HasComponent<OnJourney>(e);
                }
                Logged("atacam", out attacked);
            }
            Assert.Greater(seen, 0, "o vigia avistou o bando");
            Assert.IsTrue(onRoadWhenSeen, "ainda na estrada");
            Assert.Greater(attacked, 0, "e o ataque veio depois");
            Assert.Less(seen, attacked, "o vigia adianta o aviso");
            Assert.IsFalse(Em.HasComponent<RaidWarning>(Home), "a vila não é avisada de um ataque a ela");
        }

        // ------------------------------------------------------------------ save

        string Save() => UnityEngine.JsonUtility.ToJson(GameSave.Capture(Em));

        Entity Load(string json)
        {
            _w.Dispose();
            _w = new TravelWorld("OutpostRaidTestsLoad");
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
            GameSave.RestoreColony(Em, UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json));
            StreamAnchors.SetCamera(Em, _w.Column(_w.Banner.xz), 4);
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            _w.Raids = _w.World.CreateSystemManaged<RaidSystem>();
            List<Entity> all = Outposts.All(Em);
            Assert.AreEqual(1, all.Count);
            return all[0];
        }

        public enum SavedAt { BandOnTheWay, CountingTheMinute, TakenThreeDays, RetakeOnTheWay }

        /// <summary>Aceite 10: ida e volta no save com o bando a caminho, durante os 60 s, com o posto
        /// tomado no terceiro dia e com o grupo de retomada em viagem.</summary>
        [TestCase(SavedAt.BandOnTheWay)]
        [TestCase(SavedAt.CountingTheMinute)]
        [TestCase(SavedAt.TakenThreeDays)]
        [TestCase(SavedAt.RetakeOnTheWay)]
        public void ThroughTheSave(SavedAt state)
        {
            Entity post;
            List<Entity> people;
            switch (state)
            {
                case SavedAt.BandOnTheWay:
                {
                    post = Setup(100, Spread(1), Profession.Worker, out people);
                    var band = new List<Entity>();
                    for (int i = 0; i < 3; i++)
                    {
                        Entity e = _w.Raids.Spawn(AtPost(0, 110 + i), RaiderKind.Raider);
                        Em.AddComponent<Warband>(e);
                        Em.AddComponentData(e, new PostRaider { Site = Get(post).Site });
                        band.Add(e);
                    }
                    Assert.IsTrue(Travel.Send(Em, band, _w.FarFeet, TravelFaction.Orcs, "o posto", TravelErrand.Raid, out _, out string why), why);
                    Em.AddComponentData(Home, new PostBand { Site = Get(post).Site });
                    OrcCamp camp = CampNow;
                    camp.Band = BandPhase.Out;
                    SetCamp(camp);
                    Tick(8);
                    int3 site = Get(post).Site;
                    post = Load(Save());
                    Assert.IsTrue(PostRaids.Band(Em, out PostBand b) && b.Site.Equals(site), "o bando ao posto");
                    Assert.AreEqual(3, With<PostRaider>().Count, "os orcs dele");
                    foreach (Entity e in With<PostRaider>()) Assert.IsTrue(Em.HasComponent<OnJourney>(e), "na estrada");
                    break;
                }
                case SavedAt.CountingTheMinute:
                {
                    int3[] homes = Spread(1);
                    post = Setup(100, homes, Profession.Worker, out people);
                    Lock(people, homes);
                    BandAtPost(post, 3);
                    for (int i = 0; i < 100 * Second && PostRaids.Threat(Em, post).EmptySince <= 0; i++) { Fed(people); Tick(); }
                    double since = PostRaids.Threat(Em, post).EmptySince;
                    Assert.Greater(since, 0, "a contagem começou: " + State(post, people));
                    Tick((int)(10 * Second));
                    post = Load(Save());
                    Assert.AreEqual(since, PostRaids.Threat(Em, post).EmptySince, 1e-6, "a contagem de onde estava");
                    Assert.AreEqual(3, With<PostRaider>().Count);
                    break;
                }
                case SavedAt.TakenThreeDays:
                {
                    post = TakenPost(out people, out _);
                    _w.SetNow(_w.Now + 4 * WorldTime.DayLength);
                    PostThreat t = PostRaids.Threat(Em, post);
                    t.TakenAt = _w.Now - 3 * WorldTime.DayLength;
                    t.FedDay = (int)math.floor(_w.Now / WorldTime.DayLength);
                    PostRaids.SetThreat(Em, post, t);
                    double takenAt = t.TakenAt;
                    post = Load(Save());
                    Assert.AreEqual(OutpostPhase.Taken, Get(post).Phase);
                    Assert.AreEqual(SettlementKind.Taken, Em.GetComponentData<Settlement>(Get(post).Place).Kind);
                    Assert.AreEqual(takenAt, PostRaids.Threat(Em, post).TakenAt, 1e-6);
                    Assert.AreEqual(3, PostRaids.DaysTaken(Em, post, _w.Now));
                    Assert.AreEqual(2, PostRaids.Garrison(Em, Get(post).Site).Count, "a guarnição");
                    Assert.AreEqual(1, _w.CountAnchors(AnchorKind.Outpost), "a âncora (posta de novo ao carregar)");
                    break;
                }
                default:
                {
                    post = TakenPost(out people, out _);
                    var guards = new List<Entity>();
                    for (int i = 0; i < 3; i++) guards.Add(_w.Villager(AtVillage(2 + i, 4), Profession.Guard));
                    Tick(2);
                    Assert.IsTrue(PostRaids.Send(Em, post, guards, stay: true, out string why), why);
                    for (int i = 0; i < 400 && !Em.HasComponent<Travelling>(guards[0]); i++) { Fed(guards); Tick(); }
                    Assert.IsTrue(Em.HasComponent<Travelling>(guards[0]), "na estrada");
                    int3 site = Get(post).Site;
                    post = Load(Save());
                    int relief = 0;
                    using (var q = Em.CreateEntityQuery(typeof(PostRelief)))
                    using (var all = q.ToEntityArray(Allocator.Temp))
                        foreach (Entity v in all)
                        {
                            relief++;
                            PostRelief r = Em.GetComponentData<PostRelief>(v);
                            Assert.IsTrue(r.Site.Equals(site));
                            Assert.IsTrue(r.Stay, "a opção de ficar");
                            Assert.IsTrue(Em.HasComponent<OnJourney>(v), "em viagem");
                        }
                    Assert.AreEqual(3, relief, "o grupo de retomada");
                    break;
                }
            }
        }
    }
}
