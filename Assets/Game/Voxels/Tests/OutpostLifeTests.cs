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
    /// H2-1: the outpost as a small village of its own, 300 blocks from the banner at the far end
    /// of the test road: founded by a group that loads the cart, walks there and raises the
    /// marker; lived in with the ordinary rules; supplied by a cart people load and unload;
    /// abandoned when its people go hungry. The numbers in the comments are the spec's acceptances.
    /// </summary>
    public class OutpostLifeTests
    {
        TravelWorld _w;
        OutpostSystem _posts;
        EntityManager Em => _w.Em;

        [SetUp]
        public void SetUp()
        {
            _w = new TravelWorld("OutpostLifeTests");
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

        /// <summary>The village, with the far spot's region mapped by the cartographer.</summary>
        void Village()
        {
            _w.Village();
            Entity colony = Colony.Ensure(Em);
            DynamicBuffer<KnownRegion> known = Em.HasBuffer<KnownRegion>(colony) ? Em.GetBuffer<KnownRegion>(colony) : Em.AddBuffer<KnownRegion>(colony);
            known.Add(new KnownRegion { Region = Regions.Of(_w.Far) });
            Carts.Make(Em, Carts.ParkingSpot(Em)); // H2-2: a linha do posto ocupa uma carroça da vila
        }

        /// <summary>A cell on the road this far across (x) and along (towards the far end, z) from the banner.</summary>
        int3 AtVillage(int across, int along) => new int3(_w.Banner.x + across, _w.Banner.y, _w.Banner.z - along);

        /// <summary>A cell on the road at the outpost, this far across and back (towards the banner) from its end.</summary>
        int3 AtPost(int across, int back) => new int3(_w.Banner.x + across, _w.Banner.y, _w.Far.y + back);

        Entity Pile(int3 min, int2 size, params (Item item, int count)[] goods)
        {
            Entity pile = StockpileOps.Create(Em, min, size);
            DynamicBuffer<StockpileSlot> slots = Em.GetBuffer<StockpileSlot>(pile);
            foreach ((Item item, int count) in goods) StockpileOps.Deposit(slots, item, count);
            return pile;
        }

        void Fed(Entity v, float food = 1f, float energy = 1f)
        {
            VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
            n.Food = food;
            n.Energy = energy;
            Em.SetComponentData(v, n);
        }

        Outpost Get(Entity post) => Em.GetComponentData<Outpost>(post);
        ColonyStock VillageStock => Colony.Stock(Em);
        ColonyStock PostStock(Entity post) => Settlements.Stock(Em, Get(post).Place);

        /// <summary>A post already founded at the far end (its ground loaded), these many residents
        /// living there and these many villagers at home.</summary>
        Entity Founded(int residents, out List<Entity> people, int atHome = 0)
        {
            Village();
            Entity post = Outposts.FoundForTests(Em, _w.FarFeet, null);
            Assert.AreNotEqual(Entity.Null, post);
            Tick(160);
            people = new List<Entity>();
            for (int i = 0; i < residents; i++)
            {
                Entity v = _w.Villager(AtPost(-2 + i, 5 + i % 2));
                Settlements.SetHome(Em, v, Get(post).Place);
                people.Add(v);
            }
            for (int i = 0; i < atHome; i++) people.Add(_w.Villager(AtVillage(2 + i % 2, 3 + i)));
            return post;
        }

        /// <summary>Where things stand, for a failing assertion.</summary>
        string State(Entity post, List<Entity> people)
        {
            Outpost p = Get(post);
            var text = new System.Text.StringBuilder($"post {p.Phase} raise {p.Raise:0.0} blocked {p.SiteBlocked} site {p.Site} cart {p.Leg}/{p.CartAt} at {p.CartCell} progress {p.Progress:0.0} road {Em.GetBuffer<OutpostRoad>(post).Length}");
            foreach (Entity v in people)
            {
                if (!Em.Exists(v)) { text.Append(" | gone"); continue; }
                VillagerTask t = Em.GetComponentData<VillagerTask>(v);
                text.Append($" | {Em.GetComponentData<VillagerBody>(v).Feet} journey {Em.HasComponent<OnJourney>(v)} road {Em.HasComponent<Travelling>(v)} task {t.Kind}/{t.Step} '{Em.GetComponentData<VillagerStatus>(v).Text}'");
            }
            return text.ToString();
        }

        bool HasThought(Entity v, ThoughtKind kind)
        {
            foreach (Thought t in Em.GetBuffer<Thought>(v, true)) if (t.Kind == kind) return true;
            return false;
        }

        // ------------------------------------------------------------------ founding

        /// <summary>Acceptance 1 (and 9, with the group on the way): founding 300 blocks off, the group
        /// loads the cart at the gate, walks there with it, raises the marker, and the post's stock
        /// is exactly what was loaded (taken from the village's, once). A save half way resumes.</summary>
        [Test]
        public void FoundingFar_TheGroupLoadsGoesAndRaisesTheMarker_AndThePostHasExactlyTheLoad_AlsoAfterASaveOnTheWay()
        {
            Village();
            Pile(AtVillage(-3, 10), new int2(2, 2), (Item.Log, 20), (Item.Bread, 30));
            var group = new List<Entity> { _w.Villager(AtVillage(2, 3)), _w.Villager(AtVillage(1, 5)), _w.Villager(AtVillage(3, 6)) };
            Tick(4);
            int logs = VillageStock.Get(Item.Log), bread = VillageStock.Get(Item.Bread);
            var load = new List<(Item, int)> { (Item.Log, 12), (Item.Bread, 15) };
            Assert.IsNull(Outposts.LoadBlocked(Em, group.Count, load));
            Assert.IsTrue(Outposts.Plan(Em, _w.FarFeet, group, load, out Entity post, out string why), why);
            Assert.AreEqual(OutpostPhase.Loading, Get(post).Phase);

            // Loaded by hand at the gate, then off with the group at the cart's pace.
            for (int i = 0; i < 1500 && Get(post).Phase == OutpostPhase.Loading; i++)
            {
                foreach (Entity v in group) Fed(v);
                Tick();
            }
            Assert.AreEqual(OutpostPhase.Travelling, Get(post).Phase, "the group set off: " + State(post, group));
            int carted = 0;
            foreach (OutpostCargo c in Em.GetBuffer<OutpostCargo>(post)) carted += c.Count;
            Assert.AreEqual(27, carted, "the whole load in the cart");
            for (int i = 0; i < 1200 && Get(post).Progress < 60f; i++)
            {
                foreach (Entity v in group) Fed(v);
                Tick();
            }
            Assert.Greater(Get(post).Progress, 60f, "the cart on its way");
            foreach (Entity v in group) Assert.IsTrue(Em.HasComponent<OnJourney>(v), "the founders on the road");

            // Saved on the way, loaded in another world: the group and the cart go on from there.
            float progress = Get(post).Progress;
            string json = UnityEngine.JsonUtility.ToJson(GameSave.Capture(Em));
            _w.Dispose();
            _w = new TravelWorld("OutpostLifeTestsLoad");
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
            GameSave.RestoreColony(Em, UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json));
            StreamAnchors.SetCamera(Em, _w.Column(_w.Banner.xz), 4);
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f }); // the test's clock, not the saved one
            List<Entity> loaded = Outposts.All(Em);
            Assert.AreEqual(1, loaded.Count);
            post = loaded[0];
            Assert.AreEqual(OutpostPhase.Travelling, Get(post).Phase);
            Assert.AreEqual(progress, Get(post).Progress, 0.001f);
            Assert.AreEqual(3, Em.GetBuffer<OutpostFounder>(post).Length, "the founders, by id");
            carted = 0;
            foreach (OutpostCargo c in Em.GetBuffer<OutpostCargo>(post)) carted += c.Count;
            Assert.AreEqual(27, carted, "the load, item by item");
            group.Clear();
            foreach (OutpostFounder f in Em.GetBuffer<OutpostFounder>(post)) group.Add(f.Villager);
            foreach (Entity v in group) Assert.IsTrue(Em.HasComponent<OnJourney>(v), "still on the road");

            // There: the marker raised (a founder's work), the post founded, the cart unloaded.
            bool done = false;
            for (int i = 0; i < 4000 && !done; i++)
            {
                foreach (Entity v in group) Fed(v);
                Tick();
                Outpost p = Get(post);
                done = p.Phase == OutpostPhase.Founded && PostStock(post).Get(Item.Log) == 12 && PostStock(post).Get(Item.Bread) == 15;
            }
            Assert.AreEqual(OutpostPhase.Founded, Get(post).Phase, "the marker raised: " + State(post, group));
            Assert.AreEqual(12, PostStock(post).Get(Item.Log), "the logs, all of them");
            Assert.AreEqual(15, PostStock(post).Get(Item.Bread), "the bread, all of it");
            Assert.AreEqual(logs - 12, VillageStock.Get(Item.Log), "out of the village's, once");
            Assert.AreEqual(bread - 15, VillageStock.Get(Item.Bread));
            foreach (Entity v in group) Assert.AreEqual(Get(post).Place, Settlements.HomeOf(Em, v), "the founders live there");
        }

        // ------------------------------------------------------------------ living there

        /// <summary>Acceptance 2: with no order, residents eat from the post's stock and sleep there,
        /// their needs moving as anyone's.</summary>
        [Test]
        public void Residents_EatAndSleepAtThePost_WithNoOrder()
        {
            Entity post = Founded(2, out List<Entity> people);
            Pile(AtPost(-3, 2), new int2(2, 1), (Item.Bread, 10));
            Tick(2);
            int bread = PostStock(post).Get(Item.Bread);
            int villageFood = VillageStock.Food;
            Fed(people[0], food: 0.2f);
            Fed(people[1], energy: 0.1f);
            bool ate = false, slept = false;
            for (int i = 0; i < 2400 && !(ate && slept); i++)
            {
                Tick();
                ate |= Em.GetComponentData<VillagerNeeds>(people[0]).Food > 0.5f;
                slept |= Em.GetComponentData<VillagerNeeds>(people[1]).Energy > 0.5f;
                foreach (Entity v in people)
                    Assert.Greater(math.distance(Em.GetComponentData<VillagerBody>(v).Position.xz, (float2)_w.Banner.xz), 200f, "they stay at the post");
            }
            Assert.IsTrue(ate, "the hungry one ate");
            Assert.IsTrue(slept, "the tired one slept");
            Tick(4);
            Assert.Less(PostStock(post).Get(Item.Bread), bread, "from the post's bread");
            Assert.AreEqual(villageFood, VillageStock.Food, "nothing of the village's");
        }

        /// <summary>Acceptance 3: a building planned at the post is built by its residents with the post's material.</summary>
        [Test]
        public void ABuildingAtThePost_IsBuiltByItsResidents_WithThePostsMaterial()
        {
            Entity post = Founded(1, out List<Entity> people);
            Outposts.SetFoodPerResident(Em, post, 0);
            Pile(AtPost(-3, 2), new int2(2, 1), (Item.Log, 4));
            Tick(2);
            int villageLogs = VillageStock.Get(Item.Log);
            int3 a = AtPost(2, 9);
            Assert.IsTrue(ConstructionApi.SubmitWall(Em, a, a + new int3(0, 0, 3), 1, BlockIds.Planks, out Entity site).Ok);
            bool done = false;
            for (int i = 0; i < 2500 && !done; i++)
            {
                Fed(people[0]);
                Tick();
                done = Em.GetComponentData<ConstructionSite>(site).Status == SiteStatus.Complete;
            }
            Assert.IsTrue(done, "built by the resident: " + State(post, people));
            Assert.AreEqual(villageLogs, VillageStock.Get(Item.Log), "none of the village's logs");
        }

        /// <summary>Acceptance 4: stone got at the post goes into the post's stock; the cart brings it
        /// home (loaded and unloaded by people) and it is in the village's stock once.</summary>
        [Test]
        public void StoneAtThePost_TheCartBringsIt_AndItIsInTheVillagesStockOnce()
        {
            Entity post = Founded(2, out List<Entity> people, atHome: 1);
            Outposts.SetFoodPerResident(Em, post, 0);
            Outposts.SetTool(Em, post, Item.Pickaxe, false);
            Outposts.SetTool(Em, post, Item.Axe, false);
            Pile(AtPost(-3, 2), new int2(3, 1));
            Pile(AtVillage(-3, 10), new int2(2, 2), (Item.Bread, 20));
            Tick(2);
            // What digging there leaves: stone on the ground in the post's area (whose it is goes by
            // the spot, BASE-3); the residents carry it to the post's pile.
            StockpileOps.Drop(Em, Item.Stone, 3, AtPost(3, 9));
            int stone = VillageStock.Get(Item.Stone);
            for (int i = 0; i < 2500 && PostStock(post).Get(Item.Stone) < 3; i++)
            {
                foreach (Entity v in people) Fed(v);
                Tick();
            }
            Assert.AreEqual(3, PostStock(post).Get(Item.Stone), "dug into the post's pile: " + State(post, people));

            // Food is wanted at the post: the cart goes, and comes back with the stone.
            Outposts.SetFoodPerResident(Em, post, 2);
            for (int i = 0; i < 6000 && VillageStock.Get(Item.Stone) < stone + 3; i++)
            {
                foreach (Entity v in people) Fed(v);
                Tick();
            }
            Assert.AreEqual(stone + 3, VillageStock.Get(Item.Stone), "the stone is home: " + State(post, people));
            Assert.AreEqual(0, PostStock(post).Get(Item.Stone));
            Assert.Greater(PostStock(post).Food, 0, "and the food went there");
            for (int i = 0; i < 400; i++)
            {
                foreach (Entity v in people) Fed(v);
                Tick();
            }
            Assert.AreEqual(stone + 3, VillageStock.Get(Item.Stone), "once");
        }

        /// <summary>Acceptance 5: with the default food rule, a post of four gets food before it runs out.</summary>
        [Test]
        public void TheDefaultFoodRule_FeedsAPostOfFour_BeforeItRunsOut()
        {
            Entity post = Founded(4, out List<Entity> people, atHome: 1);
            Pile(AtVillage(-3, 10), new int2(2, 2), (Item.Bread, 40));
            Pile(AtPost(-3, 2), new int2(2, 2));
            foreach (Entity v in people) Fed(v, food: 0.7f);
            Tick(2);
            Assert.AreEqual(0, PostStock(post).Food);
            for (int i = 0; i < 3000 && PostStock(post).Food == 0; i++) Tick();
            Assert.Greater(PostStock(post).Food, 0, "food arrived: " + State(post, people));
            for (int i = 0; i < 4; i++)
                Assert.AreEqual(Get(post).Place, Settlements.HomeOf(Em, people[i]), "nobody left hungry");
            Assert.AreEqual(OutpostPhase.Founded, Get(post).Phase);
        }

        /// <summary>Acceptance 6: no supply, the post goes hungry, its people walk home (marked by it)
        /// and it is abandoned; what was built stays, in an area that is nobody's.</summary>
        [Test]
        public void WithoutSupply_ThePostStarves_ItsPeopleWalkHome_AndItIsAbandoned_TheBuildingsStay()
        {
            Entity post = Founded(2, out List<Entity> people);
            Outposts.SetFoodPerResident(Em, post, 0);
            Outposts.SetTool(Em, post, Item.Pickaxe, false);
            Outposts.SetTool(Em, post, Item.Axe, false);
            int3 wall = AtPost(3, 9);
            VoxelWorldBootstrap.RequestEdit(Em, wall, BlockIds.Planks);
            Tick(2);
            Entity place = Get(post).Place;
            foreach (Entity v in people) Fed(v, food: 0.12f);
            int log = ColonyLog.Count(Em);
            Tick(4);
            Assert.AreEqual(OutpostPhase.Ruin, Get(post).Phase, "nobody left: abandoned");
            Assert.AreEqual(place, Settlements.Of(Em, (float3)wall), "the area is the ruin's: nobody's");
            foreach (Entity v in people) Assert.IsTrue(Em.HasComponent<OnJourney>(v), "walking home");
            bool home = false;
            for (int i = 0; i < 3000 && !home; i++)
            {
                foreach (Entity v in people)
                {
                    VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                    n.Energy = 1f;
                    Em.SetComponentData(v, n);
                }
                Tick();
                home = people.TrueForAll(v => !Em.HasComponent<OnJourney>(v) && Settlements.HomeOf(Em, v) == Settlements.Village(Em));
            }
            Assert.IsTrue(home, "both live in the village again: " + State(post, people));
            Assert.AreEqual(SettlementKind.Ruin, Em.GetComponentData<Settlement>(place).Kind, "a ruin once they left it");
            Assert.AreEqual(0, _w.CountAnchors(AnchorKind.Outpost), "no ground kept loaded there");
            foreach (Entity v in people)
            {
                Assert.IsTrue(Marks.Has(Em.GetComponentData<Villager>(v), VillagerMark.HungerHardened), "Calejado de fome");
                Assert.IsTrue(HasThought(v, ThoughtKind.StarvedAtPost), "Passou fome no posto");
                Assert.IsFalse(Marks.MayBeSentTo(Em, v, place), "never sent back there");
            }
            using var q = Em.CreateEntityQuery(typeof(VoxelWorldState));
            VoxelWorldState state = q.GetSingleton<VoxelWorldState>();
            int3 size = _w.Config.SubchunkSize;
            int3 sub = VoxelMath.WorldToSubchunk(wall, size);
            Assert.IsTrue(state.Deltas.TryGetValue(new VoxelDeltaKey(sub, VoxelMath.LocalIndex(wall - sub * size, size)), out ushort block));
            Assert.AreEqual(BlockIds.Planks, block, "the building stays");
        }

        /// <summary>Acceptance 7: a lookout on watch at the post sees an orc band passing within 60
        /// blocks, and the village is warned.</summary>
        [Test]
        public void ALookoutAtThePost_SeesAnOrcBandPassing_AndWarnsTheVillage()
        {
            Entity post = Founded(1, out List<Entity> people);
            Entity colony = Colony.Ensure(Em);
            if (Em.HasComponent<RaidWarning>(colony)) Em.RemoveComponent<RaidWarning>(colony);
            Entity archer = people[0];
            Villager a = Em.GetComponentData<Villager>(archer);
            a.Profession = Profession.Archer;
            Em.SetComponentData(archer, a);
            int3 watch = Em.GetComponentData<VillagerBody>(archer).Feet;
            Em.SetComponentData(archer, new VillagerTask { Kind = TaskKind.Lookout, Step = 2, Target = watch, Timer = 1000f });
            Assert.IsTrue(Lookouts.OnWatch(Em, archer, out _));

            var band = new List<Entity>();
            for (int i = 0; i < 3; i++) band.Add(_w.Raids.Spawn(_w.Along(250 + i), RaiderKind.Raider));
            Assert.IsTrue(Travel.Send(Em, band, _w.Banner, TravelFaction.Orcs, "a vila", TravelErrand.Raid, out Entity group, out string why), why);
            Assert.AreNotEqual(Entity.Null, group);
            _w.SetNow(_w.Now + 1.0);
            _posts.Update();
            Assert.IsTrue(Em.HasComponent<RaidWarning>(colony), "the village is warned");
            Assert.Greater(Em.GetComponentData<RaidWarning>(colony).ArriveAt, _w.Now, "with when they will be there");
            Assert.AreEqual(3, Em.GetComponentData<RaidWarning>(colony).Strength);
        }

        /// <summary>Acceptance 8: one sent to the post and one called back both travel, and each one's home changes on arrival.</summary>
        [Test]
        public void SendingOneAndCallingAnother_BothTravel_AndChangeHomeOnArrival()
        {
            Entity post = Founded(2, out List<Entity> people, atHome: 1);
            Entity place = Get(post).Place;
            Entity back = people[0], going = people[2];
            Assert.AreEqual(Settlements.Village(Em), Settlements.HomeOf(Em, going));
            Assert.IsTrue(Outposts.Send(Em, post, going, out string why), why);
            Assert.IsTrue(Outposts.Recall(Em, post, back, out why), why);
            Assert.IsNotNull(Outposts.RecallBlocked(Em, post, people[1]), "the last one stays (abandon instead)");
            Tick(2);
            bool done = false;
            for (int i = 0; i < 3000 && !done; i++)
            {
                foreach (Entity v in people) Fed(v);
                Tick();
                done = Settlements.HomeOf(Em, going) == place && Settlements.HomeOf(Em, back) == Settlements.Village(Em);
            }
            Assert.IsTrue(done, "both got there: " + State(post, people));
            Assert.Greater(math.distance(Em.GetComponentData<VillagerBody>(going).Position.xz, (float2)_w.Banner.xz), 200f, "walked to the post");
            Assert.Less(math.distance(Em.GetComponentData<VillagerBody>(back).Position.xz, (float2)_w.Banner.xz), 100f, "walked home");
            Assert.AreEqual(0, Em.GetBuffer<OutpostTraveller>(post).Length);
        }

        // ------------------------------------------------------------------ saves

        string Save() => UnityEngine.JsonUtility.ToJson(GameSave.Capture(Em));

        Entity Load(string json)
        {
            _w.Dispose();
            _w = new TravelWorld("OutpostLifeTestsLoad");
            _posts = _w.World.CreateSystemManaged<OutpostSystem>();
            GameSave.RestoreColony(Em, UnityEngine.JsonUtility.FromJson<GameSave.ColonyDto>(json));
            StreamAnchors.SetCamera(Em, _w.Column(_w.Banner.xz), 4);
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            List<Entity> all = Outposts.All(Em);
            Assert.AreEqual(1, all.Count);
            return all[0];
        }

        /// <summary>Acceptance 9: the cart in each phase (loading, on the road, unloading) with its
        /// load item by item, the rules, a post with no food, and a ruin, there and back through a save.</summary>
        [TestCase(CartLeg.Loading)]
        [TestCase(CartLeg.Going)]
        [TestCase(CartLeg.Unloading)]
        public void TheCartInEachPhase_AndAHungryPost_SurviveASave(CartLeg leg)
        {
            Entity post = Founded(2, out List<Entity> people);
            Outposts.SetFoodPerResident(Em, post, 7);
            Outposts.SetTool(Em, post, Item.Axe, false);
            Outposts.SetRule(Em, post, Item.Stone, 10, false);
            Outposts.SetRule(Em, post, Item.IronOre, 0, true);
            Outposts.Rename(Em, post, "Toca Funda");
            Tick(2);
            Em.GetBuffer<OutpostCargo>(post).Clear();
            Em.GetBuffer<OutpostManifest>(post).Clear();
            Em.GetBuffer<OutpostRoad>(post).Clear();
            Outpost p = Get(post);
            p.Leg = leg;
            p.CartAt = leg == CartLeg.Loading ? CartEnd.Village : CartEnd.Post;
            p.Hungry = true;
            p.LegSince = _w.Now;
            p.Progress = leg == CartLeg.Going ? 1.5f : 0f;
            p.Trip = (byte)(leg == CartLeg.Going ? 1 : 0);
            p.LastTravel = _w.Now;
            p.NextRoute = _w.Now + 1000;
            Em.SetComponentData(post, p);
            Em.GetBuffer<OutpostCargo>(post).Add(new OutpostCargo { Item = Item.Bread, Count = 9 });
            Em.GetBuffer<OutpostCargo>(post).Add(new OutpostCargo { Item = Item.Pickaxe, Count = 1 });
            if (leg == CartLeg.Loading) Em.GetBuffer<OutpostManifest>(post).Add(new OutpostManifest { Item = Item.Bread, Count = 4 });
            if (leg == CartLeg.Going)
                for (int i = 0; i < 4; i++) Em.GetBuffer<OutpostRoad>(post).Add(new OutpostRoad { Cell = AtVillage(0, 10 + i) });
            int3 site = p.Site;

            post = Load(Save());
            Outpost l = Get(post);
            Assert.AreEqual(OutpostPhase.Founded, l.Phase);
            Assert.AreEqual(leg, l.Leg);
            Assert.AreEqual(p.CartAt, l.CartAt);
            Assert.AreEqual(p.CartCell, l.CartCell);
            Assert.AreEqual(p.Progress, l.Progress, 0.001f);
            Assert.IsTrue(l.Hungry, "the post with no food");
            Assert.AreEqual(7, l.FoodPerResident);
            Assert.IsFalse(l.BringAxe);
            Assert.AreEqual("Toca Funda", Outposts.Name(Em, post));
            Assert.AreEqual(10, Outposts.RuleFor(Em, post, Item.Stone).Keep);
            Assert.IsTrue(Outposts.RuleFor(Em, post, Item.IronOre).NoBring);
            var cargo = Em.GetBuffer<OutpostCargo>(post);
            Assert.AreEqual(2, cargo.Length);
            Assert.AreEqual(Item.Bread, cargo[0].Item);
            Assert.AreEqual(9, cargo[0].Count);
            Assert.AreEqual(leg == CartLeg.Loading ? 1 : 0, Em.GetBuffer<OutpostManifest>(post).Length);
            Assert.AreEqual(leg == CartLeg.Going ? 4 : 0, Em.GetBuffer<OutpostRoad>(post).Length);
            Assert.AreEqual(l.Place, Settlements.Of(Em, (float3)site), "the settlement it is");
            Assert.AreEqual(2, Outposts.Residents(Em, post).Count, "its residents, by home");
        }

        /// <summary>Acceptance 9: a ruin there and back: the fallen marker, the area nobody's, no anchor.</summary>
        [Test]
        public void ARuin_SurvivesASave()
        {
            Entity post = Founded(1, out List<Entity> people);
            Outposts.Abandon(Em, post);
            Assert.AreEqual(OutpostPhase.Ruin, Get(post).Phase);
            for (int i = 0; i < 600 && Em.GetComponentData<Settlement>(Get(post).Place).Kind != SettlementKind.Ruin; i++)
            {
                Fed(people[0]);
                Tick();
            }
            Assert.AreEqual(SettlementKind.Ruin, Em.GetComponentData<Settlement>(Get(post).Place).Kind, "a ruin once the resident is on the road");
            int3 site = Get(post).Site;
            post = Load(Save());
            Outpost l = Get(post);
            Assert.AreEqual(OutpostPhase.Ruin, l.Phase);
            Assert.AreNotEqual(Entity.Null, l.Place);
            Assert.AreEqual(SettlementKind.Ruin, Em.GetComponentData<Settlement>(l.Place).Kind);
            Assert.AreEqual(l.Place, Settlements.Of(Em, (float3)site));
            Assert.AreEqual(0, _w.CountAnchors(AnchorKind.Outpost), "a ruin keeps no ground loaded");
            Assert.AreEqual(0, Outposts.StandingCount(Em), "it does not count against the limit");
            Assert.AreEqual("Ruína de " + Outposts.Name(Em, post), Settlements.Name(Em, l.Place));
        }

        /// <summary>Todos os moradores, alimentados e descansados (as viagens são longas).</summary>
        void FeedAll()
        {
            using var q = Em.CreateEntityQuery(ComponentType.ReadOnly<Villager>(), ComponentType.ReadOnly<VillagerNeeds>());
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all) Fed(v);
        }

        /// <summary>
        /// F-016 (22/12): o posto vira ruína com carga nas pilhas, e o jogador escolhe. A decisão
        /// espera (e vai e volta no save); "Ignorar" deixa tudo lá; mudando de ideia, "Buscar" manda
        /// um morador da vila com a carroça, que carrega lá (das pilhas da ruína) e traz tudo de volta,
        /// também depois de um save com a carroça a caminho.
        /// </summary>
        [Test]
        public void ARuinWithLeftovers_AsksToFetchOrIgnore_AndFetchingBringsItAllHome_AlsoAfterASave()
        {
            Entity post = Founded(1, out List<Entity> people, atHome: 2);
            Outposts.SetFoodPerResident(Em, post, 0);
            Outposts.SetTool(Em, post, Item.Pickaxe, false);
            Outposts.SetTool(Em, post, Item.Axe, false);
            Pile(AtPost(-3, 2), new int2(2, 1), (Item.Stone, 10), (Item.Log, 6));
            Tick(2);
            Outposts.Abandon(Em, post);
            for (int i = 0; i < 3000 && !(Get(post).Leftovers == RuinChoice.Asked && Get(post).CartRetired); i++) { FeedAll(); Tick(); }
            Assert.AreEqual(RuinChoice.Asked, Get(post).Leftovers, "a decisão espera: " + State(post, people));
            Assert.IsTrue(Get(post).CartRetired, "a carroça da linha voltou e ficou livre");
            var left = Outposts.RuinLeft(Em, post);
            Assert.AreEqual(2, left.Count, "o que sobrou, por item");
            Assert.AreEqual(Item.Stone, left[0].Item);
            Assert.AreEqual(10, left[0].Count);
            Assert.Greater(Outposts.RuinTripHours(Em, post), 0f, "a viagem, em horas");

            // A decisão pendente vai e volta no save.
            post = Load(Save());
            Assert.AreEqual(RuinChoice.Asked, Get(post).Leftovers);
            Assert.AreEqual(OutpostPhase.Ruin, Get(post).Phase);

            // Ignorar: o que ficou, fica (e a carroça não sai).
            Outposts.IgnoreRuin(Em, post);
            for (int i = 0; i < 40; i++) { FeedAll(); Tick(); }
            Assert.AreEqual(RuinChoice.Ignore, Get(post).Leftovers);
            Assert.IsTrue(Get(post).CartRetired, "ninguém foi");
            Assert.AreEqual(10, Outposts.RuinLeft(Em, post)[0].Count, "tudo lá");

            // O estoque da vila depois de guardado o que estava no chão desde o começo.
            for (int i = 0; i < 400; i++) { FeedAll(); Tick(); }
            int stone = VillageStock.Get(Item.Stone), logs = VillageStock.Get(Item.Log);

            // Mudou de ideia: Buscar. Um morador da vila leva a carroça.
            Assert.IsNull(Outposts.FetchBlocked(Em, post));
            Assert.IsTrue(Outposts.FetchRuin(Em, post, out string why), why);
            Assert.AreEqual(RuinChoice.Fetch, Get(post).Leftovers);
            for (int i = 0; i < 2000 && !(Get(post).Fetcher != Entity.Null && Get(post).Progress > 20f); i++) { FeedAll(); Tick(); }
            Entity fetcher = Get(post).Fetcher;
            Assert.AreNotEqual(Entity.Null, fetcher, "alguém foi com a carroça: " + State(post, people));
            Entity homeOf = Em.HasComponent<Home>(fetcher) ? Em.GetComponentData<Home>(fetcher).Settlement : Entity.Null;
            Assert.IsTrue(homeOf == Entity.Null || homeOf == Settlements.Village(Em), "um morador da vila");
            Assert.IsTrue(Em.HasComponent<OnJourney>(fetcher), "na estrada, com a carroça");
            int fetcherId = Em.GetComponentData<Villager>(fetcher).Id;

            // Salvo com a carroça a caminho da ruína: continua de onde estava.
            post = Load(Save());
            Outpost l = Get(post);
            Assert.AreEqual(RuinChoice.Fetch, l.Leftovers);
            Assert.AreEqual(CartEnd.Post, l.CartAt);
            Assert.AreEqual(CartLeg.Going, l.Leg);
            Assert.AreNotEqual(Entity.Null, l.Fetcher, "quem foi, pelo número");
            Assert.AreEqual(fetcherId, Em.GetComponentData<Villager>(l.Fetcher).Id);

            bool home = false;
            for (int i = 0; i < 12000 && !home; i++)
            {
                FeedAll();
                Tick();
                home = VillageStock.Get(Item.Stone) == stone + 10 && VillageStock.Get(Item.Log) == logs + 6;
            }
            Assert.IsTrue(home, $"tudo em casa (pedra {VillageStock.Get(Item.Stone)}/{stone + 10}, toras {VillageStock.Get(Item.Log)}/{logs + 6}): " + State(post, new List<Entity> { Get(post).Fetcher }));
            Assert.AreEqual(0, Outposts.RuinLeft(Em, post).Count, "nada sobrou lá");
            for (int i = 0; i < 400 && !Get(post).CartRetired; i++) { FeedAll(); Tick(); }
            Assert.AreEqual(RuinChoice.None, Get(post).Leftovers, "a decisão acabou");
            Assert.IsTrue(Get(post).CartRetired, "a carroça livre de novo");
        }

        // ------------------------------------------------------------------ rules at the edges

        /// <summary>Where a marker may go, and why not, and what a founding load needs.</summary>
        [Test]
        public void TheMarker_NeedsAMappedRegionDistanceAndARoad_AndTheLoadItsMinimum()
        {
            _w.Village();
            Assert.IsFalse(Outposts.CanPlace(Em, _w.FarFeet, out string why));
            Assert.AreEqual("região não mapeada", why);
            Entity colony = Colony.Ensure(Em);
            DynamicBuffer<KnownRegion> known = Em.HasBuffer<KnownRegion>(colony) ? Em.GetBuffer<KnownRegion>(colony) : Em.AddBuffer<KnownRegion>(colony);
            known.Add(new KnownRegion { Region = Regions.Of(_w.Far) });
            Em.GetBuffer<KnownRegion>(colony).Add(new KnownRegion { Region = Regions.Of(_w.Along(100).xz) });
            Assert.IsFalse(Outposts.CanPlace(Em, _w.Along(100), out why));
            Assert.AreEqual("perto demais da vila", why);
            Assert.IsTrue(Outposts.CanPlace(Em, _w.FarFeet, out why), why);
            Assert.AreEqual($"faltam 2 toras na carga", Outposts.LoadBlocked(Em, 2, new List<(Item, int)> { (Item.Log, 10), (Item.Bread, 10) }));
            Assert.AreEqual("faltam 5 de comida na carga", Outposts.LoadBlocked(Em, 3, new List<(Item, int)> { (Item.Log, 12), (Item.Bread, 10) }));
            StringAssert.StartsWith("o grupo tem de", Outposts.LoadBlocked(Em, 1, new List<(Item, int)> { (Item.Log, 12), (Item.Bread, 10) }));
            Assert.AreEqual(1, Outposts.Stacks(OutpostRules.StackSize));
            Assert.AreEqual(2, Outposts.Stacks(OutpostRules.StackSize + 1));
        }

        /// <summary>
        /// M-002: o posto abandonado com gente a caminho. Quem ia morar lá e o reforço dão meia-volta, chegam
        /// à vila e continuam dela, livres para outra ordem.
        /// </summary>
        [Test]
        public void ThePostAbandoned_WithPeopleOnTheRoad_TheyTurnBackAndStayOfTheVillage()
        {
            Entity post = Founded(1, out List<Entity> people);
            Entity mover = _w.Villager(_w.Banner + new int3(1, 0, -2), Profession.Worker, 71);
            Entity guard = _w.Villager(_w.Banner + new int3(2, 0, -2), Profession.Guard, 72);
            Assert.IsTrue(Outposts.Send(Em, post, mover, out string why), why);
            Assert.IsTrue(PostRaids.Send(Em, post, new List<Entity> { guard }, false, out why), why);
            bool Far(Entity v) => Em.HasComponent<Travelling>(v) && Travel.InGroup(Em, v, out Entity g, out _) && Travel.Fraction(Em, g) > 0.4f;
            for (int i = 0; i < 4000 && !(Far(mover) && Far(guard)); i++) { Fed(mover); Fed(guard); Fed(people[0]); Tick(); }
            Assert.IsTrue(Far(mover) && Far(guard), "os dois no meio da estrada");
            Outposts.Abandon(Em, post);
            for (int i = 0; i < 40; i++) { Fed(mover); Fed(guard); Fed(people[0]); Tick(); }
            foreach (Entity v in new[] { mover, guard })
            {
                Assert.IsTrue(Travel.InGroup(Em, v, out _, out TravelGroup t), "ainda na estrada");
                Assert.IsTrue(t.Homeward, "deu meia-volta");
            }
            for (int i = 0; i < 6000 && (Em.HasComponent<OnJourney>(mover) || Em.HasComponent<OnJourney>(guard)); i++) { Fed(mover); Fed(guard); Fed(people[0]); Tick(); }
            Entity village = Settlements.Village(Em);
            foreach (Entity v in new[] { mover, guard })
            {
                Assert.AreEqual(village, Settlements.Of(Em, Em.GetComponentData<VillagerBody>(v).Position), "de volta à vila");
                Assert.AreEqual(village, Settlements.HomeOf(Em, v), "e dela");
            }
            Assert.IsFalse(Em.HasComponent<PostRelief>(guard), "o reforço acabou");
        }
    }
}
