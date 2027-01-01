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
    /// Benchmarks and abuse: the colony pushed past what play normally reaches (many villagers,
    /// every system at once, thousands of items, everyone starving, fast clock), checking both the
    /// frame budget and that nothing breaks (no one dies, nothing vanishes, no one ends in rock).
    /// Each logs a [Stress] line with its numbers.
    /// </summary>
    [Category("Stress"), Category("Slow")]
    public class StressTests
    {
        sealed class Colony40 : System.IDisposable
        {
            public readonly Unity.Entities.World World;
            public EntityManager Em => World.EntityManager;
            readonly SystemHandle _streaming, _edit;
            readonly List<SystemBase> _managed = new List<SystemBase>();
            readonly System.Diagnostics.Stopwatch _watch = new System.Diagnostics.Stopwatch();
            public double Worst;
            public int Slow, Frames;
            /// <summary>Slow frames where path searching took more than half the frame.</summary>
            public int SlowFromPaths, SlowFromIslands, SlowWithGc;
            /// <summary>For slow frames: the villager step that took longest, counted.</summary>
            public readonly Dictionary<string, int> SlowSteps = new Dictionary<string, int>();
            public double WorstPathMs;
            public int3 Banner;
            public Entity Pile;

            public Colony40(string name)
            {
                World = new Unity.Entities.World(name);
                World.CreateSystem<BlockRegistrySystem>();
                _streaming = World.CreateSystem<SubchunkStreamingSystem>();
                _managed.Add(World.CreateSystemManaged<ConstructionSystem>());
                _managed.Add(World.CreateSystemManaged<StockSystem>());
                _managed.Add(World.CreateSystemManaged<VillagerSystem>());
                _edit = World.CreateSystem<VoxelEditSystem>();
                _managed.Add(World.CreateSystemManaged<MechanicsSystem>());
                _managed.Add(World.CreateSystemManaged<TownSystem>());
                _managed.Add(World.CreateSystemManaged<MilestoneSystem>());
                _managed.Add(World.CreateSystemManaged<TownRankSystem>());
                _managed.Add(World.CreateSystemManaged<GuideSystem>());
            }

            public void Start(int villagers, uint seed = 9, byte style = TerrainStyles.Terraces)
            {
                VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig(12345);
                config.TerrainStyle = style;
                VoxelWorldBootstrap.CreateWorld(Em, config);
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(Em);
                Banner = new int3(192, TerrainGenerator.SurfaceHeight(192, 368, ctx) + 1, 368);
                VoxelWorldBootstrap.RequestLoadAroundSurface(Em, config, Banner.xz / 16 - 4, Banner.xz / 16 + 4, 1);
                Tick(false);
                Pile = ColonySetup.StartColony(Em, Banner, seed, villagers: villagers);
            }

            /// <summary>Time spent in each system while measuring (ms), to see who costs what.</summary>
            public readonly Dictionary<string, double> BySystem = new Dictionary<string, double>();
            readonly System.Diagnostics.Stopwatch _part = new System.Diagnostics.Stopwatch();

            void Run(SystemBase system, bool measure)
            {
                if (!measure) { system.Update(); return; }
                _part.Restart();
                system.Update();
                _part.Stop();
                string name = system.GetType().Name;
                BySystem.TryGetValue(name, out double ms);
                BySystem[name] = ms + _part.Elapsed.TotalMilliseconds;
            }

            /// <summary>The costliest systems, for the log, and what the pathfinder did.</summary>
            public string Costs()
            {
                var list = new List<KeyValuePair<string, double>>(BySystem);
                list.Sort((a, b) => b.Value.CompareTo(a.Value));
                var text = new System.Text.StringBuilder();
                foreach (var pair in list) text.Append($"{pair.Key} {pair.Value / System.Math.Max(1, Frames):0.00} ms; ");
                int frames = System.Math.Max(1, Frames);
                double searchMs = Nav.SearchTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                text.Append($"paths: {Nav.Searches / (float)frames:0.0} a frame ({Nav.Failures / (float)frames:0.00} failed, {Nav.FailedExpansions / System.Math.Max(1, Nav.Failures)} nodes each), {searchMs / frames:0.00} ms a frame");
                return text.ToString();
            }

            /// <summary>One frame of every system; the whole frame is timed when measuring.</summary>
            public void Tick(bool measure)
            {
                long before = _watch.ElapsedTicks;
                long searchBefore = Nav.SearchTicks;
                long islandsBefore = NavIslands.Ticks;
                int gcBefore = System.GC.CollectionCount(0);
                double cpuBefore = measure ? MedidaDeTempo.ProcessadorMs() : 0;
                if (measure) _watch.Start();
                _streaming.Update(World.Unmanaged);
                Run(_managed[0], measure);
                Run(_managed[1], measure);
                Run(_managed[2], measure);
                _edit.Update(World.Unmanaged);
                for (int i = 3; i < _managed.Count; i++) Run(_managed[i], measure);
                if (!measure) return;
                _watch.Stop();
                _cpuMs += MedidaDeTempo.ProcessadorMs() - cpuBefore;
                double ms = (_watch.ElapsedTicks - before) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                double pathMs = (Nav.SearchTicks - searchBefore) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Worst = System.Math.Max(Worst, ms);
                WorstPathMs = System.Math.Max(WorstPathMs, pathMs);
                double islandsMs = (NavIslands.Ticks - islandsBefore) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (ms > 16.0)
                {
                    Slow++;
                    if (pathMs > ms * 0.5) SlowFromPaths++;
                    else if (islandsMs > ms * 0.5) SlowFromIslands++;
                    if (System.GC.CollectionCount(0) != gcBefore) SlowWithGc++;
                    string step = VillagerSystem.SlowStep == -2 ? "setup" : VillagerSystem.SlowStep == -1 ? "decide" : ((TaskKind)VillagerSystem.SlowStep).ToString();
                    step += $" {VillagerSystem.SlowStepMs:0}ms";
                    SlowSteps.TryGetValue(step, out int n);
                    SlowSteps[step] = n + 1;
                }
                Frames++;
            }

            double _cpuMs;
            /// <summary>Processador da linha principal por quadro (sem a espera pelos outros programas da máquina).</summary>
            public double AverageCpu => Frames > 0 ? _cpuMs / Frames : 0;

            public double Average => Frames > 0 ? _watch.Elapsed.TotalMilliseconds / Frames : 0;

            public void ResetClock()
            {
                BySystem.Clear();
                Nav.SearchTicks = 0;
                Nav.Searches = Nav.Failures = Nav.FailedExpansions = 0;
                _watch.Reset();
                _cpuMs = 0;
                Worst = 0;
                Slow = 0;
                SlowFromPaths = SlowFromIslands = SlowWithGc = 0;
                SlowSteps.Clear();
                WorstPathMs = 0;
                Frames = 0;
            }

            public List<Entity> Villagers()
            {
                using var q = Em.CreateEntityQuery(typeof(Hearth.Village.Villager));
                using var all = q.ToEntityArray(Allocator.Temp);
                var list = new List<Entity>();
                foreach (Entity v in all) if (!Em.GetComponentData<Hearth.Village.Villager>(v).IsTrader) list.Add(v);
                return list;
            }

            /// <summary>Nobody dies, nobody is lost in rock or in NaN, nothing negative anywhere.</summary>
            public void AssertSane(string when)
            {
                VoxelReader reader = VoxelReader.Create(Em);
                foreach (Entity v in Villagers())
                {
                    VillagerBody b = Em.GetComponentData<VillagerBody>(v);
                    Assert.IsFalse(math.any(math.isnan(b.Position)), $"{when}: a villager's position is NaN");
                    // Quem sobe ou desce por um andaime passa por dentro da coluna (uma armação aberta): não é rocha.
                    int3 head = b.Feet + new int3(0, 1, 0);
                    if (reader.IsLoaded(b.Feet) && reader.Block(b.Feet) == BlockIds.Scaffold && reader.IsSolid(head))
                        Debug.Log($"[Stress] {when}: {Em.GetComponentData<Hearth.Village.Villager>(v).Name} on the scaffold at {b.Feet} (walking {Em.GetComponentData<PathState>(v).Active})");
                    Assert.IsFalse(reader.IsLoaded(b.Feet) && reader.IsStructural(b.Feet) && reader.IsStructural(head),
                        $"{when}: {Em.GetComponentData<Hearth.Village.Villager>(v).Name} is inside rock at {b.Feet} (blocks {reader.Block(b.Feet)} and {reader.Block(head)}, position {b.Position}, "
                        + $"{Em.GetComponentData<VillagerTask>(v).Kind}, path {Em.GetComponentData<PathState>(v).Next} of {Em.GetBuffer<PathStep>(v).Length}, walking {Em.GetComponentData<PathState>(v).Active})");
                    VillagerNeeds n = Em.GetComponentData<VillagerNeeds>(v);
                    Assert.Greater(n.Health, 0f, $"{when}: nobody dies of neglect");
                    Assert.GreaterOrEqual(n.Mood, Thoughts.Floor - 1e-4f, $"{when}: the mood floor holds");
                }
                Entity colony = Colony.Ensure(Em);
                Assert.GreaterOrEqual(Em.GetComponentData<Treasury>(colony).Coins, 0, $"{when}: no debt");
                ColonyStock stock = Colony.Stock(Em);
                for (int i = 0; i < ColonyStock.ItemCount; i++)
                    Assert.GreaterOrEqual(stock.Get((Item)i), 0, $"{when}: {(Item)i} never below zero");
            }

            public void Dispose() => World.Dispose();
        }

        static readonly Profession[] Trades =
        {
            Profession.Worker, Profession.Tanner, Profession.Weaver, Profession.Farmer,
            Profession.Carpenter, Profession.Cook, Profession.Smith, Profession.Mason,
        };

        /// <summary>A base da fase de otimização. O que é correção (ninguém na rocha, ninguém morre, nada
        /// negativo) tem de passar sempre e não depende da máquina; o tempo é medida (MedidaDeTempo).</summary>
        [Test]
        public void FortyVillagers_EverySystemAtOnce_AtFourTimesSpeed_StayWithinBudget() =>
            EverySystemAtOnce("Forty", 40, 2700, 10.0); // a minute and a half of play at 30 fps, six game minutes at 4x

        /// <summary>O teto (de teste) da vila principal, com tudo ao mesmo tempo. Aqui o alvo de tempo é o da
        /// fase de otimização que vem (100 aldeões a 100 quadros por segundo): por ora só se registra.</summary>
        [Test]
        public void AHundredVillagers_TheVillagesCeiling_EverySystemAtOnce_StaysSane() =>
            EverySystemAtOnce("Hundred", ImmigrationCheck.MostPeople, 900, 0);

        /// <summary>A mesma vila cheia no relevo que o jogo oferece ao criar um mundo (a de cima fica no antigo, para comparar
        /// com as medidas que já existem).</summary>
        [Test]
        public void AHundredVillagers_OnTheGamesRelief_StaysSane() =>
            EverySystemAtOnce("HundredHighlands", ImmigrationCheck.MostPeople, 900, 0, TerrainStyles.Highlands);

        void EverySystemAtOnce(string name, int count, int frames, double target, byte style = TerrainStyles.Terraces)
        {
            using var c = new Colony40(name);
            c.Start(count, style: style);
            EntityManager em = c.Em;
            List<Entity> people = c.Villagers();
            Assert.AreEqual(count, people.Count, "todos chegaram");
            for (int i = 0; i < people.Count; i++)
            {
                Hearth.Village.Villager v = em.GetComponentData<Hearth.Village.Villager>(people[i]);
                v.Profession = Trades[i % Trades.Length];
                v.Experience = (i * 13) % 80;
                v.Retired = i % 40 == 39;
                em.SetComponentData(people[i], v);
            }
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(c.Pile);
            StockpileOps.Deposit(slots, Item.Log, 120);
            StockpileOps.Deposit(slots, Item.Stone, 120);
            StockpileOps.Deposit(slots, Item.Grain, 40);
            StockpileOps.Deposit(slots, Item.Apple, 40);
            StockpileOps.Deposit(slots, Item.IronOre, 20);
            StockpileOps.Deposit(slots, Item.Coal, 20);
            em.SetComponentData(Colony.Ensure(em), new Treasury { Coins = 2000 });
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 1f / 30f, TimeScale = 4f });

            // Three houses, the workshops, orders of every kind, trees to cut, a festival and a master.
            ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(c.Banner + new int3(5, 0, 5)), out _, builders: 0);
            ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(c.Banner + new int3(-14, 0, 6)), out _, builders: 0);
            ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(c.Banner + new int3(6, 0, -14)), out _, builders: 0);
            foreach ((PartKind kind, int3 at) in new[]
            {
                (PartKind.Oven, new int3(-6, 0, -4)), (PartKind.Forge, new int3(-6, 0, -7)), (PartKind.Anvil, new int3(-2, 0, -6)), (PartKind.Smelter, new int3(-12, 0, -7)),
                (PartKind.MasonBench, new int3(-9, 0, -4)), (PartKind.MarketStall, new int3(3, 0, -6)), (PartKind.TrainingDummy, new int3(6, 0, -6)),
            })
                MechanicsApi.TryPlace(em, kind, c.Banner + at, 0, out _, built: true);
            for (int r = 0; r < Recipes.All.Length; r++) ProductionApi.AddOrder(em, r, OrderMode.Once, 2);
            ColonySetup.MarkNearbyTrees(em, c.Banner, 20);
            Spending.HoldFestival(em, out _);
            Spending.InviteMaster(em, Profession.Carpenter, out _);

            for (int i = 0; i < 90; i++) c.Tick(false); // warm up
            c.ResetClock();
            Nav.FailureLog = new List<(int3, int3, int, bool)>();
            NavIslands.Refused = NavIslands.Rebuilt = 0;
            for (int i = 0; i < frames; i++)
            {
                c.Tick(true);
                if (i % 90 == 0) c.AssertSane($"frame {i}"); // fora do cronômetro
                if (i % 450 == 0)
                {
                    Debug.Log($"[Stress] {people.Count} villagers, frame {i}: {c.Average:0.0} ms a frame so far; {c.Costs()}");
                }
            }
            c.AssertSane("the end");
            // Mais rápido, e trabalhando o mesmo: quanto da obra saiu no mesmo tempo de jogo.
            int laid = 0, asked = 0;
            using (var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask)))
            using (NativeArray<Entity> sites = q.ToEntityArray(Allocator.Temp))
                foreach (Entity site in sites) foreach (BuildTask t in em.GetBuffer<BuildTask>(site, true)) { asked++; if (t.Done) laid++; }
            Debug.Log($"[Stress] {people.Count} villagers, obra: {laid} de {asked} blocos; toras {Colony.Stock(em).Get(Item.Log)}, pedra {Colony.Stock(em).Get(Item.Stone)}");
            Debug.Log($"[Stress] {people.Count} villagers, failed searches: {FailureSummary(Nav.FailureLog)}; turned down by the islands without a search: {NavIslands.Refused}, columns labelled: {NavIslands.Rebuilt}");
            Nav.FailureLog = null;
            Debug.Log($"[Stress] {people.Count} villagers, every system, 4x: {c.Average:0.00} ms a frame on average ({c.AverageCpu:0.00} ms of processor), worst {c.Worst:0.0} ms, {c.Slow} frames over 16 ms ({c.SlowFromPaths} of them mostly path search, {c.SlowFromIslands} mostly the islands, {c.SlowWithGc} with a garbage collection; worst search frame {c.WorstPathMs:0.0} ms; slowest villager step in those frames: {string.Join(", ", c.SlowSteps)}); by system: {c.Costs()}");
            if (target > 0) MedidaDeTempo.Conferir($"a simulação inteira por quadro com {people.Count} aldeões", c.Average, c.AverageCpu, target, c.Slow, 8, frames);
        }

        [Test]
        public void ThousandsOfItems_AreHauled_AndNoneIsLost()
        {
            using var c = new Colony40("Storm");
            c.Start(20, 11);
            EntityManager em = c.Em;
            foreach (Entity v in c.Villagers())
            {
                Hearth.Village.Villager w = em.GetComponentData<Hearth.Village.Villager>(v);
                w.Profession = Profession.Worker;
                em.SetComponentData(v, w);
            }
            // Room for it all: twenty more piles round the banner.
            for (int p = 0; p < 20; p++)
                StockpileOps.Create(em, c.Banner + new int3(-20 + (p % 5) * 8, 0, 8 + (p / 5) * 6), new int2(5, 4));
            int Count(Item item)
            {
                int n = 0;
                using (var q = em.CreateEntityQuery(typeof(GroundItem)))
                using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                    foreach (GroundItem g in all) if (g.Item == item) n += g.Count;
                using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
                using (var piles = q.ToEntityArray(Allocator.Temp))
                    foreach (Entity p in piles) n += StockpileOps.Count(em.GetBuffer<StockpileSlot>(p), item);
                using (var q = em.CreateEntityQuery(typeof(Carrying)))
                using (var all = q.ToComponentDataArray<Carrying>(Allocator.Temp))
                    foreach (Carrying h in all) if (h.Item == item) n += h.Count;
                return n;
            }
            Tick(c, 2);
            int stoneBefore = Count(Item.Stone), coalBefore = Count(Item.Coal);
            var rnd = new Unity.Mathematics.Random(5);
            for (int i = 0; i < 300; i++)
            {
                int3 at = c.Banner + new int3(rnd.NextInt(-24, 25), 0, rnd.NextInt(-24, 25));
                StockpileOps.Drop(em, i % 2 == 0 ? Item.Stone : Item.Coal, 10, at);
            }
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 1f / 30f, TimeScale = 4f });
            c.ResetClock();
            for (int i = 0; i < 2400; i++)
            {
                foreach (Entity v in c.Villagers())
                {
                    VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                    n.Food = 1f; n.Energy = 1f;
                    em.SetComponentData(v, n);
                }
                c.Tick(true);
            }
            c.AssertSane("after the storm");
            Assert.AreEqual(stoneBefore + 1500, Count(Item.Stone), "every stone is somewhere: ground, pile or hands");
            Assert.AreEqual(coalBefore + 1500, Count(Item.Coal), "every lump of coal too");
            int onGround = 0;
            using (var q = em.CreateEntityQuery(typeof(GroundItem)))
            using (var all = q.ToComponentDataArray<GroundItem>(Allocator.Temp))
                foreach (GroundItem g in all) onGround += g.Count;
            Debug.Log($"[Stress] 3000 items, 20 haulers: {c.Average:0.00} ms a frame, worst {c.Worst:0.0} ms, {onGround} still on the ground after 80 s; by system: {c.Costs()}");
            Assert.Less(c.Average, 8.0, "hauling thousands of items stays cheap");
            Assert.Less(onGround, 3000, "and they get on with it");
        }

        /// <summary>What the failed searches were after: how many, how many gave up at the budget,
        /// how many different goals, the commonest ones and how far they were.</summary>
        static string FailureSummary(List<(int3 Start, int3 Goal, int Goals, bool Capped)> log)
        {
            if (log == null || log.Count == 0) return "none";
            var byGoal = new Dictionary<int3, int>();
            int capped = 0, many = 0;
            float far = 0f;
            foreach (var f in log)
            {
                byGoal.TryGetValue(f.Goal, out int n);
                byGoal[f.Goal] = n + 1;
                if (f.Capped) capped++;
                if (f.Goals > 1) many++;
                far += math.distance(f.Start, f.Goal);
            }
            var top = new List<KeyValuePair<int3, int>>(byGoal);
            top.Sort((a, b) => b.Value.CompareTo(a.Value));
            var text = new System.Text.StringBuilder($"{log.Count} ({capped} at the budget, {many} with several goals), {byGoal.Count} different goals, {far / log.Count:0} voxels away on average; commonest:");
            for (int i = 0; i < math.min(5, top.Count); i++) text.Append($" {top[i].Key} x{top[i].Value}");
            return text.ToString();
        }

        static void Tick(Colony40 c, int n)
        {
            for (int i = 0; i < n; i++) c.Tick(false);
        }

        [Test]
        public void EveryoneStarvingAndExhausted_NoFoodNoBeds_NobodyDies_AndItStaysCheap()
        {
            using var c = new Colony40("Famine");
            c.Start(24, 13);
            EntityManager em = c.Em;
            // Empty every pile: no food anywhere, no beds, everyone at zero.
            using (var q = em.CreateEntityQuery(typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles) em.GetBuffer<StockpileSlot>(p).Clear();
            foreach (Entity v in c.Villagers())
                em.SetComponentData(v, new VillagerNeeds { Food = 0f, Energy = 0f, Mood = Thoughts.Floor, Health = 0.05f });
            Colony.SetClock(em, new ColonyClock { FixedDeltaTime = 1f / 30f, TimeScale = 4f });
            c.ResetClock();
            for (int i = 0; i < 2400; i++)
            {
                c.Tick(true);
                if (i % 400 == 0) c.AssertSane($"famine frame {i}");
            }
            c.AssertSane("after the famine");
            Debug.Log($"[Stress] 24 starving, no food or beds: {c.Average:0.00} ms a frame, worst {c.Worst:0.0} ms; by system: {c.Costs()}");
            Assert.Less(c.Average, 8.0, "despair costs no more than work");
        }

        [Test]
        public void ABigVillage_SavesAndLoads_Quickly()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aconchego-stress-save");
            if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            try
            {
                int villagers, parts;
                double saveMs;
                using (var c = new Colony40("BigSave"))
                {
                    c.Start(40, 17);
                    EntityManager em = c.Em;
                    for (int x = 0; x < 6; x++)
                    for (int z = 0; z < 6; z++)
                        MechanicsApi.TryPlace(em, PartKind.Chair, c.Banner + new int3(-12 + x * 2, 0, -12 + z * 2), 0, out _, built: true, check: false);
                    Tick(c, 30);
                    villagers = c.Villagers().Count;
                    using (var q = em.CreateEntityQuery(typeof(MechanicalPart))) parts = q.CalculateEntityCount();
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    GameSave.Save(em, folder);
                    saveMs = watch.Elapsed.TotalMilliseconds;
                }
                using (var c = new Colony40("BigLoad"))
                {
                    EntityManager em = c.Em;
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    GameSave.ColonyDto dto = GameSave.BeginLoad(em, folder);
                    using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                        VoxelWorldBootstrap.RequestLoadAroundSurface(em, q.GetSingleton<VoxelWorldConfig>(), dto.banner.I.xz / 16 - 4, dto.banner.I.xz / 16 + 4, 1);
                    c.Tick(false);
                    c.Tick(false);
                    GameSave.RestoreColony(em, dto);
                    double loadMs = watch.Elapsed.TotalMilliseconds;
                    Assert.AreEqual(villagers, c.Villagers().Count, "every villager came back");
                    using (var q = em.CreateEntityQuery(typeof(MechanicalPart))) Assert.AreEqual(parts, q.CalculateEntityCount(), "and every placed object");
                    Debug.Log($"[Stress] save of 40 villagers and {parts} objects: {saveMs:0} ms; load {loadMs:0} ms");
                    Assert.Less(saveMs, 3000, "saving a big village takes a moment, not a wait");
                    Assert.Less(loadMs, 5000);
                    Tick(c, 30);
                    c.AssertSane("after loading");
                }
            }
            finally
            {
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
            }
        }

        /// <summary>Long walks over real terrain (cliffs, slopes, trees): paths 40 to 64 voxels long,
        /// with and without a road, must stay well inside the search budget (roads weaken the
        /// pathfinder's estimate, so this watches what that costs).</summary>
        [Test]
        public void LongPathsOverRealTerrain_StayWithinTheSearchBudget()
        {
            using var c = new Colony40("LongPaths");
            c.Start(1);
            EntityManager em = c.Em;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            VoxelReader reader = VoxelReader.Create(em);
            var path = new List<int3>();
            var goal = new List<int3>(1);
            int tried = 0, found = 0, worst = 0, capped = 0, reachableBeyond = 0, beyondExpansions = 0;
            long foundTotal = 0;
            long total = 0;
            var watch = new System.Diagnostics.Stopwatch();
            double worstMs = 0;
            for (int k = 0; k < 24; k++)
            {
                float angle = k * math.PI * 2f / 24f;
                float radius = 40 + (k % 3) * 12;
                int2 xz = c.Banner.xz + (int2)math.round(new float2(math.cos(angle), math.sin(angle)) * radius);
                if (!Nav.TryStandNear(ref reader, xz, TerrainGenerator.SurfaceHeight(xz.x, xz.y, ctx) + 1, 3, out int3 to)) continue;
                tried++;
                goal.Clear();
                goal.Add(to);
                Nav.Expansions = 0;
                watch.Restart();
                bool ok = Nav.FindPath(ref reader, c.Banner, goal, path);
                watch.Stop();
                worstMs = System.Math.Max(worstMs, watch.Elapsed.TotalMilliseconds);
                if (ok) { found++; foundTotal += Nav.Expansions; }
                else if (Nav.LastCapped)
                {
                    capped++;
                    // How far was it really? The same search with a budget twenty times as big.
                    Nav.Expansions = 0;
                    bool far = Nav.FindPath(ref reader, c.Banner, goal, path, Nav.MaxExpansions * 20);
                    if (far) reachableBeyond++;
                    beyondExpansions = math.max(beyondExpansions, far ? Nav.Expansions : 0);
                    Nav.Expansions = 0;
                    Nav.FindPath(ref reader, c.Banner, goal, path); // back to the normal budget's numbers
                }
                total += Nav.Expansions;
                worst = math.max(worst, Nav.Expansions);
            }
            Debug.Log($"[Stress] long paths: {found}/{tried} found, {tried - found - capped} with no way there (cliffs), {capped} given up at the budget ({reachableBeyond} of them reachable with up to {beyondExpansions} nodes); {total / math.max(1, tried)} expansions on average, worst {worst}, worst {worstMs:0.0} ms");
            Assert.Greater(tried, 12, "enough standing spots around");
            Assert.Greater(found, tried / 3, "a good part of the land around is reachable");
            // Terraced land leaves islands no one can walk to (cliffs with no way up): a search
            // there runs to its budget. What matters is that the budget never cuts off a way that
            // exists: none of those is reachable even with twenty times the budget.
            Assert.AreEqual(0, reachableBeyond, "the budget never gives up on a place that can be reached");
            Assert.Less(foundTotal / math.max(1, found), Nav.MaxExpansions / 2, "a way that exists is found well inside the cap");
            Assert.Less(worstMs, 25.0, "and no single search stalls a frame for long");
        }
    }
}
