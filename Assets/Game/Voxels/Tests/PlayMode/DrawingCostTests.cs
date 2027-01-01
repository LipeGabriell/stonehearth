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
    /// Quanto custa pôr na tela uma vila pronta: cercas, móveis, lavoura madura, pilhas cheias e coisas no chão, no
    /// relevo do jogo, com a câmera parada sobre ela. Diz o tempo de cada sistema de desenho e o lixo de memória por
    /// quadro, para comparar antes e depois de mexer no desenho, e guarda a imagem (desenho-*.png) para conferir que
    /// ela não mudou.
    /// </summary>
    [Category("Slow")]
    public class DrawingCostTests
    {
        RenderTexture _scene;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.AutoStartSeed = null;
            GameBootstrap.AutoStartStyle = TerrainStyles.Natural;
            Time.captureDeltaTime = 0f;
            WindSimSystem.Forced = null;
            GameSettings.VSync = true;
            if (_scene != null) _scene.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        static readonly PartKind[] Furniture =
        {
            PartKind.Bed, PartKind.Table, PartKind.Chair, PartKind.Chest, PartKind.Crate, PartKind.LampPost, PartKind.FlowerPot, PartKind.SideTable,
            PartKind.Beehive, PartKind.Lamp, PartKind.Workbench, PartKind.Loom, PartKind.ClothBanner, PartKind.Vase, PartKind.Rug, PartKind.TrainingDummy,
        };

        /// <summary>O que o motor gasta fora dos sistemas do jogo: juntar, cortar, mandar e esperar a placa de vídeo.</summary>
        static readonly HashSet<string> Engine = new HashSet<string>
        {
            "PostLateUpdate.FinishFrameRendering", "UniversalRenderPipeline.RenderSingleCameraInternal", "RenderPipelineManager.DoRenderLoop_Internal()",
            "Gfx.WaitForPresentOnGfxThread", "Gfx.WaitForRenderThread", "Gfx.WaitForGfxCommandsFromMainThread", "Gfx.PresentFrame", "Semaphore.WaitForSignal", "WaitForJobGroupID",
            "CullScriptable", "ScriptableRenderContext.Cull", "ScriptableRenderContext.Submit", "RenderLoopNewBatcher.Draw", "RenderLoop.DrawSRPBatcher", "Shadows.ExecuteDrawShadows",
            "MainLightShadow", "RenderGraph.Execute", "RenderGraph.Compile", "EditorLoop", "PlayerLoop", "UIElementsRuntimeUtility.DoDispatch", "UIR.DrawChain", "GC.Collect",
        };

        [UnityTest, Timeout(900000)]
        public IEnumerator FinishedVillage_TheCostOfEachDrawingSystem()
        {
            LogAssert.ignoreFailingMessages = true;
            GameBootstrap.AutoStartStyle = TerrainStyles.Highlands;
            GameBootstrap.AutoStartSeed = 12345;
            // O mesmo passo em todo quadro: o vento, as nuvens e os bichos ficam iguais de uma rodada para a outra.
            Time.captureDeltaTime = 1f / 30f;
            UnityEngine.Random.InitState(1);
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "o jogo começou");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGBHalf);
            Camera cam = Camera.main;
            cam.targetTexture = _scene;
            GameSettings.VSync = false;
            GameSettings.FrameCap = 0;

            // Um terreiro liso de 64 por 64 em volta do estandarte, para caber tudo sempre no mesmo lugar.
            const int Half = 32;
            for (int z = -Half; z < Half; z++)
            for (int x = -Half; x < Half; x++)
            {
                VoxelWorldBootstrap.RequestEdit(em, new int3(banner.x + x, banner.y - 1, banner.z + z), BlockIds.Grass);
                for (int y = 0; y < 14; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(banner.x + x, banner.y + y, banner.z + z), BlockIds.Air);
            }
            for (int i = 0; i < 30; i++) yield return null;

            int fences = 0, pieces = 0, crops = 0, goods = 0;
            for (int i = -Half + 1; i < Half - 1; i++)
                foreach (int3 at in new[] { new int3(i, 0, -Half + 1), new int3(i, 0, Half - 2), new int3(-Half + 1, 0, i), new int3(Half - 2, 0, i) })
                    if (MechanicsApi.TryPlace(em, PartKind.Fence, banner + at, 0, out _, built: true, check: false) == PlaceError.None) fences++;
            for (int z = 0; z < 8; z++)
            for (int x = 0; x < 20; x++)
                if (MechanicsApi.TryPlace(em, Furniture[(x + z * 5) % Furniture.Length], banner + new int3(-29 + x * 3, 0, -28 + z * 3), 0, out _, built: true, check: false) == PlaceError.None) pieces++;
            foreach ((int3 at, Crop crop) in new[] { (new int3(-28, 0, 4), Crop.Wheat), (new int3(-4, 0, 4), Crop.Pumpkin) })
            {
                Entity field = Zones.CreateField(em, banner + at, new int2(20, 20), crop);
                if (field == Entity.Null) continue;
                DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
                for (int i = 0; i < cells.Length; i++)
                {
                    if (cells[i].Stage == CropStage.Outside) continue;
                    FieldCell c = cells[i];
                    c.Stage = i % 3 == 0 ? CropStage.Ripe : CropStage.Growing;
                    c.Growth = (i % 10) / 10f;
                    cells[i] = c;
                    crops++;
                }
            }
            Entity pile = Zones.CreateStockpile(em, banner + new int3(18, 0, 4), new int2(12, 20));
            if (pile != Entity.Null)
                foreach (Item item in new[] { Item.Log, Item.Stone, Item.Grain, Item.Apple, Item.Coal, Item.IronOre, Item.Bread, Item.Wool })
                    StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), item, 400);
            for (int i = 0; i < 120; i++)
            {
                StockpileOps.Drop(em, i % 2 == 0 ? Item.Log : Item.Stone, 2, banner + new int3(-28 + i % 30, 0, 26 + i / 30));
                goods++;
            }

            // Tudo parado no mesmo instante: a hora, o vento e os passos do relógio são iguais em toda rodada.
            DevControls.SetHour(11f);
            DevControls.SetWeather(WeatherKind.Clear);
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(banner.x, banner.y, banner.z));
            rig.SetView(150f, 42f, 60f);
            Wind.Time = 100f;
            for (int i = 0; i < 240; i++) yield return null;
            Save("desenho-vila.png");
            DevControls.SetHour(23f);
            for (int i = 0; i < 60; i++) yield return null;
            Save("desenho-noite.png");
            DevControls.SetHour(11f);
            ViewSlice.Set(em, banner.y + 1);
            for (int i = 0; i < 90; i++) yield return null;
            Save("desenho-corte.png");
            ViewSlice.Set(em, ViewSlice.Off);
            for (int i = 0; i < 90; i++) yield return null;
            Time.captureDeltaTime = 0f;
            for (int i = 0; i < 10; i++) yield return null;

            _report.Clear();
            _report.AppendLine($"[Desenho] {fences} cercas, {pieces} peças, {crops} pés de lavoura, {goods} montes no chão");
            yield return Measure("parada, sem gente");
            // A mesma vila com sessenta pessoas em pé, e depois a vida correndo.
            var reader = VoxelReader.Create(em);
            int people = 0;
            for (int i = 0; people < 60 && i < 400; i++)
            {
                int2 spot = banner.xz + new int2(i % 20 * 3 - 29, i / 20 * 3 - 27);
                if (!Nav.TryStandNear(ref reader, spot, banner.y, 2, out int3 at)) continue;
                ColonySetup.SpawnVillager(em, "Gente " + people, at, Trades[people % Trades.Length], (uint)(30 + people));
                reader = VoxelReader.Create(em);
                people++;
            }
            for (int i = 0; i < 60; i++) yield return null;
            Save("desenho-gente.png");
            yield return Measure($"parada, com mais {people} pessoas");
            Colony.SetClock(em, new ColonyClock { TimeScale = 1f });
            for (int i = 0; i < 300; i++) yield return null;
            yield return Measure("a vida correndo");
            // A câmera atravessa o mundo a passo de quem procura um lugar: terreno, árvores e relva entrando.
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });
            yield return Measure("a câmera andando", i => rig.JumpTo(new Vector3(banner.x + i * 0.8f, banner.y, banner.z + i * 0.3f)));
            File.WriteAllText(Path.Combine(CaptureDir(), "desenho.txt"), _report.ToString());
            Assert.Greater(fences, 200);
            Assert.Greater(pieces, 100);
            Assert.Greater(crops, 500);
        }

        readonly StringBuilder _report = new StringBuilder();

        static readonly Profession[] Trades = { Profession.Worker, Profession.Farmer, Profession.Carpenter, Profession.Cook, Profession.Guard, Profession.Archer, Profession.Druid, Profession.FireMage, Profession.Weaver, Profession.Smith };

        /// <summary>300 quadros: a mediana, o lixo, as chamadas e quanto cada sistema leva.</summary>
        IEnumerator Measure(string title, Action<int> each = null)
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var systems = new List<(string Name, ProfilerRecorder Recorder)>();
            foreach (ProfilerRecorderHandle h in handles)
            {
                string name = ProfilerRecorderHandle.GetDescription(h).Name;
                if (name.Contains("Hearth.")
                    || Engine.Contains(name) || name is "PresentationSystemGroup" or "SimulationSystemGroup" || name.EndsWith(".LateUpdate()") || name.EndsWith(".Update()") && !name.Contains("UnityEngine"))
                    systems.Add((name, new ProfilerRecorder(h, 1, ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.WrapAroundWhenCapacityReached)));
            }
            using var garbage = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            using var calls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            var sums = new double[systems.Count];
            var worst = new double[systems.Count];
            var frames = new List<double>();
            double junk = 0, draws = 0;
            DrawCounts.Clear();
            for (int i = 0; i < 300; i++)
            {
                each?.Invoke(i);
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000.0);
                for (int s = 0; s < sums.Length; s++)
                    if (systems[s].Recorder.Valid)
                    {
                        sums[s] += systems[s].Recorder.LastValue / 1e6;
                        worst[s] = Math.Max(worst[s], systems[s].Recorder.LastValue / 1e6);
                    }
                junk += garbage.LastValue / 1024.0;
                draws += calls.LastValue;
            }
            int n = frames.Count;
            var order = new List<int>();
            for (int s = 0; s < sums.Length; s++) if (sums[s] / n >= 0.005) order.Add(s);
            order.Sort((a, b) => sums[b].CompareTo(sums[a]));
            frames.Sort();
            var text = new StringBuilder();
            text.AppendLine($"[Desenho] ---- {title}");
            text.AppendLine($"[Desenho] quadro: mediana {frames[n / 2]:0.00} ms, 95% {frames[n * 95 / 100]:0.00} ms, pior {frames[n - 1]:0} ms; lixo {junk / n:0.0} KB por quadro; {draws / n:0} chamadas; "
                            + $"peças pedidas {DrawCounts.Parts / n}, lotes {DrawCounts.Batches / n}, cubos {DrawCounts.Cubes / n}, terreno {DrawCounts.Terrain / n}");
            foreach (int s in order) text.AppendLine($"[Desenho] {systems[s].Name}: {sums[s] / n:0.000} ms (pior {worst[s]:0.0})");
            foreach ((string _, ProfilerRecorder recorder) in systems) recorder.Dispose();
            foreach (string line in text.ToString().Split('\n')) if (line.Trim().Length > 0) Debug.Log(line.Trim());
            _report.Append(text);
        }

        static string CaptureDir()
        {
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            return dir;
        }

        void Save(string fileName)
        {
            RenderTexture eight = RenderTexture.GetTemporary(_scene.width, _scene.height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(_scene, eight);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = eight;
            var t = new Texture2D(eight.width, eight.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, eight.width, eight.height), 0, 0);
            t.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(eight);
            File.WriteAllBytes(Path.Combine(CaptureDir(), fileName), t.EncodeToPNG());
            UnityEngine.Object.Destroy(t);
        }
    }
}
