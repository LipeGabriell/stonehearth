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
using UnityEngine.UIElements;

namespace Hearth.Voxels.Tests
{
    /// <summary>
    /// Plays the real game flow (Game scene, new village) with a few orders given, runs it fast
    /// for a while and saves screenshots with the interface. Explicit: run it on purpose.
    /// </summary>
    [Explicit("Review captures of the whole game.")]
    public partial class GameDemoCapture
    {
        RenderTexture _scene, _ui;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameBootstrap.AutoStartSeed = null;
            GameBootstrap.ChooseBannerSeed = null;
            ObjectArtRenderSystem.ShowWork = false;
            ObjectArtRenderSystem.DoorsOpen = null;
            FloraRenderSystem.Showcase.Clear();
            WindSystem.Forced = null;
            Time.captureFramerate = 0;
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
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);

            // Give the colony something to do, as a player would.
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var villagers = q.ToEntityArray(Allocator.Temp))
            {
                Profession[] jobs = { Profession.Tanner, Profession.Farmer, Profession.Carpenter, Profession.Worker };
                for (int i = 0; i < villagers.Length; i++)
                    em.SetComponentData(villagers[i], new ProfessionRequest { Wanted = jobs[i % jobs.Length], Pending = true });
                if (villagers.Length > 0) ColonyRenderSystem.Selected = villagers[1];
            }
            // The trees nearest the banner, one order each (a tree has many log blocks).
            int trees = ColonySetup.MarkNearbyTrees(em, banner, 6);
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
            rig.JumpTo(new Vector3(banner.x + 2, banner.y, banner.z + 2));
            rig.SetView(20f, 52f, 24f);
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
            {
                // Close by the campfire at night: the fire of glowing cubes and its embers, the
                // firelight falling in blocks, and something rare lying by it with its aura.
                GameUI.Instance.CloseWindow();
                float3 fire = Hearth.Village.VillageSpots.Campfire(banner);
                var near = new int3((int)math.floor(fire.x) + 2, banner.y, (int)math.floor(fire.z) - 1);
                StockpileOps.Drop(em, Item.Trophy, 1, near);
                rig.JumpTo(new Vector3(fire.x, fire.y, fire.z));
                rig.SetView(30f, 38f, 11f);
                for (int i = 0; i < 30; i++) yield return null;
                yield return Capture("game-night-fire.png");
                // The rare thing lying by the fire, close: its aura of gold and orange squares.
                rig.JumpTo(new Vector3(near.x + 0.5f, near.y, near.z + 0.5f));
                rig.SetView(200f, 34f, 7f);
                for (int i = 0; i < 20; i++) yield return null;
                yield return Capture("game-night-aura.png");
            }
            GameUI.Instance.TogglePause();
            GameUI.Instance.SendMessage("Update");
            yield return Capture("game-pause.png");
        }

        /// <summary>The villagers' balloons: two chatting (turn by turn, in their writing), one
        /// better at their trade, one given a fruit, a sale at the stall.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator VillagerBalloons()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            DevControls.SetHour(10f);
            DevControls.SetWeather(WeatherKind.Clear);
            VoxelReader reader = VoxelReader.Create(em);
            Entity Spawn(string name, int2 offset, uint look)
            {
                Assert.IsTrue(Nav.TryStandNear(ref reader, banner.xz + offset, banner.y, 3, out int3 at), $"room for {name}");
                return ColonySetup.SpawnVillager(em, name, at, Profession.Worker, look);
            }
            Entity a = Spawn("Ana", new int2(4, 4), 101u), b = Spawn("Bento", new int2(6, 4), 202u);
            VillagerBody standsBy = em.GetComponentData<VillagerBody>(b);
            standsBy.Position = em.GetComponentData<VillagerBody>(a).Position + new float3(2f, 0f, 0f);
            em.SetComponentData(b, standsBy);
            em.SetComponentData(a, new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Chat, Entity = b, Timer = 9999f });
            em.SetComponentData(b, new VillagerTask { Kind = TaskKind.Leisure, Index = Leisure.Chat, Entity = a, Step = 1, Timer = 9999f });
            Entity c = Spawn("Caio", new int2(2, 8), 303u), d = Spawn("Dora", new int2(8, 8), 404u), e = Spawn("Eva", new int2(10, 5), 505u);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(banner.x + 6f, banner.y, banner.z + 6f));
            rig.SetView(150f, 42f, 30f);
            for (int i = 0; i < 20; i++) yield return null;
            Balloons.Cue(em, c, BalloonCueKind.LevelUp, 2);
            Balloons.Cue(em, d, BalloonCueKind.GotFruit, 0, Item.Apple);
            Balloons.Cue(em, e, BalloonCueKind.Sale, 12);
            yield return new WaitForSeconds(0.6f);
            Assert.GreaterOrEqual(GameUI.Instance.BalloonsShown, 3, "the balloons are up");
            yield return Capture("balloons.png");
            yield return new WaitForSeconds(1.8f); // the other one's turn
            yield return Capture("balloons-2.png");
            // Up close: Caio cheering a level up (a hop, arms up, a happy face).
            rig.JumpTo((Vector3)(float3)em.GetComponentData<VillagerBody>(c).Position);
            rig.SetView(150f, 16f, 10f);
            void FaceTheCamera()
            {
                em.SetComponentData(c, new VillagerTask { Kind = TaskKind.Wander, Step = 1, Timer = 9999f });
                em.SetComponentData(c, new PathState());
                VillagerBody cb = em.GetComponentData<VillagerBody>(c);
                Vector3 toCam = cam.transform.position - (Vector3)(float3)cb.Position;
                cb.Heading = Mathf.Atan2(toCam.x, toCam.z);
                em.SetComponentData(c, cb);
            }
            for (int i = 0; i < 10; i++) { FaceTheCamera(); yield return null; }
            Balloons.Cue(em, c, BalloonCueKind.LevelUp, 3);
            for (float t = 0f; t < 0.3f; t += Time.deltaTime) { FaceTheCamera(); yield return null; }
            yield return Capture("cheer.png");
            for (float t = 0f; t < 1.0f; t += Time.deltaTime) { FaceTheCamera(); yield return null; }
            yield return Capture("cheer-2.png");
        }

        /// <summary>The wind made visible: streaks of white squares running with it, and a great
        /// windmill turning with trails off its sails' tips; in a breeze, then in a gale.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WindStreaksAndWindmill()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            DevControls.SetHour(11f);
            DevControls.SetWeather(WeatherKind.Clear);
            // A great windmill on a post of planks, its sails square to the wind (toward +x).
            int3 hub = banner + new int3(-9, 7, 6);
            for (int y = banner.y; y < hub.y; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(hub.x - 1, y, hub.z), BlockIds.Planks);
            ObjectArtRenderSystem.ShowWork = true; // its sails turn with the game's clock stopped
            MechanicsApi.TryPlace(em, PartKind.Windmill3, hub, 0, out _, built: true, check: false);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(hub.x, banner.y, hub.z));
            rig.SetView(120f, 22f, 34f);
            DevControls.SetWind(0.6f, 0f);
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) yield return null;
            yield return Capture("wind-breeze.png");
            DevControls.SetWind(1.6f, 0f);
            for (float t = 0f; t < 2.5f; t += Time.deltaTime) yield return null;
            Debug.Log($"[Wind] streaks running {WindFx.Active}, one at {WindFx.First}, camera at {cam.transform.position}, focus {rig.Focus}");
            Assert.Greater(WindFx.Active, 3, "a gale shows streaks");
            yield return Capture("wind-gale.png");
            DevControls.SetWind(null);
            ObjectArtRenderSystem.ShowWork = false;
        }

        /// <summary>The storage window: the starting stockpile with what the settlers brought, then
        /// a chest with food in it and the list of items it takes.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator StorageWindow()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            Entity ground = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Stockpile)))
            using (var piles = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity p in piles) if (em.GetComponentData<Stockpile>(p).Container == Entity.Null) { ground = p; break; }
            Assert.AreNotEqual(Entity.Null, ground, "the settlers' stockpile");
            GameUI.Instance.OpenStorage(ground);
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("storage-ground.png");

            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.Chest, banner + new int3(3, 0, -3), 0, out Entity chest, built: true, check: false));
            for (int i = 0; i < 20; i++) yield return null; // the chest gets its own stockpile
            Entity kept = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Stockpile)))
            using (var piles = q.ToEntityArray(Unity.Collections.Allocator.Temp))
                foreach (Entity p in piles) if (em.GetComponentData<Stockpile>(p).Container == chest) kept = p;
            Assert.AreNotEqual(Entity.Null, kept, "the chest keeps things");
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(kept);
            StockpileOps.Deposit(slots, Item.Apple, 8);
            StockpileOps.Deposit(slots, Item.Bread, 5);
            StockpileOps.Deposit(slots, Item.Honey, 3);
            GameUI.Instance.OpenStorage(chest);
            GameUI.Instance.SendMessage("ShowStorageItems");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("storage-chest.png");
        }

        /// <summary>EXTRA-1: the pen's window (version A): ewes, a ram, lambs, two of them named.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator PenWindow()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            Entity pen = Pens.Create(em, banner + new int3(6, 0, 6), new int2(8, 8), AnimalKind.Sheep);
            Pen p = em.GetComponentData<Pen>(pen);
            p.Feed = 12;
            p.Grass = 36;
            p.GrainNeed = 0;
            em.SetComponentData(pen, p);
            int keeper = em.GetComponentData<Villager>(ColonySetup.SpawnVillager(em, "Bento", banner, Profession.Shepherd, 9)).Id;
            for (uint i = 0; i < 5; i++)
            {
                Entity ewe = Pens.Add(em, pen, AnimalKind.Sheep, i + 1);
                Animal a = em.GetComponentData<Animal>(ewe);
                a.KeeperId = keeper;
                if (i == 0 || i == 3) { a.Name = (byte)(i == 0 ? 7 : 13); a.Friendship = 0.9f; }
                em.SetComponentData(ewe, a);
            }
            Entity ram = Pens.Add(em, pen, AnimalKind.Sheep, 9u, female: false);
            Animal r = em.GetComponentData<Animal>(ram);
            r.Name = 11;
            r.KeeperId = keeper;
            em.SetComponentData(ram, r);
            int day = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            Pens.Add(em, pen, AnimalKind.Sheep, 20u, grow: 3, born: day - 2);
            Pens.Add(em, pen, AnimalKind.Sheep, 21u, female: false, grow: 1, born: day - 4);
            GameUI.Instance.OpenPen(pen, banner + new int3(8, 0, 8));
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("cercado.png");
        }

        /// <summary>H2-1: the outposts' windows as chosen on the mockups (specs/mockups/Posto-B.png and
        /// Fundar-A.png): a founded post with residents and one on its way, then founding a third.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator OutpostWindows()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var people = new System.Collections.Generic.List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) people.Add(v);
            Entity post = Outposts.FoundForTests(em, banner + new int3(170, 0, 0), people.GetRange(0, Mathf.Min(3, people.Count)));
            Assert.AreNotEqual(Entity.Null, post);
            Outposts.Rename(em, post, "Pedra Funda");
            Outposts.SetRule(em, post, Item.Stone, 20, false);
            Outposts.SetRule(em, post, Item.IronOre, 0, true);
            yield return null;
            GameUI.Instance.OpenWindow("postos");
            yield return Capture("outposts-B.png");
            GameUI.Instance.FoundAt(banner + new int3(0, 0, 170));
            yield return Capture("outposts-found-A.png");
        }

        /// <summary>F-016: a ruína de um posto com o que sobrou, a escolha Buscar ou Ignorar na janela dos
        /// postos, e o alerta que pergunta.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator RuinChoiceWindow()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            TerrainContext context = VoxelWorldBootstrap.TerrainContextOf(em);
            int3 site = new int3(banner.x + 170, TerrainGenerator.SurfaceHeight(banner.x + 170, banner.z, context) + 1, banner.z);
            Entity post = Outposts.FoundForTests(em, site, null);
            Assert.AreNotEqual(Entity.Null, post);
            Outposts.Rename(em, post, "Pedra Funda");
            Entity pile = StockpileOps.Create(em, site + new int3(2, 0, 2), new int2(3, 2));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Stone, 34);
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Log, 12);
            for (int i = 0; i < 10; i++) yield return null;
            Outpost p = em.GetComponentData<Outpost>(post);
            p.Phase = OutpostPhase.Ruin;
            p.Leftovers = RuinChoice.Asked;
            em.SetComponentData(post, p);
            for (int i = 0; i < 90; i++) yield return null;
            Debug.Log($"[Ruína] {em.GetComponentData<Outpost>(post).Phase} {em.GetComponentData<Outpost>(post).Leftovers}, sobrou {Outposts.RuinLeft(em, post).Count}");
            yield return Capture("ruina-alerta.png");
            GameUI.Instance.OpenWindow("postos");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("ruina-escolha.png");
        }

        /// <summary>EXTRA-2, a ficha do caminho (specs/mockups/Caminho-B.png, com as peças do guia): a
        /// linha de carroça de um posto com três pontos, o mapa com os trechos e a rota livre, a
        /// ficha lateral com cada trecho, o total e a diferença para a rota livre.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator RouteSheet()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var people = new System.Collections.Generic.List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) people.Add(v);
            TerrainContext context = VoxelWorldBootstrap.TerrainContextOf(em);
            int3 Ground(int dx, int dz) => new int3(banner.x + dx, TerrainGenerator.SurfaceHeight(banner.x + dx, banner.z + dz, context) + 1, banner.z + dz);
            // No chão de lá: na altura do estandarte o marco ficava no ar (ou na rocha) e nada chegava a ele.
            Entity post = Outposts.FoundForTests(em, Ground(170, 0), people.GetRange(0, Mathf.Min(3, people.Count)));
            Assert.AreNotEqual(Entity.Null, post);
            Outposts.Rename(em, post, "Pedra Funda");
            Ambushes.Known(em).Add(new OrcRoadKnown { Cell = Ground(85, 0), At = 0 });
            var points = new System.Collections.Generic.List<int3> { Ground(40, 30), Ground(95, 40), Ground(140, 20) };
            yield return null;
            GameUI.Instance.OpenWayForTests("Pedra Funda", Carts.ParkingSpot(em), em.GetComponentData<Outpost>(post).Site, true, post, points);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 3000 && clock.Elapsed.TotalSeconds < 60; i++)
            {
                yield return null;
                VisualElement sheet = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement.Q("caminho-ficha");
                if (sheet != null && sheet.Q<Button>("caminho-concluir") != null && sheet.Q<Button>("caminho-concluir").tooltip != "planejando…") break;
            }
            for (int i = 0; i < 10; i++) yield return null;
            VisualElement root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            Assert.IsNotNull(root.Q("caminho-ficha"), "the route sheet");
            Assert.IsNotNull(root.Q("caminho-mapa"), "the map");
            Assert.IsNotNull(root.Q("trecho-3"), "a line for each stretch");
            yield return Capture("caminho-B.png");

            // A pé, pelos mesmos pontos: os trechos com passagem, o total e a diferença para a rota livre.
            GameUI.Instance.OpenWayForTests("Pedra Funda", Carts.ParkingSpot(em), em.GetComponentData<Outpost>(post).Site, false, Entity.Null, points);
            clock.Restart();
            for (int i = 0; i < 6000 && clock.Elapsed.TotalSeconds < 120 && root.Q("caminho-diferenca") == null; i++) yield return null;
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("caminho-B-a-pe.png");
            var said = new System.Collections.Generic.List<string>();
            root.Q("caminho-ficha").Query<Label>().ForEach(l => said.Add(l.text));
            Assert.IsNotNull(root.Q("caminho-diferenca"), $"the difference from the free route, after {clock.Elapsed.TotalSeconds:0} s: {string.Join(" | ", said)}");
        }

        /// <summary>H2-5, Tempo C (specs/mockups/Clima-C.png): the clock in one line and, under it,
        /// the next days in icons and the Secura.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WeatherCorner()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            DevControls.SetHour(9.7f);
            using (var q = em.CreateEntityQuery(typeof(Weather)))
            {
                Weather w = q.GetSingleton<Weather>();
                w.Dryness = 52f;
                q.SetSingleton(w);
            }
            yield return new WaitForSecondsRealtime(1.5f); // the forecast is read once a second
            yield return Capture("tempo-C.png");
        }

        /// <summary>
        /// Cenas (specs/CENAS-relatorio.md): com o tutorial, um pedido de morada, um encontro e o diário já cheio
        /// recebendo linhas, nenhum cartão da esquerda é espremido e a linha nova aparece; a secura e o ícone
        /// do tempo mudam em menos de um segundo; a carroça sem rampa vira um alerta só, com o botão que leva ao
        /// lugar com a ferramenta Rampa na mão.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator AvisosInteiros()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity colony = Colony.Ensure(em);
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            DevControls.SetHour(9.7f);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            var asks = new PendingImmigrant { Active = true, Until = now + WorldTime.DayLength, Look = 7u, Person = -1 };
            asks.Name.CopyFromTruncated("Simão");
            if (em.HasComponent<PendingImmigrant>(colony)) em.SetComponentData(colony, asks);
            else em.AddComponentData(colony, asks);
            EncounterState met = Encounters.Of(em);
            met.Pending = 1;
            Encounters.Set(em, met);
            for (int i = 0; i < ColonyLog.Capacity; i++) ColonyLog.Post(em, $"Linha antiga {i}.");
            yield return new WaitForSecondsRealtime(1f);
            var root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            VisualElement column = root.Q("avisos");
            for (int turn = 0; turn < 3; turn++)
            {
                string line = $"Notícia {turn}: a vila cresceu e agora é uma Aldeia, e um arauto espera a escolha do caminho em Cidade, na aba Geral.";
                ColonyLog.Post(em, line, MessageKind.Goal);
                for (int i = 0; i < 12; i++) yield return null;
                // O cartão do pedido é refeito a cada 0,4 s, e no quadro em que nasce ainda não tem tamanho.
                bool Measured() => column.Query<Button>().ToList().TrueForAll(b => !float.IsNaN(b.worldBound.height));
                for (int i = 0; i < 20 && !Measured(); i++) yield return null;
                float limit = column.worldBound.yMax + 0.5f;
                foreach (VisualElement card in column.Children())
                {
                    if (card.resolvedStyle.display == DisplayStyle.None) continue;
                    Rect whole = card.worldBound;
                    Assert.LessOrEqual(whole.yMax, limit, "the card ends inside the column");
                    card.Query<VisualElement>().ForEach(e =>
                    {
                        if (e.resolvedStyle.display == DisplayStyle.None || !(e is Label || e is Button)) return;
                        Assert.LessOrEqual(e.worldBound.yMax, whole.yMax + 1f, $"\"{(e as TextElement)?.text}\" inside its card");
                        if (e is Button b) Assert.GreaterOrEqual(b.worldBound.height, 20f, $"the button \"{b.text}\" is whole");
                    });
                }
                if (turn == 0) yield return Capture("avisos-inteiros.png");
            }

            // Com um aldeão selecionado, nenhum cartão cobre o dele; e a pausa tem as duas barras à vista.
            using (var vq = em.CreateEntityQuery(typeof(Villager), typeof(VillagerBody)))
            using (var all = vq.ToEntityArray(Allocator.Temp)) ColonyRenderSystem.Selected = all[0];
            em.SetComponentData(colony, new PendingImmigrant { Person = -1 });
            for (int turn = 0; turn < 3; turn++)
            {
                if (turn == 2) em.SetComponentData(colony, asks); // os dois pedidos juntos: o cartão do aldeão vai para o lado
                ColonyLog.Post(em, $"Mais uma linha no diário, com texto bastante para ocupar duas linhas do cartão ({turn}).", MessageKind.Goal);
                yield return new WaitForSecondsRealtime(1f);
                VisualElement frame = root.Q("cartao-do-aldeao");
                Assert.AreEqual(DisplayStyle.Flex, frame.resolvedStyle.display, "someone is selected");
                foreach (VisualElement card in column.Children())
                    if (card.resolvedStyle.display != DisplayStyle.None)
                        Assert.IsFalse(card.worldBound.Overlaps(frame.worldBound), $"a card over the villager's ({turn}): {card.worldBound} and {frame.worldBound}");
                yield return Capture($"avisos-e-aldeao-{turn}.png");
            }
            ColonyRenderSystem.Selected = Entity.Null;
            GameSpeed.Set(em, 0f);
            yield return new WaitForSecondsRealtime(0.8f);
            VisualElement bars = root.Q("velocidade-0").Q("barras-da-pausa");
            Assert.AreEqual(2, bars.childCount);
            foreach (VisualElement bar in bars.Children())
            {
                Assert.Greater(bar.worldBound.height, 8f, "a bar to see");
                Color ink = bar.resolvedStyle.backgroundColor, ground = root.Q("velocidade-0").resolvedStyle.backgroundColor;
                Assert.Greater(Mathf.Abs(ink.grayscale - ground.grayscale), 0.25f, "over a button of another tone");
            }
            yield return Capture("avisos-pausa.png");
            GameSpeed.Set(em, 1f);

            // A secura e o tempo no canto, em menos de um segundo.
            WeatherSystem.Set(em, WeatherKind.Drought, 72f);
            yield return new WaitForSecondsRealtime(0.9f);
            bool dry = false;
            root.Query<Label>().ForEach(l => dry |= l.text == "100");
            Assert.IsTrue(dry, "the dryness by the clock is the one now");
            yield return Capture("avisos-seca.png");

            // A carroça sem rampa.
            Entity cart = Carts.Make(em, Carts.ParkingSpot(em));
            Entity mark = em.CreateEntity(typeof(CartBarrier));
            int3 at = Carts.ParkingSpot(em) + new int3(20, 0, 0);
            em.SetComponentData(mark, new CartBarrier { Cell = at, Cart = cart, Destination = "Bosque Alto", To = at });
            yield return new WaitForSecondsRealtime(1f);
            var buttons = new System.Collections.Generic.List<Button>();
            root.Query<Button>().ForEach(b => { if (b.name != null && b.name.StartsWith("alerta-botao-carroca")) buttons.Add(b); });
            Assert.AreEqual(1, buttons.Count, "one alert, one button");
            yield return Capture("avisos-carroca.png");
            using (var press = NavigationSubmitEvent.GetPooled()) { press.target = buttons[0]; buttons[0].SendEvent(press); }
            for (int i = 0; i < 4; i++) yield return null;
            Assert.AreEqual(Tool.Ramp, ToolController.Instance.Current, "with the ramp tool in hand");
            Assert.Less(Vector2.Distance(new Vector2(Camera.main.GetComponent<CameraRig>().Focus.x, Camera.main.GetComponent<CameraRig>().Focus.z), new Vector2(at.x, at.z)), 3f, "looking at the place");
            ToolController.Instance.SetTool(Tool.Select);
            em.DestroyEntity(mark);
            yield return new WaitForSecondsRealtime(1f);
            bool left = false;
            root.Query<Button>().ForEach(b => left |= b.name != null && b.name.StartsWith("alerta-botao-carroca"));
            Assert.IsFalse(left, "the alert goes with the mark");
        }

        /// <summary>H1-1, Acampamento A (specs/mockups/Acampamento-A.png): the camp's sheet beside it.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator CampSheet()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            DevControls.SetHour(10f);
            Entity colony = Colony.Ensure(em);
            if ((OrcCamps.FrontEntity(em) != Entity.Null)) OrcCamps.Clear(em);
            using (var q = em.CreateEntityQuery(typeof(CampStructure))) em.DestroyEntity(q);
            using (var q = em.CreateEntityQuery(typeof(Raider))) em.DestroyEntity(q);
            OrcCamp camp = OrcCamps.Founded(banner.xz + new int2(-40, 6), em.GetComponentData<WorldTime>(colony).Seconds);
            camp.Warriors = 6;
            camp.Supply = 45f;
            camp.Alert = 68f;
            OrcCamps.Put(em, camp);
            for (int i = 0; i < 3000 && !OrcCamps.FrontCamp(em).Built; i++) yield return null;
            Assert.IsTrue(OrcCamps.FrontCamp(em).Built, "the camp stands");
            for (int i = 0; i < 60; i++) yield return null;
            camp = OrcCamps.FrontCamp(em);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            camp.SeenAt = now - 3.2 * WorldTime.DayLength / 24.0;
            camp.SeenWarriors = 6;
            camp.Supply = 45f;
            camp.Alert = 68f;
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToComponentDataArray<Villager>(Allocator.Temp))
                camp.SeenBy = all.Length > 0 ? all[0].Id : 0;
            OrcCamps.SetFront(em, camp);
            CameraRig rig = Camera.main.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(camp.Center.x - 6f, camp.Center.y, camp.Center.z));
            rig.SetView(0f, 55f, 34f);
            for (int i = 0; i < 20; i++) yield return null;
            GameUI.Instance.OpenCamp();
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("acampamento-A.png");
        }

        /// <summary>EXTRA-11, lotes 1 e 2: dois clãs no mundo. O acampamento de cada um com a cor dele no pano, a
        /// ficha com o nome e a faixa de Defesa, em paz (com os dois para escolher) e com um ataque anunciado.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator ClansOnTheCampSheetAndTheDefenceStrip()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            DevControls.SetHour(10f);
            Entity colony = Colony.Ensure(em);
            OrcCamps.Clear(em);
            using (var q = em.CreateEntityQuery(typeof(CampStructure))) em.DestroyEntity(q);
            using (var q = em.CreateEntityQuery(typeof(Raider))) em.DestroyEntity(q);
            var clans = new[] { ClanId.CrimsonFang, ClanId.HollowMoon };
            var ids = new int[2];
            for (int k = 0; k < 2; k++)
            {
                OrcCamp camp = OrcCamps.Founded(banner.xz + (k == 0 ? new int2(18, 8) : new int2(-40, 6)), em.GetComponentData<WorldTime>(colony).Seconds);
                camp.Clan = clans[k];
                camp.Warriors = 6;
                camp.Alert = 0f;
                ids[k] = em.GetComponentData<OrcCamp>(OrcCamps.Put(em, camp)).CampId;
            }
            for (int i = 0; i < 4000 && !(Stands(em, ids[0]) && Stands(em, ids[1])); i++) yield return null;
            CameraRig rig = Camera.main.GetComponent<CameraRig>();
            for (int k = 0; k < 2; k++)
            {
                Assert.IsTrue(Stands(em, ids[k]), "o acampamento " + clans[k]);
                Assert.IsTrue(OrcCamps.Of(em, ids[k], out Entity e, out OrcCamp camp));
                camp.SeenAt = em.GetComponentData<WorldTime>(colony).Seconds;
                camp.SeenWarriors = camp.Warriors;
                em.SetComponentData(e, camp);
                // Alguém da vila por perto: um orc só é desenhado à vista de um morador.
                using (var q = em.CreateEntityQuery(typeof(VillagerBody), typeof(Villager)))
                using (var all = q.ToEntityArray(Allocator.Temp))
                {
                    VillagerBody b = em.GetComponentData<VillagerBody>(all[0]);
                    b.Position = VillagerBody.Centre(camp.Center + new int3(7, 0, 0));
                    em.SetComponentData(all[0], b);
                }
                GameSpeed.Set(em, 1f);
                for (int i = 0; i < 90; i++) yield return null;
                rig.JumpTo(new Vector3(camp.Center.x, camp.Center.y, camp.Center.z));
                rig.SetView(35f, 45f, 15f);
                for (int i = 0; i < 10; i++) yield return null;
                yield return Capture($"clas-acampamento-{k + 1}.png");
                GameUI.Instance.OpenCamp(ids[k]);
                for (int i = 0; i < 10; i++) yield return null;
                Assert.AreEqual(1, GameUI.Instance.GetComponent<UIDocument>().rootVisualElement.Query("clan-tag").ToList().Count, "o clã na ficha");
                yield return Capture($"clas-ficha-{k + 1}.png");
                GameUI.Instance.SendMessage("CloseWindow");
            }
            GameUI.Instance.SendMessage("OpenSubmenu", "defesa");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("clas-defesa-paz.png");
            if (em.HasComponent<RaidWarning>(colony)) em.RemoveComponent<RaidWarning>(colony);
            em.AddComponentData(colony, new RaidWarning
            {
                CampId = ids[1], Strength = 3, ArriveAt = em.GetComponentData<WorldTime>(colony).Seconds + WorldTime.DayLength / 3.0,
            });
            GameUI.Instance.SendMessage("OpenSubmenu", "defesa");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("clas-defesa-ataque.png");
        }

        /// <summary>EXTRA-11, lotes 4 e 5: um acampamento estabelecido, com a paliçada, a ficha dele com o tamanho, e a
        /// notoriedade na faixa de Defesa.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator ASettledCampAndTheNotorietyBar()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            DevControls.SetHour(10f);
            Entity colony = Colony.Ensure(em);
            OrcCamps.Clear(em);
            using (var q = em.CreateEntityQuery(typeof(CampStructure))) em.DestroyEntity(q);
            using (var q = em.CreateEntityQuery(typeof(Raider))) em.DestroyEntity(q);
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            Fame.Set(em, new Notoriety
            {
                Phase = 4, PhaseAt = now, Day = em.GetComponentData<WorldTime>(colony).Day, Forced = true, Parts = NotorietyParts.Of(35, 3300f, 2, 0, 6, 6, 1, 8f),
            });
            OrcCamp camp = OrcCamps.Founded(FlatNear(em, banner.xz, 46, CampTiers.Radius(CampTier.Settled)), now);
            camp.Alert = 0f;
            camp.Tier = CampTier.Settled;
            camp.Warriors = 12;
            camp.Supply = 110f;
            OrcCamps.Put(em, camp);
            for (int i = 0; i < 6000 && OrcCamps.FrontCamp(em).Fence != CampTier.Settled; i++) yield return null;
            Assert.AreEqual(CampTier.Settled, OrcCamps.FrontCamp(em).Fence, "a paliçada está de pé");
            using (var orcs = em.CreateEntityQuery(typeof(AtCamp)))
                for (int i = 0; i < 3000 && orcs.CalculateEntityCount() < 8; i++) yield return null;
            camp = OrcCamps.FrontCamp(em);
            camp.SeenAt = now;
            camp.SeenWarriors = camp.Warriors;
            OrcCamps.SetFront(em, camp);
            CameraRig rig = Camera.main.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(camp.Center.x, camp.Center.y, camp.Center.z));
            rig.SetView(35f, 50f, 34f);
            for (int i = 0; i < 20; i++) yield return null;
            yield return Capture("clas-estabelecido.png");
            GameUI.Instance.OpenCamp();
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("clas-estabelecido-ficha.png");
            GameUI.Instance.SendMessage("CloseWindow");
            GameUI.Instance.SendMessage("OpenSubmenu", "defesa");
            for (int i = 0; i < 30; i++) yield return null;
            Assert.IsNotNull(GameUI.Instance.GetComponent<UIDocument>().rootVisualElement.Q("notoriety"), "a barra da notoriedade");
            yield return Capture("clas-notoriedade.png");

            for (int i = 0; i < Squads.Fewest; i++)
                ColonySetup.SpawnVillager(em, $"Guarda {i+1}", banner + new int3(i, 0, 1), Profession.Guard, (uint)(81 + i));
            GameUI.Instance.SendMessage("OpenSubmenu", "defesa");
            for (int i = 0; i < 10; i++) yield return null;
            var root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            Button form = root.Q<Button>("esquadrao-montar");
            Assert.IsNotNull(form);
            using (var press = NavigationSubmitEvent.GetPooled()) { press.target = form; form.SendEvent(press); }
            for (int i = 0; i < 10; i++) yield return null;
            Assert.Greater(Squads.All(em).Length, 0);
            Assert.IsNotNull(root.Q("esquadrao-" + Squads.All(em)[0].Id));
            Assert.IsNotNull(root.Q("notoriety"));
            yield return Capture("defesa-esquadrao.png");
        }

        /// <summary>O lugar mais plano a esta distância do estandarte, para o acampamento aparecer inteiro.</summary>
        static int2 FlatNear(EntityManager em, int2 from, int distance, int radius)
        {
            var ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            int2 best = from + new int2(-distance, 0);
            int least = int.MaxValue;
            for (int k = 0; k < 24; k++)
            {
                math.sincos(k * math.PI2 / 24f, out float s, out float c);
                int2 at = from + (int2)math.round(new float2(c, s) * distance);
                int middle = TerrainGenerator.SurfaceHeight(at.x, at.y, ctx), off = 0;
                for (int z = -radius; z <= radius; z += 2)
                for (int x = -radius; x <= radius; x += 2)
                    off += math.abs(TerrainGenerator.SurfaceHeight(at.x + x, at.y + z, ctx) - middle);
                if (off < least) { least = off; best = at; }
            }
            return best;
        }

        static bool Stands(EntityManager em, int camp) =>
            OrcCamps.Of(em, camp, out _, out OrcCamp c) && c.Built && OrcCamps.Structure(em, CampStructureKind.Totem, out _, camp);

        /// <summary>EXTRA-10: a ficha da fogueira (parada, pronta para pedir, em obra e no fim) e os quatro
        /// níveis no mundo, de dia e à noite, com gente em volta; e o troféu da galhada numa parede.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator FireSheetAndLevels()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            DevControls.SetHour(10f);
            // Um chão plano ao lado do estandarte, com uma parede ao fundo.
            int3 fire = banner + new int3(9, 0, 8);
            for (int x = -6; x <= 6; x++)
            for (int z = -6; z <= 6; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, fire + new int3(x, -1, z), BlockIds.Grass);
                VoxelWorldBootstrap.RequestEdit(em, fire + new int3(x, -2, z), BlockIds.Dirt);
                for (int y = 0; y <= 8; y++) VoxelWorldBootstrap.RequestEdit(em, fire + new int3(x, y, z), BlockIds.Air);
            }
            for (int x = -4; x <= 4; x++)
            for (int y = 0; y <= 4; y++)
                VoxelWorldBootstrap.RequestEdit(em, fire + new int3(x, y, 6), BlockIds.Planks);
            for (int i = 0; i < 120; i++) yield return null;
            Assert.IsTrue(VillageFires.Move(em, fire, out string why), why);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.AntlerTrophy, fire + new int3(1, 1, 5), WallPieces.Facing(new int3(0, 0, -1)), out _));
            CameraRig rig = Camera.main.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(fire.x + 0.5f, fire.y, fire.z + 1.5f));
            rig.SetView(25f, 40f, 17f);
            GameUI.Instance.OpenFire();
            yield return Capture("fogueira-ficha-1.png");
            Assert.IsTrue(VillageFires.Begin(em, out why), why);
            VillageFire work = VillageFires.Of(em);
            work.Have1 = 7;
            VillageFires.Set(em, work);
            GameUI.Instance.OpenFire();
            yield return Capture("fogueira-ficha-2-obra.png");
            GameUI.Instance.CloseWindow();
            for (int i = 0; i < 20; i++) yield return null;
            yield return Capture("fogueira-obra-no-mundo.png");
            for (int level = FireRules.First; level <= FireRules.Top; level++)
            {
                VillageFires.SetLevel(em, level);
                DevControls.SetHour(11f);
                for (int i = 0; i < 40; i++) yield return null;
                yield return Capture($"fogueira-nivel-{level}-dia.png");
                DevControls.SetHour(22f);
                for (int i = 0; i < 200; i++) yield return null;
                yield return Capture($"fogueira-nivel-{level}-noite.png");
                DevControls.SetHour(11f);
                GameUI.Instance.OpenFire();
                for (int i = 0; i < 20; i++) yield return null;
                yield return Capture($"fogueira-ficha-nivel-{level}.png");
                GameUI.Instance.CloseWindow();
            }
            VillageFires.SetLevel(em, FireRules.First);
            rig.JumpTo(new Vector3(fire.x + 1f, fire.y + 1f, fire.z + 5f));
            rig.SetView(20f, 25f, 9f);
            for (int i = 0; i < 20; i++) yield return null;
            yield return Capture("galhada-na-parede.png");
        }

        /// <summary>BASE-4, Berço A (specs/mockups/Berco-A.png): the village's lands outlined, the
        /// rest darker, a spot chosen near their edge.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator BannerLands()
        {
            GameBootstrap.ChooseBannerSeed = 12345;
            SceneManager.LoadScene("Game");
            yield return null;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            for (int i = 0; i < 4000 && !GameBootstrap.Choosing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Choosing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            WorldMap map;
            using (var q = em.CreateEntityQuery(typeof(WorldMapData))) map = q.GetSingleton<WorldMapData>().Map;
            Assert.IsTrue(WorldPlan.TryFind(map.Plan, PlaceKind.Cradle, out PlanPlace cradle), "a cradle");
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            // Looking at the lands' edge from inside them.
            float2 edge = cradle.Centre + new float2(0f, -1f) * (cradle.Radius - 30f);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(edge.x, TerrainGenerator.SurfaceHeight((int)edge.x, (int)edge.y, ctx), edge.y));
            rig.SetView(0f, 62f, 170f);
            for (int i = 0; i < 300; i++) yield return null; // the land streams in round the camera
            int3 spot = default;
            for (int r = 0; r <= 30 && spot.Equals(default(int3)); r++)
            for (int dz = -r; dz <= r && spot.Equals(default(int3)); dz++)
            for (int dx = -r; dx <= r && spot.Equals(default(int3)); dx++)
            {
                int2 c = (int2)edge + new int2(dx - 25, dz + 20);
                var feet = new int3(c.x, TerrainGenerator.SurfaceHeight(c.x, c.y, ctx) + 1, c.y);
                if (GameBootstrap.CanPlant(em, feet, out _)) spot = feet;
            }
            Assert.IsFalse(spot.Equals(default(int3)), "firm ground in the lands");
            ToolController.Instance.ChooseBannerSpot(spot);
            for (int i = 0; i < 20; i++) yield return null;
            yield return Capture("berco-A.png");
        }

        /// <summary>H3-5, Gargalos B (specs/mockups/Gargalos-B.png): the town window's "Travando" tab
        /// with the village and an outpost, and the button with the count by the clock.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator StuckPanel()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var people = new System.Collections.Generic.List<Entity>();
            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all) people.Add(v);
            // An outpost with two of them and no food; chairs wanted with no workbench; a pasture of ewes alone.
            Entity post = Outposts.FoundForTests(em, banner + new int3(170, 0, 0), people.GetRange(0, Mathf.Min(2, people.Count)));
            Assert.AreNotEqual(Entity.Null, post);
            Outposts.Rename(em, post, "Pedra Funda");
            for (int i = 0; i < 5; i++) ProductionApi.AddOrder(em, 9, OrderMode.Once, 1);
            Entity pen = Pens.Create(em, banner + new int3(6, 0, 6), new int2(6, 6), AnimalKind.Sheep);
            for (uint i = 0; i < 3; i++) Pens.Add(em, pen, AnimalKind.Sheep, i + 1);
            for (int i = 0; i < 30; i++) yield return null;
            GameUI.Instance.Stuck.Refresh(em, force: true);
            // Seven hours on: the orders have been stopped long enough to count.
            Entity colony = Colony.Ensure(em);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            time.Seconds += 7.0 * WorldTime.DayLength / 24.0;
            em.SetComponentData(colony, time);
            for (int i = 0; i < 5; i++) yield return null;
            GameUI.Instance.Stuck.Refresh(em, force: true);
            foreach (Bottleneck b in GameUI.Instance.Stuck.Lines) Debug.Log($"[Travando] {b.Kind}: {b.Title} · {b.Detail}");
            Assert.Greater(GameUI.Instance.Stuck.Count, 0, "something is stuck");
            GameUI.Instance.SelectTab("Travando");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("gargalos-B.png");
        }

        /// <summary>The villager's sheet with everything in view (a while into the game, so they
        /// have thoughts and work), the grid of trades over it, and a tooltip on an attribute.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WildAnimalSheet()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var at = VillagerBody.Centre(banner + new int3(7, 0, 1));
            Entity deer = em.CreateEntity(typeof(WildAnimal));
            em.SetComponentData(deer, new WildAnimal { Kind = WildAnimalKind.Deer, Position = at, WanderTarget = at,
                Health = 8, MaxHealth = 8, NextDecision = double.MaxValue, HomeRegion = Regions.Of(banner.xz) });
            GameUI.Instance.OpenWildAnimal(deer);
            Assert.IsNotNull(Hunting.Blocked(em));
            yield return Capture("game-deer.png");
            ColonySetup.SpawnVillager(em, "Lia", banner, Profession.Trapper, 7);
            GameUI.Instance.OpenWildAnimal(deer);
            Assert.IsNull(Hunting.Blocked(em));
            yield return Capture("game-hunt.png");
        }

        /// <summary>O mascote na tela: a ficha dele, "Adotar" na do bicho selvagem e o Caçador com três lobos.</summary>
        [UnityTest, Timeout(1200000)]
        public IEnumerator PetSheets()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            for (int i = 0; i < 60; i++) yield return null;
            Estudio.PararVila(em);
            DevControls.SetHour(10f);
            DevControls.SetWeather(WeatherKind.Clear);
            VoxelReader reader = VoxelReader.Create(em);
            int3 Feet(int x, int z)
            {
                Assert.IsTrue(Nav.TryStandNear(ref reader, banner.xz + new int2(x, z), banner.y, 8, out int3 at));
                return at;
            }
            int today = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Day;
            Entity Animal(WildAnimalKind kind, int3 feet, float health)
            {
                float3 at = VillagerBody.Centre(feet);
                Entity e = em.CreateEntity(typeof(WildAnimal));
                em.SetComponentData(e, new WildAnimal { Kind = kind, Position = at, WanderTarget = at, Den = at, Health = health, MaxHealth = health,
                    NextDecision = double.MaxValue, HomeRegion = Regions.Of(feet.xz), Heading = math.PI });
                return e;
            }
            Entity owner = ColonySetup.SpawnVillager(em, "Lia", Feet(6, -6), Profession.Farmer, 7);
            Entity rabbit = Animal(WildAnimalKind.Rabbit, Feet(8, -6), 8f);
            Pets.Bond(em, rabbit, owner, today);
            GameUI.Instance.OpenWildAnimal(rabbit);
            yield return Capture("pet-sheet.png");
            WildAnimal hungry = em.GetComponentData<WildAnimal>(rabbit);
            hungry.FedDay = today - 3;
            em.SetComponentData(rabbit, hungry);
            GameUI.Instance.OpenWildAnimal(rabbit);
            yield return Capture("pet-sheet-hungry.png");
            Entity wild = Animal(WildAnimalKind.Rabbit, Feet(10, -4), 8f);
            GameUI.Instance.OpenWildAnimal(wild);
            yield return Capture("pet-adopt.png");

            Entity trapper = ColonySetup.SpawnVillager(em, "Breno", Feet(6, 6), Profession.Trapper, 11);
            Hearth.Village.Villager who = em.GetComponentData<Hearth.Village.Villager>(trapper);
            who.Experience = 600;
            em.SetComponentData(trapper, who);
            Entity first = Entity.Null;
            for (int k = 0; k < 3; k++)
            {
                Entity wolf = Animal(WildAnimalKind.Wolf, Feet(3 + 3 * k, 9), FaunaRules.WolfHealth);
                Pets.Bond(em, wolf, trapper, today);
                if (k == 0) first = wolf;
            }
            GameUI.Instance.OpenWildAnimal(first);
            yield return Capture("pet-wolf-sheet.png");
            GameUI.Instance.OpenSheet(trapper);
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("pet-trapper-sheet.png");
            GameUI.Instance.SendMessage("CloseWindow");
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(em.GetComponentData<VillagerBody>(trapper).Position);
            rig.SetView(180f, 32f, 16f);
            for (int i = 0; i < 40; i++) yield return null;
            yield return Capture("pet-trapper-wolves.png");
        }

        /// <summary>The sheet's two tabs ("Agora" and "Vida") with a life behind them: a surname,
        /// a title, two marks, a partner and a child, a mother in the book of the dead and a
        /// father alive, two friends, and a fever on its second day.</summary>
        [UnityTest, Timeout(1200000)]
        public IEnumerator VillagerSheetTabs()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            Colony.SetClock(em, new ColonyClock { TimeScale = 6f });
            for (int i = 0; i < 200; i++) yield return null;
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });

            Entity laura, partner, nina;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var villagers = q.ToEntityArray(Allocator.Temp))
            {
                Assert.GreaterOrEqual(villagers.Length, 3);
                laura = villagers[0];
                partner = villagers[1];
                nina = villagers[2];
            }
            Entity father = ColonySetup.SpawnVillager(em, "Jonas", banner + new int3(3, 0, 2), Profession.Farmer, 0x51A7u);
            Entity ivo = ColonySetup.SpawnVillager(em, "Ivo", banner + new int3(-3, 0, 2), Profession.Worker, 0x2B1Du);
            Entity bia = ColonySetup.SpawnVillager(em, "Bia", banner + new int3(2, 0, -3), Profession.Worker, 0x7E11u);
            int Id(Entity e) => em.GetComponentData<Hearth.Village.Villager>(e).Id;
            string Name(Entity e) => em.GetComponentData<Hearth.Village.Villager>(e).Name.ToString();
            Entity colony = Colony.Ensure(em);
            double At(int day)
            {
                WorldTime t = em.GetComponentData<WorldTime>(colony);
                t.Seconds = (day - 1) * (double)WorldTime.DayLength + WorldTime.DayLength * 0.4;
                em.SetComponentData(colony, t);
                return t.Seconds;
            }
            ushort ribeiro = (ushort)(Array.IndexOf(FamilyRules.Surnames, "Ribeiro") + 1);
            ushort fontes = (ushort)(Array.IndexOf(FamilyRules.Surnames, "Fontes") + 1);
            void Life(Entity e, ushort surname, int parentA = 0, int parentB = 0)
            {
                VillagerLife life = Lives.Life(em, e);
                life.Surname = surname;
                life.ParentA = parentA;
                life.ParentB = parentB;
                Lives.SetLife(em, e, life);
            }
            const int olga = 90001;
            Life(laura, ribeiro, olga, Id(father));
            Life(father, ribeiro);
            Life(partner, fontes);
            Life(bia, ribeiro, Id(laura), Id(partner));
            void Pair(Entity a, Entity b)
            {
                var family = new Family { PartnerId = Id(b) };
                if (em.HasComponent<Family>(a)) em.SetComponentData(a, family);
                else em.AddComponentData(a, family);
            }

            At(5);
            Hearth.Village.Villager titled = em.GetComponentData<Hearth.Village.Villager>(laura);
            titled.Titles |= (ushort)(1 << (int)DeedKind.Felled);
            em.SetComponentData(laura, titled);
            ColonyLog.Post(em, $"{Name(laura)} ganhou o apelido de \"Lenhador de mão cheia\" (50 feitos).", MessageKind.Goal, null, laura);
            At(7);
            Pair(laura, partner);
            Pair(partner, laura);
            ColonyLog.Post(em, $"{Name(laura)} e {Name(partner)} agora são uma família.", MessageKind.Villager, null, laura);
            At(8);
            Marks.Give(em, laura, VillagerMark.Travelled);
            var mother = new RecordEntry
            {
                Id = olga, Name = "Olga", Surname = ribeiro, Face = em.GetComponentData<Hearth.Village.Villager>(nina).VisualLook ^ 0x3Cu,
                Profession = Profession.Farmer, Day = 9,
            };
            mother.Cause.CopyFromTruncated("de febre, sem tratamento");
            VillageRecord.Of(em).Add(mother);
            At(10);
            Marks.Give(em, laura, VillagerMark.Veteran);
            em.AddComponentData(bia, new Child { AgeDays = 1.5f });
            ColonyLog.Post(em, $"{Name(laura)} e {Name(partner)} receberam uma criança: {Name(bia)}!", MessageKind.Villager, null, bia);
            At(11);
            Illness fever = Colds.Fever(11);
            fever.HalfTreatments = 2;
            fever.TreatedDay = 11;
            if (em.HasComponent<Illness>(laura)) em.SetComponentData(laura, fever);
            else em.AddComponentData(laura, fever);
            ColonyLog.Post(em, $"{Name(laura)} está com febre: de cama até o curandeiro tratar (3 vezes; 2 na enfermaria).", MessageKind.Danger, null, laura);
            double now = At(12);
            Bonds.Add(em, laura, nina, 72, now);
            Bonds.Add(em, laura, ivo, 48, now);
            Assert.AreEqual(2, Bonds.Friends(em, laura).Count, "two friends");

            GameUI.Instance.OpenSheet(laura);
            GameUI.Instance.SendMessage("ShowSheetTab", "Agora");
            for (int i = 0; i < 10; i++) yield return null;
            VisualElement root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            Assert.IsNotNull(root.Q("sheet-illness"), "the fever strip");
            yield return Capture("sheet-agora.png");
            GameUI.Instance.SendMessage("ShowSheetTab", "Vida");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsNull(root.Q("sheet-illness"));
            Assert.IsNotNull(root.Q("sheet-family"), "the family tree");
            Assert.IsNotNull(root.Q("sheet-story"), "what she lived");
            yield return Capture("sheet-vida.png");
            // The tab stays open for the next sheet.
            GameUI.Instance.OpenSheet(partner);
            for (int i = 0; i < 5; i++) yield return null;
            Assert.IsNotNull(root.Q("sheet-family"), "the life tab stays open");
            yield return Capture("sheet-vida-partner.png");
            GameUI.Instance.SendMessage("ShowSheetTab", "Agora");
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator VillagerSheet()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            Entity laura;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var villagers = q.ToEntityArray(Allocator.Temp))
            {
                laura = villagers[0];
                em.SetComponentData(villagers[1], new ProfessionRequest { Wanted = Profession.Tanner, Pending = true });
                Mayors.Appoint(em, em.GetComponentData<Hearth.Village.Villager>(laura).Id);
            }
            Colony.SetClock(em, new ColonyClock { TimeScale = 6f });
            for (int i = 0; i < 400; i++) yield return null;
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });
            GameUI.Instance.OpenSheet(laura);
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("sheet.png");
            void SelectResident(string name)
            {
                Button arrow = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement.Q<Button>(name);
                Assert.IsNotNull(arrow);
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = arrow;
                arrow.SendEvent(submit);
            }
            SelectResident("resident-next");
            yield return null;
            Assert.AreNotEqual(laura, ColonyRenderSystem.Selected);
            SelectResident("resident-prev");
            yield return null;
            Assert.AreEqual(laura, ColonyRenderSystem.Selected);
            GameUI.Instance.SendMessage("OpenJobGrid");
            for (int i = 0; i < 5; i++) yield return null;
            yield return Capture("sheet-trades.png");
            foreach (Profession pick in new[] { Profession.Cartographer, Profession.Archer, Profession.Cook })
            {
                GameUI.Instance.SendMessage("PickJob", pick);
                for (int i = 0; i < 5; i++) yield return null;
                yield return Capture($"sheet-trades-{pick}.png");
            }
            GameUI.Instance.SendMessage("ShowWholeTree");
            for (int i = 0; i < 5; i++) yield return null;
            yield return Capture("sheet-trades-whole.png");
            {
                VisualElement Canvas() => GameUI.Instance.GetComponent<UIDocument>().rootVisualElement.Q("trade-tree");
                void Pointer<T>(EventType type, Vector2 at, Vector2 delta) where T : PointerEventBase<T>, new()
                {
                    using (T e = PointerEventBase<T>.GetPooled(new Event { type = type, button = 0, mousePosition = at, delta = delta }))
                        Canvas().panel.visualTree.SendEvent(e);
                }
                // A janela refeita só tem escala e lugar depois do layout.
                bool Measured() => !float.IsNaN(Canvas()[0].resolvedStyle.scale.value.x) && !float.IsNaN(Canvas().worldBound.width);
                for (int i = 0; i < 20 && !Measured(); i++) yield return null;
                using (WheelEvent e = WheelEvent.GetPooled(new Event { type = EventType.ScrollWheel, mousePosition = Canvas().worldBound.center, delta = new Vector2(0f, -3f) }))
                {
                    e.target = Canvas();
                    Vector3 before = Canvas()[0].resolvedStyle.scale.value;
                    Canvas().SendEvent(e);
                    yield return null;
                    for (int i = 0; i < 20 && !Measured(); i++) yield return null;
                    Assert.Greater(Canvas()[0].resolvedStyle.scale.value.x, before.x, "the wheel zooms in");
                }
                VisualElement tree = Canvas()[0];
                Vector3 from = tree.resolvedStyle.translate;
                Vector2 start = default; // on a tile well inside the canvas: the drag must not pick it
                // Os blocos só têm lugar depois do layout que segue o zoom: com a máquina carregada leva alguns quadros.
                for (int wait = 0; wait < 30 && start == default; wait++)
                {
                    foreach (VisualElement tile in tree.Children())
                        if (tile.pickingMode == PickingMode.Position && Canvas().worldBound.center.x - tile.worldBound.center.x is > 60f and < 300f) start = tile.worldBound.center;
                    if (start == default) yield return null;
                }
                Pointer<PointerDownEvent>(EventType.MouseDown, start, default);
                yield return null;
                Pointer<PointerMoveEvent>(EventType.MouseDrag, start + new Vector2(60f, 0f), new Vector2(60f, 0f));
                // O estilo resolvido só muda depois do layout: com a máquina carregada um quadro não basta.
                for (int wait = 0; wait < 10 && Mathf.Abs(tree.resolvedStyle.translate.x - (from.x + 60f)) > 1f; wait++) yield return null;
                Assert.AreNotEqual(default(Vector2), start, "there is a tile to start the drag on");
                Assert.AreEqual(from.x + 60f, tree.resolvedStyle.translate.x, 1f, "the canvas follows the pointer");
                for (int i = 0; i < 120; i++) yield return null;
                Assert.AreSame(tree, Canvas()[0], "the window waits for the drag to end before it is drawn anew");
                Pointer<PointerUpEvent>(EventType.MouseUp, start + new Vector2(60f, 0f), default);
                for (int i = 0; i < 5; i++) yield return null;
                yield return Capture("sheet-trades-dragged.png");
            }
            GameUI.Instance.CloseWindow();
            GameUI.Instance.OpenSheet(laura);
            GameUI.Instance.PinTooltip("Chance de experiência extra: 57%.", new Vector2(300, 330));
            for (int i = 0; i < 5; i++) yield return null;
            yield return Capture("sheet-tooltip.png");
            GameUI.Instance.PinTooltip(null, default);
        }

        /// <summary>The villagers' window: the list (a few at work, one with a trade on the way),
        /// then the grid of the work each one takes, building suspended for all and one who
        /// does not carry.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator CitizensWindow()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var villagers = q.ToEntityArray(Allocator.Temp))
            {
                Profession[] jobs = { Profession.Tanner, Profession.Farmer, Profession.Weaver, Profession.Worker };
                for (int i = 0; i < villagers.Length; i++)
                {
                    Hearth.Village.Villager v = em.GetComponentData<Hearth.Village.Villager>(villagers[i]);
                    v.Profession = jobs[i % jobs.Length];
                    if (i == 1) v.CanHaul = false;
                    em.SetComponentData(villagers[i], v);
                }
                ColonyRenderSystem.Selected = villagers[0];
            }
            Colony.SetClock(em, new ColonyClock { TimeScale = 6f });
            for (int i = 0; i < 300; i++) yield return null;
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });
            GameUI.Instance.OpenWindow("moradores", "Lista");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("citizens-list.png");
            WorkRules.SetSuspended(em, WorkKind.Build, true);
            GameUI.Instance.OpenWindow("moradores", "Trabalhos");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("citizens-work.png");
            WorkRules.SetSuspended(em, WorkKind.Build, false);
        }

        /// <summary>Os tetos altos (22/12) na tela: 100 na lista de Moradores, com rolagem até o último, e
        /// uma cidade cheia na janela dos Postos (no cartão, os primeiros rostos e a conta do resto).</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator CemMoradores_NaLista_EUmaCidadeCheia()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            int people;
            using (var q = em.CreateEntityQuery(typeof(Villager))) people = q.CalculateEntityCount();
            var residents = new System.Collections.Generic.List<Entity>();
            for (int i = people; i < ImmigrationCheck.MostPeople; i++)
            {
                Entity v = ColonySetup.SpawnVillager(em, "Morador " + i, banner + new int3(i % 9 - 4, 0, i / 9 % 9 - 4), (Profession)(i % 6), (uint)(100 + i * 7));
                if (residents.Count < CityRules.MostResidents) residents.Add(v);
            }
            GameUI.Instance.OpenWindow("moradores", "Lista");
            for (int i = 0; i < 10; i++) yield return null;
            VisualElement root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            var body = (ScrollView)typeof(GameUI).GetField("_windowBody", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(GameUI.Instance);
            yield return Capture("moradores-100-topo.png");
            // Em páginas do tamanho da janela (prancha moradores-lista): cada um aparece uma vez, e nada rola.
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int page = 0; page < 60; page++)
            {
                foreach (VisualElement row in root.Query<VisualElement>().Where(e => e.name != null && e.name.StartsWith("morador-ver-")).ToList())
                    Assert.IsTrue(seen.Add(row.name), "ninguém em duas páginas: " + row.name);
                Assert.LessOrEqual(body.contentContainer.layout.height, body.contentViewport.layout.height + 1.5f, "a página cabe na janela");
                Button next = root.Q<Button>("pagina-seguinte");
                if (next == null || !next.enabledSelf) break;
                using (var submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = next;
                    next.SendEvent(submit);
                }
                for (int i = 0; i < 4; i++) yield return null;
            }
            Assert.AreEqual(ImmigrationCheck.MostPeople, seen.Count, "uma linha por morador");
            yield return Capture("moradores-100-fim.png");
            GameUI.Instance.OpenWindow("moradores", "Trabalhos");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("trabalhos-100.png");

            Entity post = Outposts.FoundForTests(em, banner + new int3(170, 0, 0), residents);
            Assert.AreNotEqual(Entity.Null, post);
            Cities.CharterForTests(em, post, residents[0]);
            yield return null;
            GameUI.Instance.OpenWindow("postos");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsNotNull(root.Query<Label>().Where(l => l.text == $"{CityRules.MostResidents}/{CityRules.MostResidents}").First(), "a conta da cidade cheia");
            body.scrollOffset = Vector2.zero;
            for (int i = 0; i < 5; i++) yield return null;
            yield return Capture("cidade-40.png");
        }

        /// <summary>The zones submenu opening upward: the field chosen, its crops above the strip;
        /// then the stockpile's facts.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator ZonesMenu()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            ToolController.Instance.FieldCrop = Crop.Corn;
            ToolController.Instance.SetTool(Tool.Field);
            GameUI.Instance.SendMessage("OpenSubmenu", "zonas");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("zones-field.png");
            ToolController.Instance.SetTool(Tool.Stockpile);
            GameUI.Instance.SendMessage("ZonesFor", "estoque");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("zones-stock.png");
        }

        /// <summary>Abre a pausa lateral, captura a tela e retoma a partida.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator PausaMarcador()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            GameUI.Instance.TogglePause();
            for (int i = 0; i < 12; i++) yield return null;
            Assert.IsTrue(GameUI.Instance.Paused);
            yield return Capture("pausa-marcador.png");
            GameUI.Instance.TogglePause();
            Assert.IsFalse(GameUI.Instance.Paused);
        }

        /// <summary>The building menu: its categories, tools and the selected room's options.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator BuildMenu()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            ToolController.Instance.SetTool(Tool.House);
            GameUI.Instance.SendMessage("OpenSubmenu", "construir");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("build-menu.png");
        }

        /// <summary>The bar's Ofícios button shows one tile per trade; a tile opens that trade's recipes.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator PatrolMenu()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var villagers = q.ToEntityArray(Allocator.Temp))
            {
                Assert.GreaterOrEqual(villagers.Length,2);
                for (int i = 0; i < math.min(4,villagers.Length); i++)
                {
                    var v = em.GetComponentData<Hearth.Village.Villager>(villagers[i]);
                    v.Profession = Profession.Guard;
                    em.SetComponentData(villagers[i],v);
                    if (i < 2) Patrols.Assign(em,villagers[i],1,true);
                }
            }
            int3 banner = em.GetComponentData<ColonyBanner>(Colony.Ensure(em)).Cell;
            Patrols.Toggle(em,1,banner + new int3(-9,0,-7));
            Patrols.Toggle(em,1,banner + new int3(9,0,-7));
            Patrols.Toggle(em,1,banner + new int3(9,0,7));
            Patrols.Toggle(em,1,banner + new int3(-9,0,7));
            Button bar = root.Q<Button>("bar-defesa");
            Assert.IsNotNull(bar, "the bar has the defense button");
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = bar;
                bar.SendEvent(submit);
            }
            for (int i = 0; i < 10; i++) yield return null;
            var toggle = root.Q("patrol-editor");
            Assert.IsNotNull(toggle);
            using (var click = ClickEvent.GetPooled())
            {
                click.target = toggle;
                toggle.SendEvent(click);
            }
            for (int i = 0; i < 8; i++) yield return null;
            var header = root.Q("patrol-header");
            Assert.IsNotNull(header);
            Assert.Greater(header.worldBound.width,100f);
            Assert.Greater(header.worldBound.yMin,0);
            yield return Capture("patrol-menu.png");
            GameUI.Instance.AddPatrolPoint(banner);
            GameUI.Instance.EndPatrol(false);
            Assert.AreEqual(4,Patrols.Points(em).Length, "cancel keeps the original route");
            Assert.IsNull(root.Q("patrol-header"));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator TradesMenu()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            Button bar = root.Q<Button>("bar-oficios");
            Assert.IsNotNull(bar, "the bar has the trades button");
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = bar;
                bar.SendEvent(submit);
            }
            for (int i = 0; i < 10; i++) yield return null;
            VisualElement carpenter = root.Q("trade-pick-" + Profession.Carpenter);
            Assert.IsNotNull(carpenter, "the trades are listed");
            Assert.Greater(carpenter.worldBound.width, 10f, "the tile is laid out on screen");
            Assert.Greater(carpenter.worldBound.yMin, 0f);
            Assert.Less(carpenter.worldBound.yMax, 900f);
            yield return Capture("trades-menu.png");
            using (var click = ClickEvent.GetPooled())
            {
                click.target = carpenter;
                carpenter.SendEvent(click);
            }
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual(0f, carpenter.worldBound.width, "the strip closes for the window");
            Assert.IsTrue(GameUI.Instance.CraftListed(Profession.Carpenter), "the window lists the carpenter's recipes");
            Assert.IsNotNull(root.Q<Button>("add-production-order"), "the trade's recipes are open");
            yield return Capture("trades-carpenter.png");
        }

        /// <summary>
        /// Interface lote 1 (specs/GUIA-INTERFACE-ASTRA.md, pranchas hud e oficios-menu): o HUD B com
        /// os dez estandartes, o resumo da vila, o relógio com a velocidade e a pilha de alertas; o
        /// menu de Ofícios no tecido com a ponta no estandarte; um destaque só; o clique no mundo
        /// atrás da barra; um nome longo, um estandarte sem ação e a vila sem ninguém; em 1600 × 900,
        /// 1280 × 720 e 1920 × 1080.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator HudB()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            DevControls.SetHour(9.7f);
            foreach ((int w, int h) in new[] { (1600, 900), (1280, 720), (1920, 1080) })
            {
                if (_scene != null) _scene.Release();
                if (_ui != null) _ui.Release();
                _scene = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                _ui = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
                cam.targetTexture = _scene;
                GameUI.Instance.RenderTo(_ui);
                GameUI.Instance.CloseWindow();
                for (int i = 0; i < 10; i++) yield return null;
                yield return Capture($"hud-B-{w}.png");

                // The banners: ten, in order, inside the screen, none raised with nothing open.
                string[] order = { "cidade", "moradores", "construir", "colocar", "colher", "zonas", "oficios", "defesa", "vizinhos", "diario" };
                float last = -1f;
                foreach (string id in order)
                {
                    Cozy.Estandarte e = GameUI.Instance.EstandarteDe(id);
                    Assert.IsNotNull(e, id);
                    Rect r = e.worldBound;
                    Assert.Greater(r.xMin, last, $"{id} after the one before");
                    Assert.GreaterOrEqual(r.xMin, 0f, id);
                    Assert.LessOrEqual(r.yMax, root.layout.height + 0.5f, id);
                    last = r.xMin;
                }
                Assert.IsNull(GameUI.Instance.EstandarteAtivo, "no banner raised with nothing open");

                // Ofícios: the cloth over the bar, the tip at its banner, one banner raised.
                Button bar = root.Q<Button>("bar-oficios");
                using (var submit = NavigationSubmitEvent.GetPooled())
                {
                    submit.target = bar;
                    bar.SendEvent(submit);
                }
                for (int i = 0; i < 6; i++) yield return null;
                GameUI.Instance.SendMessage("Update");
                for (int i = 0; i < 6; i++) yield return null;
                Cozy.PainelTecido pano = GameUI.Instance.PainelDoMenu;
                Assert.AreEqual(Visibility.Visible, pano.resolvedStyle.visibility, "the cloth shows");
                Assert.Less(Mathf.Abs(pano.worldBound.x + pano.PontaX - bar.worldBound.center.x), 2f, "the tip is at the banner's centre");
                Assert.Less(pano.worldBound.yMax, bar.worldBound.yMin + 12f, "the cloth sits above the bar");
                Assert.Greater(pano.worldBound.yMin, GameUI.TopoLivre - 1f, "the cloth stays under the top HUD");
                Assert.AreEqual("oficios", GameUI.Instance.EstandarteAtivo, "one banner raised");
                int raised = 0;
                foreach (string id in order) if (GameUI.Instance.EstandarteDe(id).Ativo) raised++;
                Assert.AreEqual(1, raised, "one highlight");
                yield return Capture($"hud-B-oficios-{w}.png");

                // A click in the world beside the cloth and between the banners' tips goes through.
                IPanel panel = root.panel;
                Rect first = GameUI.Instance.EstandarteDe("cidade").worldBound;
                VisualElement picked = panel.Pick(new Vector2(first.xMin - 30f, first.center.y));
                Assert.IsTrue(picked == null || picked.pickingMode == PickingMode.Ignore || picked == root, $"the world left of the bar ({picked?.name})");
                picked = panel.Pick(new Vector2(first.xMax + 1.5f, first.yMax - 4f));
                Assert.IsTrue(picked == null || !(picked is Cozy.Estandarte), "between two tips is the world");
                picked = panel.Pick(first.center);
                Assert.IsTrue(picked is Cozy.Estandarte, "the banner takes its click");
                GameUI.Instance.CloseWindow();
                for (int i = 0; i < 4; i++) yield return null;
            }

            // Build (wide) and defence menus in the cloth, at 1600 × 900.
            _scene.Release();
            _ui.Release();
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            GameUI.Instance.SendMessage("OpenSubmenu", "defesa");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("hud-B-defesa.png");
            GameUI.Instance.SendMessage("OpenSubmenu", "construir");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("hud-B-construir.png");
            GameUI.Instance.CloseWindow();

            // A long name, a banner with nothing to do, an alert kept under the clock, a window.
            string before = VillageName.Of(em);
            VillageName.Set(em, "Vila Velha de Nossa Senhora dos Campos Altos do Vale");
            GameUI.Instance.EstandarteDe("diario").Disponivel(false, "Nada no diário ainda.");
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            GameUI.Instance.Alertar("captura", "aviso", "Orcs avistados perto do moinho do riacho", true, now + 100.0, null);
            GameUI.Instance.SendMessage("Update");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.Contains("captura", new System.Collections.Generic.List<string>(GameUI.Instance.ChavesAlertas));
            GameUI.Instance.Alertar("captura", "aviso", "Orcs avistados perto do moinho do riacho", true, now + 100.0, null);
            Assert.AreEqual(1, new System.Collections.Generic.List<string>(GameUI.Instance.ChavesAlertas).FindAll(k => k == "captura").Count, "no duplicate alert");
            Rect name = root.Q("resumo-vila").worldBound, clock = root.Q("relogio").worldBound;
            Assert.Less(name.xMax, clock.xMin, "the long name does not run into the clock");
            yield return Capture("hud-B-nome-longo.png");
            GameUI.Instance.SelectTab("Geral");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("hud-B-janela-cidade.png");
            GameUI.Instance.CloseWindow();
            GameUI.Instance.TirarAlerta("captura");
            GameUI.Instance.EstandarteDe("diario").Disponivel(true);
            VillageName.Set(em, before);

            // The village with no one: the numbers show dashes and zeros, nothing breaks.
            ColonyRenderSystem.Selected = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager), typeof(VillagerNeeds)))
            using (var all = q.ToEntityArray(Allocator.Temp))
                foreach (Entity v in all)
                {
                    var villager = em.GetComponentData<Hearth.Village.Villager>(v);
                    villager.IsTrader = true; // out of the count, as the HUD counts
                    em.SetComponentData(v, villager);
                }
            GameUI.Instance.SendMessage("Update");
            for (int i = 0; i < 30; i++) yield return null;
            yield return Capture("hud-B-vila-vazia.png");
            GameUI.Instance.SendMessage("OpenSubmenu", "oficios");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("hud-B-oficios-vazio.png");
        }

        /// <summary>
        /// Lacunas X-001, X-002 e X-004: no Reinado, a ficha de outro morador tem "Nomear" apagado e a
        /// do rei, "Deixar o cargo" apagado, os dois com o motivo; e o texto do F3, ligado, fica fora
        /// do resumo da vila, do relógio, dos alertas e da barra, em 1600 × 900 e em 1280 × 720.
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Lacunas_ReinadoNaFicha_EFpsForaDoHud()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Camera cam = Camera.main;
            var root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            Entity king, folk;
            using (var q = em.CreateEntityQuery(typeof(Hearth.Village.Villager)))
            using (var villagers = q.ToEntityArray(Allocator.Temp))
            {
                king = villagers[0];
                folk = villagers[1];
            }
            Mayors.Appoint(em, em.GetComponentData<Hearth.Village.Villager>(king).Id);
            Entity colony = Colony.Ensure(em);
            if (em.HasComponent<ColonyRank>(colony)) em.SetComponentData(colony, new ColonyRank { Rank = TownRanks.City });
            else em.AddComponentData(colony, new ColonyRank { Rank = TownRanks.City });
            Assert.IsTrue(TownGovernments.Choose(em, TownGovernment.Kingdom), "o Reinado");
            Colony.SetClock(em, new ColonyClock { TimeScale = 0f });

            GameUI.Instance.OpenSheet(folk);
            for (int i = 0; i < 10; i++) yield return null;
            Button appoint = root.Q<Button>("nomear-prefeito");
            Assert.IsNotNull(appoint, "o botão de nomear na ficha");
            Assert.IsFalse(appoint.enabledSelf, "X-001: apagado enquanto o rei vive");
            Assert.AreEqual(Mayors.LifeRulerReason, appoint.tooltip, "X-001: com o motivo");
            GameUI.Instance.PinTooltip(appoint.tooltip, appoint.worldBound.center);
            yield return Capture("lacunas-reinado-nomear.png");
            GameUI.Instance.PinTooltip(null, default);

            GameUI.Instance.CloseWindow();
            GameUI.Instance.OpenSheet(king);
            for (int i = 0; i < 10; i++) yield return null;
            Button resign = root.Q<Button>("deixar-cargo");
            Assert.IsNotNull(resign, "o botão de deixar o cargo na ficha do rei");
            Assert.IsFalse(resign.enabledSelf, "X-002: o rei não abdica");
            Assert.AreEqual(Mayors.LifeRulerReason, resign.tooltip, "X-002: com o motivo");
            yield return Capture("lacunas-reinado-deixar.png");
            GameUI.Instance.CloseWindow();

            // X-004: o F3 ligado, com um alerta na pilha.
            bool showFps = GameSettings.ShowFps;
            try
            {
                GameSettings.ShowFps = true;
                double now = em.GetComponentData<WorldTime>(colony).Seconds;
                GameUI.Instance.Alertar("lacuna-fps", "aviso", "Orcs avistados perto do moinho", true, now + 100.0, null);
                foreach ((int w, int h) in new[] { (1600, 900), (1280, 720) })
                {
                    _scene.Release();
                    _ui.Release();
                    _scene = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                    _ui = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
                    cam.targetTexture = _scene;
                    GameUI.Instance.RenderTo(_ui);
                    VisualElement fps = null;
                    for (int i = 0; i < 300 && (fps == null || string.IsNullOrEmpty((fps as Label)?.text) || float.IsNaN(fps.layout.height)); i++)
                    {
                        fps = root.Q("fps-depuracao");
                        yield return null;
                    }
                    for (int i = 0; i < 10; i++) yield return null;
                    Assert.IsNotNull(fps, "o texto do F3");
                    Rect at = fps.worldBound;
                    Assert.Greater(at.height, 0f, "o F3 aparece");
                    var covered = new System.Collections.Generic.List<(string, VisualElement)>
                    {
                        ("resumo", root.Q("resumo-vila")), ("relógio", root.Q("relogio")), ("alertas", root.Q("alertas")),
                    };
                    foreach (string id in new[] { "cidade", "moradores", "construir", "colocar", "colher", "zonas", "oficios", "defesa", "vizinhos", "diario" })
                        covered.Add(("estandarte " + id, GameUI.Instance.EstandarteDe(id)));
                    foreach ((string what, VisualElement e) in covered)
                    {
                        Assert.IsNotNull(e, what);
                        Assert.IsFalse(at.Overlaps(e.worldBound), $"{w}×{h}: o F3 ({at}) cobre {what} ({e.worldBound})");
                    }
                    Assert.LessOrEqual(at.yMax, root.layout.height + 0.5f, "dentro da tela");
                    yield return Capture($"lacunas-fps-{w}.png");
                }
            }
            finally
            {
                GameSettings.ShowFps = showFps;
                GameUI.Instance.TirarAlerta("lacuna-fps");
            }
        }

        /// <summary>The recipe card makes batch yield, inputs and working time visible together.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator WorkshopRecipeMenu()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            GameUI.Instance.OpenWindow("oficina", "Receitas");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("workshop-recipes.png");
            var root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            GameUI.Instance.SendMessage("ShowEquipmentGuide", Item.Sword);
            for (int i = 0; i < 8; i++) yield return null;
            yield return Capture("workshop-tree.png");
            Button bars = root.Q<Button>("source-IronBar");
            Assert.IsNotNull(bars);
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = bars;
                bars.SendEvent(submit);
            }
            for (int i = 0; i < 8; i++) yield return null;
            Assert.IsNotNull(root.Q<Button>("source-Hammer"));
            yield return Capture("workshop-bars.png");
            Button trade = root.Q<Button>("recipe-trade");
            Assert.IsNotNull(trade);
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = trade;
                trade.SendEvent(submit);
            }
            for (int i = 0; i < 8; i++) yield return null;
            Assert.IsNotNull(root.Q("trade-tree"));
            Button tool = root.Q<Button>("trade-tool-guide");
            Assert.IsNotNull(tool);
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = tool;
                tool.SendEvent(submit);
            }
            for (int i = 0; i < 8; i++) yield return null;
            Assert.IsNotNull(root.Q<Button>("source-Chisel"));
            yield return Capture("workshop-hammer.png");
            void SubmitButton(string name)
            {
                Button button = root.Q<Button>(name);
                Assert.IsNotNull(button, name);
                Assert.IsTrue(button.enabledInHierarchy, name);
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = button;
                button.SendEvent(submit);
            }
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int hammer = Recipes.Making(Item.Hammer);
            Assert.IsNotNull(Recipes.Missing(em, hammer), "the order has an unmet prerequisite");
            SubmitButton("recipe-open");
            yield return null;
            SubmitButton("add-production-order");
            using var orders = em.CreateEntityQuery(typeof(ProductionOrder));
            using var current = orders.ToComponentDataArray<ProductionOrder>(Allocator.Temp);
            Assert.IsTrue(System.Array.Exists(current.ToArray(), o => o.Recipe == hammer && !o.Finished));
        }

        /// <summary>The stall's prices show material cost, margin, global quote and its recent movement.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator MarketPrices()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            Assert.AreEqual(PlaceError.None, MechanicsApi.TryPlace(em, PartKind.MarketStall, banner + new int3(8, 0, 3), 0, out Entity stall, built: true, check: false));
            for (int i = 0; i < 30; i++) yield return null;
            Entity pile = Entity.Null;
            using (var q = em.CreateEntityQuery(typeof(Stockpile), typeof(StockpileSlot)))
            using (var piles = q.ToEntityArray(Allocator.Temp))
                foreach (Entity p in piles) if (em.GetComponentData<Stockpile>(p).Container == stall) { pile = p; break; }
            Assert.IsTrue(pile != Entity.Null, "the built stall has a shelf");
            DynamicBuffer<StockpileSlot> slots = em.GetBuffer<StockpileSlot>(pile);
            Assert.AreEqual(4, StockpileOps.Deposit(slots, Item.Bread, 4, StockSystem.StallPerSlot, 3f));
            Assert.AreEqual(1, StockpileOps.Deposit(slots, Item.Bed, 1, StockSystem.StallPerSlot, 6f));
            MarketExchange.SetMargin(em, Item.Bread, 20);
            MarketExchange.SetMargin(em, Item.Bed, 30);
            Entity colony = Colony.Ensure(em);
            for (int day = 2; day <= 14; day++) MarketExchange.CloseDay(em, day);
            Camera.main.GetComponent<CameraRig>().JumpTo(new Vector3(banner.x + 5, banner.y, banner.z + 2));
            Camera.main.GetComponent<CameraRig>().SetView(35f, 50f, 32f);
            GameUI.Instance.OpenStall(stall);
            GameUI.Instance.OpenWindow("barraca", "Preços");
            for (int i = 0; i < 20; i++) yield return null;
            yield return Capture("market-prices.png");
        }

        /// <summary>A trade cart leaves the banner, is seen on the road, is waylaid by an orc and
        /// goes on once a fighter sent from the panel brings the orc down.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator TradeCaravan_OnTheRoad_AndAmbushed()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            Entity colony = Colony.Ensure(em);
            Entity town = Entity.Null;
            for (int i = 0; i < 600 && town == Entity.Null; i++)
            {
                using (var q = em.CreateEntityQuery(typeof(Town)))
                using (var towns = q.ToEntityArray(Allocator.Temp))
                    if (towns.Length > 0) town = towns[0];
                yield return null;
            }
            Assert.IsTrue(town != Entity.Null, "the world has a neighbour");
            double now = em.GetComponentData<WorldTime>(colony).Seconds;
            Town t = em.GetComponentData<Town>(town);
            t.Known = true;
            t.RequestItem = Item.Bread; t.RequestCount = 4; t.RequestReward = 20;
            t.RequestUntil = now + WorldTime.DayLength; t.DeliveryAt = 0; t.OnRoad = false;
            em.SetComponentData(town, t);
            Entity pile = StockpileOps.Create(em, banner + new int3(4, 0, 4), new int2(2, 2));
            StockpileOps.Deposit(em.GetBuffer<StockpileSlot>(pile), Item.Bread, 4);
            if ((OrcCamps.FrontEntity(em) != Entity.Null)) OrcCamps.Clear(em);
            int coins = em.GetComponentData<Treasury>(colony).Coins;
            Assert.IsTrue(Trade.FulfilRequest(em, town), "the cart leaves with the bread");

            int3 cart = banner;
            for (int i = 0; i < 6000; i++)
            {
                cart = em.GetComponentData<Town>(town).CartCell;
                if (math.csum(math.abs(cart.xz - banner.xz)) >= 14) break;
                yield return null;
            }
            t = em.GetComponentData<Town>(town);
            Assert.IsFalse(t.RoadBlocked, "a way to the neighbour was found");
            Assert.GreaterOrEqual(math.csum(math.abs(cart.xz - banner.xz)), 14, "the cart travels over the ground");
            Assert.AreEqual(coins, em.GetComponentData<Treasury>(colony).Coins, "nothing is paid on the road");
            CameraRig rig = Camera.main.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(cart.x, cart.y, cart.z));
            rig.SetView(35f, 62f, 16f);
            for (int i = 0; i < 6; i++) yield return null;
            yield return Capture("caravan-road.png");

            // H2-3: a emboscada é um encontro de verdade na estrada, com um bando de orcs reais (AmbushTests).
            Assert.IsFalse(em.HasComponent<RaidWarning>(colony), "no raid on the village came of it");
        }

        /// <summary>H1-1 and H1-3: the orc camp with its models (no border), by day and at night (the
        /// fire of cubes over the pit), and the attack lines of the defence strip.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator OrcCampArt()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);

            // The camp near the banner, calm, with six warriors (three tents) and plenty of supply.
            Entity colony = Colony.Ensure(em);
            if ((OrcCamps.FrontEntity(em) != Entity.Null)) OrcCamps.Clear(em);
            using (var q = em.CreateEntityQuery(typeof(CampStructure))) em.DestroyEntity(q);
            using (var q = em.CreateEntityQuery(typeof(Raider))) em.DestroyEntity(q);
            OrcCamp camp = OrcCamps.Founded(banner.xz + new int2(18, 8), em.GetComponentData<WorldTime>(colony).Seconds);
            camp.Alert = 0f;
            camp.Warriors = 6;
            camp.Supply = 80f;
            OrcCamps.Put(em, camp);
            for (int i = 0; i < 3000 && !OrcCamps.FrontCamp(em).Built; i++) yield return null;
            camp = OrcCamps.FrontCamp(em);
            Assert.IsTrue(camp.Built, "the camp stands");
            for (int i = 0; i < 120; i++) yield return null;
            CameraRig rig = Camera.main.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(camp.Center.x, camp.Center.y, camp.Center.z));
            rig.SetView(35f, 52f, 20f);
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("acampamento-dia.png");

            WorldTime time = em.GetComponentData<WorldTime>(colony);
            time.Seconds = Math.Floor(time.Seconds / WorldTime.DayLength) * WorldTime.DayLength + WorldTime.DayLength * 23.0 / 24.0;
            em.SetComponentData(colony, time);
            for (int i = 0; i < 30; i++) yield return null;
            yield return Capture("acampamento-noite.png");

            GameUI.Instance.SendMessage("OpenSubmenu", "defesa");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("acampamento-faixa.png");
        }

        /// <summary>Defence A: the same command strip in calm and when scouts report a raid.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator DefenseMenu()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            GameUI.Instance.SendMessage("OpenSubmenu", "defesa");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("defense-calm.png");

            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity colony = Colony.Ensure(em);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            if (em.HasComponent<RaidWarning>(colony)) em.RemoveComponent<RaidWarning>(colony);
            em.AddComponentData(colony, new RaidWarning
            {
                ArriveAt = time.Seconds + WorldTime.DayLength / 8.0,
                Strength = 4,
                Chief = true,
            });
            GameUI.Instance.SendMessage("OpenSubmenu", "defesa");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("defense-warning.png");
        }

        /// <summary>The diary groups messages into dated cards without losing their map links.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator DiaryCards()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity colony = Colony.Ensure(em);
            WorldTime time = em.GetComponentData<WorldTime>(colony);
            time.Seconds = WorldTime.DayLength * 0.4;
            em.SetComponentData(colony, time);
            ColonyLog.Post(em, "Os lenhadores trouxeram 6 toras para o estoque.", MessageKind.Work, new int3(4, 0, 3));
            ColonyLog.Post(em, "O primeiro campo foi arado.", MessageKind.Goal, new int3(-2, 0, 5));
            time.Seconds = WorldTime.DayLength + WorldTime.DayLength * 0.48;
            em.SetComponentData(colony, time);
            ColonyLog.Post(em, "Chegou uma comerciante de Brumavale.", MessageKind.Trade);
            GameUI.Instance.OpenWindow("cidade", "Diário");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("diary-cards.png");
        }

        /// <summary>The placing menu: furniture costs against the village stock, then engineering objects.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator PlaceMenu()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            GameUI.Instance.SendMessage("OpenSubmenu", "colocar");
            for (int i = 0; i < 10; i++) yield return null;
            // Um botão por peça do catálogo, de verdade na tela (a varredura de PlaceCatalogTests cobre o resto).
            VisualElement root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            var em = World.DefaultGameObjectInjectionWorld.EntityManager;
            for (int c = 0; c < PlaceCatalog.Categories.Length; c++)
            {
                typeof(GameUI).GetField("_placeCat", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(GameUI.Instance, c);
                GameUI.Instance.SendMessage("OpenSubmenu", "colocar");
                yield return null;
                foreach (PartKind kind in PlaceCatalog.Shown(em, c)) Assert.IsNotNull(root.Q("place-" + kind), $"{kind} no menu Colocar");
                if (c == 4) break; // a Praça, com o crânio do dragão
            }
            StringAssert.Contains("Só depois de matar o dragão", root.Q("place-" + PartKind.DragonSkull).tooltip);
            yield return Capture("place-menu.png");
            // O portão na mão: a escolha da madeira; o altar: a descrição com a regra.
            ToolController.Instance.PlaceKind = PartKind.Gate;
            ToolController.Instance.AncientWood = true;
            ToolController.Instance.SetTool(Tool.Place);
            GameUI.Instance.SendMessage("OpenSubmenu", "colocar");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsNotNull(root.Q("ancient-choice"), "a madeira do portão");
            Assert.IsTrue(PartStyles.IsAncient(PartKind.Gate, ToolController.Instance.StyleInHand));
            Readable(root);
            yield return Capture("place-menu-portao-ancestral.png");
            ToolController.Instance.PlaceKind = PartKind.DragonSkull;
            ToolController.Instance.SetTool(Tool.Place);
            GameUI.Instance.SendMessage("OpenSubmenu", "colocar");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsNull(root.Q("ancient-choice"));
            Readable(root);
            yield return Capture("place-menu-cranio.png");
            // Construir: os blocos e a porta.
            ToolController.Instance.SetTool(Tool.Blocks);
            GameUI.Instance.SendMessage("ShowBuildTool", "blocos");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsNotNull(root.Q("material-" + BlockIds.Obsidian), "o bloco de obsidiana");
            Assert.IsNotNull(root.Q("material-" + BlockIds.AncientPlanks), "o bloco de madeira ancestral");
            yield return Capture("build-menu-blocos.png");
            GameUI.Instance.SendMessage("ShowBuildTool", "porta");
            for (int i = 0; i < 10; i++) yield return null;
            Assert.IsNotNull(root.Q("ancient-choice"), "a madeira da porta");
            Assert.IsTrue(PartStyles.IsAncient(PartKind.Door, ToolController.Instance.DoorInHand));
            yield return Capture("build-menu-porta-ancestral.png");
            ToolController.Instance.AncientWood = false;
            ToolController.Instance.SetTool(Tool.Select);
        }

        /// <summary>O cartão da peça na mão: as linhas uma embaixo da outra, inteiras e dentro do cartão.</summary>
        static void Readable(VisualElement root)
        {
            VisualElement card = root.Q("place-card");
            Assert.IsNotNull(card, "o cartão da peça");
            float bottom = 0f;
            foreach (VisualElement part in card.Children())
            {
                Assert.GreaterOrEqual(part.worldBound.yMin, bottom - 1f, "uma linha por cima da outra");
                Assert.LessOrEqual(part.worldBound.yMax, card.worldBound.yMax + 1f, "linha fora do cartão");
                bottom = part.worldBound.yMax;
                foreach (VisualElement inside in part.Query<Label>().ToList())
                    Assert.LessOrEqual(inside.worldBound.yMax, part.worldBound.yMax + 1f, "texto fora da linha: " + ((Label)inside).text);
            }
            Assert.LessOrEqual(card.worldBound.yMax, card.parent.worldBound.yMax + 1f, "cartão fora do painel");
        }

        /// <summary>The map keeps unknown towns hidden until a cartographer makes contact.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator NeighborsMap()
        {
            TownSystem.MeetAtStart = false;
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);

            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Entity townEntity = Entity.Null;
            Town town = default;
            for (int i = 0; i < 100 && townEntity == Entity.Null; i++)
            {
                using var q = em.CreateEntityQuery(typeof(Town));
                if (!q.IsEmpty)
                {
                    using var towns = q.ToEntityArray(Allocator.Temp);
                    townEntity = towns[0];
                    town = em.GetComponentData<Town>(townEntity);
                }
                else yield return null;
            }
            Assert.AreNotEqual(Entity.Null, townEntity, "the world has neighbouring towns");

            GameUI.Instance.SelectTab("Mapa");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("neighbors-map-unknown.png");
            GameUI.Instance.SelectTab("Vizinhos");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("neighbors-none-known.png");

            using (var q = em.CreateEntityQuery(typeof(Villager)))
            using (var villagers = q.ToEntityArray(Allocator.Temp))
            {
                Assert.Greater(villagers.Length, 0, "the village has a resident to assign as cartographer");
                Villager cartographer = em.GetComponentData<Villager>(villagers[0]);
                cartographer.Profession = Profession.Cartographer;
                em.SetComponentData(villagers[0], cartographer);
            }
            GameUI.Instance.SelectTab("Mapa");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("neighbors-map-compass.png");

            Entity colony = Colony.Ensure(em);
            town.Known = true;
            em.SetComponentData(townEntity, town);
            if (!em.HasBuffer<KnownRegion>(colony)) em.AddBuffer<KnownRegion>(colony);
            int2 townRegion = Regions.Of(town.Location);
            DynamicBuffer<KnownRegion> known = em.GetBuffer<KnownRegion>(colony);
            bool alreadyMapped = false;
            foreach (KnownRegion region in known)
                if (region.Region.Equals(townRegion)) { alreadyMapped = true; break; }
            if (!alreadyMapped) known.Add(new KnownRegion { Region = townRegion });

            GameUI.Instance.SelectTab("Mapa");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("neighbors-map-contact.png");
            GameUI.Instance.SelectTab("Vizinhos");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("neighbors-known-town.png");
        }

        /// <summary>The harvest tools stay simple; the icons have no green selection frame.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator HarvestMenu()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            GameUI.Instance.SendMessage("OpenSubmenu", "colher");
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("harvest-menu.png");
        }

        /// <summary>The terrain's triangles once a new game has loaded around the village (logged:
        /// a measure of what the mesher leaves out), and the view cut a few voxels under the ground.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TerrainTriangles()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            for (int i = 0; i < 300; i++) yield return null;
            var render = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SubchunkRenderSystem>();
            Debug.Log($"[Triangles] terrain {render.TerrainTriangles}");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            rig.SetView(150f, 55f, 70f);
            ViewSlice.Set(em, bootstrap.Banner.y - 14);
            for (int i = 0; i < 120; i++) yield return null;
            Debug.Log($"[Triangles] cut 14 under the ground: terrain {render.TerrainTriangles}");
            yield return Capture("underground-cut.png");
            ViewSlice.Set(em, ViewSlice.Off);
        }

        /// <summary>A waterfall in the natural world nearest the village: the river's drop with the
        /// most water, side on and from below, the water falling as one body and splashing.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator Waterfall()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            WorldMap map = ctx.Map;
            float2 home = bootstrap.Banner.xz;
            int best = -1;
            float bestScore = float.MaxValue;
            float2 fall = default, dir = default;
            int top = 0, bottomLevel = 0;
            for (int i = 0; i < map.Height.Length; i++)
            {
                if (!map.IsRiver(i) || map.RiverDrop[i] > 1f) continue;
                int hi = TerrainGenerator.LevelHeight(map.RiverIn[i], map), lo = TerrainGenerator.LevelHeight(map.RiverOut[i], map);
                if (hi - lo < 6) continue; // a real fall
                TerrainGenerator.RiverSegment(map, i, ctx.SeedOffset, out float2 a, out float2 b);
                float2 at = math.lerp(a, b, map.RiverDrop[i]);
                if (hi < WorldMap.SeaLevel + 6) continue; // not down at the sea
                float score = math.distance(at, home) - (hi - lo) * 6f - math.sqrt(map.Flow[i]) * 2f;
                if (score >= bestScore) continue;
                bestScore = score;
                best = i;
                fall = at;
                dir = math.normalize(b - a);
                top = hi;
                bottomLevel = lo;
            }
            Assert.GreaterOrEqual(best, 0, "a waterfall somewhere");
            Debug.Log($"[Waterfall] at {fall}, {top} -> {bottomLevel}, {math.distance(fall, home):0} from the banner");
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig))) config = q.GetSingleton<VoxelWorldConfig>();
            int2 column = (int2)fall / config.SubchunkSize.xz;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 3, column + 3, 1);
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            float2 side = new float2(-dir.y, dir.x);
            rig.JumpTo(new Vector3(fall.x, (top + bottomLevel) * 0.5f, fall.y));
            float yaw = math.degrees(math.atan2(side.x, side.y));
            // From in front, low (downstream, facing the curtain), then from either side, higher.
            float front = math.degrees(math.atan2(-dir.x, -dir.y));
            rig.SetView(front, 30f, 22f + (top - bottomLevel) * 0.9f);
            for (int i = 0; i < 300; i++) yield return null;
            cam.GetComponent<WaterFx>()?.ScanNow();
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("waterfall.png");
            rig.SetView(front + 180f, 30f, 22f + (top - bottomLevel) * 0.9f);
            for (int i = 0; i < 20; i++) yield return null;
            yield return Capture("waterfall-back.png");
            rig.SetView(yaw + 20f, 48f, 26f + (top - bottomLevel));
            for (int i = 0; i < 20; i++) yield return null;
            yield return Capture("waterfall-2.png");
        }

        /// <summary>The natural relief's steepest slopes near the village, side on: where steps a
        /// villager could stand on do not fit, one clean wall (soil on top, the rock's bands below),
        /// not a cliff speckled with one-voxel ledges. Two seeds.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Cliffs()
        {
            foreach (long seed in new long[] { 12345 })
            {
                GameBootstrap.AutoStartSeed = seed;
                SceneManager.LoadScene("Game");
                for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
                Assert.IsTrue(GameBootstrap.Playing, "the game started");
                var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
                EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
                TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
                float2 home = bootstrap.Banner.xz;
                // The tallest rise over six voxels within 160 of the banner, sampled every 4.
                float2 spot = home, down = new float2(1, 0);
                int rise = 0;
                for (int z = -160; z <= 160; z += 4)
                for (int x = -160; x <= 160; x += 4)
                {
                    var p = (int2)home + new int2(x, z);
                    int h = TerrainGenerator.SurfaceHeight(p.x, p.y, ctx);
                    if (h < WorldMap.SeaLevel + 2) continue;
                    for (int d = 0; d < 4; d++)
                    {
                        int2 o = d == 0 ? new int2(6, 0) : d == 1 ? new int2(-6, 0) : d == 2 ? new int2(0, 6) : new int2(0, -6);
                        int r = h - TerrainGenerator.SurfaceHeight(p.x + o.x, p.y + o.y, ctx);
                        if (r > rise) { rise = r; spot = p; down = (float2)o / 6f; }
                    }
                }
                Debug.Log($"[Cliffs] seed {seed}: a rise of {rise} at {spot}");
                VoxelWorldConfig config;
                using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig))) config = q.GetSingleton<VoxelWorldConfig>();
                int2 column = (int2)spot / config.SubchunkSize.xz;
                VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 3, column + 3, 1);
                Camera cam = Camera.main;
                _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
                _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
                cam.targetTexture = _scene;
                GameUI.Instance.RenderTo(_ui);
                var rig = cam.GetComponent<CameraRig>();
                int ground = TerrainGenerator.SurfaceHeight((int)spot.x, (int)spot.y, ctx);
                rig.JumpTo(new Vector3(spot.x + down.x * 6f, ground - rise * 0.5f, spot.y + down.y * 6f));
                float yaw = math.degrees(math.atan2(-down.x, -down.y));
                rig.SetView(yaw + 25f, 30f, 55f + rise * 1.5f);
                for (int i = 0; i < 300; i++) yield return null;
                yield return Capture($"cliffs-{seed}.png");
                rig.SetView(yaw + 70f, 42f, 90f + rise * 2f);
                for (int i = 0; i < 30; i++) yield return null;
                yield return Capture($"cliffs-{seed}-wide.png");
                cam.targetTexture = null;
            }
        }

        /// <summary>The underground of a natural world: the skylit cavern nearest the village (a
        /// river's arm falling into it if one does) from above and from its rim; the hall seen
        /// inside with the view cut (explored, so it shows); and a cave mouth on a hillside.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Underground()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            WorldMap map = ctx.Map;
            float2 home = bootstrap.Banner.xz;
            Assert.Greater(map.Caverns.Length, 0, "caverns");
            // The skylit cavern a river falls into, else the nearest skylit one, else the nearest.
            int pick = -1;
            float best = float.MaxValue;
            for (int i = 0; i < map.Caverns.Length; i++)
            {
                Cavern cv = map.Caverns[i];
                float score = math.distance(cv.Centre, home) - (cv.SkyRadius > 0f ? 400f : 0f);
                foreach (Sinkhole s in map.Sinks) if (math.distance(s.To, cv.Skylight) < cv.SkyRadius + 2f) score -= 800f;
                if (score < best) { best = score; pick = i; }
            }
            Cavern cave = map.Caverns[pick];
            Debug.Log($"[Underground] cavern at {cave.Centre}, radii {cave.Radii}, floor {cave.Floor}, height {cave.Height}, sky {cave.SkyRadius:0.0}, {math.distance(cave.Centre, home):0} from the banner");
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig))) config = q.GetSingleton<VoxelWorldConfig>();
            // Seen, so the hall shows (as if a villager had been there).
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldState)))
            {
                VoxelWorldState state = q.GetSingleton<VoxelWorldState>();
                int r = (int)math.cmax(cave.Radii) + 12;
                for (int y = cave.Floor - 4; y <= cave.Floor + cave.Height + 4; y += Exploration.Region)
                for (int z = (int)cave.Centre.y - r; z <= (int)cave.Centre.y + r; z += Exploration.Region)
                for (int x = (int)cave.Centre.x - r; x <= (int)cave.Centre.x + r; x += Exploration.Region)
                    state.Explored.Add(Exploration.RegionOf(new int3(x, y, z)));
            }
            int2 column = (int2)cave.Centre / config.SubchunkSize.xz;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 4, column + 4, 1);
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            float2 look = cave.SkyRadius > 0f ? cave.Skylight : cave.Centre;
            int ground = TerrainGenerator.SurfaceHeight((int)look.x, (int)look.y, ctx);
            rig.JumpTo(new Vector3(look.x, ground, look.y));
            rig.SetView(140f, 62f, 55f);
            for (int i = 0; i < 400; i++) yield return null;
            cam.GetComponent<WaterFx>()?.ScanNow();
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("underground-skylight.png");
            rig.SetView(200f, 30f, 32f);
            for (int i = 0; i < 30; i++) yield return null;
            cam.GetComponent<WaterFx>()?.ScanNow();
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("underground-skylight-2.png");
            // Inside the hall: the view cut a few voxels above its floor.
            rig.JumpTo(new Vector3(cave.Centre.x, cave.Floor + 2, cave.Centre.y));
            ViewSlice.Set(em, cave.Floor + 7);
            rig.SetView(150f, 48f, 45f);
            for (int i = 0; i < 120; i++) yield return null;
            yield return Capture("underground-hall.png");
            ViewSlice.Set(em, ViewSlice.Off);
            // A cave mouth: the nearest tunnel's open end.
            float mouthBest = float.MaxValue;
            float2 mouth = default, inward = default;
            foreach (CaveTunnel t in map.Tunnels)
            {
                TerrainColumn end = TerrainGenerator.Column((int)t.B.x, (int)t.B.y, ctx);
                if (end.HasCave || end.Surface > t.FloorB + 2) continue;
                float d = math.distance(t.B, home);
                if (d < mouthBest) { mouthBest = d; mouth = t.B; inward = math.normalize(t.A - t.B); }
            }
            if (mouthBest < float.MaxValue)
            {
                int2 mc = (int2)mouth / config.SubchunkSize.xz;
                VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, mc - 3, mc + 3, 1);
                int mg = TerrainGenerator.SurfaceHeight((int)mouth.x, (int)mouth.y, ctx);
                rig.JumpTo(new Vector3(mouth.x + inward.x * 6f, mg + 2, mouth.y + inward.y * 6f));
                float yaw = math.degrees(math.atan2(-inward.x, -inward.y));
                rig.SetView(yaw + 180f, 20f, 26f);
                for (int i = 0; i < 300; i++) yield return null;
                yield return Capture("underground-mouth.png");
            }
        }

        /// <summary>H4-1: o salão profundo com ruína mais perto da vila, visto com o corte logo acima
        /// do chão dele (como se um aldeão tivesse andado por lá): cristal, cogumelo luminoso, ninho,
        /// ruína e os bichos (vistos).</summary>
        [UnityTest, Timeout(1200000)]
        public IEnumerator DeepHall()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            WorldMap map = ctx.Map;
            float2 home = bootstrap.Banner.xz;
            Assert.Greater(map.DeepHalls.Length, 0, "salões profundos");
            int pick = -1;
            float best = float.MaxValue;
            for (int i = 0; i < map.DeepHalls.Length; i++)
            {
                DeepHall h = map.DeepHalls[i];
                float score = math.distance(h.Centre, home) - (h.HasRuin ? 2000f : 0f) - (h.HasNest ? 500f : 0f);
                if (score < best) { best = score; pick = i; }
            }
            DeepHall hall = map.DeepHalls[pick];
            Debug.Log($"[DeepHall] salão {pick} em {hall.Centre}, chão {hall.Floor}, altura {hall.Height}, ruína {hall.HasRuin}, ninho {hall.HasNest}, {math.distance(hall.Centre, home):0} do estandarte");
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig))) config = q.GetSingleton<VoxelWorldConfig>();
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldState)))
            {
                VoxelWorldState state = q.GetSingleton<VoxelWorldState>();
                int r = (int)hall.Reach + 12;
                for (int y = hall.Floor - 4; y <= hall.Floor + hall.Height + 4; y += Exploration.Region)
                for (int z = (int)hall.Centre.y - r; z <= (int)hall.Centre.y + r; z += Exploration.Region)
                for (int x = (int)hall.Centre.x - r; x <= (int)hall.Centre.x + r; x += Exploration.Region)
                    state.Explored.Add(Exploration.RegionOf(new int3(x, y, z)));
            }
            yield return LoadAround(em, config, hall.Centre);
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            // Os bichos só se desenham vistos: na captura, todos vistos.
            for (int i = 0; i < 240; i++)
            {
                yield return null;
                using var cq = em.CreateEntityQuery(typeof(DeepCreature));
                using var bodies = cq.ToEntityArray(Allocator.Temp);
                foreach (Entity e in bodies)
                {
                    DeepCreature c = em.GetComponentData<DeepCreature>(e);
                    c.Seen = true;
                    em.SetComponentData(e, c);
                }
            }
            rig.JumpTo(new Vector3(hall.Centre.x, hall.Floor + 2, hall.Centre.y));
            ViewSlice.Set(em, hall.Floor + 9);
            rig.SetView(150f, 55f, hall.Reach * 1.6f);
            for (int i = 0; i < 120; i++) yield return null;
            yield return Capture("cavernas-salao-profundo.png");
            if (hall.HasRuin)
            {
                float2 ruin = (float2)hall.RuinCorner + DeepRules.RuinSide * 0.5f;
                rig.JumpTo(new Vector3(ruin.x, hall.RuinFloor + 1, ruin.y));
                ViewSlice.Set(em, hall.RuinFloor + 7);
                rig.SetView(210f, 45f, 26f);
                for (int i = 0; i < 90; i++) yield return null;
                yield return Capture("cavernas-ruina.png");
            }
            if (hall.HasNest)
            {
                rig.JumpTo(new Vector3(hall.Nest.x, hall.Nest.y, hall.Nest.z));
                ViewSlice.Set(em, hall.Nest.y + 6);
                rig.SetView(60f, 40f, 20f);
                for (int i = 0; i < 90; i++) yield return null;
                yield return Capture("cavernas-ninho.png");
            }
            ViewSlice.Set(em, ViewSlice.Off);
        }

        /// <summary>A dam: a river near the village closed with stone from bank to bank, two high;
        /// the water climbs behind it (a spring rises upstream at the crest). Before and after.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator RiverDam()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            WorldMap map = ctx.Map;
            float2 home = bootstrap.Banner.xz;
            // A level stretch of river near the village (not at the sea).
            int pick = -1;
            float best = float.MaxValue;
            for (int i = 0; i < map.Height.Length; i++)
            {
                if (!map.IsRiver(i) || map.RiverDrop[i] <= 1f || map.RiverIn[i] != map.RiverOut[i]) continue;
                int down = map.Downstream[i];
                if (down < 0 || map.IsSea(down)) continue;
                TerrainGenerator.RiverSegment(map, i, ctx.SeedOffset, out float2 ra, out float2 rb);
                float d = math.distance((ra + rb) * 0.5f, home);
                if (d < best) { best = d; pick = i; }
            }
            Assert.GreaterOrEqual(pick, 0, "a river");
            TerrainGenerator.RiverSegment(map, pick, ctx.SeedOffset, out float2 a, out float2 b);
            float2 mid = (a + b) * 0.5f, dir = math.normalize(b - a), side = new float2(-dir.y, dir.x);
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig))) config = q.GetSingleton<VoxelWorldConfig>();
            int2 column = (int2)mid / config.SubchunkSize.xz;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 3, column + 3, 1);
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            TerrainColumn here = TerrainGenerator.Column((int)mid.x, (int)mid.y, ctx);
            int top = here.WaterTop;
            rig.JumpTo(new Vector3(mid.x - dir.x * 6f, top, mid.y - dir.y * 6f));
            rig.SetView(math.degrees(math.atan2(side.x, side.y)) + 35f, 45f, 34f);
            for (int i = 0; i < 300; i++) yield return null;
            yield return Capture("dam-before.png");
            // Stone across the channel, at the water's level and one above.
            int placed = 0;
            for (int s = -10; s <= 10; s++)
            {
                var c = (int2)math.floor(mid + side * s);
                TerrainColumn qc = TerrainGenerator.Column(c.x, c.y, ctx);
                if (!qc.HasWater || qc.WaterTop != top) continue;
                for (int y = qc.Surface + 1; y <= top + 1; y++) VoxelWorldBootstrap.RequestEdit(em, new int3(c.x, y, c.y), BlockIds.Stone);
                placed++;
            }
            Debug.Log($"[Dam] {placed} columns closed at {mid}, water top {top}");
            for (int i = 0; i < 5; i++) yield return null;
            using (var wq = em.CreateEntityQuery(typeof(WaterState)))
            {
                WaterState ws = wq.GetSingleton<WaterState>();
                foreach (WaterSpring sp in ws.Springs)
                    if (math.distance(new float2(sp.Voxel.x, sp.Voxel.z), mid) < 60f)
                        Debug.Log($"[Dam] spring at {sp.Voxel} rate {sp.RatePerStep}, {math.distance(new float2(sp.Voxel.x, sp.Voxel.z), mid):0} from the dam");
            }
            Assert.Greater(placed, 0, "the channel closed");
            // Upstream, the water climbs above the river's own level (given time: it fills as the
            // river brings it).
            int risen = 0;
            float until = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < until && risen < 12)
            {
                for (int i = 0; i < 30; i++) yield return null;
                VoxelReader reader = VoxelReader.Create(em);
                risen = 0;
                for (int z = -12; z <= 12; z++)
                for (int x = -12; x <= 12; x++)
                {
                    var c = (int2)math.floor(mid) + new int2(x, z);
                    if (reader.Water(new int3(c.x, top + 1, c.y)) > 0) risen++;
                }
            }
            Debug.Log($"[Dam] {risen} columns round the dam hold water above the river's level");
            yield return Capture("dam-after.png");
            Assert.Greater(risen, 0, "the water climbs behind the dam");
        }

        /// <summary>Choosing the founders: the whole screen, a grid of six, nothing to scroll; and
        /// the new-world card with its seed field.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator FoundersAndSeed()
        {
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 30; i++) yield return null;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            GameUI.Instance.ShowEmbark(Hearth.Village.ColonySetup.RollCandidates(7u, 6), _ => { }, () => { });
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("founders.png");
            GameUI.Instance.ShowNewWorld(_ => { }, () => { });
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("new-world.png");
            var seedBox = UnityEngine.UIElements.UQueryExtensions.Q<TypeBox>(GameUI.Instance.GetComponent<UnityEngine.UIElements.UIDocument>().rootVisualElement);
            Assert.IsNotNull(seedBox, "a box to type the seed in");
            Assert.AreEqual(123L, GameUI.SeedOf("123"));
            Assert.AreEqual(GameUI.SeedOf("Aconchego"), GameUI.SeedOf("aconchego "), "the same word, the same world");
        }

        /// <summary>The two reliefs side by side, for the owner to compare: top-down relief maps of
        /// three medium worlds in each, with their numbers (flat land, walkable climbs, cliffs,
        /// lakes, rivers, how long the map took), into relief.md.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator ReliefMaps()
        {
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            var report = new System.Text.StringBuilder("| Semente | Relevo | chão plano (7×7 iguais) | subidas a pé | paredões | lagos | rios | mapa ms |\n|---|---|---|---|---|---|---|---|\n");
            var size = new int2(512);
            foreach (ulong seed in new ulong[] { 12345, 777, 4242 })
            foreach (byte style in new[] { TerrainStyles.Terraces, TerrainStyles.Natural })
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                using var map = WorldMap.Create(seed, size, Allocator.TempJob, TerrainGenerator.CurrentVersion, style);
                long mapMs = clock.ElapsedMilliseconds;
                TerrainContext ctx = TerrainContext.For(seed, map);
                Texture2D relief = TerrainPreview.RenderReliefMap(ctx, size, 16);
                File.WriteAllBytes(Path.Combine(dir, $"relief-{seed}-{(style == TerrainStyles.Natural ? "natural" : "patamares")}.png"), relief.EncodeToPNG());
                UnityEngine.Object.Destroy(relief);
                using NativeArray<int> heights = TerrainPreview.ComputeHeights(ctx, int2.zero, size, Allocator.TempJob);
                TerrainPreview.Stats stats = TerrainPreview.Measure(heights, size, true);
                // Flat land: columns whose 7 x 7 around are all at their height.
                int flat = 0, land = 0;
                for (int z = 3; z < size.y - 3; z += 2)
                for (int x = 3; x < size.x - 3; x += 2)
                {
                    int hh = heights[x + z * size.x];
                    if (hh < WorldMap.SeaLevel) continue;
                    land++;
                    bool same = true;
                    for (int dz = -3; dz <= 3 && same; dz++)
                    for (int dx = -3; dx <= 3; dx++)
                        if (heights[x + dx + (z + dz) * size.x] != hh) { same = false; break; }
                    if (same) flat++;
                }
                int rivers = 0;
                for (int i = 0; i < map.Height.Length; i++) if (map.IsRiver(i)) rivers++;
                report.Append($"| {seed} | {TerrainStyles.Name(style)} | {100f * flat / math.max(1, land):0}% | {100f * stats.WalkableSteps:0.0}% | {100f * stats.Cliffs:0.0}% | {map.Lakes.Length} | {rivers} células | {mapMs} |\n");
                yield return null;
            }
            File.WriteAllText(Path.Combine(dir, "relief.md"), report.ToString());
            Debug.Log("[Relief]\n" + report);
        }

        /// <summary>The village's surroundings in each relief, seed 12345, from above at an angle.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator ReliefInGame([Values(0, 1)] int style)
        {
            GameBootstrap.AutoStartSeed = 12345;
            GameBootstrap.AutoStartStyle = (byte)style;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo((Vector3)(float3)bootstrap.Banner);
            rig.SetView(135f, 42f, 95f);
            for (int i = 0; i < 90; i++) yield return null;
            string name = style == TerrainStyles.Natural ? "natural" : "patamares";
            yield return Capture($"relief-game-{name}.png");
            rig.SetView(315f, 30f, 70f);
            for (int i = 0; i < 40; i++) yield return null;
            yield return Capture($"relief-game-{name}-2.png");
            GameBootstrap.AutoStartStyle = TerrainStyles.Natural;
        }

        /// <summary>Choosing where the banner goes: "Outro mapa" throws the map away and makes
        /// another from a new seed, ready to choose again.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator AnotherMap_BeforeTheBanner()
        {
            GameBootstrap.ChooseBannerSeed = 777;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Choosing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Choosing, "choosing the banner's spot");
            long first = GameBootstrap.Instance.Seed;
            GameBootstrap.Instance.RerollMap();
            yield return null;
            // O mapa novo passa pela escolha de região, como para quem joga: confirma a sugerida.
            Button explore = null;
            for (int i = 0; i < 4000 && explore == null; i++)
            {
                yield return null;
                explore = GameUI.Instance == null ? null : GameUI.Instance.GetComponent<UIDocument>()?.rootVisualElement?
                    .Query<Button>().Where(button => button.text == "Explorar região").First();
            }
            Assert.IsNotNull(explore, "the new map's region screen");
            using (var press = NavigationSubmitEvent.GetPooled()) { press.target = explore; explore.SendEvent(press); }
            for (int i = 0; i < 4000 && !GameBootstrap.Choosing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Choosing, "choosing again, on the new map");
            Assert.AreNotEqual(first, GameBootstrap.Instance.Seed, "another seed");
            Debug.Log($"[Reroll] {first} -> {GameBootstrap.Instance.Seed}");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            for (int i = 0; i < 20; i++) yield return null;
            yield return Capture("another-map.png");
            GameBootstrap.ChooseBannerSeed = null;
        }

        /// <summary>The interface's own draws: the world hidden (the camera draws no layer), the HUD
        /// with the Colocar menu open (many icons) and the task marks; logged for comparing how the
        /// icons are packed, and a picture to judge them.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator InterfaceDraws()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            GameUI.Instance.SendMessage("OpenSubmenu", "colocar");
            for (int i = 0; i < 30; i++) yield return null;
            yield return Capture("interface-icons.png");
            cam.cullingMask = 0;
            for (int i = 0; i < 10; i++) yield return null;
            using var drawCalls = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count", 1);
            using var setPass = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count", 1);
            double draws = 0, passes = 0;
            for (int i = 0; i < 60; i++)
            {
                yield return null;
                draws += drawCalls.LastValue;
                passes += setPass.LastValue;
            }
            Debug.Log($"[UiDraws] with the world hidden: {draws / 60:0.0} draw calls, {passes / 60:0.0} set-pass calls a frame");
            cam.cullingMask = ~0;
        }

        /// <summary>Task marks: trees marked to be felled (an axe over each), a dig (a pickaxe), and
        /// the marks gone once the orders are.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TaskMarks()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            // The trees nearest the banner, marked as the chop tool marks them (at the trunk's corner).
            var trees = new System.Collections.Generic.List<TreeSite>();
            int2 home = banner.xz / Flora.Grid;
            for (int r = 0; r < 12 && trees.Count < 5; r++)
            for (int dz = -r; dz <= r && trees.Count < 5; dz++)
            for (int dx = -r; dx <= r && trees.Count < 5; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                if (Flora.TryTree(home + new int2(dx, dz), ctx, out TreeSite t)) trees.Add(t);
            }
            Assert.Greater(trees.Count, 2, "trees near the village");
            Entity colony = Hearth.Voxels.Construction.Colony.Ensure(em);
            DynamicBuffer<HarvestOrder> orders = em.GetBuffer<HarvestOrder>(colony);
            foreach (TreeSite t in trees) orders.Add(new HarvestOrder { Kind = HarvestKind.Tree, Voxel = t.Base });
            // A dig beside the banner.
            int3 dig = banner + new int3(4, 0, -6);
            ConstructionApi.SubmitDig(em, new int3(dig.x, dig.y - 3, dig.z), new int3(dig.x + 3, dig.y - 1, dig.z + 3), out _);
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            float3 middle = (float3)banner;
            foreach (TreeSite t in trees) middle += (float3)t.Base;
            middle /= trees.Count + 1;
            rig.JumpTo((Vector3)middle);
            rig.SetView(150f, 45f, 40f);
            for (int i = 0; i < 30; i++) yield return null;
            Debug.Log($"[TaskMarks] {GameUI.Instance.TaskMarksShown} marks for {trees.Count} trees and a dig");
            Assert.GreaterOrEqual(GameUI.Instance.TaskMarksShown, trees.Count + 1, "a mark over each tree and the dig");
            yield return Capture("task-marks.png");
            orders = em.GetBuffer<HarvestOrder>(colony);
            orders.Clear();
            for (int i = 0; i < 3; i++) yield return null;
            Assert.LessOrEqual(GameUI.Instance.TaskMarksShown, 13, "the trees' marks go with their orders");
        }

        /// <summary>The lake nearest the village: from above at an angle, and closer, along its shore.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator Lake()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            Assert.Greater(ctx.Map.Lakes.Length, 0, "the world has lakes");
            float2 home = bootstrap.Banner.xz;
            Hearth.Voxels.Lake lake = ctx.Map.Lakes[0];
            foreach (Hearth.Voxels.Lake l in ctx.Map.Lakes)
                if (math.distance(l.Centre, home) < math.distance(lake.Centre, home)) lake = l;
            Debug.Log($"[Lake] {ctx.Map.Lakes.Length} lakes; nearest at {lake.Centre}, radius {lake.Radius:F1}, level {lake.Level}, {math.distance(lake.Centre, home):F0} from the banner");
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            // The ground around it (the game keeps only the village's surroundings loaded).
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig))) config = q.GetSingleton<VoxelWorldConfig>();
            int2 column = (int2)lake.Centre / config.SubchunkSize.xz;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, column - 5, column + 5, 1);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(lake.Centre.x, lake.Level, lake.Centre.y));
            rig.SetView(150f, 50f, lake.Radius * 3.2f + 20f);
            for (int i = 0; i < 400; i++) yield return null;
            yield return Capture("lake.png");
            rig.SetView(200f, 28f, lake.Radius * 1.6f + 10f);
            for (int i = 0; i < 60; i++) yield return null;
            yield return Capture("lake-shore.png");
        }

        /// <summary>A fence ring with a gate, the window offering it as a pasture or a coop, and the
        /// pasture made, sheep inside.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator FencedPen()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            // A ring round 5 x 4 of ground beside the village, a gate in its near side.
            int3 lo = banner + new int3(-12, 0, 4);
            int3 hi = lo + new int3(6, 0, 5);
            for (int x = lo.x; x <= hi.x; x++)
            for (int z = lo.z; z <= hi.z; z++)
            {
                bool edge = x == lo.x || x == hi.x || z == lo.z || z == hi.z;
                if (!edge) continue;
                bool gate = z == lo.z && x == lo.x + 3;
                MechanicsApi.TryPlace(em, gate ? PartKind.Gate : PartKind.Fence, new int3(x, banner.y, z), (byte)(z == lo.z || z == hi.z ? 0 : 2), out _, built: true, check: false);
            }
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(lo.x + 3, banner.y, lo.z + 3));
            rig.SetView(150f, 45f, 22f);
            for (int i = 0; i < 10; i++) yield return null;
            int3 inside = new int3(lo.x + 2, banner.y, lo.z + 2);
            Assert.AreEqual(Enclosures.Result.Closed, Enclosures.Find(em, inside, out _, out int2 size), "the fence closes the ground in");
            Assert.AreEqual(new int2(5, 4), size);
            GameUI.Instance.OpenPen(Entity.Null, inside);
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("pen-choose.png");
            GameUI.Instance.SendMessage("MakePenForTest", 1); // a pasture
            for (int i = 0; i < 60; i++) yield return null;
            Assert.AreNotEqual(Entity.Null, Enclosures.PenAt(em, inside), "a pasture now");
            yield return Capture("pen-pasture.png");
        }

        /// <summary>A storm: dark heavy clouds, the wind blowing hard, and a bolt of lightning.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator StormAndLightning()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(banner.x, banner.y, banner.z));
            Estudio.VilaQuaseParada(em);

            // Dark heavy clouds, the wind blowing hard (the banner flies straight out, the plants
            // bow), rain, and a bolt of lightning in front of the village: set at once.
            DevControls.SetHour(15.5f);
            DevControls.SetWeather(WeatherKind.Storm);
            rig.SetView(150f, 14f, 55f);
            for (int i = 0; i < 30; i++) yield return null;
            Assert.Greater(DayNight.Storm, 0.9f, "the storm came in");
            Assert.Greater(Wind.Strength, 0.95f, "a storm blows hard");
            yield return Capture("storm.png");
            Vector3 ahead = cam.transform.position + Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized * 45f;
            Lightning.Hold = true;
            Lightning.StrikeAt(new Vector3(Mathf.Floor(ahead.x) + 0.5f, TerrainGenerator.SurfaceHeight((int)Mathf.Floor(ahead.x), (int)Mathf.Floor(ahead.z),
                VoxelWorldBootstrap.TerrainContextOf(em)) + 1f, Mathf.Floor(ahead.z) + 0.5f));
            yield return null;
            Assert.Greater(DayNight.Flash, 0.5f, "the world flashes");
            yield return Capture("storm-lightning.png");
            Lightning.Hold = false;
            // Looking up at the storm's clouds through the rain.
            rig.SetView(150f, 2f, 22f);
            for (int i = 0; i < 10; i++) yield return null;
            yield return Capture("storm-sky.png");
        }

        /// <summary>
        /// The sky and the land's shape: looking across to the horizon by day (the sky in bands,
        /// the square sun, the clouds), zoomed out into the clouds, the mountains from above, the
        /// sunset, and the night (the square moon and stars).
        /// </summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator SkyCloudsAndMountains()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            var bootstrap = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = bootstrap.Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(banner.x, banner.y, banner.z));

            IEnumerator At(float hour, float yaw, float pitch, float distance, string file)
            {
                // Clear weather, so the sky is the sky's own colour.
                using (var wq = em.CreateEntityQuery(typeof(Weather)))
                    if (!wq.IsEmpty)
                    {
                        Weather w = wq.GetSingleton<Weather>();
                        w.Kind = WeatherKind.Clear;
                        w.Raining = false;
                        w.Until = double.MaxValue;
                        wq.SetSingleton(w);
                    }
                Entity colony = Colony.Ensure(em);
                WorldTime time = em.GetComponentData<WorldTime>(colony);
                time.Seconds = (time.Day - 1) * WorldTime.DayLength + WorldTime.DayLength * hour / 24.0;
                em.SetComponentData(colony, time);
                rig.SetView(yaw, pitch, distance);
                for (int i = 0; i < 150; i++) yield return null;
                yield return Capture(file);
            }
            Estudio.VilaQuaseParada(em);
            for (int i = 0; i < 200; i++) yield return null;
            // The sun rises around yaw 147 and sets around yaw 35 (DayNight.SkyDirection).
            yield return At(9.5f, 150f, 3f, 30f, "sky-day.png");
            yield return At(6.6f, 147f, 3f, 30f, "sky-sunrise.png");
            yield return At(9.5f, 150f, 22f, 200f, "sky-clouds-high.png");
            yield return At(11f, 60f, 45f, 120f, "world-mountains.png");
            // Toward the setting sun from over the village's clearing (the focus a little ahead of it).
            rig.JumpTo(new Vector3(banner.x + Mathf.Sin(35f * Mathf.Deg2Rad) * 22f, banner.y, banner.z + Mathf.Cos(35f * Mathf.Deg2Rad) * 22f));
            yield return At(19.3f, 35f, 10f, 60f, "sky-sunset.png");
            rig.JumpTo(new Vector3(banner.x, banner.y, banner.z));
            yield return At(23.5f, 150f, 2f, 30f, "sky-night.png");
            yield return At(18.1f, 145f, 2f, 30f, "sky-moonrise.png");


            // The riverside: the river nearest the village, then the nearest waterfall.
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            WorldMap map = ctx.Map;
            float2 home = banner.xz;
            int nearest = -1, fall = -1;
            float best = float.MaxValue, bestFall = float.MaxValue;
            for (int i = 0; i < map.Height.Length; i++)
            {
                if (!map.IsRiver(i)) continue;
                TerrainGenerator.RiverSegment(map, i, ctx.SeedOffset, out float2 a, out float2 b);
                float d = math.distance(a, home);
                if (d < best && map.Flow[i] > 150f) { best = d; nearest = i; }
                if (map.RiverDrop[i] <= 1f && d < bestFall) { bestFall = d; fall = i; }
            }
            foreach ((int cell, string file, float yaw, float pitch, float distance) in new[] { (nearest, "river-life.png", 30f, 38f, 26f), (fall, "waterfall-life.png", 20f, 34f, 42f), (nearest, "river-woods.png", 200f, 28f, 48f) })
            {
                if (cell < 0) continue;
                TerrainGenerator.RiverSegment(map, cell, ctx.SeedOffset, out float2 a, out float2 b);
                float2 p = cell == fall ? math.lerp(a, b, map.RiverDrop[cell]) : a;
                TerrainColumn column = TerrainGenerator.Column((int)p.x, (int)p.y, ctx);
                var config = em.CreateEntityQuery(typeof(VoxelWorldConfig)).GetSingleton<VoxelWorldConfig>();
                int2 sub = (int2)p / config.SubchunkSize.xz;
                VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, sub - 3, sub + 3);
                for (int i = 0; i < 60; i++) yield return null;
                rig.JumpTo(new Vector3(p.x, column.TopHeight, p.y));
                yield return At(10.5f, yaw, pitch, distance, file);
            }
        }

        /// <summary>
        /// The caves of the world: a cave mouth from outside (ore showing in the cliff), then its
        /// network cut open from above once explored, and the same for a deep cavern.
        /// </summary>
        [UnityTest, Timeout(1200000)]
        public IEnumerator CavesAndOre()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started");
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();

            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            VoxelWorldConfig config;
            using (var configQuery = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                config = configQuery.GetSingleton<VoxelWorldConfig>();
            int2 world = config.WorldSizeInColumns * config.SubchunkSize.xz;
            FeatureSite mouth = default, cavern = default;
            float mouthDistance = float.MaxValue, cavernDistance = float.MaxValue;
            int2 lastCell = world / TerrainGenerator.FeatureCellSize;
            for (int cz = 0; cz <= lastCell.y; cz++)
            for (int cx = 0; cx <= lastCell.x; cx++)
            {
                if (!TerrainGenerator.TryGetFeatureSite(new int2(cx, cz), ctx, out FeatureSite site)) continue;
                float2 at = site.ChamberCentre;
                if (math.any(at < 24f) || math.any(at > world - 24)) continue;
                float d = math.distance(at, banner.xz);
                if (site.Kind == FeatureKind.CaveMouth && d < mouthDistance) { mouth = site; mouthDistance = d; }
                if (site.Kind == FeatureKind.Cavern && d < cavernDistance) { cavern = site; cavernDistance = d; }
            }
            Debug.Log($"[GameDemoCapture] nearest cave mouth {(mouth.Exists ? mouth.Anchor + " floor " + mouth.LowerLevel : "none")}, cavern {(cavern.Exists ? cavern.Anchor + " floor " + cavern.LowerLevel : "none")}");

            if (mouth.Exists)
            {
                // From outside, looking into the cliff.
                float yaw = math.degrees(math.atan2(mouth.Uphill.x, mouth.Uphill.y));
                float2 front = mouth.Anchor - mouth.Uphill * 3f;
                yield return LoadAround(em, config, mouth.ChamberCentre);
                rig.JumpTo(new Vector3(front.x, mouth.LowerLevel + 3, front.y));
                rig.SetView(yaw + 25f, 18f, 30f);
                for (int i = 0; i < 60; i++) yield return null;
                yield return Capture("caves-mouth.png");
                yield return CutOpen(em, rig, mouth, "caves-network.png", "caves-chamber.png");
            }
            if (cavern.Exists)
            {
                yield return LoadAround(em, config, cavern.ChamberCentre);
                yield return CutOpen(em, rig, cavern, "caves-cavern.png", "caves-cavern-close.png");
            }
            ViewSlice.Set(em, ViewSlice.Off);
            for (int i = 0; i < 10; i++) yield return null;
        }

        /// <summary>Load the chunks around a point far from the village (the game only keeps the
        /// village's surroundings loaded) and wait until they are there.</summary>
        static IEnumerator LoadAround(EntityManager em, VoxelWorldConfig config, float2 at)
        {
            int2 centre = (int2)math.floor(at) / config.SubchunkSize.xz;
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, centre - 7, centre + 7, 1);
            for (int i = 0; i < 2000; i++)
            {
                yield return null;
                using var pending = em.CreateEntityQuery(typeof(VoxelWorldState));
                if (i > 60 && em.GetBuffer<SubchunkLoadRequest>(pending.GetSingletonEntity()).Length == 0) break;
            }
            for (int i = 0; i < 120; i++) yield return null;
        }

        /// <summary>Explore a cave network (as villagers walking through would) and look at it
        /// with the view cut just above its floor: the whole network, then its main chamber.</summary>
        IEnumerator CutOpen(EntityManager em, CameraRig rig, FeatureSite site, string wide, string close)
        {
            float2 hub = site.ChamberCentre;
            rig.JumpTo(new Vector3(hub.x, site.LowerLevel + 1, hub.y));
            rig.SetView(30f, 62f, 95f);
            for (int i = 0; i < 60; i++) yield return null;
            VoxelReader reader = VoxelReader.Create(em);
            void RevealAt(float2 p)
            {
                var cell = new int3((int)math.floor(p.x), site.LowerLevel + 1, (int)math.floor(p.y));
                if (reader.IsLoaded(cell) && reader.Block(cell) == BlockIds.Air) Exploration.Reveal(em, ref reader, cell);
            }
            RevealAt(hub);
            for (int i = 0; i < site.Passages.Length; i++)
            {
                CavePassage passage = site.Passages[i];
                float length = math.distance(passage.A, passage.B);
                for (float t = 0f; t <= length; t += 4f)
                {
                    float2 p = passage.A + (passage.B - passage.A) * (t / math.max(length, 1f));
                    for (int side = -2; side <= 2; side++)
                        RevealAt(p + new float2(side, 0) * 1.5f);
                }
                RevealAt(passage.B);
            }
            ViewSlice.Set(em, site.LowerLevel + 5);
            for (int i = 0; i < 60; i++) yield return null;
            yield return Capture(wide);
            rig.SetView(40f, 48f, 34f);
            for (int i = 0; i < 40; i++) yield return null;
            yield return Capture(close);
            ViewSlice.Set(em, ViewSlice.Off);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator MapaDeFundacao()
        {
            GameBootstrap.AutoStartSeed = GameBootstrap.ChooseBannerSeed = null;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 10; i++) yield return null;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            Camera.main.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            var boot = GameBootstrap.Instance;
            var create = typeof(GameBootstrap).GetMethod("NewGame", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            boot.StartCoroutine((IEnumerator)create.Invoke(boot, new object[] { 12345L, null }));
            for (int i = 0; i < 5000 && root.Q<Image>("mapa-fundacao") == null; i++) yield return null;
            var map = root.Q<Image>("mapa-fundacao");
            Assert.IsNotNull(map);
            yield return Capture("game-mapa-fundacao.png");
            uint version = map.image.updateCount;
            float start = Time.realtimeSinceStartup;
            for (int i = 0; i < 60; i++) yield return null;
            Debug.Log($"[Mapa] 60 quadros em {Time.realtimeSinceStartup - start:F2} s, textura {map.image.width}px");
            Assert.AreEqual(version, map.image.updateCount, "Mapa parado não deve reenviar textura");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator MainMenu_AndChoosingTheSettlers()
        {
            GameBootstrap.AutoStartSeed = null;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 10; i++) yield return null;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            yield return Capture("game-menu.png");
            var boot = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>();
            // BASE-5: com uma ficha errada, o menu dá lugar à lista de erros; consertada, volta.
            var files = Hearth.Sheets.SheetLibrary.ReadFolder(Hearth.Sheets.SheetLibrary.Folder);
            for (int i = 0; i < files.Count; i++) files[i] = (files[i].File, files[i].Text.Replace("\"recarga\": 12", "\"recarda\": 12").Replace("\"lado\": \"vila\"", "\"lado\": \"vilas\""));
            typeof(Hearth.Sheets.SheetLibrary).GetProperty("Current").SetValue(null, null);
            Assert.IsFalse(Hearth.Sheets.SheetLibrary.Use(files, out _));
            boot.SendMessage("ShowMainMenu");
            yield return Capture("game-ficha-errada.png");
            Assert.IsTrue(Hearth.Sheets.SheetLibrary.Reload(out Hearth.Sheets.SheetReport fixedNow), fixedNow.Text());
            boot.SendMessage("ShowMainMenu");
            // (by reflection: SendMessage would reach GameUI.ShowWorlds first, a different method)
            typeof(GameBootstrap).GetMethod("ShowWorlds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(boot, null);
            yield return Capture("game-worlds.png");
            GameUI.Instance.ShowMenu(null, () => {}, () => {}, () => {});
            yield return Capture("game-atlas-novo.png");
            var sample = new Hearth.Village.SaveInfo { Village = "Pedra Mansa", Day = 17, People = 12, Saved = new DateTime(2026,12,28) };
            GameUI.Instance.ShowMenu(() => {}, () => {}, () => {}, () => {}, sample);
            yield return Capture("game-atlas-salvo.png");
            var slots = new System.Collections.Generic.List<GameUI.WorldSlot>();
            slots.Add(new GameUI.WorldSlot { Save = sample });
            sample.Village = "Vale Azul";
            slots.Add(new GameUI.WorldSlot { Save = sample });
            slots.Add(new GameUI.WorldSlot());
            GameUI.Instance.ShowWorlds(slots, _ => {}, _ => {}, _ => {}, () => {});
            yield return Capture("game-atlas-mundos.png");
            GameUI.Instance.ShowNewWorld(_ => { }, () => { });
            yield return Capture("game-newworld.png");
            // Os três relevos, com a geração nova escolhida.
            byte relief = GameUI.Instance.ChosenStyle;
            foreach (string tip in new[] { "Relevo", TerrainStyles.Name(TerrainStyles.Geo) })
            {
                var choice = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement.Query<Button>().Where(b => b.tooltip != null && b.tooltip.StartsWith(tip)).First();
                Assert.IsNotNull(choice, tip);
                using (var press = NavigationSubmitEvent.GetPooled()) { press.target = choice; choice.SendEvent(press); }
                yield return new WaitForSecondsRealtime(.65f);
            }
            Assert.AreEqual(TerrainStyles.Geo, GameUI.Instance.ChosenStyle);
            yield return Capture("game-newworld-relevo.png");
            GameUI.Instance.ChosenStyle = relief;
            GameUI.Instance.ShowSettings(() => { });
            yield return Capture("game-settings.png");
            var atlasRoot = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            for (int tab = 1; tab < 5; tab++)
            {
                var button = atlasRoot.Q<Button>("categoria-configuracoes-" + tab);
                Assert.IsNotNull(button);
                using (var press = NavigationSubmitEvent.GetPooled()) { press.target = button; button.SendEvent(press); }
                yield return new WaitForSecondsRealtime(.65f);
                yield return Capture($"game-settings-{tab}.png");
            }
            boot.SendMessage("Embark", 12345L);
            yield return Capture("game-embark.png");
            // A save's picture: what the camera sees, without the interface.
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aconchego-thumb-test");
            System.IO.Directory.CreateDirectory(folder);
            GameBootstrap.TakePicture(folder);
            string thumb = System.IO.Path.Combine(folder, Hearth.Village.SaveSlots.ThumbFile);
            Assert.IsTrue(System.IO.File.Exists(thumb), "the save has its picture");
            var picture = new Texture2D(2, 2);
            picture.LoadImage(System.IO.File.ReadAllBytes(thumb));
            Assert.AreEqual(384, picture.width);
            Assert.AreSame(_scene, cam.targetTexture, "the camera goes back to what it was drawing to");
            string outDir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(outDir)) { Directory.CreateDirectory(outDir); File.Copy(thumb, Path.Combine(outDir, "game-thumb.png"), true); }
            System.IO.Directory.Delete(folder, true);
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
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            for (int i = 0; i < 12; i++) yield return null;
            yield return Capture("worldgen-painting.png");
            for (int i = 0; i < 4000 && !GameUI.Instance.WorldGenTitle.StartsWith("Preparando"); i++) yield return null;
            for (int i = 0; i < 6; i++) yield return null;
            yield return Capture("worldgen-loading.png");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing, "the game started after the map");
        }

        /// <summary>The player's start: flying over the new world with the banner in hand, the
        /// region card at the top left, then the banner planted and the settlers arriving.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator ChoosingTheBannerSpot()
        {
            GameBootstrap.ChooseBannerSeed = 12345;
            SceneManager.LoadScene("Game");
            yield return null;
            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            for (int i = 0; i < 4000 && !GameBootstrap.Choosing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Choosing);
            for (int i = 0; i < 240; i++) yield return null; // the valley streams in around the camera
            yield return Capture("banner-choosing.png");

            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var rig = cam.GetComponent<CameraRig>();
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            var focus = new int2((int)math.floor(rig.Focus.x), (int)math.floor(rig.Focus.z));
            int3 spot = default;
            for (int r = 0; r <= 30 && spot.Equals(default(int3)); r++)
            for (int dz = -r; dz <= r && spot.Equals(default(int3)); dz++)
            for (int dx = -r; dx <= r && spot.Equals(default(int3)); dx++)
            {
                int2 c = focus + new int2(dx, dz);
                var feet = new int3(c.x, TerrainGenerator.SurfaceHeight(c.x, c.y, ctx) + 1, c.y);
                if (GameBootstrap.CanPlant(em, feet, out _)) spot = feet;
            }
            Assert.IsTrue(GameBootstrap.Instance.Plant(spot));
            yield return new WaitForSecondsRealtime(2.4f);
            yield return Capture("banner-arrival.png");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            rig.SetView(40f, 50f, 34f);
            for (int i = 0; i < 90; i++) yield return null;
            yield return Capture("banner-planted.png");
        }

        /// <summary>
        /// A row of villagers on open ground, time stopped, seen low from the front: every
        /// profession, the hair styles, beards and a trader, some at work with their tools.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator VillagerLineup()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;

            // Open, flat ground: a 12 x 5 strip with nothing above it.
            VoxelReader reader = VoxelReader.Create(em);
            int3 spot = default;
            bool found = false;
            for (int r = 6; r <= 48 && !found; r += 2)
            for (int dz = -r; dz <= r && !found; dz += 2)
            for (int dx = -r; dx <= r && !found; dx += 2)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int3 c = new int3(banner.x + dx, banner.y, banner.z + dz);
                for (int dy = -3; dy <= 3 && !found; dy++)
                {
                    int3 f = c + new int3(0, dy, 0);
                    bool ok = true;
                    for (int x = -6; x <= 6 && ok; x++)
                    for (int z = -2; z <= 6 && ok; z++)
                    {
                        int3 p = f + new int3(x, 0, z);
                        ok = reader.IsLoaded(p) && reader.IsSolid(p - new int3(0, 1, 0));
                        for (int h = 0; h < 5 && ok; h++) ok = reader.Block(p + new int3(0, h, 0)) == BlockIds.Air;
                    }
                    if (ok) { spot = f; found = true; }
                }
            }
            Assert.IsTrue(found, "open ground for the lineup");

            Profession[] jobs = { Profession.Worker, Profession.Tanner, Profession.Weaver, Profession.Farmer, Profession.Carpenter, Profession.Cook, Profession.Worker, Profession.Farmer };
            uint[] looks = { 0x00000000u, 0x00001111u, 0x00002202u, 0x00003323u, 0x00004434u, 0x00009140u, 0x0000A251u, 0x0000F362u };
            var lineup = new System.Collections.Generic.List<Entity>();
            for (int i = 0; i < jobs.Length; i++)
            {
                int3 feet = spot + new int3(-5 + i * 1 + (i >= 4 ? 2 : 0), 0, 0);
                if (i >= 4) feet = spot + new int3(-6 + (i - 4) * 3, 0, 3);
                else feet = spot + new int3(-6 + i * 3, 0, 0);
                Entity v = ColonySetup.SpawnVillager(em, $"Modelo {i}", feet, jobs[i], looks[i] * 2654435761u + (uint)i * 0x111u);
                lineup.Add(v);
            }
            Entity trader = ColonySetup.SpawnVillager(em, "Mascate", spot + new int3(6, 0, 3), Profession.Worker, 77u, trader: true);
            lineup.Add(trader);
            for (int i = 0; i < lineup.Count; i++)
            {
                VillagerBody b = em.GetComponentData<VillagerBody>(lineup[i]);
                b.Heading = 0f; // facing +z, towards the camera
                b.Working = i % 2 == 1;
                em.SetComponentData(lineup[i], b);
                em.SetComponentData(lineup[i], new VillagerTask { Kind = TaskKind.Wander, Timer = 9999f });
            }

            // Workshops and furniture behind them, a heap of every item in front.
            MechanicsApi.TryPlace(em, PartKind.Workbench, spot + new int3(-6, 0, -2), 0, out _, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Oven, spot + new int3(-4, 0, -2), 0, out _, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Table, spot + new int3(-2, 0, -3), 0, out _, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Chair, spot + new int3(0, 0, -2), 6, out Entity chair, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Chest, spot + new int3(7, 0, -2), 0, out _, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Bed, spot + new int3(2, 0, -2), 0, out Entity bed, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Workbench, spot + new int3(6, 0, 0), 0, out _, built: false, check: false);
            // A little power train and two machines, for the machine art.
            MechanicsApi.TryPlace(em, PartKind.HandCrank, spot + new int3(-6, 0, 1), 0, out _, built: true, check: false);
            for (int x = -5; x <= -3; x++)
                MechanicsApi.TryPlace(em, PartKind.Shaft, spot + new int3(x, 0, 1), 0, out _, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Gearbox, spot + new int3(-2, 0, 1), 0, out Entity gearbox, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Shaft, spot + new int3(-2, 0, 2), 2, out _, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Shaft, spot + new int3(-2, 0, 3), 2, out _, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Millstone, spot + new int3(1, 0, 2), 0, out _, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.WaterWheel, spot + new int3(5, 2, 2), 0, out _, built: true, check: false);
            Item[] goods = { Item.Log, Item.Stone, Item.Grain, Item.Flour, Item.Bread, Item.Berries, Item.Axe };
            for (int i = 0; i < goods.Length; i++)
                StockpileOps.Drop(em, goods[i], 3 + i * 2, spot + new int3(-6 + i * 2 - (i >= 7 ? 1 : 0), 0, 5));

            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(spot.x + 0.5f, spot.y + 1.2f, spot.z + 1.5f));
            rig.SetView(180f, 14f, 13f);
            for (int i = 0; i < 60; i++) { KeepPose(em, lineup); yield return null; }
            yield return Capture("villagers-lineup-front.png");
            rig.SetView(215f, 22f, 9f);
            for (int i = 0; i < 60; i++) { KeepPose(em, lineup); yield return null; }
            yield return Capture("villagers-lineup-close.png");
            // The workshops, furniture and heaps on their own: the villagers step aside.
            foreach (Entity v in lineup)
            {
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Position += new float3(40f, 0f, 0f);
                em.SetComponentData(v, b);
            }
            rig.JumpTo(new Vector3(spot.x + 0.5f, spot.y, spot.z + 1.5f));
            rig.SetView(195f, 34f, 11f);
            for (int i = 0; i < 60; i++) yield return null;
            yield return Capture("voxart-objects.png");
            ObjectArtRenderSystem.ShowWork = true; // machines turning and stations at work
            rig.JumpTo(new Vector3(spot.x - 3f, spot.y, spot.z + 1.5f));
            rig.SetView(215f, 34f, 6f);
            for (int i = 0; i < 50; i++) yield return null;
            yield return Capture("voxart-gearbox.png");
            rig.JumpTo(new Vector3(spot.x + 1.5f, spot.y + 0.5f, spot.z + 2.5f));
            rig.SetView(200f, 32f, 6f);
            for (int i = 0; i < 50; i++) yield return null;
            yield return Capture("voxart-mill.png");
            // Short frame sequences of the machines at work, for animated previews (GIFs).
            rig.JumpTo(new Vector3(spot.x + 1.5f, spot.y + 0.3f, spot.z + 2.5f));
            rig.SetView(200f, 36f, 5f);
            yield return Record("anim-mill", 60);
            rig.JumpTo(new Vector3(spot.x - 2.5f, spot.y + 0.3f, spot.z + 1.5f));
            rig.SetView(215f, 40f, 3.5f);
            yield return Record("anim-gearbox", 60);
            {
                // Someone asleep in the bed and someone eating at the chair, posed by the furniture.
                Entity sleeper = lineup[2], eater = lineup[3];
                VillagerBody sb = em.GetComponentData<VillagerBody>(sleeper), eb = em.GetComponentData<VillagerBody>(eater);
                void Use()
                {
                    MechanicalPart b = em.GetComponentData<MechanicalPart>(bed), c = em.GetComponentData<MechanicalPart>(chair);
                    VillagerBody s1 = em.GetComponentData<VillagerBody>(sleeper);
                    PartCatalog.UseInWorld(b.Kind, b.Anchor, b.Orientation, out s1.Position, out s1.Heading, out _);
                    s1.Sleeping = true; s1.Working = false;
                    em.SetComponentData(sleeper, s1);
                    em.SetComponentData(sleeper, new VillagerTask { Kind = TaskKind.Sleep, Entity = bed, Step = 1, Timer = 9999f });
                    VillagerBody e1 = em.GetComponentData<VillagerBody>(eater);
                    PartCatalog.UseInWorld(c.Kind, c.Anchor, c.Orientation, out e1.Position, out e1.Heading, out _);
                    e1.Working = true; e1.Sleeping = false;
                    em.SetComponentData(eater, e1);
                    em.SetComponentData(eater, new VillagerTask { Kind = TaskKind.Eat, Entity = chair, Index = 1, Step = 2, Timer = 9999f });
                }
                rig.JumpTo(new Vector3(spot.x + 3.5f, spot.y + 1f, spot.z - 1f));
                rig.SetView(20f, 40f, 6.5f);
                yield return Record("anim-furniture", 45, Use);
                em.SetComponentData(sleeper, sb);
                em.SetComponentData(eater, eb);
                em.SetComponentData(sleeper, new VillagerTask { Kind = TaskKind.Wander, Timer = 9999f });
                em.SetComponentData(eater, new VillagerTask { Kind = TaskKind.Wander, Timer = 9999f });
            }
            // Closed sides are planked over; the window chooses them.
            MechanicsApi.SetClosed(em, gearbox, (1 << 0) | (1 << 6) | (1 << Directions.Up));
            yield return Record("anim-gearbox-closed", 30);
            GameUI.Instance.OpenGearbox(gearbox);
            yield return Capture("voxart-gearbox-window.png");
            GameUI.Instance.CloseWindow();
            MechanicsApi.SetClosed(em, gearbox, 0);
            ObjectArtRenderSystem.ShowWork = false;
            foreach (Entity v in lineup)
            {
                VillagerBody b = em.GetComponentData<VillagerBody>(v);
                b.Position -= new float3(40f, 0f, 0f);
                em.SetComponentData(v, b);
            }
            GameUI.Instance.OpenWindow("moradores");
            for (int i = 0; i < 10; i++) { KeepPose(em, lineup); yield return null; }
            yield return Capture("voxart-citizens.png");
            GameUI.Instance.CloseWindow();
            ColonyRenderSystem.Selected = lineup[3];
            GameUI.Instance.OpenSheet(lineup[3]);
            for (int i = 0; i < 10; i++) { KeepPose(em, lineup); yield return null; }
            yield return Capture("villagers-lineup-sheet.png");
        }

        /// <summary>A little room built on the spot (walls of planks, a double door, a window, a bed
        /// with someone asleep in it): the house details at work, for review.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator HouseDetails()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            // A grass floor beside the village, clear above, and a room of planks on it: x 0..8,
            // z 0..6, walls 5 tall (no roof), a door in the -z wall (x 3..5), a window in the +x
            // wall (z 2..3, a block up).
            // On the ground (the camera keeps its focus on the terrain): the highest solid voxel
            // over the spot, the floor levelled there.
            int3 o = banner + new int3(4, 0, 30);
            {
                VoxelReader ground = VoxelReader.Create(em);
                for (int y = banner.y + 24; y > banner.y - 24; y--)
                    if (ground.IsSolid(new int3(o.x, y, o.z))) { o.y = y + 1; break; }
            }
            for (int x = -8; x <= 16; x++)
            for (int z = -10; z <= 14; z++)
            {
                VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, -1, z), BlockIds.Grass);
                for (int y = 0; y <= 10; y++) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Air);
            }
            for (int x = 0; x <= 8; x++)
            for (int z = 0; z <= 6; z++)
            for (int y = 0; y <= 4; y++)
            {
                bool wall = x == 0 || x == 8 || z == 0 || z == 6;
                bool doorway = z == 0 && x >= 3 && x <= 5 && y <= 3;
                bool opening = x == 8 && (z == 2 || z == 3) && (y == 1 || y == 2);
                if (wall && !doorway && !opening) VoxelWorldBootstrap.RequestEdit(em, o + new int3(x, y, z), BlockIds.Planks);
            }
            // Wait for the edits to land before building on them.
            for (int i = 0; i < 600; i++)
            {
                yield return null;
                VoxelReader r = VoxelReader.Create(em);
                if (r.IsSolid(o + new int3(16, -1, 14)) && r.IsSolid(o + new int3(8, 4, 6)) && r.Block(o + new int3(4, 1, 0)) == BlockIds.Air) break;
            }
            MechanicsApi.TryPlace(em, PartKind.Door, o + new int3(4, 0, 0), 4, out _, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Window, o + new int3(8, 1, 3), 6, out Entity window, built: true, check: false);
            MechanicsApi.TryPlace(em, PartKind.Bed, o + new int3(1, 0, 4), 0, out Entity bed, built: true, check: false);
            Entity sleeper = ColonySetup.SpawnVillager(em, "Dorminhoco", o + new int3(2, 0, 2), Profession.Farmer, 31u);
            void Sleep()
            {
                MechanicalPart b = em.GetComponentData<MechanicalPart>(bed);
                VillagerBody s1 = em.GetComponentData<VillagerBody>(sleeper);
                PartCatalog.UseInWorld(b.Kind, b.Anchor, b.Orientation, out s1.Position, out s1.Heading, out _);
                s1.Sleeping = true;
                em.SetComponentData(sleeper, s1);
                em.SetComponentData(sleeper, new VillagerTask { Kind = TaskKind.Sleep, Entity = bed, Step = 1, Timer = 9999f });
            }

            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            // The front: the double door opening and shutting.
            rig.JumpTo(new Vector3(o.x + 4.5f, o.y + 2f, o.z + 0.5f));
            rig.SetView(12f, 24f, 9f);    // from the -z side, in front of the door
            int frame = 0;
            void Doors() { Sleep(); ObjectArtRenderSystem.DoorsOpen = frame++ / 30 % 2 == 0; }
            yield return Record("anim-door", 75, Doors);
            ObjectArtRenderSystem.DoorsOpen = null;
            // The side: the window's shutters.
            rig.JumpTo(new Vector3(o.x + 8.5f, o.y + 2f, o.z + 3f));
            rig.SetView(255f, 22f, 6.5f); // from the +x side, outside the window
            frame = 0;
            void Shutters() { Sleep(); em.SetComponentData(window, new Hinged { Open = frame++ / 30 % 2 == 0 }); }
            yield return Record("anim-window", 75, Shutters);
            // Inside, from above (the roof is off): the bed and its sleeper.
            rig.JumpTo(new Vector3(o.x + 3f, o.y + 1f, o.z + 4.5f));
            rig.SetView(200f, 55f, 8f);
            for (int i = 0; i < 60; i++) { Sleep(); yield return null; }
            yield return Capture("house-bed.png");
            ObjectArtRenderSystem.DoorsOpen = null;
        }

        /// <summary>The oaks of every size (one model voxel per block) standing in a row beside the
        /// village, a villager at the foot of each for scale, the pines in a row behind them, from
        /// the game's own camera angles.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator TreeLineup()
        {
            GameBootstrap.AutoStartSeed = 12345;
            SceneManager.LoadScene("Game");
            for (int i = 0; i < 4000 && !GameBootstrap.Playing; i++) yield return null;
            Assert.IsTrue(GameBootstrap.Playing);
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            Estudio.PararVila(em);
            int3 banner = UnityEngine.Object.FindAnyObjectByType<GameBootstrap>().Banner;
            VoxelReader reader = VoxelReader.Create(em);
            int3 Ground(int x, int z)
            {
                for (int y = banner.y + 20; y > banner.y - 20; y--)
                {
                    ushort b = reader.Block(new int3(x, y, z));
                    if (reader.IsSolid(new int3(x, y, z)) && b != BlockIds.Log && b != BlockIds.OakLeaves && b != BlockIds.PineLeaves)
                        return new int3(x, y + 1, z);
                }
                return new int3(x, banner.y, z);
            }
            // Oaks of every size in a row, a villager at each foot; pines behind; birches and fruit
            // trees (large, medium) behind those.
            int[] xs = { -26, -18, -6, 12 };
            for (int i = 0; i < 4; i++)
            {
                FloraRenderSystem.Showcase.Add(new TreeSite { Kind = TreeKind.Oak, Size = (TreeSize)i, Base = Ground(banner.x + xs[i], banner.z - 12) });
                ColonySetup.SpawnVillager(em, "Escala " + (TreeSize)i, Ground(banner.x + xs[i] + 2 + i, banner.z - 8), Profession.Worker, 50u + (uint)i);
            }
            int[] px = { -22, -12, 2 };
            for (int i = 0; i < 3; i++)
                FloraRenderSystem.Showcase.Add(new TreeSite { Kind = TreeKind.Pine, Size = (TreeSize)i, Base = Ground(banner.x + px[i], banner.z - 26) });
            // Birches and fruit trees on open, level ground nearby: the first clearing found going
            // round the banner, wide enough and with nothing standing in it.
            int3 Clearing(int halfX, int halfZ)
            {
                for (int r = 12; r <= 90; r += 4)
                for (int dz = -r; dz <= r; dz += 4)
                for (int dx = -r; dx <= r; dx += 4)
                {
                    if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                    int3 g = Ground(banner.x + dx, banner.z + dz);
                    bool ok = true;
                    for (int z = -halfZ; z <= halfZ && ok; z += 2)
                    for (int x = -halfX; x <= halfX && ok; x += 2)
                    {
                        int3 q = Ground(g.x + x, g.z + z);
                        ok = q.y == g.y && reader.IsLoaded(q);
                        for (int k = 0; k < 8 && ok; k++) ok = reader.Block(q + new int3(0, k, 0)) == BlockIds.Air;
                    }
                    if (ok) return g;
                }
                return Ground(banner.x, banner.z + 20);
            }
            int3 open = Clearing(18, 8);
            TreeKind[] others = { TreeKind.Birch, TreeKind.Apple, TreeKind.Orange };
            for (int i = 0; i < 3; i++)
            {
                FloraRenderSystem.Showcase.Add(new TreeSite { Kind = others[i], Size = TreeSize.Large, Base = Ground(open.x - 12 + i * 12, open.z - 4) });
                FloraRenderSystem.Showcase.Add(new TreeSite { Kind = others[i], Size = TreeSize.Medium, Variant = 1, Base = Ground(open.x - 8 + i * 12, open.z + 4) });
            }
            ColonySetup.SpawnVillager(em, "Escala", Ground(open.x + 16, open.z + 2), Profession.Worker, 61u);

            Camera cam = Camera.main;
            _scene = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGBHalf);
            _ui = new RenderTexture(1600, 900, 0, RenderTextureFormat.ARGB32);
            cam.targetTexture = _scene;
            GameUI.Instance.RenderTo(_ui);
            var rig = cam.GetComponent<CameraRig>();
            rig.JumpTo(new Vector3(banner.x + 0.5f, banner.y, banner.z - 8f));
            rig.SetView(45f, 52f, 46f);
            for (int i = 0; i < 90; i++) yield return null;
            yield return Capture("trees-test-overview.png");
            rig.SetView(20f, 24f, 38f);
            for (int i = 0; i < 90; i++) yield return null;
            yield return Capture("trees-test-low.png");
            rig.SetView(200f, 30f, 40f);
            for (int i = 0; i < 90; i++) yield return null;
            yield return Capture("trees-test-back.png");
            rig.JumpTo(new Vector3(open.x + 0.5f, open.y, open.z + 0.5f));
            rig.SetView(20f, 26f, 34f);
            for (int i = 0; i < 90; i++) yield return null;
            yield return Capture("trees-test-species.png");
            // The wind, strong: crowns sliding, fruit with them, tufts and flowers leaning.
            WindSystem.Forced = 1f;
            rig.JumpTo(new Vector3(banner.x + 0.5f, banner.y, banner.z - 10f));
            rig.SetView(200f, 22f, 30f);                  // towards the rows of oaks and pines, over the grass
            yield return Record("anim-wind", 45);
            WindSystem.Forced = null;
        }

        /// <summary>Hold the lineup still (the villager systems may move them between frames).</summary>
        static void KeepPose(EntityManager em, System.Collections.Generic.List<Entity> lineup)
        {
            for (int i = 0; i < lineup.Count; i++)
            {
                if (!em.Exists(lineup[i])) continue;
                VillagerBody b = em.GetComponentData<VillagerBody>(lineup[i]);
                b.Heading = 0f;
                b.Working = i % 2 == 1;
                b.Sleeping = false;
                em.SetComponentData(lineup[i], b);
                em.SetComponentData(lineup[i], new PathState());
            }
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

        /// <summary>The scene alone, one PNG per frame at a fixed 15 frames per second of game
        /// time (however long each frame takes to save), after a moment to settle.</summary>
        IEnumerator Record(string prefix, int frames, Action eachFrame = null)
        {
            // A PNG a frame is slow (hundreds of them): only when asked for (HEARTH_RECORD=1).
            // Otherwise the scene still runs a few frames, so whatever it sets up is drawn.
            if (Environment.GetEnvironmentVariable("HEARTH_RECORD") != "1")
            {
                for (int i = 0; i < 5; i++) { eachFrame?.Invoke(); yield return null; }
                Debug.Log($"[GameDemoCapture] Not recording {prefix} (set HEARTH_RECORD=1 for its frames)");
                yield break;
            }
            Time.captureFramerate = 15;
            for (int i = 0; i < 60; i++) { eachFrame?.Invoke(); yield return null; } // the camera glides into place first
            string dir = Environment.GetEnvironmentVariable("HEARTH_CAPTURE_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Application.temporaryCachePath;
            Directory.CreateDirectory(dir);
            for (int f = 0; f < frames; f++)
            {
                eachFrame?.Invoke();
                yield return null;
                Texture2D scene = Read(_scene);
                File.WriteAllBytes(Path.Combine(dir, $"{prefix}-{f:000}.png"), scene.EncodeToPNG());
                UnityEngine.Object.Destroy(scene);
            }
            Time.captureFramerate = 0;
            Debug.Log($"[GameDemoCapture] Recorded {frames} frames of {prefix}");
        }

        // A cena é desenhada em HDR, como na tela do jogo: num alvo de 8 bits os claros do fogo saem cortados
        // antes da curva do fim do quadro, e uma parede perto da fogueira fica amarela na foto sem o estar no jogo.
        static Texture2D Read(RenderTexture rt)
        {
            var previous = RenderTexture.active;
            RenderTexture eight = RenderTexture.GetTemporary(rt.width, rt.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            if (rt.format == RenderTextureFormat.ARGBHalf) { Graphics.Blit(rt, eight); rt = eight; }
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(eight);
            return t;
        }
    }
}
