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
    /// A world of real terrain where the anchors decide what is loaded (BASE-1) and groups travel
    /// the road between live areas without loading it (BASE-2).
    /// </summary>
    public sealed class TravelWorld : System.IDisposable
    {
        public readonly World World;
        public EntityManager Em => World.EntityManager;
        public readonly StreamAnchorSystem Anchors;
        public readonly TravelSystem Travel;
        public RaidSystem Raids;
        readonly SystemHandle _streaming, _edit;
        readonly SystemBase _construction, _stock, _villagers, _mechanics;
        public VoxelWorldConfig Config;
        public TerrainContext Context;
        public int3 Banner;
        public int2 Far;
        /// <summary>The road on foot from the banner to the far spot (open land, nearly straight).</summary>
        public readonly List<int3> Path = new List<int3>();
        /// <summary>Where someone stands at the far spot (the road's end).</summary>
        public int3 FarFeet => Path[Path.Count - 1];
        public const float Dt = 0.25f;

        public TravelWorld(string name)
        {
            World = new World(name);
            World.CreateSystem<BlockRegistrySystem>();
            Anchors = World.CreateSystemManaged<StreamAnchorSystem>();
            _streaming = World.CreateSystem<SubchunkStreamingSystem>();
            _construction = World.CreateSystemManaged<ConstructionSystem>();
            _stock = World.CreateSystemManaged<StockSystem>();
            _villagers = World.CreateSystemManaged<VillagerSystem>();
            Travel = World.CreateSystemManaged<TravelSystem>();
            _edit = World.CreateSystem<VoxelEditSystem>();
            _mechanics = World.CreateSystemManaged<MechanicsSystem>();

            Config = VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(Em, Config);
            Context = VoxelWorldBootstrap.TerrainContextOf(Em);
            LayRoad(300);
            Colony.Ensure(Em);
            Colony.SetClock(Em, new ColonyClock { FixedDeltaTime = Dt, TimeScale = 1f });
        }

        /// <summary>A village (no settlers) at the banner, its ground loaded, the orcs at peace (no camp, no raids).</summary>
        public void Village(int view = 4)
        {
            StreamAnchors.SetCamera(Em, Column(Banner.xz), view);
            Tick(60);
            ColonySetup.StartColony(Em, Banner, 7, villagers: 0);
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Peaceful });
            Raids = World.CreateSystemManaged<RaidSystem>();
            Tick(20);
        }

        /// <summary>Half the width of the old road laid for the tests.</summary>
        public const int RoadHalfWidth = 4;

        /// <summary>
        /// An old road from the banner to a spot this far away: a strip nine blocks wide, level at
        /// the banner's height, cut through hills and built up over hollows, with nothing standing
        /// on it (as edits, kept in the deltas like any). On natural relief a walk with climbs of 2
        /// does not reach everywhere (see the report of 18/12); the travel rules are what is tested
        /// here, so the tests walk a road known to be there.
        /// </summary>
        void LayRoad(int distance)
        {
            Banner = Feet(new int2(192, 368));
            int2 along = new int2(0, -1);
            Far = Banner.xz + along * distance;
            int level = Banner.y;
            for (int d = -RoadHalfWidth; d <= distance + RoadHalfWidth; d++)
            for (int w = -RoadHalfWidth; w <= RoadHalfWidth; w++)
            {
                int2 xz = Banner.xz + along * d + new int2(w, 0);
                int surface = TerrainGenerator.SurfaceHeight(xz.x, xz.y, Context);
                for (int y = level; y <= math.max(surface, level) + 12; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(xz.x, y, xz.y), BlockIds.Air);
                for (int y = surface + 1; y < level; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(xz.x, y, xz.y), BlockIds.Stone);
            }
            _edit.Update(World.Unmanaged);
            Assert.IsTrue(Travel.RouteOnFoot(Banner, new int3(Far.x, level, Far.y), Path), "a road on foot along the strip");
        }

        public void Tick(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                Anchors.Update();
                _streaming.Update(World.Unmanaged);
                _construction.Update();
                _stock.Update();
                _villagers.Update();
                Travel.Update();
                _edit.Update(World.Unmanaged);
                _mechanics.Update();
                Raids?.Update();
            }
        }

        public int2 Column(int2 voxel) => voxel / Config.SubchunkSize.xz;

        /// <summary>The top solid block at a spot: the road's, or the generated ground's.</summary>
        public int Top(int2 xz)
        {
            bool road = math.abs(xz.x - Banner.x) <= RoadHalfWidth && xz.y <= Banner.z + RoadHalfWidth && xz.y >= Far.y - RoadHalfWidth;
            return road ? Banner.y - 1 : TerrainGenerator.SurfaceHeight(xz.x, xz.y, Context);
        }

        /// <summary>Where someone stands on the generated ground at a spot.</summary>
        public int3 Feet(int2 xz) => new int3(xz.x, TerrainGenerator.SurfaceHeight(xz.x, xz.y, Context) + 1, xz.y);

        /// <summary>The cell of the road to the far spot this many blocks from the banner.</summary>
        public int3 Along(float blocks)
        {
            float walked = 0f;
            for (int i = 0; i + 1 < Path.Count; i++)
            {
                if (walked >= blocks) return Path[i];
                walked += Hearth.Village.Travel.StepLength(Path[math.max(i - 1, 0)], Path[i], Path[i + 1], Path[math.min(i + 2, Path.Count - 1)]);
            }
            return Path[Path.Count - 1];
        }

        public HashSet<int2> LoadedColumns()
        {
            var set = new HashSet<int2>();
            using var q = Em.CreateEntityQuery(typeof(VoxelWorldState));
            foreach (var pair in q.GetSingleton<VoxelWorldState>().LoadedSubchunks) set.Add(pair.Key.xz);
            return set;
        }

        public int CountAnchors(AnchorKind kind)
        {
            using var q = Em.CreateEntityQuery(typeof(StreamAnchor));
            int n = 0;
            foreach (StreamAnchor a in Em.GetBuffer<StreamAnchor>(q.GetSingletonEntity(), true)) if (a.Kind == kind) n++;
            return n;
        }

        public Entity Villager(int3 feet, Profession profession = Profession.Worker, uint look = 3)
        {
            Entity v = ColonySetup.SpawnVillager(Em, "Viajante", feet, profession, look);
            Rested(v);
            return v;
        }

        public void Rested(Entity v)
        {
            VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
            n.Food = 1f;
            n.Energy = 1f;
            Em.SetComponentData(v, n);
        }

        public double Now => Em.GetComponentData<WorldTime>(Colony.Ensure(Em)).Seconds;

        public void SetNow(double seconds)
        {
            Entity colony = Colony.Ensure(Em);
            WorldTime t = Em.GetComponentData<WorldTime>(colony);
            t.Seconds = seconds;
            Em.SetComponentData(colony, t);
        }

        /// <summary>Send members off and put them on the road at once (they stand where it starts,
        /// outside any live area): before any frame, so nothing is loaded round them.</summary>
        public Entity SendNow(List<Entity> members, int3 to, TravelFaction faction, string destination = "o posto")
        {
            Assert.IsTrue(Hearth.Village.Travel.Send(Em, members, to, faction, destination, TravelErrand.None, out Entity group, out string why), why);
            Assert.AreNotEqual(Entity.Null, group, "a journey, not a walk");
            Travel.Update();
            foreach (Entity m in members) Assert.IsTrue(Em.HasComponent<Travelling>(m), "on the road from where they stand");
            return group;
        }

        public void Dispose() => World.Dispose();
    }

    public class TravelTests
    {
        TravelWorld _w;
        EntityManager Em => _w.Em;

        [SetUp]
        public void SetUp() => _w = new TravelWorld("TravelTests");

        [TearDown]
        public void TearDown() => _w?.Dispose();

        /// <summary>
        /// BASE-2, acceptance 1, 2 and 7: a villager sent to a live spot 300 blocks away gets there
        /// in the time of 300 blocks at walking pace (10%), as hungry as that walk makes anyone,
        /// and no column on the way is ever loaded.
        /// </summary>
        [Test]
        public void AVillagerSentFar_ArrivesInWalkingTime_WithoutLoadingTheWay()
        {
            _w.Village();
            Entity post = Em.CreateEntity();
            int2 farColumn = _w.Column(_w.Far), home = _w.Column(_w.Banner.xz);
            Assert.IsTrue(StreamAnchors.Put(Em, post, AnchorKind.Outpost, farColumn));
            _w.Tick(160);
            VoxelReader reader = VoxelReader.Create(Em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, _w.Banner.xz + new int2(-2, 0), _w.Banner.y, 6, out int3 start));
            Entity v = _w.Villager(start);
            int3 to = _w.FarFeet;

            Assert.IsTrue(Travel.Send(Em, new List<Entity> { v }, to, TravelFaction.Village, "o posto", TravelErrand.None, out Entity group, out string why), why);
            Assert.AreNotEqual(Entity.Null, group);
            to = Em.GetComponentData<TravelGroup>(group).To;
            double sent = _w.Now;
            float food = Em.GetComponentData<VillagerNeeds>(v).Food;
            // Allowed: what the camera, the banner and the villager there keep, and the outpost with whoever arrives.
            int nearHome = math.max(4 + StreamRules.CameraUnloadMargin, StreamRules.BannerRadius + StreamRules.VillagerRadius);
            int nearPost = StreamRules.OutpostRadius + StreamRules.VillagerRadius;
            bool travelled = false;
            double arrived = -1;
            for (int tick = 0; tick < 4000 && arrived < 0; tick++)
            {
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Energy = 1f; // awake the whole way (sleeping is its own test)
                Em.SetComponentData(v, n);
                _w.Tick();
                travelled |= Em.HasComponent<Travelling>(v);
                foreach (int2 c in _w.LoadedColumns())
                    Assert.IsTrue(math.cmax(math.abs(c - home)) <= nearHome || math.cmax(math.abs(c - farColumn)) <= nearPost,
                        $"column {c} on the way was loaded (tick {tick})");
                float3 at = Em.GetComponentData<VillagerBody>(v).Position;
                if (!Em.HasComponent<OnJourney>(v) && math.distance(at.xz, VillagerBody.Centre(to).xz) <= 1.5f) arrived = _w.Now;
            }
            Assert.IsTrue(travelled, "they went on the road");
            Assert.Greater(arrived, 0, "and got there");
            double took = arrived - sent;
            var road = new List<int3>();
            Assert.IsTrue(_w.Travel.RouteOnFoot(start, to, road));
            double walk = Travel.Length(road) / VillagerRules.WalkSpeed;
            Debug.Log($"[Travel] {math.distance((float2)start.xz, (float2)to.xz):0} blocks straight, {Travel.Length(road):0} on the road, in {took:0.0} s (walking: {walk:0.0} s)");
            Assert.GreaterOrEqual(math.distance((float2)start.xz, (float2)to.xz), 290f, "about 300 blocks away");
            Assert.AreEqual(walk, took, walk * 0.1, "in walking time");

            Villager villager = Em.GetComponentData<Villager>(v);
            float hunger = (villager.Trait == Trait.Hearty ? 0.75f : 1f) * VillagerTraits.FoodFactor(villager);
            float expected = food - VillagerRules.FoodPerDay * hunger * (float)(took / WorldTime.DayLength);
            Assert.AreEqual(expected, Em.GetComponentData<VillagerNeeds>(v).Food, 0.01f, "as hungry as the walk makes anyone");
        }

        Entity Group(int count, int3 at, out List<Entity> members)
        {
            members = new List<Entity>();
            for (int i = 0; i < count; i++) members.Add(_w.Villager(at, Profession.Worker, (uint)(10 + i)));
            return _w.SendNow(members, _w.FarFeet, TravelFaction.Village);
        }

        /// <summary>BASE-2, acceptance 2b: nobody stops alone. Three of five tired: all sleep;
        /// two: the group walks on. The average hungry: all eat what they carry, the hungriest first.</summary>
        [Test]
        public void TheGroupSleepsAndEatsTogether()
        {
            StreamAnchors.SetCamera(Em, _w.Column(_w.Banner.xz), 4);
            _w.Tick(60);
            Entity three = Group(5, _w.Banner, out List<Entity> a);
            Entity two = Group(5, _w.Banner, out List<Entity> b);
            float sleepy = VillagerRules.TiredBelow * 0.5f;
            for (int i = 0; i < 3; i++) SetNeeds(a[i], 1f, sleepy);
            for (int i = 0; i < 2; i++) SetNeeds(b[i], 1f, sleepy);
            _w.Tick(6);
            TravelGroup ta = Em.GetComponentData<TravelGroup>(three), tb = Em.GetComponentData<TravelGroup>(two);
            Assert.IsTrue(ta.Asleep, "three of five under the line: the group stops to sleep");
            Assert.AreEqual(TravelState.Stopped, ta.State);
            foreach (Entity v in a) Assert.IsTrue(Em.GetComponentData<VillagerBody>(v).Sleeping, "all of them, on the ground");
            float stopped = ta.Progress;
            Assert.IsFalse(tb.Asleep, "two of five: on it goes");
            Assert.AreEqual(TravelState.Going, tb.State);
            float going = tb.Progress;
            _w.Tick(8);
            Assert.AreEqual(stopped, Em.GetComponentData<TravelGroup>(three).Progress, 1e-4f, "nobody moves while they sleep");
            Assert.Greater(Em.GetComponentData<TravelGroup>(two).Progress, going);

            // Eating: two hungry ones and three fed enough, the average under the line; three pieces in the bags.
            Entity meal = Group(5, _w.Banner, out List<Entity> c);
            float[] food = { 0.05f, 0.1f, 0.3f, 0.55f, 0.55f };
            for (int i = 0; i < 5; i++) SetNeeds(c[i], food[i], 1f);
            Em.SetComponentData(c[4], new Lunch { Food = Item.Bread, Count = 1 });
            Em.SetComponentData(c[3], new Carrying { Item = Item.Bread, Count = 2 });
            _w.Tick(6);
            Assert.Less(Em.GetComponentData<TravelGroup>(meal).MealUntil - _w.Now, TravelRules.MealSeconds + 0.01, "they stopped to eat");
            Assert.Greater(Em.GetComponentData<TravelGroup>(meal).MealUntil, 0.0);
            Assert.AreEqual(0, Em.GetComponentData<Lunch>(c[4]).Count, "the lunch was shared");
            Assert.AreEqual(0, Em.GetComponentData<Carrying>(c[3]).Count, "and the bread carried");
            float bread = ItemCatalog.FoodValue(Item.Bread);
            Assert.Greater(Em.GetComponentData<VillagerNeeds>(c[0]).Food, food[0] + bread * 0.9f, "the hungriest ate first");
            Assert.Greater(Em.GetComponentData<VillagerNeeds>(c[1]).Food, food[1] + bread * 0.9f);
            Assert.Less(Em.GetComponentData<VillagerNeeds>(c[4]).Food, food[4] + 0.01f, "the one who carried it, fed enough, waited");
        }

        void SetNeeds(Entity v, float food, float energy)
        {
            VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
            n.Food = food;
            n.Energy = energy;
            Em.SetComponentData(v, n);
        }

        /// <summary>BASE-2, acceptance 3: a village group and an orc group that cross on the road meet
        /// (an encounter anchor), fight by the ordinary rules, and whoever is left goes on; the anchor goes.</summary>
        [Test]
        public void TwoEnemyGroupsCrossing_MeetFightAndTheSurvivorsGoOn()
        {
            _w.Village();
            int3 p1 = _w.Along(140), p2 = _w.Along(195);
            Entity g1 = _w.Villager(p1, Profession.Guard, 21), g2 = _w.Villager(p1, Profession.Guard, 22);
            Entity village = _w.SendNow(new List<Entity> { g1, g2 }, _w.FarFeet, TravelFaction.Village);
            Entity orc = _w.Raids.Spawn(p2, RaiderKind.Raider);
            Raider r = Em.GetComponentData<Raider>(orc);
            r.Health = 8f;
            Em.SetComponentData(orc, r);
            Entity orcs = _w.SendNow(new List<Entity> { orc }, _w.Banner, TravelFaction.Orcs, "a vila");

            bool met = false, fought = false;
            for (int tick = 0; tick < 3000; tick++)
            {
                _w.Rested(g1);
                _w.Rested(g2);
                _w.Tick();
                if (_w.CountAnchors(AnchorKind.Encounter) > 0) met = true;
                if (met && !Em.HasComponent<Travelling>(g1) && Em.Exists(orc) && !Em.HasComponent<Travelling>(orc)) fought = true;
                if (met && !Em.Exists(orc) && Em.Exists(village) && Em.HasComponent<Travelling>(g1) && Em.HasComponent<Travelling>(g2)
                    && _w.CountAnchors(AnchorKind.Encounter) == 0)
                    break;
            }
            Assert.IsTrue(met, "they met: an encounter anchor");
            Assert.IsTrue(fought, "both came off the road to fight");
            Assert.IsFalse(Em.Exists(orc), "the orc fell (or ran)");
            Assert.IsFalse(Em.Exists(orcs), "its group is no more");
            Assert.IsTrue(Em.Exists(village), "the village's group goes on");
            Assert.IsTrue(Em.HasComponent<Travelling>(g1) && Em.HasComponent<Travelling>(g2), "on the road again");
            Assert.AreEqual(TravelState.Going, Em.GetComponentData<TravelGroup>(village).State);
            Assert.AreEqual(0, _w.CountAnchors(AnchorKind.Encounter), "and the encounter's anchor is gone");
        }

        /// <summary>BASE-2, acceptance 4: a group whose road crosses another live area walks through
        /// it in the world, and is back on the road past it.</summary>
        [Test]
        public void AGroupThroughAnotherLiveArea_WalksInIt_AndLeavesTheRoadOnlyThere()
        {
            _w.Village();
            Entity post = Em.CreateEntity();
            int3 middle = _w.Along(200), there = _w.Along(280);
            // A small live area half way (a meeting's, the smallest anchor), none at the end.
            Assert.IsTrue(StreamAnchors.Put(Em, post, AnchorKind.Encounter, _w.Column(middle.xz)));
            _w.Tick(60);
            Entity v = _w.Villager(_w.Along(130));
            Entity group = _w.SendNow(new List<Entity> { v }, there, TravelFaction.Village);
            bool inside = false, backOnTheRoad = false, arrived = false;
            for (int tick = 0; tick < 5000 && !arrived; tick++)
            {
                _w.Rested(v);
                _w.Tick();
                bool travelling = Em.HasComponent<Travelling>(v);
                int2 column = _w.Column((int2)math.floor(Em.GetComponentData<VillagerBody>(v).Position.xz));
                bool inArea = math.cmax(math.abs(column - _w.Column(middle.xz))) <= StreamRules.EncounterRadius;
                if (!travelling && Em.HasComponent<OnJourney>(v))
                {
                    Assert.IsTrue(inArea, $"off the road only inside a live area ({column})");
                    if (inArea) inside = true;
                }
                if (inside && travelling) backOnTheRoad = true;
                arrived = !Em.HasComponent<OnJourney>(v);
            }
            Assert.IsTrue(inside, "walked through the area in the world");
            Assert.IsTrue(backOnTheRoad, "and back on the road past it");
            Assert.IsTrue(arrived, "and got there");
            Assert.IsFalse(Em.Exists(group));
        }

        /// <summary>BASE-2, acceptance 5: a trench dug across the road ahead makes the group find a way
        /// round; a moat with no way round stops it, and half a day later it turns back home.</summary>
        [Test]
        public void ACutRoad_IsPlannedAgain_AndWithNoWayRound_TheGroupTurnsBack()
        {
            _w.Village();
            int3 from = _w.Along(140);
            Entity v = _w.Villager(from);
            int3 to = _w.Along(280);
            Entity group = _w.SendNow(new List<Entity> { v }, to, TravelFaction.Village);
            _w.Tick(12);

            // A trench three wide and five deep across the middle of the road ahead (room round it).
            DynamicBuffer<TravelStep> route = Em.GetBuffer<TravelStep>(group);
            int ahead = (int)Em.GetComponentData<TravelGroup>(group).Progress + 25;
            int3 cut = route[ahead].Cell;
            int3 along = route[ahead + 1].Cell - route[ahead].Cell;
            int3 across = new int3(along.z, 0, along.x);
            var trench = new HashSet<int2>();
            for (int k = -1; k <= 1; k++)
            {
                int2 xz = cut.xz + across.xz * k;
                trench.Add(xz);
                int top = _w.Top(xz);
                for (int y = top - 4; y <= top + 2; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(xz.x, y, xz.y), BlockIds.Air);
            }
            _w.Tick(8);
            TravelGroup t = Em.GetComponentData<TravelGroup>(group);
            Assert.IsFalse(t.Blocked, "a way round the trench");
            route = Em.GetBuffer<TravelStep>(group);
            for (int i = (int)t.Progress; i < route.Length; i++)
                Assert.IsFalse(trench.Contains(route[i].Cell.xz), "the new road goes round the trench");

            // A moat all round the destination: no way at all.
            for (int dz = -5; dz <= 5; dz++)
            for (int dx = -5; dx <= 5; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != 5) continue;
                int2 xz = to.xz + new int2(dx, dz);
                int top = _w.Top(xz);
                for (int y = top - 6; y <= top + 2; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(xz.x, y, xz.y), BlockIds.Air);
            }
            _w.Tick(8);
            t = Em.GetComponentData<TravelGroup>(group);
            Assert.IsTrue(t.Blocked, "no way round: the group stops");
            Assert.AreEqual(TravelState.Stopped, t.State);
            float stoppedAt = t.Progress;
            _w.Tick(8);
            Assert.AreEqual(stoppedAt, Em.GetComponentData<TravelGroup>(group).Progress, 1e-4f);

            _w.SetNow(_w.Now + TravelRules.BlockedPatience + 1);
            _w.Tick(8);
            t = Em.GetComponentData<TravelGroup>(group);
            Assert.IsTrue(t.Homeward, "half a day stopped: it turns back");
            Assert.IsFalse(t.Blocked);
            Assert.AreEqual(from, t.To, "home, where it left from");
        }

        /// <summary>BASE-2, acceptance 6: groups going, asleep, cut off, walking back to the road
        /// and at a meeting go into the save and come back as they were; one on the road goes on.</summary>
        [Test]
        public void TravellingGroups_InEveryState_GoThroughTheSave()
        {
            _w.Village();
            Entity a = _w.Villager(_w.Along(140), Profession.Worker, 31);
            Entity b = _w.Villager(_w.Along(145), Profession.Worker, 32), b2 = _w.Villager(_w.Along(145), Profession.Worker, 33);
            Entity c = _w.Villager(_w.Along(150), Profession.Worker, 34);
            Entity d = _w.Villager(_w.Along(155), Profession.Guard, 35);
            Entity going = _w.SendNow(new List<Entity> { a }, _w.FarFeet, TravelFaction.Village);
            Entity asleep = _w.SendNow(new List<Entity> { b, b2 }, _w.FarFeet, TravelFaction.Village);
            Entity cut = _w.SendNow(new List<Entity> { c }, _w.FarFeet, TravelFaction.Village);
            Entity meeting = _w.SendNow(new List<Entity> { d }, _w.FarFeet, TravelFaction.Village);
            Entity orc = _w.Raids.Spawn(_w.Along(200), RaiderKind.Raider);
            Entity orcs = _w.SendNow(new List<Entity> { orc }, _w.Banner, TravelFaction.Orcs, "a vila");
            _w.Tick(4);

            TravelGroup t = Em.GetComponentData<TravelGroup>(asleep);
            t.Asleep = true;
            Em.SetComponentData(asleep, t);
            t = Em.GetComponentData<TravelGroup>(cut);
            t.Blocked = true;
            t.Since = _w.Now - 30;
            Em.SetComponentData(cut, t);
            // The guard and the orc at a meeting, its ground still loading.
            Entity met = Em.CreateEntity(typeof(TravelMeeting));
            Em.SetComponentData(met, new TravelMeeting { Cell = _w.Along(180), A = meeting, B = orcs, QuietSince = _w.Now - 3 });
            foreach (Entity side in new[] { meeting, orcs })
            {
                t = Em.GetComponentData<TravelGroup>(side);
                t.State = TravelState.Meeting;
                t.Meeting = met;
                t.Board = (int)t.Progress;
                Em.SetComponentData(side, t);
            }

            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            Assert.AreEqual(5, dto.travel.Count);
            var before = new Dictionary<int, TravelGroup>();
            var steps = new Dictionary<int, int>();
            foreach (Entity g in new[] { going, asleep, cut, meeting, orcs })
            {
                int id = FirstMember(Em, g);
                before[id] = Em.GetComponentData<TravelGroup>(g);
                steps[id] = Em.GetBuffer<TravelStep>(g).Length;
            }

            using var restored = new TravelWorld("TravelTests.Restored");
            GameSave.RestoreColony(restored.Em, dto);
            Colony.SetClock(restored.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            EntityManager em = restored.Em;
            using (var q = em.CreateEntityQuery(typeof(TravelGroup)))
            using (var groups = q.ToEntityArray(Allocator.Temp))
            {
                Assert.AreEqual(5, groups.Length);
                foreach (Entity g in groups)
                {
                    int id = FirstMember(em, g);
                    Assert.IsTrue(before.ContainsKey(id), $"group of {id}");
                    TravelGroup was = before[id], now = em.GetComponentData<TravelGroup>(g);
                    Assert.AreEqual(was.Progress, now.Progress, 1e-4f);
                    Assert.AreEqual(was.State, now.State);
                    Assert.AreEqual(was.Faction, now.Faction);
                    Assert.AreEqual(was.Asleep, now.Asleep);
                    Assert.AreEqual(was.Blocked, now.Blocked);
                    Assert.AreEqual(was.Since, now.Since, 1e-6);
                    Assert.AreEqual(was.To, now.To);
                    Assert.AreEqual(was.Board, now.Board);
                    Assert.AreEqual(was.Destination, now.Destination);
                    Assert.AreEqual(steps[id], em.GetBuffer<TravelStep>(g).Length, "the route");
                    Assert.AreEqual(was.Meeting != Entity.Null, now.Meeting != Entity.Null, "the meeting");
                    foreach (TravelMember m in em.GetBuffer<TravelMember>(g))
                    {
                        Assert.IsTrue(em.HasComponent<OnJourney>(m.Member));
                        Assert.AreEqual(m.Stage == TravelStage.OnRoad, em.HasComponent<Travelling>(m.Member), "on the road as before");
                    }
                }
            }
            Assert.AreEqual(2, CountMembers(em, asleep: true), "both sleepers in one group");
            Assert.AreEqual(1, restored.CountAnchors(AnchorKind.Encounter), "the meeting's anchor is put back");
            using (var q = em.CreateEntityQuery(typeof(TravelMeeting)))
            {
                Assert.AreEqual(1, q.CalculateEntityCount());
                TravelMeeting m = q.GetSingleton<TravelMeeting>();
                Assert.AreEqual(_w.Along(180), m.Cell);
                Assert.IsTrue(em.Exists(m.A) && em.Exists(m.B) && m.A != m.B);
            }

            // The one that was going goes on from the same spot.
            Entity again = ColonyLog.Find(em, Em.GetComponentData<Villager>(a).Id);
            Entity restoredGoing = em.GetComponentData<OnJourney>(again).Group;
            float start = em.GetComponentData<TravelGroup>(restoredGoing).Progress;
            restored.Tick(12);
            Assert.Greater(em.GetComponentData<TravelGroup>(restoredGoing).Progress, start, "and walks on");
        }

        static int FirstMember(EntityManager em, Entity group)
        {
            Entity m = em.GetBuffer<TravelMember>(group)[0].Member;
            return em.HasComponent<Villager>(m) ? em.GetComponentData<Villager>(m).Id : -1;
        }

        static int CountMembers(EntityManager em, bool asleep)
        {
            using var q = em.CreateEntityQuery(typeof(TravelGroup));
            using var groups = q.ToEntityArray(Allocator.Temp);
            foreach (Entity g in groups)
                if (em.GetComponentData<TravelGroup>(g).Asleep == asleep) return em.GetBuffer<TravelMember>(g).Length;
            return 0;
        }

        /// <summary>Within one live area there is no journey: an ordinary walk.</summary>
        [Test]
        public void WithinOneLiveArea_ItIsAnOrdinaryWalk()
        {
            _w.Village();
            VoxelReader reader = VoxelReader.Create(Em);
            Assert.IsTrue(Nav.TryStandNear(ref reader, _w.Banner.xz + new int2(-2, 0), _w.Banner.y, 6, out int3 start));
            Assert.IsTrue(Nav.TryStandNear(ref reader, _w.Banner.xz + new int2(12, 6), _w.Banner.y, 6, out int3 near));
            Entity v = _w.Villager(start);
            Assert.IsTrue(Travel.Send(Em, new List<Entity> { v }, near, TravelFaction.Village, "ali", TravelErrand.None, out Entity group, out string why), why);
            Assert.AreEqual(Entity.Null, group);
            Assert.IsFalse(Em.HasComponent<OnJourney>(v));
        }
    }
}
