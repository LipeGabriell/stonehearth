using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// BASE-3: two settlements 300 blocks apart (the village at the banner, an outpost at the far
    /// end of the test road), each with its own stock. A villager only uses what is in their own.
    /// </summary>
    public class SettlementTests
    {
        TravelWorld _w;
        EntityManager Em => _w.Em;
        Entity _post;

        [SetUp]
        public void SetUp() => _w = new TravelWorld("SettlementTests");

        [TearDown]
        public void TearDown() => _w?.Dispose();

        /// <summary>The village (its kit pile at the banner) and an outpost at the far spot, its ground loaded.</summary>
        void TwoSettlements()
        {
            _w.Village();
            _post = Settlements.Found(Em, _w.FarFeet);
            Assert.AreNotEqual(Entity.Null, _post, "an outpost anchor");
            _w.Tick(160);
        }

        /// <summary>A cell on the road at the outpost, this far across (x) and along (z) from its end.</summary>
        int3 AtPost(int across, int along) => new int3(_w.Banner.x + across, _w.Banner.y, _w.Far.y + along);

        Entity Pile(int3 min, int2 size, params (Item item, int count)[] goods)
        {
            Entity pile = StockpileOps.Create(Em, min, size);
            DynamicBuffer<StockpileSlot> slots = Em.GetBuffer<StockpileSlot>(pile);
            foreach ((Item item, int count) in goods) StockpileOps.Deposit(slots, item, count);
            return pile;
        }

        Entity Resident(int3 feet, Profession profession = Profession.Worker)
        {
            Entity v = _w.Villager(feet, profession);
            Settlements.SetHome(Em, v, _post);
            return v;
        }

        void Fed(Entity v, float food = 1f)
        {
            VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
            n.Food = food;
            n.Energy = 1f;
            Em.SetComponentData(v, n);
        }

        ColonyStock Village => Colony.Stock(Em);
        ColonyStock Post => Settlements.Stock(Em, _post);

        [Test]
        public void OnlyTheVillage_EverythingIsTheVillages()
        {
            _w.Village();
            Entity village = Settlements.Village(Em);
            Assert.AreEqual(village, Colony.Ensure(Em));
            Assert.AreEqual(SettlementKind.Village, Em.GetComponentData<Settlement>(village).Kind);
            Assert.AreEqual(_w.Banner, Em.GetComponentData<Settlement>(village).Centre, "centred on the banner");
            Assert.AreEqual(village, Settlements.Of(Em, (float3)_w.FarFeet), "far away, still the village's");
            Assert.AreEqual(Colony.Stock(Em).Food, Settlements.Stock(Em, village).Food);
            Assert.Greater(Colony.Stock(Em).Food, 0, "the kit's food is counted");
        }

        /// <summary>Acceptance 2: a hungry resident of the outpost eats from the outpost's stock and
        /// never from the village's; with none there, they do not set off for the village.</summary>
        [Test]
        public void AHungryResident_EatsFromTheOutpost_AndNeverGoesToTheVillage()
        {
            TwoSettlements();
            Entity pile = Pile(AtPost(-3, 2), new int2(2, 1), (Item.Bread, 3));
            _w.Tick(2);
            Assert.AreEqual(3, Post.Get(Item.Bread), "the outpost counts its own pile");
            int villageFood = Village.Food;
            Assert.Greater(villageFood, 0);
            Assert.AreEqual(_post, Settlements.Of(Em, (float3)AtPost(0, 0)));
            Assert.AreEqual(Settlements.Village(Em), Settlements.Of(Em, (float3)_w.Banner));

            Entity v = Resident(AtPost(0, 4));
            Fed(v, 0.1f);
            bool ate = false;
            for (int i = 0; i < 600 && !ate; i++)
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Energy = 1f;
                Em.SetComponentData(v, n);
                _w.Tick();
                ate = Em.GetComponentData<VillagerNeeds>(v).Food > 0.3f;
            }
            Assert.IsTrue(ate, "they ate");
            _w.Tick(2);
            Assert.AreEqual(2, Post.Get(Item.Bread), "a bread from the outpost");
            Assert.AreEqual(villageFood, Village.Food, "nothing from the village");

            // Nothing left at the outpost: hungry, they stay there.
            StockpileOps.Withdraw(Em.GetBuffer<StockpileSlot>(pile), Item.Bread, 2);
            _w.Tick(2);
            Assert.AreEqual(0, Post.Food);
            Fed(v, 0.1f);
            for (int i = 0; i < 400; i++)
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Energy = 1f;
                Em.SetComponentData(v, n);
                _w.Tick();
                float3 at = Em.GetComponentData<VillagerBody>(v).Position;
                Assert.Greater(math.distance(at.xz, (float2)_w.Banner.xz), 200f, $"never set off for the village (tick {i})");
            }
            Assert.AreEqual(villageFood, Village.Food, "and took nothing from it");
        }

        /// <summary>Acceptance 3: a wall at the outpost gets its material from the outpost's stock only.</summary>
        [Test]
        public void ABuildingAtTheOutpost_TakesOnlyTheOutpostsMaterial()
        {
            TwoSettlements();
            Pile(AtPost(-3, 2), new int2(2, 1), (Item.Log, 4));
            _w.Tick(2);
            int villageLogs = Village.Get(Item.Log);
            Assert.Greater(villageLogs, 0, "the village has logs too");
            Entity v = Resident(AtPost(0, 4));
            int3 a = AtPost(2, 8);
            Assert.IsTrue(ConstructionApi.SubmitWall(Em, a, a + new int3(0, 0, 3), 1, BlockIds.Planks, out Entity site).Ok);
            bool done = false;
            for (int i = 0; i < 2500 && !done; i++)
            {
                Fed(v);
                _w.Tick();
                done = Em.GetComponentData<ConstructionSite>(site).Status == SiteStatus.Complete;
            }
            Assert.IsTrue(done, "the outpost's resident built it");
            _w.Tick(4);
            Assert.Less(Post.Get(Item.Log) + Em.GetComponentData<Carrying>(v).Count, 4, "with the outpost's logs");
            Assert.AreEqual(villageLogs, Village.Get(Item.Log), "none of the village's");
        }

        /// <summary>Acceptance 4: an order for the outpost, made at the outpost's workbench, uses the outpost's stock.</summary>
        [Test]
        public void AnOrderAtTheOutpostsWorkshop_UsesTheOutpostsStock()
        {
            TwoSettlements();
            Pile(AtPost(-3, 2), new int2(3, 1), (Item.Log, 2));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, PartKind.Workbench, AtPost(3, 6), 0, out _));
            _w.Tick(2);
            int villageLogs = Village.Get(Item.Log);
            int recipe = Recipes.Making(Item.Hoe);
            Assert.AreEqual(2, Recipes.All[recipe].N1, "a hoe takes two logs");
            Entity order = ProductionApi.AddOrder(Em, recipe, OrderMode.Once, 1, settlement: _post);
            Entity v = Resident(AtPost(0, 4), Profession.Carpenter);
            bool made = false;
            for (int i = 0; i < 2500 && !made; i++)
            {
                Fed(v);
                _w.Tick();
                made = Em.GetComponentData<ProductionOrder>(order).Made >= 1;
            }
            Assert.IsTrue(made, "the outpost's carpenter made it");
            for (int i = 0; i < 300 && Post.Get(Item.Hoe) == 0; i++)
            {
                Fed(v);
                _w.Tick();
            }
            Assert.AreEqual(0, Post.Get(Item.Log), "the outpost's two logs");
            Assert.AreEqual(1, Post.Get(Item.Hoe), "the hoe kept at the outpost");
            Assert.AreEqual(villageLogs, Village.Get(Item.Log), "none of the village's");
        }

        /// <summary>Acceptance 5 (the data behind the stock bar): the stock shown follows the camera.</summary>
        [Test]
        public void TheWatchedSettlement_FollowsTheCamera()
        {
            TwoSettlements();
            Pile(AtPost(-3, 2), new int2(1, 1), (Item.Stone, 7));
            _w.Tick(2);
            Entity village = Settlements.Village(Em);
            Assert.AreEqual(village, Settlements.Watched(Em), "the camera at the banner");
            Assert.AreEqual(Village.Get(Item.Stone), Settlements.Stock(Em, Settlements.Watched(Em)).Get(Item.Stone));
            StreamAnchors.SetCamera(Em, _w.Column(_w.Far), 4);
            Assert.AreEqual(_post, Settlements.Watched(Em), "the camera at the outpost");
            Assert.AreEqual(7, Settlements.Stock(Em, Settlements.Watched(Em)).Get(Item.Stone));
            Assert.AreEqual("Posto", Settlements.Name(Em, _post));
            StreamAnchors.SetCamera(Em, _w.Column(_w.Banner.xz + new int2(0, -150)), 4);
            Assert.AreEqual(village, Settlements.Watched(Em), "between the two: the village");
        }

        /// <summary>Acceptance 6: two settlements with different stocks, a resident and an order of
        /// the outpost's, there and back through a save.</summary>
        [Test]
        public void TwoSettlements_SurviveASave()
        {
            TwoSettlements();
            Pile(AtPost(-3, 2), new int2(2, 1), (Item.Stone, 5), (Item.Bread, 3));
            Entity v = Resident(AtPost(0, 4));
            int id = Em.GetComponentData<Villager>(v).Id;
            Entity order = ProductionApi.AddOrder(Em, Recipes.Making(Item.Hoe), OrderMode.Once, 1, settlement: _post);
            ProductionApi.SetPaused(Em, order, true);
            _w.Tick(2);
            ColonyStock village = Village, post = Post;
            Assert.AreEqual(5, post.Get(Item.Stone));
            Assert.AreNotEqual(village.Get(Item.Stone), post.Get(Item.Stone), "different stocks");
            string json = UnityEngine.JsonUtility.ToJson(GameSave.Capture(Em));

            using var other = new TravelWorld("SettlementTestsLoad");
            EntityManager em = other.Em;
            GameSave.RestoreColony(em, UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json));
            using (var q = em.CreateEntityQuery(typeof(Settlement)))
                Assert.AreEqual(2, q.CalculateEntityCount(), "the village and the outpost");
            Entity loadedPost = Settlements.Of(em, (float3)AtPost(0, 0));
            Assert.AreNotEqual(Settlements.Village(em), loadedPost);
            Assert.AreEqual(_w.FarFeet, em.GetComponentData<Settlement>(loadedPost).Centre);
            for (int i = 0; i < ColonyStock.ItemCount; i++)
            {
                Assert.AreEqual(village.Get((Item)i), Colony.Stock(em).Get((Item)i), $"the village's {(Item)i}");
                Assert.AreEqual(post.Get((Item)i), Settlements.Stock(em, loadedPost).Get((Item)i), $"the outpost's {(Item)i}");
            }
            Entity resident = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity e in all) if (em.GetComponentData<Villager>(e).Id == id) resident = e;
            Assert.AreNotEqual(Entity.Null, resident);
            Assert.AreEqual(loadedPost, Settlements.HomeOf(em, resident), "still the outpost's resident");
            int hoes = 0;
            using (var q = em.CreateEntityQuery(typeof(ProductionOrder)))
            using (var orders = q.ToComponentDataArray<ProductionOrder>(Unity.Collections.Allocator.Temp))
                foreach (ProductionOrder o in orders)
                {
                    if (o.Recipe != Recipes.Making(Item.Hoe)) continue;
                    hoes++;
                    Assert.AreEqual(loadedPost, o.Settlement, "the order is still the outpost's");
                }
            Assert.AreEqual(1, hoes);
        }

        /// <summary>H3-5 A ("O que está travando", Gargalos B): the lines go by place (the outpost with
        /// no food and no beds has its own), and a line silenced stays away 3 days, back if still so.</summary>
        [Test]
        public void Bottlenecks_GoByPlace_AndASilencedLineComesBackAfterThreeDays()
        {
            TwoSettlements();
            Resident(AtPost(0, 2));
            Resident(AtPost(1, 2));
            _w.Tick(2);
            var stuck = new Bottlenecks();
            stuck.Refresh(Em, force: true);
            Assert.IsTrue(stuck.Lines.Exists(l => l.Kind == BottleneckKind.NoFood && l.Place == _post), "the outpost has no food");
            Bottleneck beds = stuck.Lines.Find(l => l.Kind == BottleneckKind.NoBed && l.Place == _post);
            Assert.AreEqual("2 sem cama", beds.Title, "two at the outpost without a bed");
            Assert.IsTrue(beds.Grave);
            Assert.IsFalse(stuck.Lines.Exists(l => l.Kind == BottleneckKind.NoFood && l.Place == Settlements.Village(Em)), "the village has its kit's food");
            int all = stuck.Count;
            stuck.Silence(beds.Key);
            Assert.AreEqual(all - 1, stuck.Count, "silenced");
            Entity colony = Colony.Ensure(Em);
            WorldTime time = Em.GetComponentData<WorldTime>(colony);
            time.Seconds += 3.1 * WorldTime.DayLength;
            Em.SetComponentData(colony, time);
            stuck.Refresh(Em, force: true);
            Assert.IsTrue(stuck.Lines.Exists(l => l.Key == beds.Key), "still without beds");
            Assert.IsFalse(stuck.IsSilenced(beds.Key), "and back after 3 days");
        }

        // ------------------------------------------------------------------ lote 6 das lacunas

        /// <summary>M-007: a ordem direta sobre algo de outro lugar é recusada com o motivo (cama, máquina, andar
        /// até a área dele); sobre um posto tomado, diz para retomar. O campo aberto não é de ninguém.</summary>
        [Test]
        public void ADirectOrder_AboutSomethingOfAnotherPlace_IsRefusedWithTheReason()
        {
            TwoSettlements();
            Entity local = _w.Villager(_w.Banner + new int3(1, 0, -2), Profession.Guard), far = Resident(AtPost(0, 2), Profession.Guard);
            int localId = Em.GetComponentData<Villager>(local).Id, farId = Em.GetComponentData<Villager>(far).Id;
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, PartKind.Bed, _w.Banner + new int3(3, 0, -8), 0, out Entity home, built: true, check: false));
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, PartKind.Bed, AtPost(3, 6), 0, out Entity away, built: true, check: false));
            Assert.IsTrue(DirectOrders.GiveBed(Em, home, localId, out string why), why);
            Assert.IsFalse(DirectOrders.GiveBed(Em, away, localId, out why));
            Assert.AreEqual(DirectOrders.Elsewhere, why);
            Assert.AreEqual(localId, Em.GetComponentData<BedOwner>(home).OwnerId, "a cama que tinha continua dele");
            Assert.IsTrue(DirectOrders.GiveBed(Em, away, farId, out why), why);
            Assert.IsTrue(DirectOrders.GiveBed(Em, away, 0, out why), "deixar livre vale sempre");

            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(Em, PartKind.Ballista, AtPost(-3, 14), 0, out Entity ballista, built: true, check: false));
            SiegeEngines.Toggle(Em, ballista, localId);
            Assert.AreEqual(0, SiegeEngines.CrewOf(Em, ballista).Shooter, "quem é da vila não entra na equipe do posto");
            SiegeEngines.Toggle(Em, ballista, farId);
            Assert.AreEqual(farId, SiegeEngines.CrewOf(Em, ballista).Shooter);

            Assert.AreEqual(DirectOrders.Elsewhere, DirectOrders.Refusal(Em, local, AtPost(0, 5), ground: true));
            Assert.AreEqual(DirectOrders.Elsewhere, DirectOrders.Refusal(Em, far, _w.Banner, ground: true));
            Assert.IsNull(DirectOrders.Refusal(Em, far, AtPost(0, 5), ground: true));
            Assert.IsNull(DirectOrders.Refusal(Em, far, _w.Along(150), ground: true), "o campo aberto não é de ninguém");
            Settlements.SetTaken(Em, _post, true);
            StringAssert.StartsWith("os orcs tomaram", DirectOrders.Refusal(Em, local, AtPost(0, 5), ground: true));
        }

        /// <summary>M-008: o jogador marca o ponto de reunião de um posto; o da vila não muda, e os dois voltam com o save. Num posto tomado, não.</summary>
        [Test]
        public void ThePostHasItsOwnRallyPoint_AlsoAfterASave_AndATakenOneHasNone()
        {
            TwoSettlements();
            Entity village = Settlements.Village(Em);
            Assert.AreEqual(_w.FarFeet, Defense.RallyPoint(Em, _post), "sem marcar, o marco");
            int3 there = AtPost(2, 9), here = _w.Banner + new int3(4, 0, -4);
            Assert.IsTrue(Defense.SetRally(Em, there, out Entity place, out string why), why);
            Assert.AreEqual(_post, place);
            Assert.AreEqual(there, Defense.RallyPoint(Em, _post));
            Assert.AreEqual(_w.Banner, Defense.RallyPoint(Em, village), "o da vila continua no estandarte");
            Assert.IsTrue(Defense.SetRally(Em, here, out place, out why), why);
            Assert.AreEqual(village, place);
            Assert.AreEqual(there, Defense.RallyPoint(Em, _post));
            // Um guarda de lá, em alerta, se reúne nele.
            Entity guard = Resident(AtPost(0, 2), Profession.Guard);
            DefenseRules rules = Defense.Rules(Em);
            rules.Alert = true;
            Defense.SetRules(Em, rules);
            for (int i = 0; i < 600 && math.distance(Em.GetComponentData<VillagerBody>(guard).Position.xz, VillagerBody.Centre(there).xz) > 4f; i++) { Fed(guard); _w.Tick(); }
            Assert.LessOrEqual(math.distance(Em.GetComponentData<VillagerBody>(guard).Position.xz, VillagerBody.Centre(there).xz), 4f, "o guarda foi ao ponto marcado");

            string json = UnityEngine.JsonUtility.ToJson(GameSave.Capture(Em));
            using (var other = new TravelWorld("SettlementTestsRally"))
            {
                GameSave.RestoreColony(other.Em, UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json));
                Assert.AreEqual(there, Defense.RallyPoint(other.Em, Settlements.Of(other.Em, (float3)AtPost(0, 0))));
                Assert.AreEqual(here, Defense.RallyPoint(other.Em, Settlements.Village(other.Em)));
            }
            Settlements.SetTaken(Em, _post, true);
            Assert.IsFalse(Defense.SetRally(Em, AtPost(1, 1), out _, out why));
            StringAssert.StartsWith("os orcs tomaram", why);
        }

        /// <summary>M-009: a sobra da tora usada numa obra do posto fica no posto (e vai no save); o bicho é do lugar do cercado, onde quer que ande.</summary>
        [Test]
        public void MaterialCredit_AndTheHerd_BelongToThePlace()
        {
            TwoSettlements();
            Pile(AtPost(-3, 2), new int2(3, 1), (Item.Log, 10));
            Entity v = Resident(AtPost(0, 4), Profession.Carpenter);
            Assert.IsTrue(ConstructionApi.SubmitWall(Em, AtPost(-2, 14), AtPost(2, 14), 1, BlockIds.Planks, out Entity site).Ok);
            for (int i = 0; i < 3000 && Em.GetComponentData<ConstructionSite>(site).Status != SiteStatus.Complete; i++) { Fed(v); _w.Tick(); }
            Assert.AreEqual(SiteStatus.Complete, Em.GetComponentData<ConstructionSite>(site).Status);
            int left = BuildCredit.Of(Em, _post).Get(Item.Log);
            Assert.Greater(left, 0, "a sobra da tora ficou no posto");
            Assert.AreEqual(0, BuildCredit.Of(Em).Get(Item.Log), "a vila não ganhou nada");

            Entity pen = Pens.Create(Em, _w.Banner + new int3(-3, 0, -20), new int2(5, 5), AnimalKind.Cattle);
            Entity ox = Em.CreateEntity(typeof(Animal));
            Em.SetComponentData(ox, new Animal { Kind = AnimalKind.Cattle, Pen = pen, Use = OxUse.Plough, Position = (float3)AtPost(1, 3) });
            Assert.IsTrue(Em.GetComponentData<Animal>(ox).IsOx, "um boi crescido");
            Assert.AreEqual(ox, Ploughing.FreeOx(Em, Settlements.Village(Em)), "da vila, pelo cercado, mesmo andando pelo posto");
            Assert.AreEqual(Entity.Null, Ploughing.FreeOx(Em, _post));

            string json = UnityEngine.JsonUtility.ToJson(GameSave.Capture(Em));
            using var other = new TravelWorld("SettlementTestsCredit");
            GameSave.RestoreColony(other.Em, UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json));
            Assert.AreEqual(left, BuildCredit.Of(other.Em, Settlements.Of(other.Em, (float3)AtPost(0, 0))).Get(Item.Log));
            Assert.AreEqual(0, BuildCredit.Of(other.Em).Get(Item.Log));
        }
    }
}
