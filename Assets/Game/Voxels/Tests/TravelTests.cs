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

        public TravelWorld(string name, bool road = true, VoxelWorldConfig? config = null)
        {
            World = new World(name);
            World.CreateSystem<BlockRegistrySystem>();
            Anchors = World.CreateSystemManaged<StreamAnchorSystem>();
            _streaming = World.CreateSystem<SubchunkStreamingSystem>();
            _construction = World.CreateSystemManaged<ConstructionSystem>();
            _stock = World.CreateSystemManaged<StockSystem>();
            _villagers = World.CreateSystemManaged<VillagerSystem>();
            Travel = World.CreateSystemManaged<TravelSystem>();
            Travel.PlanAtOnce = true; // the rule tests plan within Send; PlanningInTheBackground does not
            _edit = World.CreateSystem<VoxelEditSystem>();
            _mechanics = World.CreateSystemManaged<MechanicsSystem>();

            Config = config ?? VoxelWorldBootstrap.DefaultConfig(12345);
            VoxelWorldBootstrap.CreateWorld(Em, Config);
            Context = VoxelWorldBootstrap.TerrainContextOf(Em);
            if (road) LayRoad(300);
            else Banner = Feet(new int2(192, 368));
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

        /// <summary>
        /// F-001 (22/12): os orcs sobem só 2 blocos. O acampamento dos testes fica num pátio no nível
        /// da estrada, encostado nela: o corte da estrada pelos morros deixa dos lados paredões que só
        /// a escalada (que saiu) vencia. O pátio vai do lugar do acampamento (com folga em volta do
        /// raio dele) até o meio da estrada.
        /// </summary>
        public int2 Yard(int2 centre)
        {
            int r = CampRules.CampRadius + 2, level = Banner.y;
            int x0 = math.min(centre.x - r, Banner.x), x1 = math.max(centre.x + r, Banner.x);
            for (int x = x0; x <= x1; x++)
            for (int z = centre.y - r; z <= centre.y + r; z++)
            {
                int surface = TerrainGenerator.SurfaceHeight(x, z, Context);
                for (int y = level; y <= math.max(surface, level) + 12; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Air);
                for (int y = surface + 1; y < level; y++) VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), BlockIds.Stone);
            }
            _edit.Update(World.Unmanaged);
            return centre;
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

    public partial class TravelTests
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

        /// <summary>
        /// Cenas, defeito 1, no mundo em que apareceu (semente 12345, médio): o acampamento 13 blocos abaixo da
        /// vila, a uns 70, tudo na área viva dela. Seis descem com a escada e chegam, sem parar por madeira.
        /// </summary>
        [Test]
        public void TheScenesWorld_SixGoDownToTheCamp_WithTheirLadders()
        {
            using var w = new TravelWorld("Cenas.Mundo", road: false, config: VoxelWorldBootstrap.ConfigFor(12345, WorldSize.Medium));
            EntityManager em = w.Em;
            w.Banner = w.Feet(new int2(1340, 1295));
            w.Village();
            Entity colony = Colony.Ensure(em);
            int3 camp = w.Feet(new int2(1290, 1338));
            Entity place = em.CreateEntity(typeof(CampStructure));
            StreamAnchors.Put(em, place, AnchorKind.OrcCamp, w.Column(camp.xz));
            w.Tick(40);
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp)) StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(piles[0]), Item.Log, 20);
            var party = new List<Entity>();
            for (int i = 0; i < 6; i++) party.Add(ColonySetup.SpawnVillager(em, "Seis" + i, w.Feet(new int2(1337 + i % 3, 1290 + i / 3)), Profession.Guard, 90u + (uint)i));
            w.Tick(4);
            Assert.IsTrue(Hearth.Village.Travel.Send(em, party, camp, TravelFaction.Village, "o acampamento", TravelErrand.Home, out Entity g, out string why), why);
            var route = new List<int3>();
            foreach (TravelStep s in em.GetBuffer<TravelStep>(g)) route.Add(s.Cell);
            Assert.Greater(w.Travel.LadderBlocks(route, 0, out _), 0, "it takes ladders to get there");
            bool stopped = false;
            for (int i = 0; i < 4000 && em.Exists(g); i++)
            {
                foreach (Entity v in party)
                {
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Food = n.Energy = 1f;
                    em.SetComponentData(v, n);
                }
                w.Tick();
                if (em.Exists(g) && em.GetComponentData<TravelGroup>(g).Blocked) stopped = true;
            }
            foreach (ColonyMessage m in em.GetBuffer<ColonyMessage>(colony)) UnityEngine.Debug.Log("[Cenas] " + m.Text);
            Assert.IsFalse(stopped, "never short of wood nor cut");
            Assert.IsFalse(em.Exists(g), "they arrived");
            // Saídos da estrada, andam o que falta até o ponto (e depois, livres, voltam para casa pela mesma escada).
            var nearest = new float[party.Count];
            for (int i = 0; i < nearest.Length; i++)
            {
                VillagerBody b = em.GetComponentData<VillagerBody>(party[i]);
                nearest[i] = math.distance(b.Position, VillagerBody.Centre(camp));
                Assert.LessOrEqual(b.Feet.y, camp.y + 3, $"{i} off the road below the cliff, at {b.Feet}");
            }
            for (int t = 0; t < 200; t++)
            {
                w.Tick();
                for (int i = 0; i < nearest.Length; i++)
                    nearest[i] = math.min(nearest[i], math.distance(em.GetComponentData<VillagerBody>(party[i]).Position, VillagerBody.Centre(camp)));
            }
            for (int i = 0; i < nearest.Length; i++) Assert.Less(nearest[i], 8f, $"{i} got to the camp");
        }

        /// <summary>
        /// Cenas, defeito 2, no mundo em que apareceu: a carroça para Bosque Alto (uns 900 blocos em linha reta)
        /// não tem caminho no relevo em degraus, e a busca diz isso sem varrer a mesma terra dezenas de vezes;
        /// com a estrada feita, a rota sai, e também depressa.
        /// </summary>
        [Test]
        public void TheScenesWorld_ACartsFarSearch_IsShort_WithAndWithoutTheRoad()
        {
            using var w = new TravelWorld("Cenas.Carroça", road: false, config: VoxelWorldBootstrap.ConfigFor(12345, WorldSize.Medium));
            w.Banner = w.Feet(new int2(1340, 1295));
            w.Village();
            int3 from = w.Feet(new int2(1337, 1292)), to = w.Feet(new int2(582, 1844));
            var route = new List<int3>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.IsFalse(w.Travel.CartRouteNow(from, to, route), "no cart gets there over the steps");
            UnityEngine.Debug.Log($"[Cenas] sem estrada: {w.Travel.CartSearchCells} células, {clock.ElapsedMilliseconds} ms");
            Assert.Less(w.Travel.CartSearchCells, 2 * TravelRules.WalkSearchBudget, "it says so without going over the same land again and again");
            int blocks = w.Travel.LayRoadNow(from, to);
            Assert.Greater(blocks, 900, "the road was laid");
            w.Tick(20);
            clock.Restart();
            Assert.IsTrue(w.Travel.CartRouteNow(from, to, route), "the road takes the cart there");
            UnityEngine.Debug.Log($"[Cenas] com estrada de {blocks} blocos: {w.Travel.CartSearchCells} células, {clock.ElapsedMilliseconds} ms, rota de {route.Count}");
            Assert.Less(w.Travel.CartSearchCells, 2 * TravelRules.WalkSearchBudget);
        }

        // ------------------------------------------------------------------ ladders (BASE-2, paredões)

        /// <summary>
        /// A closed hall underground (as in the villager tests): a floor at Floor, and from x = 32 on
        /// a ledge Rise blocks higher, wall to wall, so the only way up without a ladder is the one a
        /// test opens. No anchors: the whole hall is road.
        /// </summary>
        sealed class Hall : System.IDisposable
        {
            public const int Floor = -124, Rise = 6, LedgeX = 32;
            public readonly World World;
            public EntityManager Em => World.EntityManager;
            public readonly TravelSystem Travel;
            readonly SystemHandle _streaming, _edit;
            readonly SystemBase _construction, _stock, _villagers, _mechanics;
            public Entity Pile;

            public Hall(string name, bool create = true)
            {
                World = new World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _construction = World.CreateSystemManaged<ConstructionSystem>();
                _stock = World.CreateSystemManaged<StockSystem>();
                _villagers = World.CreateSystemManaged<VillagerSystem>();
                Travel = World.CreateSystemManaged<TravelSystem>();
                Travel.PlanAtOnce = true;
                _edit = World.CreateSystem<VoxelEditSystem>();
                _mechanics = World.CreateSystemManaged<MechanicsSystem>();
                if (!create) return;
                var config = VoxelWorldBootstrap.DefaultConfig(5);
                config.WorldSizeInColumns = new int2(4, 4);
                VoxelWorldBootstrap.CreateWorld(Em, config);
                Load();
                Clock();
                Em.AddComponentData(Colony.Ensure(Em), new ColonyRules { VillagersDoTheWork = true });
                for (int x = 16; x <= 47; x++)
                for (int y = Floor; y <= -113; y++)
                for (int z = 16; z <= 31; z++)
                    VoxelWorldBootstrap.RequestEdit(Em, new int3(x, y, z), x >= LedgeX && y < Floor + Rise ? BlockIds.Stone : BlockIds.Air);
                Tick();
                Pile = StockpileOps.Create(Em, new int3(17, Floor, 17), new int2(4, 3));
            }

            public void Load()
            {
                for (int sx = 1; sx <= 2; sx++) VoxelWorldBootstrap.RequestLoad(Em, new int3(sx, -8, 1));
                Tick();
            }

            /// <summary>Depois de carregar: a pilha que veio do save.</summary>
            public void FindPile()
            {
                using var q = Em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot));
                Pile = q.GetSingletonEntity();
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
                    _edit.Update(World.Unmanaged);
                    _mechanics.Update();
                }
            }

            public Entity Villager(int3 feet, uint look)
            {
                Entity v = ColonySetup.SpawnVillager(Em, "Escada", feet, Profession.Worker, look);
                VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                n.Food = 1f;
                n.Energy = 1f;
                Em.SetComponentData(v, n);
                return v;
            }

            public int Logs => StockpileOps.Count(Em.GetBuffer<StockpileSlot>(Pile), Item.Log);
            public int Carried(Entity v) => Em.GetComponentData<Carrying>(v).Item == Item.Log ? Em.GetComponentData<Carrying>(v).Count : 0;

            public int LaddersIn(int3 min, int3 max)
            {
                VoxelReader reader = VoxelReader.Create(Em);
                int n = 0;
                for (int x = min.x; x <= max.x; x++)
                for (int y = min.y; y <= max.y; y++)
                for (int z = min.z; z <= max.z; z++)
                    if (reader.Block(new int3(x, y, z)) == BlockIds.Ladder) n++;
                return n;
            }

            /// <summary>Lacunas M-003/M-004: ticks until the member has fetched from the pile all the group's
            /// list asks of him (fed and awake); false if not in time.</summary>
            public bool Fetched(Entity v, Entity group, int frames = 1200)
            {
                for (int i = 0; i < frames && TravelPacks.Packing(Em, group, v); i++)
                {
                    VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                    n.Food = 1f;
                    n.Energy = 1f;
                    Em.SetComponentData(v, n);
                    Tick();
                }
                return !TravelPacks.Packing(Em, group, v);
            }

            /// <summary>Ticks while a villager is on a journey (and keeps them fed and awake).</summary>
            public bool Until(Entity v, int frames = 2400)
            {
                for (int i = 0; i < frames && Em.HasComponent<OnJourney>(v); i++)
                {
                    VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                    n.Food = 1f;
                    n.Energy = 1f;
                    Em.SetComponentData(v, n);
                    Tick();
                }
                return !Em.HasComponent<OnJourney>(v);
            }

            public void Dispose() => World.Dispose();
        }

        static readonly int3 Below = new int3(20, Hall.Floor, 24), Above = new int3(44, Hall.Floor + Hall.Rise, 24);
        static readonly int3 HallMin = new int3(16, Hall.Floor, 16), HallMax = new int3(47, -113, 31);

        /// <summary>
        /// BASE-2, walls (a): a ledge six blocks up with no way round. With no logs the group does not
        /// set off and says how many it lacks; with them it sets off carrying them, puts up a ladder
        /// of seven blocks for two logs, and the ladder stays: the way back costs nothing.
        /// </summary>
        [Test]
        public void AWallSixHigh_NeedsTwoLogs_TheLadderStays_AndTheWayBackIsFree()
        {
            using var hall = new Hall("TravelTests.Wall");
            Entity v = hall.Villager(Below, 41);
            var party = new List<Entity> { v };
            Assert.IsFalse(Travel.Send(hall.Em, party, Above, TravelFaction.Village, "a borda", TravelErrand.None, out _, out string why));
            StringAssert.Contains("faltam 2 toras", why, "no logs: says how many it lacks");
            Assert.IsFalse(hall.Em.HasComponent<OnJourney>(v));

            StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Log, 5);
            Assert.IsTrue(Travel.Send(hall.Em, party, Above, TravelFaction.Village, "a borda", TravelErrand.None, out Entity group, out why), why);
            // M-003: nada sai do estoque na partida; ele anda até a pilha e pega as duas.
            Assert.AreEqual(5, hall.Logs, "the logs are still in the pile when the group sets off");
            Assert.AreEqual(0, hall.Carried(v));
            Assert.IsTrue(hall.Fetched(v, group), "he walks to the pile and takes them");
            Assert.AreEqual(3, hall.Logs, "two logs out of the stock");
            Assert.AreEqual(2, hall.Carried(v), "carried along");
            bool built = false;
            for (int i = 0; i < 2400 && hall.Em.HasComponent<OnJourney>(v); i++)
            {
                hall.Tick();
                if (hall.Em.Exists(group) && hall.Em.GetComponentData<TravelGroup>(group).Building) built = true;
            }
            Assert.IsTrue(built, "they stopped to build");
            Assert.IsFalse(hall.Em.HasComponent<OnJourney>(v), "and got up there");
            Assert.AreEqual(Above.y, hall.Em.GetComponentData<VillagerBody>(v).Feet.y, "on the ledge");
            Assert.AreEqual(Hall.Rise + 1, hall.LaddersIn(HallMin, HallMax), "a ladder of seven blocks stands in the world");
            Assert.AreEqual(0, hall.Carried(v), "the two logs went into it");
            Assert.AreEqual(3, hall.Logs);

            Assert.IsTrue(Travel.Send(hall.Em, party, Below, TravelFaction.Village, "o fundo", TravelErrand.None, out _, out why), why);
            Assert.AreEqual(3, hall.Logs, "the way back takes no log");
            Assert.AreEqual(0, hall.Carried(v));
            Assert.IsTrue(hall.Until(v), "and it gets down");
            Assert.AreEqual(Below.y, hall.Em.GetComponentData<VillagerBody>(v).Feet.y);
            Assert.AreEqual(Hall.Rise + 1, hall.LaddersIn(HallMin, HallMax), "by the same ladder");
        }

        /// <summary>BASE-2, walls (b): a stair of climbs of 2 within three times the distance is taken
        /// instead of building.</summary>
        [Test]
        public void AWayRoundWithinTheDetour_IsTakenInsteadOfALadder()
        {
            using var hall = new Hall("TravelTests.WayRound");
            // Steps of two up to the ledge along the far wall.
            for (int z = 30; z <= 31; z++)
            {
                for (int y = Hall.Floor; y < Hall.Floor + 2; y++) VoxelWorldBootstrap.RequestEdit(hall.Em, new int3(30, y, z), BlockIds.Stone);
                for (int y = Hall.Floor; y < Hall.Floor + 4; y++) VoxelWorldBootstrap.RequestEdit(hall.Em, new int3(31, y, z), BlockIds.Stone);
            }
            hall.Tick();
            int3 from = new int3(20, Hall.Floor, 17), to = new int3(44, Hall.Floor + Hall.Rise, 17);
            var route = new List<int3>();
            Assert.IsTrue(hall.Travel.RouteOnFoot(from, to, route, ladders: true));
            for (int i = 0; i + 1 < route.Count; i++)
                Assert.LessOrEqual(math.abs(route[i + 1].y - route[i].y), CharacterScale.MaxClimb, "no ladder on the way chosen");
            Assert.LessOrEqual(route.Count, TravelRules.LadderDetour * math.distance((float2)from.xz, (float2)to.xz) + 1);
            Entity v = hall.Villager(from, 42);
            Assert.IsTrue(Travel.Send(hall.Em, new List<Entity> { v }, to, TravelFaction.Village, "a borda", TravelErrand.None, out _, out string why), why);
            Assert.AreEqual(0, hall.Carried(v), "nothing to build: no logs taken");
        }

        /// <summary>
        /// F-001 (22/12): os orcs sobem só 2 blocos, como os aldeões, e não põem escada. O paredão de
        /// 6 sem volta barra o caminho deles (o aldeão passaria pondo escada); o bando diante dele vai
        /// até onde a caminhada chega mais perto (CampRules.AnyDistance) e para ao pé do paredão.
        /// </summary>
        [Test]
        public void AnOrcBand_DoesNotClimbAWallSixHigh_AndGoesOnlyAsNearAsItWalks()
        {
            using var hall = new Hall("TravelTests.OrcWall");
            Assert.IsFalse(TravelRules.BuildsLadders(TravelFaction.Orcs), "orc não põe escada");
            Assert.IsTrue(TravelRules.BuildsLadders(TravelFaction.Village));
            var route = new List<int3>();
            Entity asker = hall.Em.CreateEntity();
            Assert.AreEqual(RouteAnswer.None, hall.Travel.RouteLater(asker, Below, Above, route), "sem escalar e sem escada: nenhum caminho");
            Assert.IsTrue(hall.Travel.RouteOnFoot(Below, Above, route, ladders: true), "quem põe escada passa");

            Entity band = hall.Em.CreateEntity();
            Assert.AreEqual(RouteAnswer.Found, hall.Travel.RouteLater(band, Below, Above, route, nearWithin: CampRules.AnyDistance), "até onde chega mais perto");
            for (int i = 0; i + 1 < route.Count; i++)
                Assert.LessOrEqual(math.abs(route[i + 1].y - route[i].y), CharacterScale.MaxClimb, "nenhum passo de mais de 2");
            int3 end = route[route.Count - 1];
            Assert.AreEqual(Hall.Floor, end.y, "fica embaixo");
            Assert.AreEqual(Hall.LedgeX - 1, end.x, "ao pé do paredão");

            Entity far = hall.Em.CreateEntity();
            Assert.AreEqual(RouteAnswer.None, hall.Travel.RouteLater(far, Below, Above, route, nearWithin: 4f), "longe demais do alvo: nada");
        }

        /// <summary>BASE-2, walls (c): saved half way up the ladder, loaded, and finished with no block
        /// or log twice.</summary>
        [Test]
        public void ALadderHalfBuilt_GoesThroughTheSave()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aconchego-travel-ladder");
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            int villagerId;
            TravelGroup saved;
            try
            {
                using (var hall = new Hall("TravelTests.LadderSave"))
                {
                    Entity v = hall.Villager(Below, 43);
                    villagerId = hall.Em.GetComponentData<Villager>(v).Id;
                    StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Log, 2);
                    Assert.IsTrue(Travel.Send(hall.Em, new List<Entity> { v }, Above, TravelFaction.Village, "a borda", TravelErrand.None, out Entity group, out string why), why);
                    for (int i = 0; i < 2400 && hall.LaddersIn(HallMin, HallMax) < 3; i++) hall.Tick();
                    saved = hall.Em.GetComponentData<TravelGroup>(group);
                    Assert.IsTrue(saved.Building, "half way up");
                    Assert.AreEqual(3, hall.LaddersIn(HallMin, HallMax));
                    Assert.AreEqual(1, hall.Carried(v), "one log used, one to go");
                    GameSave.Save(hall.Em, folder);
                }
                using var loaded = new Hall("TravelTests.LadderLoad", create: false);
                GameSave.ColonyDto dto = GameSave.BeginLoad(loaded.Em, folder);
                loaded.Load();
                GameSave.RestoreColony(loaded.Em, dto);
                loaded.Clock();
                Entity again = ColonyLog.Find(loaded.Em, villagerId);
                Assert.IsTrue(loaded.Em.HasComponent<Travelling>(again));
                TravelGroup back = loaded.Em.GetComponentData<TravelGroup>(loaded.Em.GetComponentData<OnJourney>(again).Group);
                Assert.IsTrue(back.Building);
                Assert.AreEqual(saved.Placed, back.Placed);
                Assert.AreEqual(saved.Laid, back.Laid);
                Assert.AreEqual(saved.Work, back.Work, 1e-4f);
                Assert.AreEqual(1, loaded.Carried(again), "the log still carried");
                Assert.AreEqual(3, loaded.LaddersIn(HallMin, HallMax), "the blocks put up are in the world");
                Assert.IsTrue(loaded.Until(again), "and the journey ends up there");
                Assert.AreEqual(Above.y, loaded.Em.GetComponentData<VillagerBody>(again).Feet.y);
                Assert.AreEqual(Hall.Rise + 1, loaded.LaddersIn(HallMin, HallMax), "seven blocks, none twice");
                Assert.AreEqual(0, loaded.Carried(again), "two logs in all");
            }
            finally
            {
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }

        /// <summary>Quantos de um item há na pilha do salão.</summary>
        static int InPile(Hall hall, Item item) => StockpileOps.Count(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), item);

        /// <summary>
        /// Lacuna M-003: as toras da escada não saem do estoque na partida; quem vai anda até a pilha e
        /// as pega. Salvo a caminho da pilha e carregado, ele termina a busca (as duas toras, nenhuma a
        /// mais), sobe pela escada e as duas vão nela.
        /// </summary>
        [Test]
        public void TheLadderLogs_AreFetchedFromThePile_AlsoAcrossASaveOnTheWayThere()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aconchego-travel-pack-logs");
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            int villagerId;
            try
            {
                using (var hall = new Hall("TravelTests.PackLogs"))
                {
                    Entity v = hall.Villager(Below, 44);
                    villagerId = hall.Em.GetComponentData<Villager>(v).Id;
                    StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Log, 2);
                    Assert.IsTrue(Travel.Send(hall.Em, new List<Entity> { v }, Above, TravelFaction.Village, "a borda", TravelErrand.None, out Entity group, out string why), why);
                    Assert.IsTrue(TravelPacks.Packing(hall.Em, group, v), "tem as toras a buscar");
                    Assert.AreEqual(2, TravelPacks.Pending(hall.Em, Item.Log), "e elas ficam reservadas");
                    Assert.AreEqual(0, TravelPacks.Free(hall.Em, Item.Log), "outro grupo não conta com elas");
                    for (int i = 0; i < 20 && hall.Em.GetComponentData<VillagerTask>(v).Kind != TaskKind.PackForJourney; i++) hall.Tick();
                    hall.Tick();
                    Assert.AreEqual(TaskKind.PackForJourney, hall.Em.GetComponentData<VillagerTask>(v).Kind, "a caminho da pilha");
                    Assert.AreEqual(2, hall.Logs, "ainda na pilha");
                    Assert.AreEqual(0, hall.Carried(v));
                    Assert.IsFalse(hall.Em.HasComponent<Travelling>(v), "e não pegou a estrada");
                    GameSave.Save(hall.Em, folder);
                }
                using var loaded = new Hall("TravelTests.PackLogsLoad", create: false);
                GameSave.ColonyDto dto = GameSave.BeginLoad(loaded.Em, folder);
                loaded.Load();
                GameSave.RestoreColony(loaded.Em, dto);
                loaded.Clock();
                loaded.FindPile();
                Entity again = ColonyLog.Find(loaded.Em, villagerId);
                Entity g = loaded.Em.GetComponentData<OnJourney>(again).Group;
                Assert.IsTrue(TravelPacks.Packing(loaded.Em, g, again), "a busca voltou com o save");
                Assert.IsTrue(loaded.Fetched(again, g), "e ele termina a busca");
                Assert.AreEqual(0, loaded.Logs, "as duas saíram da pilha");
                Assert.AreEqual(2, loaded.Carried(again), "na mão dele");
                Assert.IsTrue(loaded.Until(again), "e a viagem acaba lá em cima");
                Assert.AreEqual(Above.y, loaded.Em.GetComponentData<VillagerBody>(again).Feet.y);
                Assert.AreEqual(Hall.Rise + 1, loaded.LaddersIn(HallMin, HallMax), "a escada de sete blocos");
                Assert.AreEqual(0, loaded.Carried(again), "as duas toras foram nela");
            }
            finally
            {
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }

        /// <summary>
        /// Lacuna M-004: a tenda e as duas toras dela não saem do estoque na partida; o primeiro do grupo
        /// anda até a pilha e as pega, e só então o grupo tem a tenda. Salvo a caminho e carregado, ele
        /// termina a busca uma vez só. Sem tenda no estoque, o grupo vai sem e ninguém espera.
        /// </summary>
        [Test]
        public void TheTent_IsFetchedFromThePileBeforeTheRoad_AlsoAcrossASave_AndWithoutOneTheGroupGoesWithout()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aconchego-travel-pack-tent");
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            var far = new int3(30, Hall.Floor, 30);
            int villagerId;
            try
            {
                using (var hall = new Hall("TravelTests.PackTent"))
                {
                    Entity none = hall.Villager(new int3(22, Hall.Floor, 22), 46);
                    Assert.IsTrue(Travel.Send(hall.Em, new List<Entity> { none }, far, TravelFaction.Village, "o canto", TravelErrand.None, out Entity bare, out string why), why);
                    Assert.IsFalse(hall.Em.HasBuffer<TravelPack>(bare) && hall.Em.GetBuffer<TravelPack>(bare).Length > 0, "sem tenda no estoque, nada a buscar");
                    Assert.IsTrue(hall.Until(none), "e vai sem esperar");

                    Entity v = hall.Villager(Below, 45);
                    villagerId = hall.Em.GetComponentData<Villager>(v).Id;
                    StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Tent, 1);
                    StockpileOps.Deposit(hall.Em.GetBuffer<StockpileSlot>(hall.Pile), Item.Log, FrostRules.TravelTentLogs);
                    Assert.IsTrue(Travel.Send(hall.Em, new List<Entity> { v }, far, TravelFaction.Village, "o canto", TravelErrand.None, out Entity group, out why), why);
                    Assert.IsFalse(hall.Em.HasComponent<TravelTent>(group), "a tenda ainda não está com o grupo");
                    Assert.AreEqual(1, InPile(hall, Item.Tent), "está na pilha");
                    Assert.IsTrue(TravelPacks.Packing(hall.Em, group, v));
                    for (int i = 0; i < 20 && hall.Em.GetComponentData<VillagerTask>(v).Kind != TaskKind.PackForJourney; i++) hall.Tick();
                    hall.Tick();
                    Assert.AreEqual(TaskKind.PackForJourney, hall.Em.GetComponentData<VillagerTask>(v).Kind, "a caminho da pilha");
                    Assert.AreEqual(1, InPile(hall, Item.Tent), "a tenda ainda na pilha");
                    GameSave.Save(hall.Em, folder);
                }
                using var loaded = new Hall("TravelTests.PackTentLoad", create: false);
                GameSave.ColonyDto dto = GameSave.BeginLoad(loaded.Em, folder);
                loaded.Load();
                GameSave.RestoreColony(loaded.Em, dto);
                loaded.Clock();
                loaded.FindPile();
                Entity again = ColonyLog.Find(loaded.Em, villagerId);
                Entity g = loaded.Em.GetComponentData<OnJourney>(again).Group;
                Assert.IsTrue(loaded.Fetched(again, g), "ele busca a tenda e a lenha");
                Assert.IsTrue(loaded.Em.HasComponent<TravelTent>(g), "o grupo tem a tenda");
                Assert.AreEqual(FrostRules.TravelTentLogs, loaded.Em.GetComponentData<TravelTent>(g).Logs, "com as duas toras");
                Assert.AreEqual(0, InPile(loaded, Item.Tent), "a tenda saiu da pilha");
                Assert.AreEqual(0, loaded.Logs, "e as toras");
                Assert.AreEqual(0, loaded.Carried(again), "a tenda e a lenha vão com o grupo, não na mão");
                Assert.IsTrue(loaded.Until(again), "e o grupo parte e chega");
            }
            finally
            {
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }

        /// <summary>
        /// M-040: o grupo leva as poções que o jogador escolheu: cada um busca a sua parte antes da estrada, a
        /// reserva fica, a dose é bebida longe do estoque, e de volta o que sobrou vai para o chão da vila.
        /// </summary>
        [Test]
        public void AGroup_TakesThePotionsChosen_DrinksThemAway_AndLeavesTheRestAtHome()
        {
            using var hall = new Hall("TravelTests.Potions");
            EntityManager em = hall.Em;
            Entity a = hall.Villager(new int3(20, Hall.Floor, 22), 51), b = hall.Villager(new int3(21, Hall.Floor, 22), 52);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(hall.Pile), Item.HealingPotion, 4);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(hall.Pile), Item.CrawlerOil, 1);
            Alchemy.SetReserve(em, Potion.Healing, 1);
            Alchemy.SetPerGroup(em, Potion.Healing, 5);
            Alchemy.SetPerGroup(em, Potion.Oil, 1);
            Alchemy.SetPerGroup(em, Potion.Vigor, 3);
            Assert.AreEqual(0, Alchemy.PerGroup(em, Potion.Vigor), "só as que servem na estrada");
            hall.Tick();
            Assert.IsTrue(Travel.Send(em, new List<Entity> { a, b }, new int3(30, Hall.Floor, 30), TravelFaction.Village, "a emboscada", TravelErrand.Help, out Entity group, out string why), why);
            Assert.AreEqual(3, TravelPacks.Pending(em, Item.HealingPotion), "quatro menos a reserva de uma");
            em.AddComponentData(a, new Assaulting()); // em missão: não larga as doses
            em.AddComponentData(b, new Assaulting());
            for (int i = 0; i < 400 && (TravelPacks.Packing(em, group, a) || TravelPacks.Packing(em, group, b)); i++) hall.Tick();
            Assert.AreEqual(3, GroupPotions.Carried(em, a, Potion.Healing) + GroupPotions.Carried(em, b, Potion.Healing));
            Assert.AreEqual(1, GroupPotions.Carried(em, a, Potion.Oil) + GroupPotions.Carried(em, b, Potion.Oil));
            Assert.AreEqual(1, InPile(hall, Item.HealingPotion), "a reserva ficou");
            Assert.AreEqual(2, GroupPotions.Of(em, group).Count, "a ficha do grupo mostra as duas");
            Assert.IsTrue(hall.Until(a), "e o grupo parte e chega");

            // O save leva as doses e a escolha.
            int[] bag = GroupPotions.Capture(em, a);
            AlchemySave rules = JsonUtility.FromJson<AlchemySave>(JsonUtility.ToJson(AlchemySave.Capture(em)));
            Alchemy.SetPerGroup(em, Potion.Oil, 0);
            AlchemySave.Restore(em, rules);
            Assert.AreEqual(1, Alchemy.PerGroup(em, Potion.Oil));
            int doses = GroupPotions.Carried(em, a, Potion.Healing);
            GroupPotions.Lose(em, a);
            Assert.AreEqual(0, GroupPotions.Carried(em, a, Potion.Healing));
            GroupPotions.Restore(em, a, bag);
            Assert.AreEqual(doses, GroupPotions.Carried(em, a, Potion.Healing));

            // Ferido: bebe a que leva, sem ir ao estoque.
            Assert.Greater(doses, 0);
            VillagerNeeds n = em.GetComponentData<VillagerNeeds>(a);
            n.Health = 0.2f;
            em.SetComponentData(a, n);
            for (int i = 0; i < 80 && em.GetComponentData<VillagerNeeds>(a).Health < 0.5f; i++) hall.Tick();
            Assert.GreaterOrEqual(em.GetComponentData<VillagerNeeds>(a).Health, 0.5f, "bebeu");
            Assert.AreEqual(doses - 1, GroupPotions.Carried(em, a, Potion.Healing));
            Assert.AreEqual(1, InPile(hall, Item.HealingPotion));

            // Com um orc a dez blocos e a regra do óleo, o lutador passa o que o grupo leva.
            GroupPotions.Lose(em, a);
            GroupPotions.Put(em, a, Potion.Oil, 1);
            Villager who = em.GetComponentData<Villager>(a);
            who.Profession = Profession.Guard;
            em.SetComponentData(a, who);
            Alchemy.SetRule(em, Potion.Oil, PotionRule.FightersOil);
            for (int i = 0; i < 20; i++) hall.Tick();
            Assert.IsFalse(Alchemy.Active(em, a, Potion.Oil), "sem inimigo perto, guarda");
            Entity orc = em.CreateEntity(typeof(Raider));
            em.SetComponentData(orc, new Raider { Health = 20f, MaxHealth = 20f, Position = em.GetComponentData<VillagerBody>(a).Position + new float3(-10f, 0f, 0f) });
            for (int i = 0; i < 600 && !Alchemy.Active(em, a, Potion.Oil); i++)
            {
                VillagerNeeds fit = em.GetComponentData<VillagerNeeds>(a);
                fit.Food = fit.Energy = 1f;
                em.SetComponentData(a, fit);
                hall.Tick();
            }
            Assert.IsTrue(Alchemy.Active(em, a, Potion.Oil), $"passou o óleo na arma ({em.GetComponentData<VillagerTask>(a).Kind}, {em.GetComponentData<VillagerStatus>(a).Text}, {em.GetComponentData<WorldTime>(Colony.Ensure(em)).Hour:0.0} h, {em.GetComponentData<Villager>(a).Profession}, leva {GroupPotions.Carried(em, a, Potion.Oil)})");
            Assert.AreEqual(0, GroupPotions.Carried(em, a, Potion.Oil));
            em.DestroyEntity(orc);

            // Acabou a missão, em casa: o que sobrou vai para o estoque.
            em.RemoveComponent<Assaulting>(a);
            em.RemoveComponent<Assaulting>(b);
            for (int i = 0; i < 80 && (em.HasBuffer<PotionBag>(a) || em.HasBuffer<PotionBag>(b)); i++) hall.Tick();
            Assert.IsFalse(em.HasBuffer<PotionBag>(a) || em.HasBuffer<PotionBag>(b), "ninguém fica com elas");
        }

        /// <summary>
        /// A road with ladders on the Natural relief that the old budget of 60 000 cells could not
        /// find (line 10 of the measure of 19/12: it ran out 19 blocks from the end) is found, and
        /// quickly: the walk's budget, and each column worked out once per search.
        /// </summary>
        [Test]
        public void ALongRoadWithLadders_OnNaturalRelief_IsFound()
        {
            _w.Dispose();
            _w = new TravelWorld("TravelTests.Natural", road: false, config: VoxelWorldBootstrap.ConfigForTest(12345, 32));
            var route = new List<int3>();
            int3 from = _w.Feet(new int2(224, 96)), to = _w.Feet(new int2(224, 396));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.IsTrue(_w.Travel.RouteOnFoot(from, to, route, ladders: true), "a road, with ladders");
            Debug.Log($"[Travel] estrada com escada no relevo Natural: {route.Count} células em {clock.Elapsed.TotalMilliseconds:0} ms");
            Assert.Less(clock.Elapsed.TotalSeconds, 5.0, "found in a few seconds at most");
            Assert.Greater(_w.Travel.LadderBlocks(route, 0, out _), 0, "it needs ladders");
        }
    
        // ------------------------------------------------------------------ two levels, in the background

        /// <summary>
        /// A planned world (Medium): from the cradle to the place farthest from it, a road of more
        /// than 1 024 cells (the old limit of one route) is planned in two levels and walked to the
        /// end; saved half way and loaded, it goes on from the same spot on the same road.
        /// </summary>
        [Test, Timeout(1800000)]
        public void ARoadOfMoreThan1024Cells_IsWalked_AndGoesThroughTheSave()
        {
            _w.Dispose();
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor(12345, WorldSize.Medium);
            _w = new TravelWorld("TravelTests.Long", road: false, config: config);
            NativeArray<PlanPlace> plan = _w.Context.Map.Plan;
            Assert.IsTrue(WorldPlan.TryFind(plan, PlaceKind.Cradle, out PlanPlace cradle));
            int2 middle = (int2)math.round(cradle.Centre);
            int3 start = TravelMeasures.Stand(_w, middle, middle);
            PlanPlace far = default;
            float farthest = 0f;
            foreach (PlanPlace place in plan)
            {
                float d = math.csum(math.abs(place.Centre - cradle.Centre));
                if (place.Kind != PlaceKind.Cradle && d > farthest) { farthest = d; far = place; }
            }
            int3 end = TravelMeasures.Stand(_w, (int2)math.round(far.Centre + math.normalizesafe(cradle.Centre - far.Centre) * far.Radius), middle);
            // A village (for the save), its banner well off the road.
            ColonySetup.StartColony(Em, _w.Feet(new int2(40, 40)), 7, villagers: 0);
            Defense.SetRules(Em, new DefenseRules { Difficulty = Difficulty.Peaceful });

            Entity v = _w.Villager(start);
            int id = Em.GetComponentData<Villager>(v).Id;
            Entity group = _w.SendNow(new List<Entity> { v }, end, TravelFaction.Neighbour, "a vila distante");
            int cells = Em.GetBuffer<TravelStep>(group).Length;
            Debug.Log($"[Travel] {WorldPlan.Name(far.Kind)}: {cells} células de {start} a {end}");
            Assert.Greater(cells, TravelRules.OneRouteCells, "a road longer than one route could hold");
            for (int i = 0; i < 20000 && Em.GetComponentData<TravelGroup>(group).Progress < cells / 2; i++)
            {
                _w.Rested(v);
                _w.Tick();
            }
            TravelGroup half = Em.GetComponentData<TravelGroup>(group);
            Assert.GreaterOrEqual(half.Progress, cells / 2, "half way");
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));

            using var restored = new TravelWorld("TravelTests.LongRestored", road: false, config: config);
            GameSave.RestoreColony(restored.Em, dto);
            Colony.SetClock(restored.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            EntityManager em = restored.Em;
            Entity again = ColonyLog.Find(em, id);
            Entity back = em.GetComponentData<OnJourney>(again).Group;
            Assert.AreEqual(cells, em.GetBuffer<TravelStep>(back).Length, "the whole road");
            Assert.AreEqual(half.Progress, em.GetComponentData<TravelGroup>(back).Progress, 1e-3f, "from the same spot");
            for (int i = 0; i < 20000 && em.HasComponent<OnJourney>(again); i++)
            {
                restored.Rested(again);
                restored.Tick();
            }
            Assert.IsFalse(em.HasComponent<OnJourney>(again), "and it gets there");
            Assert.Less(math.distance(em.GetComponentData<VillagerBody>(again).Position.xz, VillagerBody.Centre(end).xz), 3f);
        }

        /// <summary>
        /// The road is planned in the background: the group waits "planning" (nobody on the road,
        /// nothing moving) and sets off when the plan is in. Saved while planning and loaded, it
        /// plans again and sets off.
        /// </summary>
        [Test]
        public void AGroupPlansInTheBackground_ThenSetsOff_AndPlanningGoesThroughTheSave()
        {
            _w.Village();
            _w.Travel.PlanAtOnce = false;
            Entity v = _w.Villager(_w.Along(140), Profession.Worker, 51);
            Assert.IsTrue(Travel.Send(Em, new List<Entity> { v }, _w.FarFeet, TravelFaction.Village, "o posto", TravelErrand.None, out Entity group, out string why), why);
            Assert.AreEqual(TravelState.Planning, Em.GetComponentData<TravelGroup>(group).State, "planning");
            Assert.AreEqual(0, Em.GetBuffer<TravelStep>(group).Length, "no road yet");
            StringAssert.Contains("planejando", Travel.Status(Em, v));

            // Saved while planning.
            GameSave.ColonyDto dto = JsonUtility.FromJson<GameSave.ColonyDto>(JsonUtility.ToJson(GameSave.Capture(Em)));
            int id = Em.GetComponentData<Villager>(v).Id;

            bool planned = false;
            for (int i = 0; i < 400 && !Em.HasComponent<Travelling>(v); i++)
            {
                _w.Rested(v);
                _w.Tick();
                if (Em.Exists(group) && Em.GetComponentData<TravelGroup>(group).State != TravelState.Planning) planned = true;
            }
            Assert.IsTrue(planned, "the plan came in");
            Assert.IsTrue(Em.HasComponent<Travelling>(v), "and they set off");
            Assert.Greater(Em.GetBuffer<TravelStep>(group).Length, 140, "the road to the far spot, 160 blocks on");

            using var restored = new TravelWorld("TravelTests.PlanningRestored");
            restored.Travel.PlanAtOnce = false;
            GameSave.RestoreColony(restored.Em, dto);
            Colony.SetClock(restored.Em, new ColonyClock { FixedDeltaTime = TravelWorld.Dt, TimeScale = 1f });
            Entity again = ColonyLog.Find(restored.Em, id);
            Entity back = restored.Em.GetComponentData<OnJourney>(again).Group;
            Assert.AreEqual(TravelState.Planning, restored.Em.GetComponentData<TravelGroup>(back).State, "still planning after the load");
            for (int i = 0; i < 400 && !restored.Em.HasComponent<Travelling>(again); i++)
            {
                restored.Rested(again);
                restored.Tick();
            }
            Assert.IsTrue(restored.Em.HasComponent<Travelling>(again), "planned again and on the road");
        }
    }

    /// <summary>
    /// Measures for reports (slow; the "medidas" group runs them, no other). Route searches on foot
    /// on generated relief, each one explained: found, or why not (start or end not standable,
    /// every reachable cell expanded, the budget spent, a route over the 1 024 cells of one), how
    /// many cells it expanded, the cell it got nearest the end and what lies just past it, and
    /// how long it took.
    /// </summary>
    public class TravelMeasures
    {
        const int Seed = 12345;

        static string Row(RouteProbe p, List<int3> route, TravelWorld w)
        {
            if (p.Found)
            {
                int blocks = w.Travel.LadderBlocks(route, 0, out int logs);
                return $"achou: {route.Count} células, {Hearth.Village.Travel.Length(route):0} blocos{(blocks > 0 ? $", escada {blocks} blocos ({logs} toras)" : "")}, {p.Milliseconds:0} ms";
            }
            return $"{p.Why}: {p.Expanded} expandidos, mais perto a {p.Left:0} do destino em {p.Nearest}, {p.Milliseconds:0} ms; depois: {p.Frontier}";
        }

        /// <summary>A search without new ladders and, if it fails, one with them.</summary>
        static string Search(TravelWorld w, int3 from, int3 to, int budget, List<int3> route)
        {
            RouteProbe flat = w.Travel.Probe(from, to, false, budget, route);
            if (flat.Found) return "sem escada " + Row(flat, route, w);
            RouteProbe ladder = w.Travel.Probe(from, to, true, budget, route);
            return $"sem escada [{flat.Why}, {flat.Expanded}, {flat.Milliseconds:0} ms] / com escada " + Row(ladder, route, w);
        }

        /// <summary>Loads every column within one of the line between two spots, and waits for it.</summary>
        static void LoadCorridor(TravelWorld w, int2 from, int2 to)
        {
            var columns = new HashSet<int2>();
            float length = math.distance((float2)from, (float2)to);
            for (float d = 0f; d <= length; d += 4f)
            {
                int2 at = from + (int2)math.round(math.normalizesafe((float2)(to - from)) * d);
                int2 c = w.Column(at);
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int2 k = c + new int2(dx, dz);
                    if (math.all(k >= 0) && math.all(k < w.Config.WorldSizeInColumns)) columns.Add(k);
                }
            }
            foreach (int2 c in columns) VoxelWorldBootstrap.RequestLoadAroundSurface(w.Em, w.Config, c, c, 1);
            for (int i = 0; i < 800; i++)
            {
                w.Tick();
                VoxelReader reader = VoxelReader.Create(w.Em);
                bool all = true;
                foreach (int2 c in columns)
                {
                    int2 mid = c * w.Config.SubchunkSize.xz + w.Config.SubchunkSize.xz / 2;
                    if (!reader.IsLoaded(w.Feet(mid))) { all = false; break; }
                }
                if (all) return;
            }
            Debug.Log("[Medida] corredor não terminou de carregar");
        }

        /// <summary>
        /// The 16 dry straight lines of 300 blocks of 18/12 (seed 12345, the default test world,
        /// which has the old terraced relief), and the same search on the game's Natural relief:
        /// each line under three conditions, (a) as the game searches, (b) with ten times the
        /// budget, (c) with the corridor between the two spots loaded.
        /// </summary>
        [Test, Timeout(7200000)]
        public void Measure_SixteenDryLines([Values(false, true)] bool natural)
        {
            VoxelWorldConfig config = natural ? VoxelWorldBootstrap.ConfigForTest(Seed, 32) : VoxelWorldBootstrap.DefaultConfig(Seed);
            using var w = new TravelWorld("TravelMeasures.Lines", road: false, config: config);
            Debug.Log($"[Medida] relevo {(natural ? "Natural" : "Patamares (o mundo padrão dos testes)")}, {config.WorldSizeInColumns.x * 16} blocos de lado, semente {Seed}");
            int2 size = w.Config.WorldSizeInColumns * w.Config.SubchunkSize.xz;
            var banners = new List<int2> { new int2(192, 368) };
            for (int z = 96; z <= size.y - 96; z += 64)
            for (int x = 96; x <= size.x - 96; x += 64)
                banners.Add(new int2(x, z));
            var route = new List<int3>();
            int lines = 0, foundA = 0, foundB = 0, foundC = 0;
            foreach (int2 home in banners)
            {
                if (lines >= 16) break;
                if (!Dry(w, home, home)) continue;
                for (int k = 0; k < 72 && lines < 16; k++)
                {
                    float angle = (k * 5f + 90f) * math.PI / 180f;
                    int2 at = home + (int2)math.round(new float2(math.cos(angle), math.sin(angle)) * 300);
                    if (math.any(at < 64) || math.any(at >= size - 64) || !Dry(w, home, at)) continue;
                    lines++;
                    int3 start = w.Feet(home), end = w.Feet(at);
                    string a = Search(w, start, end, 0, route);
                    if (a.Contains("achou")) foundA++;
                    string b = Search(w, start, end, TravelSystem.WalkBudget * 10, route);
                    if (b.Contains("achou")) foundB++;
                    LoadCorridor(w, home, at);
                    string c = Search(w, start, end, 0, route);
                    if (c.Contains("achou")) foundC++;
                    Debug.Log($"[Medida] linha {lines}: {home} -> {at}, reta {math.distance((float2)home, (float2)at):0}\n  (a) {a}\n  (b) {b}\n  (c) {c}");
                }
            }
            Debug.Log($"[Medida] resumo {(natural ? "Natural" : "Patamares")}: {lines} linhas; com rota (a) {foundA}, (b) {foundB}, (c) {foundC}");
            Assert.Greater(lines, 0);
        }

        /// <summary>
        /// A planned world (Small, 1 536 blocks, the game's relief): from the middle of the cradle
        /// to the near edge of every neighbouring town and special place, a search on foot with
        /// ladders, as the game searches and with ten times the budget.
        /// </summary>
        [Test, Timeout(7200000)]
        public void Measure_PlannedSmallWorld()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor(Seed, WorldSize.Small);
            using var w = new TravelWorld("TravelMeasures.Planned", road: false, config: config);
            Debug.Log($"[Medida] mundo com planta Pequeno ({config.WorldSizeInColumns.x * 16} blocos), semente {Seed}, feito em {clock.Elapsed.TotalSeconds:0.0} s");
            NativeArray<PlanPlace> plan = w.Context.Map.Plan;
            Assert.IsTrue(WorldPlan.TryFind(plan, PlaceKind.Cradle, out PlanPlace cradle), "a cradle");
            int3 start = Stand(w, (int2)math.round(cradle.Centre), (int2)math.round(cradle.Centre));
            var route = new List<int3>();
            foreach (PlanPlace place in plan)
            {
                if (place.Kind == PlaceKind.Cradle) continue;
                float2 back = math.normalizesafe(cradle.Centre - place.Centre);
                int2 edge = (int2)math.round(place.Centre + back * place.Radius);
                int3 end = Stand(w, edge, (int2)math.round(cradle.Centre));
                float straight = math.distance((float2)start.xz, (float2)end.xz);
                string a = Search(w, start, end, 0, route);
                string b = Search(w, start, end, TravelSystem.WalkBudget * 10, route);
                Debug.Log($"[Medida] {WorldPlan.Name(place.Kind)} ({place.Kind}): de {start} a {end}, reta {straight:0}, "
                    + $"{math.csum(math.abs(end.xz - start.xz))} células em linha de passos\n  (a) {a}\n  (b) {b}");
            }
        }

        /// <summary>
        /// Two levels (19/12): planned worlds of the three sizes and three seeds, from the cradle's
        /// middle to the near edge of every other place: found or not, cells, ladder blocks and
        /// logs (walkers), the orcs' road (no ladders, F-001), the whole search's time, and the worst frame
        /// the travel system takes with the plan in the background.
        /// </summary>
        [Test, Timeout(7200000)]
        public void Measure_TwoLevels([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size, [Values(12345u, 7u, 2024u)] uint seed)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor(seed, size);
            using var w = new TravelWorld("TravelMeasures.TwoLevels", road: false, config: config);
            Debug.Log($"[Medida2] {size} ({config.WorldSizeInColumns.x * 16} blocos), semente {seed}, mundo em {clock.Elapsed.TotalSeconds:0.0} s");
            NativeArray<PlanPlace> plan = w.Context.Map.Plan;
            Assert.IsTrue(WorldPlan.TryFind(plan, PlaceKind.Cradle, out PlanPlace cradle), "a cradle");
            int2 middle = (int2)math.round(cradle.Centre);
            int3 start = Stand(w, middle, middle);
            var route = new List<int3>();
            int places = 0, found = 0;
            double worstSearch = 0;
            foreach (PlanPlace place in plan)
            {
                if (place.Kind == PlaceKind.Cradle) continue;
                places++;
                float2 back = math.normalizesafe(cradle.Centre - place.Centre);
                int3 end = Stand(w, (int2)math.round(place.Centre + back * place.Radius), middle);
                float straight = math.distance((float2)start.xz, (float2)end.xz);
                clock.Restart();
                bool walk = w.Travel.RouteOnFoot(start, end, route, ladders: true);
                double walkMs = clock.Elapsed.TotalMilliseconds;
                int cells = route.Count, logs = 0, blocks = 0;
                float length = Hearth.Village.Travel.Length(route);
                if (walk) blocks = w.Travel.LadderBlocks(route, 0, out logs);
                clock.Restart();
                bool climb = w.Travel.RouteOnFoot(start, end, route);
                double climbMs = clock.Elapsed.TotalMilliseconds;
                // The same road planned in the background, as the game plans it: the worst frame.
                w.Travel.PlanAtOnce = false;
                w.Travel.WorstFrameMs = 0;
                Entity v = w.Villager(start, Profession.Worker, 60);
                Hearth.Village.Travel.Send(w.Em, new List<Entity> { v }, end, TravelFaction.Neighbour, "medida", TravelErrand.None, out Entity g, out _);
                int frames = 0;
                while (frames < 600 && w.Em.Exists(g) && w.Em.GetComponentData<TravelGroup>(g).State == TravelState.Planning) { w.Tick(); frames++; }
                double frame = w.Travel.WorstFrameMs;
                w.Em.DestroyEntity(v);
                w.Travel.PlanAtOnce = true;
                if (walk) found++;
                worstSearch = math.max(worstSearch, walkMs);
                Debug.Log($"[Medida2] {size} {seed} {WorldPlan.Name(place.Kind)}: reta {straight:0}; a pé {(walk ? $"achou, {cells} células, {length:0} blocos" : "NÃO achou")}"
                    + $"{(walk ? $", escada {blocks} blocos ({logs} toras)" : "")}, {walkMs:0} ms; orcs {(climb ? "acham" : "NÃO acham")} ({climbMs:0} ms); "
                    + $"em segundo plano: {frames} quadros, pior quadro {frame:0.0} ms");
            }
            Debug.Log($"[Medida2] resumo {size} {seed}: {found} de {places} com rota a pé; busca mais longa {worstSearch:0} ms");
        }

        /// <summary>
        /// 22/12: o acampamento orc só nasce de onde um bando chega a pé ao estandarte. Nos três tamanhos
        /// e nos dois relevos, com três estandartes no berço de cada semente: quantos alcançam, quantos
        /// caíram no último caso e quanto a escolha custa (tempo até a resposta, e o que prende o quadro).
        /// E o lugar do clã que migra, pela mesma regra.
        /// </summary>
        [Test, Timeout(1800000)]
        public void Measure_CampSites([Values(WorldSize.Small, WorldSize.Medium, WorldSize.Large)] WorldSize size,
            [Values(TerrainStyles.Highlands, TerrainStyles.Natural)] byte style, [Values(12345u, 7u, 2024u, 99u)] uint seed)
        {
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor(seed, size);
            config.TerrainStyle = style;
            int reach = 0, last = 0, routes = 0;
            double worst = 0, frame = 0, total = 0;
            var gaps = new System.Text.StringBuilder();
            using var w = new TravelWorld("TravelMeasures.CampSites", road: false, config: config);
            Assert.IsTrue(WorldPlan.TryFind(w.Context.Map.Plan, PlaceKind.Cradle, out PlanPlace cradle), "a cradle");
            int2 middle = (int2)math.round(cradle.Centre);
            Entity colony = Colony.Ensure(w.Em);
            w.Em.AddComponentData(colony, new ColonyBanner());
            Defense.SetRules(w.Em, new DefenseRules { Difficulty = Difficulty.Normal });
            w.Raids = w.World.CreateSystemManaged<RaidSystem>();
            var route = new List<int3>();
            foreach (int2 off in new[] { new int2(0, 0), new int2(40, 24), new int2(-32, 40) })
            {
                int3 home = Stand(w, middle + off, middle + new int2(64, 0));
                w.Em.SetComponentData(colony, new ColonyBanner { Cell = home });
                if ((OrcCamps.FrontEntity(w.Em) != Entity.Null)) OrcCamps.Clear(w.Em);
                w.Travel.PlanAtOnce = false;
                for (int i = 0; i < 60000 && !(OrcCamps.FrontEntity(w.Em) != Entity.Null); i++)
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    w.Raids.Update();
                    frame = math.max(frame, clock.Elapsed.TotalMilliseconds);
                    if (!(OrcCamps.FrontEntity(w.Em) != Entity.Null)) System.Threading.Thread.Sleep(1);
                }
                Assert.IsTrue((OrcCamps.FrontEntity(w.Em) != Entity.Null), "um acampamento");
                w.Travel.PlanAtOnce = true;
                int2 at = OrcCamps.FrontCamp(w.Em).Location;
                Assert.IsTrue(w.Travel.GroundAt(w.Feet(at), out int3 camp));
                w.Travel.GroundAt(home, out int3 goal);
                bool walks = w.Travel.RouteLater(w.Em.CreateEntity(), camp, goal, route, nearWithin: CampRules.AnyDistance) == RouteAnswer.Found && route[route.Count - 1].Equals(goal);
                Assert.AreEqual(w.Raids.SiteGap <= 0f, walks, "o que a escolha diz é o que a viagem acha");
                if (walks) reach++;
                else { last++; gaps.Append($" {w.Raids.SiteGap:0}"); }
                routes += w.Raids.SiteRoutes;
                total += w.Raids.SiteMs;
                worst = math.max(worst, w.Raids.SiteMs);
            }
            Debug.Log($"[MedidaAcampamento] {size} {TerrainStyles.Name(style)} semente {seed}: alcança {reach}, último caso {last}{(last > 0 ? " (faltam" + gaps + ")" : "")}, "
                + $"rotas {routes}, em segundo plano {total / 3:0} ms em média e {worst:0} no pior, maior quadro {frame:0.0} ms");

            // O clã: a borda, o lugar e a volta do lugar à vila.
            if (!WorldEvents.Force(w.Em, WorldEventKind.Migration, w.Now)) { Debug.Log($"[MedidaClã] {size} {TerrainStyles.Name(style)} semente {seed}: o evento não coube"); return; }
            var time = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 400 && !Migration.Of(w.Em).Planned && Migration.Of(w.Em).Tries < Migration.Of(w.Em).MostTries; i++) WorldEvents.Second(w.Em, w.Now);
            MigrationState m = Migration.Of(w.Em);
            Debug.Log($"[MedidaClã] {size} {TerrainStyles.Name(style)} semente {seed}: {(m.Planned ? m.LastResort ? $"{(m.Isolated ? "vila isolada pelo relevo" : "último caso")}, faltam {m.SpareGap:0}" : "alcança" : "sem lugar, o clã não vem")}, "
                + $"tentativa {m.Tries + 1}, {m.Length:0} blocos, {time.ElapsedMilliseconds} ms em segundo plano");
        }

        /// <summary>Ground to stand on at a spot, or the nearest towards another (every 8 blocks).</summary>
        internal static int3 Stand(TravelWorld w, int2 at, int2 towards)
        {
            float2 dir = math.normalizesafe((float2)(towards - at));
            for (int k = 0; k < 24; k++)
            {
                int2 xz = at + (int2)math.round(dir * 8f * k);
                if (w.Travel.GroundAt(w.Feet(xz), out int3 feet) && w.Travel.StandsOnFoot(feet)) return feet;
            }
            return w.Feet(at);
        }

        /// <summary>No water and no bare rock on the line between two spots (every two blocks, and round the end).</summary>
        static bool Dry(TravelWorld w, int2 from, int2 to)
        {
            float length = math.distance((float2)from, (float2)to);
            for (float d = 0f; d <= length; d += 2f)
            {
                int2 at = from + (int2)math.round(math.normalizesafe((float2)(to - from)) * d);
                TerrainColumn c = TerrainGenerator.Column(at.x, at.y, w.Context);
                if (c.HasWater || c.Rocky) return false;
            }
            for (int dz = -12; dz <= 12; dz += 4)
            for (int dx = -12; dx <= 12; dx += 4)
            {
                TerrainColumn c = TerrainGenerator.Column(to.x + dx, to.y + dz, w.Context);
                if (c.HasWater || c.Rocky) return false;
            }
            return true;
        }
    }
}
