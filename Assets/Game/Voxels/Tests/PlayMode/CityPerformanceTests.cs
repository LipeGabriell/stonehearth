using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// The game as it is played (the picture, the interface, the effects, the simulation), with a
    /// town growing: forty villagers of every trade, three houses going up, the workshops busy,
    /// trees to cut, goods to haul, a windmill turning, in a storm (rain, lightning, the visible
    /// wind: the heaviest weather) at three times the speed. Each picture setting in turn (high,
    /// medium, low, and everything off) is measured over the same stretch: frames a second, the
    /// average, the 95th percentile and the worst frame, frames over 33 ms. A table and a picture
    /// of each go to the capture folder (perf.md, perf-*.png).
    /// </summary>
    [Category("Slow")]
    public class CityPerformanceTests
    {
        RenderTexture _scene;
        bool _changedSettings;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.AutoStartSeed = null;
            WindSimSystem.Forced = null;
            if (_changedSettings)
            {
                GameSettings.Picture = GameSettings.Quality.High;
                GameSettings.VSync = true;
            }
            if (_scene != null) _scene.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        static readonly Profession[] Trades =
        {
            Profession.Worker, Profession.Woodcutter, Profession.Farmer, Profession.Carpenter, Profession.Worker,
            Profession.Cook, Profession.Miner, Profession.Farmer, Profession.Worker, Profession.Woodcutter,
        };

        [UnityTest, Timeout(900000)]
        public IEnumerator SevenResidents_SmeltIronOnHighlands()
        {
            var previous = GameBootstrap.AutoStartStyle;
            GameBootstrap.AutoStartStyle = TerrainStyles.Highlands;
            try
            {
                GameBootstrap.AutoStartSeed = 12345;
                SceneManager.LoadScene("Game");
                for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
                Assert.IsTrue(GameBootstrap.Playing);
                var em = World.DefaultGameObjectInjectionWorld.EntityManager;
                int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
                var reader = VoxelReader.Create(em);
                int spawned = 0;
                for (int i = 0; spawned < 3 && i < 60; i++)
                {
                    int2 spot = banner.xz + new int2(i % 7 - 3, i / 7 + 2);
                    if (!Nav.TryStandNear(ref reader, spot, banner.y, 3, out int3 at)) continue;
                    ColonySetup.SpawnVillager(em, "Teste " + spawned, at, spawned == 0 ? Profession.Smith : Profession.Worker, (uint)(30 + spawned));
                    spawned++;
                }
                using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager))) Assert.AreEqual(7, q.CalculateEntityCount());
                using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
                {
                    var slots = em.GetBuffer<StockpileSlot>(q.GetSingletonEntity());
                    StockpileOps.Deposit(slots, Item.Smelter, 1);
                    StockpileOps.Deposit(slots, Item.IronOre, 2);
                    StockpileOps.Deposit(slots, Item.Log, 1);
                }
                Entity station = Entity.Null;
                for (int i = 0; i < 100 && station == Entity.Null; i++)
                {
                    var cell = banner + new int3(i % 10 - 5, 0, i / 10 + 4);
                    if (Array.TrueForAll(Zones.Free(em, cell, new int2(4)), free => free))
                        MechanicsApi.TryPlace(em, PartKind.Smelter, cell + new int3(1,0,1), 0, out station, built: false);
                }
                Assert.AreNotEqual(Entity.Null, station);
                var order = ProductionApi.AddOrder(em, Recipes.Making(Item.IronBar), OrderMode.Once, 1);
                var colony = Colony.Ensure(em);
                Assert.AreEqual(1f, em.GetComponentData<ColonyClock>(colony).TimeScale);
                _scene = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
                Camera.main.targetTexture = _scene;
                for (int i = 0; i < 60; i++) yield return null;
                var samples = new List<double>();
                var timer = System.Diagnostics.Stopwatch.StartNew();
                double last = 0;
                while (last < 10)
                {
                    yield return null;
                    double time = timer.Elapsed.TotalSeconds;
                    samples.Add((time - last) * 1000);
                    last = time;
                }
                samples.Sort();
                Debug.Log($"[Seven] {samples.Count / last:0.0} FPS, p95 {samples[(int)(samples.Count * .95)]:0.0} ms, {samples.Count} frames");
                Colony.SetClock(em, new ColonyClock { TimeScale = 3, CalendarRate = WorldTime.DefaultCalendarRate });
                while (timer.Elapsed.TotalSeconds < 80 && !em.GetComponentData<ProductionOrder>(order).Finished) yield return null;
                Assert.IsTrue(MechanicsSystem.IsBuilt(em, station));
                Assert.IsTrue(em.GetComponentData<ProductionOrder>(order).Finished, em.GetComponentData<ProductionOrder>(order).Blocked.ToString());
                GameUI.Instance.OpenWorkshop(station);
                yield return null;
            }
            finally { GameBootstrap.AutoStartStyle = previous; }
        }

        [UnityTest, Timeout(1800000)]
        public IEnumerator GrowingTown_FrameTimes_ForEachPictureSetting()
        {
            _changedSettings = true;
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene; // a full-HD picture drawn every frame, as on a screen

            // ---- the town: forty villagers of every trade, work of every kind
            VoxelReader reader = VoxelReader.Create(em);
            int spawned = 0;
            for (int i = 0; spawned < 36 && i < 400; i++)
            {
                int2 spot = banner.xz + new int2(i % 13 - 6, i / 13 % 13 - 6) * 2;
                if (!Nav.TryStandNear(ref reader, spot, banner.y, 3, out int3 at)) continue;
                Entity v = ColonySetup.SpawnVillager(em, "Aldeão " + spawned, at, Trades[spawned % Trades.Length], 1000u + (uint)spawned * 97u);
                Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                villager.Experience = spawned * 7 % 60;
                em.SetComponentData(v, villager);
                spawned++;
            }
            Assert.Greater(spawned, 30, "room for the town's people");
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                if (piles.Length > 0)
                {
                    DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(piles[0]);
                    StockpileOps.Deposit(slots, Item.Log, 120);
                    StockpileOps.Deposit(slots, Item.Stone, 120);
                    StockpileOps.Deposit(slots, Item.Grain, 40);
                    StockpileOps.Deposit(slots, Item.Apple, 40);
                    StockpileOps.Deposit(slots, Item.Log, 40);
                }
            // Goods lying about for the haulers.
            for (int k = 0; k < 8; k++)
                StockpileOps.Drop(em, k % 2 == 0 ? Item.Log : Item.Stone, 6, banner + new int3(-10 + k * 3, 0, 12));
            em.SetComponentData(Colony.Ensure(em), new Treasury { Coins = 2000 });
            ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(banner + new int3(5, 0, 5)), out _, builders: 0);
            ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(banner + new int3(-14, 0, 6)), out _, builders: 0);
            ConstructionApi.SubmitRoom(em, RoomSpec.Cottage(banner + new int3(6, 0, -14)), out _, builders: 0);
            foreach ((PartKind kind, int3 at) in new[]
            {
                (PartKind.Workbench, new int3(-6, 0, -4)), (PartKind.Oven, new int3(-9, 0, -4)), (PartKind.MasonBench, new int3(-12, 0, -4)),
                (PartKind.MarketStall, new int3(3, 0, -6)), (PartKind.TrainingDummy, new int3(6, 0, -6)),
            })
                MechanicsApi.TryPlace(em, kind, banner + at, 0, out _, built: true);
            for (int r = 0; r < Recipes.All.Length; r++) ProductionApi.AddOrder(em, r, OrderMode.Once, 2);
            ColonySetup.MarkNearbyTrees(em, banner, 22);
            // A windmill on a post of planks, turning in the storm's wind.
            int3 hub = banner + new int3(-9, 7, -12);
            for (int y = banner.y; y < hub.y; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(hub.x - 1, y, hub.z), BlockIds.Planks);
            MechanicsApi.TryPlace(em, PartKind.Windmill3, hub, 0, out _, built: true, check: false);

            // ---- the heaviest weather, at three times the speed, the village in view
            DevControls.SetHour(15f);
            DevControls.SetWeather(WeatherKind.Storm);
            Entity colony = Colony.Ensure(em);
            ColonyClock clock = em.GetComponentData<ColonyClock>(colony);
            clock.TimeScale = 3f;
            em.SetComponentData(colony, clock);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(banner.x, banner.y, banner.z));
            rig.SetView(150f, 42f, 55f);
            GameSettings.VSync = false;
            GameSettings.FrameCap = 0;

            int people;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
                people = q.CalculateEntityCount();
            var report = new StringBuilder();
            report.AppendLine($"# Desempenho: cidade crescendo, {people} aldeões, tempestade, velocidade 3×, imagem 1920×1080");
            report.AppendLine();
            report.AppendLine("| Configuração | Quadros/s | ms médio | ms mediano | ms 95% | pior ms | quadros > 33 ms | simulação ms | efeitos e interface ms | desenho e o resto ms | chamadas de desenho |");
            report.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");

            var runs = new List<(string name, string file, Action set)>
            {
                ("Alta", "perf-alta", () => GameSettings.Picture = GameSettings.Quality.High),
                ("Média", "perf-media", () => GameSettings.Picture = GameSettings.Quality.Medium),
                ("Baixa", "perf-baixa", () => GameSettings.Picture = GameSettings.Quality.Low),
                ("Sem desenhar (só a simulação)", null, () => cam.enabled = false),
                ("Mínima (tudo desligado)", "perf-minima", () =>
                {
                    GameSettings.Picture = GameSettings.Quality.Low;
                    GameSettings.RenderScale = 0.5f;
                    GameSettings.Antialias = 1;
                    GameSettings.Shadows = 0;
                    GameSettings.Particles = 0;
                    GameSettings.PlantSway = false;
                    GameSettings.WindStreaks = false;
                    GameSettings.Clouds = false;
                    GameSettings.CloudShadows = false;
                }),
            };
            // Every setting once first, unmeasured: the shaders each needs are made the first time
            // it draws (a game built ahead of time has them ready).
            foreach ((string name, string file, Action set) in runs)
            {
                cam.enabled = true;
                set();
                GameSettings.VSync = false;
                for (float t = 0f; t < 1.5f; t += Time.unscaledDeltaTime) yield return null;
            }
            var averages = new List<double>();
            foreach ((string name, string file, Action set) in runs)
            {
                cam.enabled = true;
                set();
                GameSettings.VSync = false;
                for (float t = 0f; t < 2f; t += Time.unscaledDeltaTime) yield return null; // settle
                var frames = new List<double>();
                // Where the time goes: the game's simulation (villagers, building, water, wind...),
                // the presentation (effects, models, balloons, the interface's systems), the drawing.
                using var simulation = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "SimulationSystemGroup", 1);
                using var presentation = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "PresentationSystemGroup", 1);
                // How many draws the picture takes (the CPU's work to hand it to the GPU grows with them).
                using var drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
                using var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count", 1);
                // Every phase of the frame (and the interface's parts), to name what a long frame was busy with.
                // (Many recorders weigh on the frame: only when asked, HEARTH_PERF_PHASES=1.)
                var phases = new List<(string name, ProfilerRecorder rec)>();
                if (Environment.GetEnvironmentVariable("HEARTH_PERF_PHASES") == "1")
                {
                    var handles = new List<ProfilerRecorderHandle>();
                    ProfilerRecorderHandle.GetAvailable(handles);
                    foreach (ProfilerRecorderHandle h in handles)
                    {
                        string stat = ProfilerRecorderHandle.GetDescription(h).Name;
                        bool phase = stat.StartsWith("Update.") || stat.StartsWith("PreLateUpdate.") || stat.StartsWith("PostLateUpdate.")
                                     || stat.StartsWith("EarlyUpdate.") || stat.StartsWith("PreUpdate.") || stat.StartsWith("FixedUpdate.")
                                     || stat.StartsWith("GameUI.") || stat == "GC.Collect" || stat == "Shader.CreateGPUProgram"
                                     || stat == "Gfx.WaitForPresentOnGfxThread" || stat.StartsWith("UIElements") || stat.StartsWith("UIR.")
                                     || stat == "EditorLoop" || stat == "PlayerLoop" || stat.StartsWith("GC.") || stat.StartsWith("Loading.")
                                     || stat.StartsWith("Application.") || stat.StartsWith("Initialization.") || stat.Contains("Autosave") || stat.Contains("GameSave");
                        if (phase) phases.Add((stat, new ProfilerRecorder(h, 1, ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.SumAllSamplesInFrame)));
                    }
                }
                double simMs = 0, presMs = 0, draws = 0, lots = 0;
                double terrain = 0, water = 0, parts = 0, cubes = 0, groups = 0;
                DrawCounts.Clear();
                for (float t = 0f; t < 12f; t += Time.unscaledDeltaTime)
                {
                    yield return null;
                    frames.Add(Time.unscaledDeltaTime * 1000.0);
                    if (Time.unscaledDeltaTime > 0.3f)
                    {
                        var busy = new List<(double ms, string name)>();
                        foreach ((string stat, ProfilerRecorder rec) in phases)
                            if (rec.Valid && rec.LastValue / 1e6 > 20.0) busy.Add((rec.LastValue / 1e6, stat));
                        busy.Sort((x, y) => y.ms.CompareTo(x.ms));
                        var line = new StringBuilder();
                        foreach ((double ms, string stat) in busy) line.Append($"{stat} {ms:0} ms; ");
                        Debug.Log($"[Perf] {name}: long frame busy with: {line}");
                    }
                    if (Time.unscaledDeltaTime > 0.3f)
                        Debug.Log($"[Perf] {name}: a {Time.unscaledDeltaTime * 1000f:0} ms frame at {t:0.0} s (simulation {simulation.LastValue / 1e6:0.0} ms, presentation {presentation.LastValue / 1e6:0.0} ms, "
                                  + $"terrain meshes built {World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SubchunkRenderSystem>()?.MeshesBuiltLastUpdate}, marks {GameUI.Instance?.TaskMarksShown})");
                    simMs += simulation.LastValue / 1e6;
                    presMs += presentation.LastValue / 1e6;
                    draws += drawCalls.LastValue;
                    lots += batches.LastValue;
                    terrain += DrawCounts.Terrain; water += DrawCounts.Water; parts += DrawCounts.Parts; cubes += DrawCounts.Cubes; groups += DrawCounts.Batches;
                    DrawCounts.Clear();
                }
                foreach ((string _, ProfilerRecorder rec) in phases) rec.Dispose();
                frames.Sort();
                double sum = 0;
                int slow = 0;
                foreach (double f in frames) { sum += f; if (f > 33.3) slow++; }
                double avg = sum / frames.Count, p95 = frames[(int)(frames.Count * 0.95)], worst = frames[frames.Count - 1], median = frames[frames.Count / 2];
                averages.Add(avg);
                int n = Math.Max(1, frames.Count);
                double rest = Math.Max(0, avg - (simMs + presMs) / n);
                report.AppendLine($"| {name} | {1000.0 / avg:0} | {avg:0.0} | {median:0.0} | {p95:0.0} | {worst:0.0} | {slow} | {simMs / n:0.0} | {presMs / n:0.0} | {rest:0.0} | {draws / n:0} |");
                Debug.Log($"[Perf] {name} draws asked a frame: terrain {terrain / n:0}, water {water / n:0}, model parts {parts / n:0}, single cubes {cubes / n:0}, instanced batches {groups / n:0}");
                Debug.Log($"[Perf] {name}: {1000.0 / avg:0} fps, {avg:0.0} ms on average, 95% {p95:0.0} ms, worst {worst:0.0} ms, {slow} frames over 33 ms, of {frames.Count}");
                if (file != null) Save(file + ".jpg");
            }
            report.AppendLine();
            {
                var terrainSystem = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SubchunkRenderSystem>();
                long triangles = terrainSystem != null ? terrainSystem.TerrainTriangles : 0;
                report.AppendLine($"Terreno carregado: {triangles:N0} triângulos.");
                Debug.Log($"[Perf] terrain triangles {triangles}");
            }
            report.AppendLine();
            report.AppendLine("Medido no editor do Unity em modo de teste (um pouco mais lento que o jogo gerado); vale a comparação entre as configurações. "
                              + "Os quadros de mais de um segundo que aparecem às vezes acontecem fora do quadro do jogo (o editor parado): o mediano não os sente.");
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "perf.md"), report.ToString());
            Debug.Log("[Perf]\n" + report);
            cam.enabled = true;
            Assert.AreEqual(runs.Count, averages.Count);
            Assert.LessOrEqual(averages[4], averages[0] * 1.1, "everything off is no slower than high");
        }

        /// <summary>The picture drawn now, to the capture folder.</summary>
        void Save(string fileName)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = _scene;
            var t = new Texture2D(_scene.width, _scene.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, _scene.width, _scene.height), 0, 0);
            t.Apply();
            RenderTexture.active = previous;
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, fileName), t.EncodeToJPG(85));
            UnityEngine.Object.Destroy(t);
        }
    }
}
