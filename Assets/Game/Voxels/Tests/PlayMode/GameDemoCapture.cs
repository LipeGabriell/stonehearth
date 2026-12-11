using System;
using System.Collections;
using System.IO;
using Hearth.Client;
using Hearth.Village;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Plays the real game flow (Game scene, new village) with a few orders given, runs it fast
    /// for a while and saves screenshots with the interface. Explicit: run it on purpose.
    /// </summary>
    [Explicit("Review captures of the whole game.")]
    public class GameDemoCapture
    {
        RenderTexture _scene, _ui;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.AutoStartSeed = null;
            if (_scene != null) _scene.Release();
            if (_ui != null) _ui.Release();
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
                UnityEngine.Object.Destroy(root);
            yield return null;
            GameBootstrap.ResetWorld();
            yield return null;
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator NewVillage_DayOne()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");

            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);

            // Give the colony something to do, as a player would.
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var villagers = q.ToEntityArray(Allocator.Temp))
            {
                Profession[] jobs = { Profession.Woodcutter, Profession.Farmer, Profession.Carpenter, Profession.Worker };
                for (int i = 0; i < villagers.Length; i++)
                    em.SetComponentData(villagers[i], new ProfessionRequest { Wanted = jobs[i % jobs.Length], Pending = true });
                if (villagers.Length > 0) ColonyRenderSystem.Selected = villagers[1];
            }
            VoxelReader reader = VoxelReader.Create(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(Colony.Ensure(em));
            int trees = 0;
            for (int z = banner.z - 24; z <= banner.z + 24; z++)
            for (int x = banner.x - 24; x <= banner.x + 24 && trees < 6; x++)
            for (int y = banner.y - 2; y <= banner.y + 3; y++)
            {
                var v = new int3(x, y, z);
                if (reader.Block(v) == BlockIds.Log && reader.Block(v - new int3(0, 1, 0)) != BlockIds.Log)
                {
                    orders.Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = v });
                    trees++;
                }
            }
            Entity field = em.CreateEntity(typeof(Field), typeof(FieldCell));
            em.SetComponentData(field, new Field { Min = banner + new int3(-9, -1, 3), Size = new int2(5, 4) });
            DynamicBuffer<FieldCell> cells = em.GetBuffer<FieldCell>(field);
            cells.ResizeUninitialized(20);
            for (int i = 0; i < 20; i++) cells[i] = default;
            RoomSpec house = RoomSpec.Cottage(banner + new int3(4, 0, 4));
            house.Size = new int2(7, 6);
            PlanCheck check = ConstructionApi.SubmitRoom(em, house, out Entity site, builders: 0);
            Debug.Log($"[GameDemoCapture] banner {banner}, {trees} trees marked, house: {check}");
            MechanicsApi.TryPlace(em, PartKind.Workbench, banner + new int3(-4, 0, -4), 0, out _, built: false);
            ProductionApi.AddOrder(em, 9, OrderMode.Once, 2); // chairs, needs the workbench

            Colony.SetClock(em, new ColonyClock { TimeScale = 6f });
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(banner.x + 2, banner.y, banner.z + 2));
            rig.SetView(45f, 52f, 40f);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 200; i++) yield return null;
            Debug.Log($"[GameDemoCapture] 200 frames in {watch.ElapsedMilliseconds} ms");
            Profile(em);
            for (int i = 0; i < 700; i++) yield return null;
            Log(em, site);
            yield return Capture("game-village-overview.png");

            for (int i = 0; i < 1500; i++) yield return null;
            Log(em, site);
            rig.SetView(20f, 52f, 24f);
            for (int i = 0; i < 30; i++) yield return null;
            yield return Capture("game-village-close.png");
            GameUI.Instance.OpenWindow("moradores");
            yield return Capture("game-citizens.png");
            GameUI.Instance.OpenSheet(ColonyRenderSystem.Selected);
            yield return Capture("game-sheet.png");
            GameUI.Instance.OpenWindow("oficina", "Receitas");
            yield return Capture("game-workshop.png");
            GameUI.Instance.SelectTab("Metas");
            yield return Capture("game-goals.png");
            GameUI.Instance.SelectTab("Geral");
            yield return Capture("game-town.png");
            GameUI.Instance.CloseWindow();

            // The free camera: low over the ground, looking across the village.
            rig.SetView(150f, 14f, 30f);
            for (int i = 0; i < 40; i++) yield return null;
            yield return Capture("game-low-angle.png");
            yield return Underground(em, rig);
            rig.JumpTo(new Vector3(banner.x + 2, banner.y, banner.z + 2));
            rig.SetView(20f, 52f, 30f);
            {
                Entity colony = Colony.Ensure(em);
                WorldTime night = em.GetComponentData<WorldTime>(colony);
                night.Seconds = (night.Day - 1) * WorldTime.DayLength + WorldTime.DayLength * 22.5 / 24.0;
                em.SetComponentData(colony, night);
                GameUI.Instance.SelectTab("Diário");
                for (int i = 0; i < 10; i++) yield return null;
                yield return Capture("game-night.png");
            }
            GameUI.Instance.TogglePause();
            GameUI.Instance.SendMessage("Update");
            yield return Capture("game-pause.png");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator MainMenu_AndChoosingTheSettlers()
        {
            GameBootstrap.AutoStartSeed = null;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 10; i++) yield return null;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            yield return Capture("game-menu.png");
            UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().SendMessage("Embark", 12345L);
            yield return Capture("game-embark.png");
        }

        /// <summary>
        /// Look into the ground at a cave near the village: first as nobody has seen it (dark
        /// rock), then as if a villager had walked in.
        /// </summary>
        IEnumerator Underground(EntityManager em, CameraRig rig)
        {
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            VoxelReader reader = VoxelReader.Create(em);
            int3 cave = default;
            bool found = false;
            for (int r = 4; r <= 56 && !found; r += 2)
            for (int dz = -r; dz <= r && !found; dz += 2)
            for (int dx = -r; dx <= r && !found; dx += 2)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int x = banner.x + dx, z = banner.z + dz;
                TerrainColumn c = TerrainGenerator.Column(x, z, ctx);
                var cell = new int3(x, c.CaveFloor + 1, z);
                if (c.HasCave && c.CaveHeight >= 3 && reader.IsLoaded(cell) && reader.Block(cell) == BlockIds.Air
                    && Exploration.IsUnderground(ref reader, cell + new int3(0, 1, 0)))
                {
                    cave = cell;
                    found = true;
                }
            }
            Debug.Log($"[GameDemoCapture] cave near the village: {(found ? cave.ToString() : "none, digging a hall")}");
            if (!found)
            {
                // No cave close by: dig a hall under the meadow, as miners would.
                int2 at = banner.xz + new int2(14, 10);
                int floor = TerrainGenerator.SurfaceHeight(at.x, at.y, ctx) - 12;
                for (int x = -5; x <= 5; x++)
                for (int z = -4; z <= 4; z++)
                for (int y = 1; y <= 4; y++)
                {
                    bool pillar = math.abs(x) == 2 && math.abs(z) == 2;
                    if (!pillar) VoxelWorldBootstrap.RequestEdit(em, new int3(at.x + x, floor + y, at.y + z), BlockIds.Air);
                }
                for (int x = 6; x <= 14; x++) // a tunnel running off it
                for (int y = 1; y <= 3; y++)
                    VoxelWorldBootstrap.RequestEdit(em, new int3(at.x + x, floor + y, at.y), BlockIds.Air);
                for (int i = 0; i < 10; i++) yield return null;
                cave = new int3(at.x, floor + 1, at.y);
            }
            rig.JumpTo(new Vector3(cave.x + 0.5f, cave.y, cave.z + 0.5f));
            rig.SetView(35f, 58f, 34f);
            ViewSlice.Set(em, cave.y + 1);
            for (int i = 0; i < 40; i++) yield return null;
            yield return Capture("game-underground-unexplored.png");

            // As if a villager had walked through: reveal from cave cells around.
            reader = VoxelReader.Create(em);
            for (int dz = -16; dz <= 16; dz += 4)
            for (int dx = -16; dx <= 16; dx += 4)
            {
                var p = new int3(cave.x + dx, cave.y, cave.z + dz);
                for (int dy = -3; dy <= 3; dy++)
                {
                    int3 q = p + new int3(0, dy, 0);
                    if (reader.IsLoaded(q) && reader.Block(q) == BlockIds.Air && Exploration.IsUnderground(ref reader, q + new int3(0, 1, 0)))
                    {
                        Exploration.Reveal(em, ref reader, q);
                        break;
                    }
                }
            }
            for (int i = 0; i < 40; i++) yield return null;
            yield return Capture("game-underground-explored.png");
            ViewSlice.Set(em, ViewSlice.Off);
            for (int i = 0; i < 20; i++) yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator WorldGeneration_ShowsTheMapGrowing()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            yield return null;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            for (int i = 0; i < 12; i++) yield return null;
            yield return Capture("worldgen-painting.png");
            for (int i = 0; i < 4000 && !GameUI.Instance.WorldGenTitle.StartsWith("Procurando"); i++) yield return null;
            for (int i = 0; i < 18; i++) yield return null;
            yield return Capture("worldgen-searching.png");
            for (int i = 0; i < 4000 && !GameUI.Instance.WorldGenTitle.StartsWith("Preparando"); i++) yield return null;
            for (int i = 0; i < 6; i++) yield return null;
            yield return Capture("worldgen-loading.png");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started after the map");
        }

        static void Profile(EntityManager em)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            foreach (var type in new[] { typeof(VillagerSystem), typeof(ConstructionSystem), typeof(StockSystem), typeof(MechanicsSystem), typeof(ColonyRenderSystem), typeof(TownSystem) })
            {
                var system = world.GetExistingSystemManaged(type) as SystemBase;
                if (system == null) continue;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 10; i++) system.Update();
                Debug.Log($"[GameDemoCapture] {type.Name}: {watch.Elapsed.TotalMilliseconds / 10:0.00} ms per update");
            }
            var ui = GameUI.Instance;
            var w2 = System.Diagnostics.Stopwatch.StartNew();
            ui.SendMessage("Update");
            Debug.Log($"[GameDemoCapture] GameUI.Update: {w2.Elapsed.TotalMilliseconds:0.00} ms");
            using var q = em.CreateEntityQuery(typeof(VoxelWorldState));
            Debug.Log($"[GameDemoCapture] loaded subchunks: {q.GetSingleton<VoxelWorldState>().LoadedSubchunks.Count}");
        }

        static void Log(EntityManager em, Entity site)
        {
            WorldTime time = em.GetComponentData<WorldTime>(Colony.Ensure(em));
            Debug.Log($"[GameDemoCapture] {time}; stock {Colony.Stock(em)}; house {em.GetComponentData<ConstructionSite>(site).Describe()}");
            using var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerStatus));
            using var all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity v in all)
            {
                Hearth.Village.Villager villager = em.GetComponentData<Hearth.Village.Villager>(v);
                VillagerNeeds n = em.GetComponentData<VillagerNeeds>(v);
                Debug.Log($"[GameDemoCapture]   {villager.Name} ({Professions.Name(villager.Profession)}): {em.GetComponentData<VillagerStatus>(v).Text} · food {n.Food:0.00} energy {n.Energy:0.00} mood {n.Mood:0.00}");
            }
        }

        IEnumerator Capture(string fileName)
        {
            for (int frame = 0; frame < 4; frame++)
                yield return null;
            Texture2D scene = Read(_scene);
            Texture2D ui = Read(_ui);
            Color[] a = scene.GetPixels();
            Color[] b = ui.GetPixels();
            for (int i = 0; i < a.Length; i++)
                a[i] = Color.Lerp(a[i], new Color(b[i].r, b[i].g, b[i].b, 1f), b[i].a);
            scene.SetPixels(a);
            scene.Apply();
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, fileName);
            File.WriteAllBytes(path, scene.EncodeToPNG());
            UnityEngine.Object.Destroy(scene);
            UnityEngine.Object.Destroy(ui);
            Debug.Log($"[GameDemoCapture] Saved {path}");
        }

        static Texture2D Read(RenderTexture rt)
        {
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = previous;
            return t;
        }
    }
}
