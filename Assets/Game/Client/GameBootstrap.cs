using System;
using System.Collections;
using System.Collections.Generic;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Hearth.Client
{
    /// <summary>
    /// The game's entry point in the Game scene: shows the main menu, lets the player choose the
    /// first settlers, generates the world, then drops the player into it as a free camera
    /// holding the banner (as hearth-style colony games start): they fly over the valley, read
    /// how much game and ore each region holds, and plant the banner on firm ground. The colony
    /// starts there and the interface takes over.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        public static bool Playing;
        /// <summary>True while the player flies over the new world choosing where to plant the banner.</summary>
        public static bool Choosing;
        /// <summary>Tests: skip the menu and start at once with this seed, the banner planted
        /// where the automatic search puts it (flat, dry, woods around).</summary>
        public static long? AutoStartSeed;
        /// <summary>Tests: skip the menu and the settlers, and go straight to choosing the banner's spot.</summary>
        public static long? ChooseBannerSeed;
        /// <summary>Tests: the relief of the worlds they start.</summary>
        public static byte AutoStartStyle = TerrainStyles.Natural;
        /// <summary>Tests: the size of the worlds they start (null: the menu's, Medium).</summary>
        public static WorldSize? AutoStartSize;
        public static GameBootstrap Instance { get; private set; }

        [SerializeField] int loadRadius = 4;

        static string s_openAfterReload;

        Camera _camera;
        CameraRig _rig;
        GameUI _ui;
        Light _sun;

        public int3 Banner { get; private set; }

        void Start()
        {
            Instance = this;
            Playing = false;
            Choosing = false;
            ViewSlice.Reset();
            BuildingView.Reset();
            _camera = Camera.main;
            if (_camera == null)
            {
                var go = new GameObject("Main Camera");
                _camera = go.AddComponent<Camera>();
                go.tag = "MainCamera";
            }
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.farClipPlane = 900f;
            _camera.fieldOfView = 45f;
            _rig = _camera.gameObject.AddComponent<CameraRig>();
            _rig.InputEnabled = false;
            _camera.gameObject.AddComponent<ToolController>();
            GameUI.InstallBench(_rig); // a bancada de depuração: só ganchos, desligada por padrão
            _sun = FindAnyObjectByType<Light>();
            if (_sun == null)
            {
                var light = new GameObject("Sun");
                _sun = light.AddComponent<Light>();
                _sun.type = LightType.Directional;
            }
            _sun.shadows = LightShadows.Soft;
            var dayNight = gameObject.AddComponent<DayNight>();
            dayNight.Sun = _sun;
            dayNight.Camera = _camera;
            var ambience = gameObject.AddComponent<Ambience>();
            ambience.DayNight = dayNight;
            ambience.Camera = _camera;
            gameObject.AddComponent<WaterFx>().Camera = _camera;
            gameObject.AddComponent<Clouds>().Camera = _camera;
            gameObject.AddComponent<EdgeFog>().Camera = _camera;
            gameObject.AddComponent<FireLightManager>().Camera = _camera;
            gameObject.AddComponent<Lightning>().Camera = _camera;
            gameObject.AddComponent<Precipitation>().Camera = _camera;
            gameObject.AddComponent<WindFx>().Camera = _camera;
            gameObject.AddComponent<FishFx>().Camera = _camera;
            Wildlife.ClearHover();
            gameObject.AddComponent<VillageSounds>().Camera = _camera;
            if (_camera.GetComponent<AudioListener>() == null && FindAnyObjectByType<AudioListener>() == null)
                _camera.gameObject.AddComponent<AudioListener>();
            GameSettings.Apply(); // the player's quality, volume and brightness

            // UI Toolkit reads the mouse and keyboard through an EventSystem driven by the Input System.
            if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var events = new GameObject("EventSystem");
                events.AddComponent<UnityEngine.EventSystems.EventSystem>();
                events.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            }

            _ui = gameObject.AddComponent<GameUI>();
            _ui.Build(_camera);
            if (s_openAfterReload != null)
            {
                string folder = s_openAfterReload;
                s_openAfterReload = null;
                StartCoroutine(LoadGame(folder));
            }
            else if (s_reroll.HasValue)
            {
                // Another map, asked for while choosing the banner's spot: the same settlers, world and size.
                (long seed, System.Collections.Generic.List<ColonySetup.Candidate> settlers, int slot, WorldSize size, byte style) = s_reroll.Value;
                s_reroll = null;
                _slot = slot;
                _ui.ChosenWorldSize = size;
                _ui.ChosenStyle = style;
                StartCoroutine(NewGame(seed, settlers));
            }
            else if (AutoStartSeed.HasValue) { if (AutoStartSize.HasValue) _ui.ChosenWorldSize = AutoStartSize.Value; StartCoroutine(NewGame(AutoStartSeed.Value, null)); }
            else if (ChooseBannerSeed.HasValue && AutoStartSize.HasValue) { _ui.ChosenWorldSize = AutoStartSize.Value; StartCoroutine(NewGame(ChooseBannerSeed.Value, null)); }
            else if (ChooseBannerSeed.HasValue) StartCoroutine(NewGame(ChooseBannerSeed.Value, null));
            else
            {
                ShowMainMenu();
                // A slow pan over a scenic view behind the menu would be nice; for now a still sky.
                dayNight.Apply(16.5f);
            }
        }

        uint _roll;

        /// <summary>Choose the first four villagers, then start (the notebook's opening).</summary>
        void Embark(long seed)
        {
            var candidates = ColonySetup.RollCandidates((uint)seed + _roll * 101u, 6);
            // Veterans of a new expedition come first among the candidates.
            var veterans = Expedition.Candidates(Expedition.Peek(SaveSlots.Root));
            if (veterans.Count > 0)
            {
                candidates.RemoveRange(0, System.Math.Min(veterans.Count, candidates.Count));
                candidates.InsertRange(0, veterans);
            }
            _ui.ShowEmbark(candidates,
                chosen => StartCoroutine(NewGame(seed, chosen)),
                () => { _roll++; Embark(seed); },
                _slot >= 0 ? () => _ui.ShowNewWorld(Embark, ShowWorlds) : null);
        }

        long _seed;
        /// <summary>Where the automatic search put the village, by world (tests start the same world many times).</summary>
        static readonly System.Collections.Generic.Dictionary<(long, int, int), int2> s_homes = new System.Collections.Generic.Dictionary<(long, int, int), int2>();
        System.Collections.Generic.List<ColonySetup.Candidate> _settlers;

        IEnumerator NewGame(long seed, System.Collections.Generic.List<ColonySetup.Candidate> settlers)
        {
            _seed = seed;
            _settlers = settlers;
            CurrentName = SaveSlots.FreeName(SaveSlots.Root, "Vila"); // a new village never overwrites a saved one
            if (_slot >= 0) SaveSlots.SetSlot(SaveSlots.Root, _slot, CurrentName); // the world it was made in
            _ui.ShowLoading("Gerando o mundo…");
            yield return null;
            var world = World.DefaultGameObjectInjectionWorld;
            EntityManager em = world.EntityManager;
            VoxelWorldConfig config = VoxelWorldBootstrap.ConfigFor((ulong)seed, _ui.ChosenWorldSize);
            config.TerrainStyle = AutoStartSeed.HasValue || ChooseBannerSeed.HasValue ? AutoStartStyle : _ui.ChosenStyle;
            // The map a stage at a time, saying which (BASE-4: planta, relevo, rios, cavernas).
            var made = new WorldMap[1];
            var stages = VoxelWorldBootstrap.MakeMap(config, made);
            while (stages.MoveNext())
            {
                _ui.SetTravelProgress($"Gerando o mundo: {WorldMap.Stages[stages.Current]}", stages.Current + 1, WorldMap.Stages.Length);
                yield return null;
            }
            if (made[0].PlanFailures != 0)
            {
                // Garantias (22/12): um mundo incompleto nunca chega ao jogador.
                string lacks = WorldGuarantees.Describe(made[0], TerrainGenerator.SeedOffset(config.Seed));
                made[0].Dispose();
                _ui.ShowLoading($"A semente {seed} não fecha um mundo completo ({lacks}). Escolha outra.", ReturnToMenu);
                yield break;
            }
            VoxelWorldBootstrap.CreateWorld(em, config, made[0]);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            KeepCameraInWorld(config);

            var map = new WorldGenMap(config.WorldSizeInColumns * config.SubchunkSize.xz, config.SubchunkSize.x);
            _ui.ShowWorldGen(map, "Erguendo montanhas e cavando rios…");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (AutoStartSeed.HasValue)
            {
                // Tests and demos: no map to paint (nobody looks at it), and the banner where the
                // automatic search puts it, found once a session for a world.
                Debug.Log($"[Start] world made in {clock.ElapsedMilliseconds} ms");
                var key = (seed, config.GeneratorVersion * 16 + config.TerrainStyle, config.WorldSizeInColumns.x);
                if (!s_homes.TryGetValue(key, out int2 home)) s_homes[key] = home = FindHomeNow(config, ctx);
                Debug.Log($"[Start] home found in {clock.ElapsedMilliseconds} ms");
                _ui.SetWorldGenText("Preparando o vale…", "");
                yield return LoadAround(em, config, ctx, map, home, loadRadius, minFrames: 0);
                Debug.Log($"[Start] valley loaded in {clock.ElapsedMilliseconds} ms");
                map.Dispose();
                yield return Settle(new int3(home.x, TerrainGenerator.SurfaceHeight(home.x, home.y, ctx) + 1, home.y), glide: false);
                Debug.Log($"[Start] playing after {clock.ElapsedMilliseconds} ms");
                yield break;
            }
            yield return PaintMap(map, ctx);

            int2 worldSize = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int2 view = StartView(config, ctx);
            bool go = ChooseBannerSeed.HasValue, leave = false; // tests go straight to the banner
            PlanPlace? lands = WorldPlan.TryFind(ctx.Map.Plan, PlaceKind.Cradle, out var place) ? place : (PlanPlace?)null;
            _ui.ShowWorldPreview(map, DescribeRegion(config, ctx, view),
                voxel =>
                {
                    view = StartView(config, ctx, math.clamp(voxel, 0, worldSize - 1));
                    return (view, DescribeRegion(config, ctx, view));
                },
                () => go = true, () => leave = true, WorldPlan.Summary(ctx.Map.Plan), view, lands);
            while (!go && !leave) yield return null;
            if (leave)
            {
                map.Dispose();
                ReturnToMenu();
                yield break;
            }
            _ui.ShowWorldGen(map, "Preparando o vale…");
            _ui.SetWorldGenText("Preparando o vale…", "");
            yield return LoadAround(em, config, ctx, map, view, 2);
            map.Dispose();

            // The player takes the camera, holding the banner.
            _bannerStart = new Vector3(view.x, TerrainGenerator.SurfaceHeight(view.x, view.y, ctx) + 1, view.y);
            _rig.JumpTo(_bannerStart);
            _rig.SetView(45f, 56f, 84f);
            _rig.InputEnabled = true;
            Choosing = true;
            ToolController.Instance?.SetTool(Tool.Banner);
            _ui.ShowBannerChoice(ReturnToMenu);
        }

        /// <summary>A new map waiting for the scene to start over (see <see cref="RerollMap"/>).</summary>
        static (long seed, System.Collections.Generic.List<ColonySetup.Candidate> settlers, int slot, WorldSize size, byte style)? s_reroll;

        /// <summary>The seed of the world being made or played.</summary>
        public long Seed => _seed;

        /// <summary>
        /// While the banner is not planted yet: throw this map away and make another from a new
        /// seed (the same settlers, world slot and size). Nothing was saved yet, so nothing is lost.
        /// </summary>
        public void RerollMap()
        {
            if (!Choosing) return;
            long seed;
            do seed = GameUI.SeedOf(GameUI.RandomSeedText()); while (seed == _seed);
            GameUI.ForgetSeedText(seed);
            byte style;
            using (var q = World.DefaultGameObjectInjectionWorld.EntityManager.CreateEntityQuery(typeof(VoxelWorldConfig)))
                style = q.IsEmpty ? _ui.ChosenStyle : q.GetSingleton<VoxelWorldConfig>().TerrainStyle;
            s_reroll = (seed, _settlers, _slot, _ui.ChosenWorldSize, style);
            if (AutoStartSeed.HasValue) AutoStartSeed = null;
            if (ChooseBannerSeed.HasValue) ChooseBannerSeed = null;
            ResetWorld();
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        }

        /// <summary>Where the camera starts over a new world: the middle, or the nearest open land to
        /// it (not water, not a bare mountain top). Only a few columns are looked at: no search.</summary>
        static int2 StartView(in VoxelWorldConfig config, in TerrainContext ctx) =>
            StartView(config, ctx, WorldPlan.TryFind(ctx.Map.Plan, PlaceKind.Cradle, out PlanPlace cradle)
                ? (int2)math.round(cradle.Centre) : config.WorldSizeInColumns * config.SubchunkSize.xz / 2);

        Vector3 _bannerStart;
        public void RecenterBanner()
        {
            if (Choosing) _rig.JumpTo(_bannerStart);
        }

        /// <summary>The nearest open land to a spot (the world preview's click).</summary>
        public static int2 StartView(in VoxelWorldConfig config, in TerrainContext ctx, int2 middle)
        {
            int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
            bool bounded = WorldPlan.TryFind(ctx.Map.Plan, PlaceKind.Cradle, out PlanPlace lands);
            float safe = lands.Radius - math.min(32f, lands.Radius * .25f);
            if (bounded && math.distance((float2)middle, lands.Centre) > safe)
                middle = (int2)math.round(lands.Centre + math.normalizesafe((float2)middle - lands.Centre) * safe);
            for (int r = 0; r <= 12; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 p = math.clamp(middle + new int2(dx, dz) * 16, 32, size - 33);
                if (bounded && math.distance((float2)p, lands.Centre) > safe) continue;
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                if (!c.HasWater && !c.Rocky) return p;
            }
            return middle;
        }

        static readonly string[,] s_regionNames =
        {
            // [x, z]: west to east, south to north.
            { "Sudoeste", "Oeste", "Noroeste" },
            { "Sul", "Centro", "Norte" },
            { "Sudeste", "Leste", "Nordeste" },
        };

        /// <summary>The region a spot is in (one of nine) and what that region is like, from a
        /// sample of its columns: water, rock, high or low land.</summary>
        static string DescribeRegion(in VoxelWorldConfig config, in TerrainContext ctx, int2 voxel)
        {
            int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int2 region = WorldGenMap.RegionOf(voxel, size);
            int2 min = region * size / WorldGenMap.RegionsPerSide;
            int2 max = (region + 1) * size / WorldGenMap.RegionsPerSide;
            const int Samples = 14;
            int water = 0, rocky = 0, high = 0, low = 0, n = 0;
            for (int j = 0; j < Samples; j++)
            for (int i = 0; i < Samples; i++)
            {
                int2 p = min + (max - min) * new int2(2 * i + 1, 2 * j + 1) / (2 * Samples);
                TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
                n++;
                if (c.HasWater) { water++; continue; }
                if (c.Rocky) rocky++;
                int above = c.TopHeight - WorldMap.SeaLevel;
                if (above > 30) high++;
                else if (above < 8) low++;
            }
            var traits = new System.Collections.Generic.List<string>();
            if (water * 100 >= n * 35) traits.Add("muita água (lagos, rios ou mar)");
            else if (water * 100 >= n * 6) traits.Add("rios por perto");
            if (rocky * 100 >= n * 30) traits.Add("serras de pedra");
            if (high * 100 >= n * 40) traits.Add("terras altas");
            else if (low * 100 >= n * 40) traits.Add("baixadas");
            if (traits.Count == 0 || (rocky * 100 < n * 15 && water * 100 < n * 35)) traits.Add("campos abertos");
            TerrainColumn here = TerrainGenerator.Column(voxel.x, voxel.y, ctx);
            return $"Região: {s_regionNames[region.x, region.y]} · {string.Join(", ", traits)}.\n"
                   + $"A câmera começa a {math.max(0, here.TopHeight - WorldMap.SeaLevel)} blocos acima do mar.";
        }

        void KeepCameraInWorld(in VoxelWorldConfig config)
        {
            int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
            _rig.Bounds = new Rect(8f, 8f, size.x - 16f, size.y - 16f);
        }

        /// <summary>
        /// Can the banner stand with its foot in this voxel? Firm ground below (not water, not a
        /// tree), air above for its height, inside the loaded world and not at its very edge.
        /// Returns why not, for the player.
        /// </summary>
        public static bool CanPlant(EntityManager em, int3 feet, out string why)
        {
            why = "";
            using (var configs = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
            using (var states = em.CreateEntityQuery(typeof(VoxelWorldState)))
                if (configs.IsEmpty || states.IsEmpty) { why = "O mundo ainda não está pronto."; return false; }
            VoxelReader reader = VoxelReader.Create(em);
            VoxelWorldConfig config = reader.Config;
            int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
            if (math.any(feet.xz < EdgeMargin) || math.any(feet.xz >= size - EdgeMargin))
            {
                why = "Muito perto da borda do mundo.";
                return false;
            }
            using (var maps = em.CreateEntityQuery(typeof(WorldMapData)))
                if (!maps.IsEmpty && !WorldPlan.InCradle(feet.xz, maps.GetSingleton<WorldMapData>().Map.Plan))
                {
                    why = "Fora das terras da vila.";
                    return false;
                }
            int3 below = feet - new int3(0, 1, 0);
            if (!reader.IsLoaded(feet) || !reader.IsLoaded(below))
            {
                why = "Este pedaço do vale ainda está carregando.";
                return false;
            }
            ushort ground = reader.Block(below);
            if (!reader.IsSolid(below) || ground == BlockIds.Water)
            {
                why = "Precisa de chão firme embaixo.";
                return false;
            }
            if (ground == BlockIds.Log || ground == BlockIds.OakLeaves || ground == BlockIds.PineLeaves)
            {
                why = "Não dá para fincar o estandarte numa árvore.";
                return false;
            }
            for (int h = 0; h < BannerHeight; h++)
            {
                if (reader.Block(feet + new int3(0, h, 0)) == BlockIds.Air) continue;
                why = "Precisa de espaço livre em cima.";
                return false;
            }
            return true;
        }

        /// <summary>Voxels of air the banner needs above its foot.</summary>
        public const int BannerHeight = 4;
        /// <summary>How close to the world's edge the banner may go (room for the colony around it).</summary>
        public const int EdgeMargin = 24;

        // Procura um ângulo livre entre as copas sem remover árvores do mundo.
        static (float yaw, float pitch, bool crowded) FoundationView(EntityManager em, Vector3 foot, float yaw)
        {
            var reader = VoxelReader.Create(em);
            float best = float.PositiveInfinity;
            var choice = (yaw, 48f);
            foreach (float pitch in new[] { 48f, 62f, 76f, 84f })
            for (int i = 0; i < 12; i++)
            {
                float angle = yaw + (i % 2 == 0 ? i / 2 : -(i + 1) / 2) * 30f;
                var rot = Quaternion.Euler(pitch, angle, 0);
                Vector3 ray = rot * Vector3.back;
                float cost = (pitch - 48) * .08f + i * .1f;
                for (int x = -3; x <= 3; x++)
                for (int z = -2; z <= 4; z++)
                {
                    Vector3 point = foot + Vector3.up * 1.3f + Quaternion.Euler(0,angle,0) * new Vector3(x,0,-z);
                    for (float d = .5f; d < 23; d += .75f)
                    {
                        Vector3 v = point + ray * d;
                        int3 cell = new int3(Mathf.FloorToInt(v.x), Mathf.FloorToInt(v.y), Mathf.FloorToInt(v.z));
                        if (!reader.IsLoaded(cell) || reader.Block(cell) == BlockIds.Air) continue;
                        cost += x == 0 && z == 0 ? 100 : 1;
                        break;
                    }
                }
                if (cost < best) { best = cost; choice = (angle, pitch); }
            }
            return (choice.Item1, choice.Item2, best > 9);
        }

        /// <summary>Plant the banner here and start the colony around it (while choosing).</summary>
        public bool Plant(int3 feet)
        {
            if (!Choosing || !CanPlant(World.DefaultGameObjectInjectionWorld.EntityManager, feet, out _)) return false;
            Choosing = false;
            StartCoroutine(Settle(feet, glide: true));
            return true;
        }

        bool _planting;
        internal bool PresentingFoundation => _planting || Arrival != null;
        bool _bannerImpact;
        double _plantStarted;
        const float PlantDuration = 1.65f;
        internal FoundationArrival Arrival { get; private set; }

        /// <summary>Start the colony at the banner: load the ground around it, bring the settlers
        /// and the starting kit, and hand over to the game's interface.</summary>
        IEnumerator Settle(int3 banner, bool glide)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                config = q.GetSingleton<VoxelWorldConfig>();
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            Banner = banner;
            Vector3 foot = VillagerBody.Centre(banner);
            var view = glide ? FoundationView(em, foot, _rig.Yaw) : (yaw: 0f, pitch: 0f, crowded: false);
            _planting = glide;
            if (glide)
            {
                _plantStarted = Time.unscaledTimeAsDouble;
                _bannerImpact = false;
                _ui.SetBannerStatus("Fincando o estandarte…");
                _rig.InputEnabled = false;
                _rig.MoveTo(foot + Vector3.up * 1.5f);
                _rig.SetView(view.yaw, view.crowded ? 54f : view.pitch, 32f);
            }
            yield return LoadAround(em, config, ctx, null, banner.xz, loadRadius, minFrames: 0);
            if (glide)
            {
                while (Time.unscaledTimeAsDouble - _plantStarted < PlantDuration) yield return null;
                GameSpeed.Set(em, 0f);
            }
            _planting = false;

            Entity firstPile = ColonySetup.StartColony(em, Banner, (uint)_seed, settlers: _settlers, kit: _ui.ChosenKit, origin: _ui.ChosenOrigin);
            VillageName.Set(em, VillageName.Suggest((uint)_seed));
            Defense.SetRules(em, new DefenseRules { Difficulty = _ui.ChosenDifficulty });
            Expedition.Plan expedition = Expedition.Take(SaveSlots.Root);
            if (expedition != null && em.Exists(firstPile))
            {
                Expedition.Unpack(em.GetBuffer<StockpileSlot>(firstPile), expedition);
                ColonyLog.Post(em, $"A expedição vinda de {expedition.from} chegou para fundar a vila.", MessageKind.Villager, Banner);
            }
            if (glide)
            {
                Arrival = new FoundationArrival(em, banner, firstPile, view.yaw);
                Vector3 toward = Quaternion.Euler(0f, view.yaw, 0f) * Vector3.back;
                _rig.MoveTo(foot + toward * 1.4f + Vector3.up * 1.2f);
                _rig.SetView(view.yaw, view.crowded ? 54f : view.pitch, 24f);
                _ui.SetBannerStatus("Os primeiros moradores estão chegando…");
                while (Arrival.Age < FoundationArrival.ReportAt) yield return null;
                _ui.ShowFoundationArrival(em, firstPile);
                while (Arrival.Age < FoundationArrival.EndAt) yield return null;
                Arrival = null;
            }
            Colony.SetClock(em, new ColonyClock { TimeScale = 1f, CalendarRate = WorldTime.DefaultCalendarRate });
            if (glide) GameSpeed.Set(em, 1f);
            if (!glide) _rig.JumpTo(new Vector3(Banner.x, Banner.y, Banner.z));
            _rig.InputEnabled = true;
            Playing = true;
            _ui.ShowGame();
            // The cave mouths' first stretch shows from outside from now on (not while the spot is
            // chosen: nothing underground gives the land away before then).
            Exploration.SeeCaveMouths(em);
            if (_slot >= 0) StartCoroutine(FirstSave()); // so the world is there, with its picture, from the start
            // As in Stonehearth: the new village is named as its banner goes in.
            if (glide) _ui.OpenVillage();
        }

        // ------------------------------------------------------------------ the valley around the camera

        /// <summary>Tell the world where the camera looks and how far it sees: the stream
        /// anchors (StreamAnchorSystem) decide what loads, what is drawn and what goes.</summary>
        void ReportView()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
            {
                if (q.IsEmpty) return;
                config = q.GetSingleton<VoxelWorldConfig>();
            }
            StreamAnchors.SetCamera(em, StreamAnchors.ColumnOf(_rig.Focus, config), GameSettings.ViewRadius);
        }

        /// <summary>Paint the whole map, a slice of time per frame, so it visibly grows from the middle.</summary>
        IEnumerator PaintMap(WorldGenMap map, TerrainContext ctx)
        {
            while (!map.Done)
            {
                map.PaintSome(ctx, 9f);
                _ui.SetTravelProgress(null, map.Painted, map.ChunkCount, "regiões do mapa desenhadas");
                yield return null;
            }
        }

        /// <summary>
        /// Ask for the chunks around a spot and wait until each has its ground meshed, lighting
        /// them up on the map (when there is one) as they come in.
        /// </summary>
        IEnumerator LoadAround(EntityManager em, VoxelWorldConfig config, TerrainContext ctx, WorldGenMap map, int2 home, int radius = -1, int minFrames = 20)
        {
            if (radius < 0) radius = loadRadius;
            int2 column = home / config.SubchunkSize.xz;
            int2 min = math.max(column - radius, 0);
            int2 max = math.min(column + radius, config.WorldSizeInColumns - 1);
            VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, min, max, 1);
            int2 size = max - min + 1;
            var loaded = new bool[size.x * size.y];
            var surfaces = new int3[loaded.Length];
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
            {
                int2 c = min + new int2(x, z);
                int2 middle = c * config.SubchunkSize.xz + config.SubchunkSize.xz / 2;
                int y = TerrainGenerator.SurfaceHeight(middle.x, middle.y, ctx);
                surfaces[x + z * size.x] = new int3(c.x, VoxelMath.FloorDiv(new int3(0, y, 0), config.SubchunkSize).y, c.y);
            }
            var render = World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SubchunkRenderSystem>();
            for (int frame = 0; frame < 900; frame++)
            {
                int done = 0;
                for (int i = 0; i < loaded.Length; i++)
                {
                    if (!loaded[i] && render != null && render.TryGetMesh(surfaces[i], out _)) loaded[i] = true;
                    if (loaded[i]) done++;
                }
                if (map != null)
                {
                    map.SetLoading(home, min, max, loaded);
                    _ui.SetTravelProgress(null, done, loaded.Length, "regiões do vale prontas");
                }
                if (done == loaded.Length && frame >= minFrames) break;
                yield return null;
            }
            // A few more frames so trees, water and the last meshes settle before the villagers arrive.
            for (int i = 0; i < 10; i++) yield return null;
        }

        /// <summary>The world being made from the worlds screen (-1: none, as when a test starts one).</summary>
        int _slot = -1;

        /// <summary>The main menu: Continuar (the newest save), Jogar (the four worlds), Configurações, Sair.</summary>
        void ShowMainMenu()
        {
            // BASE-5: com uma ficha errada, o jogo para aqui e diz qual, em vez de começar sem combate.
            if (!Hearth.Sheets.SheetLibrary.EnsureLoaded())
            {
                _ui.ShowSheetErrors(Hearth.Sheets.SheetLibrary.LastReport, () => { Hearth.Sheets.SheetLibrary.Reload(out _); ShowMainMenu(); }, Application.Quit);
                return;
            }
            SaveInfo? latest = SaveSlots.Latest(SaveSlots.Root);
            _ui.ShowMenu(latest.HasValue ? () => StartCoroutine(LoadGame(latest.Value.Folder)) : (System.Action)null,
                ShowWorlds, () => _ui.ShowSettings(ShowMainMenu), Application.Quit,
                latest, latest.HasValue ? LoadPicture(latest.Value.Folder) : null);
        }

        /// <summary>The four worlds: open one, make a new one in an empty one, or throw one away.</summary>
        void ShowWorlds() => ShowWorldsAt(-1);

        void ShowWorldsAt(int focus)
        {
            string root = SaveSlots.Root;
            string[] villages = SaveSlots.Slots(root);
            var slots = new System.Collections.Generic.List<GameUI.WorldSlot>();
            foreach (string village in villages)
            {
                SaveInfo? save = village.Length > 0 ? SaveSlots.Newest(root, village) : null;
                slots.Add(new GameUI.WorldSlot { Save = save, Picture = save.HasValue ? LoadPicture(save.Value.Folder) : null });
            }
            _ui.ShowWorlds(slots,
                i => { if (slots[i].Save.HasValue) StartCoroutine(LoadGame(slots[i].Save.Value.Folder)); },
                i => { _slot = i; _roll = 0; _ui.ShowNewWorld(Embark, ShowWorlds); },
                i => { SaveSlots.DeleteVillage(root, villages[i]); ShowWorlds(); },
                ShowMainMenu,
                i => _ui.ShowVersions(SaveSlots.Versions(root, villages[i]), folder => StartCoroutine(LoadGame(folder)), () => ShowWorldsAt(i)), focus);
        }

        public static void OpenVersion(string folder)
        {
            s_openAfterReload = folder;
            ReturnToMenu();
        }

        /// <summary>A save's picture (taken when it was saved), or none.</summary>
        internal static Texture2D LoadPicture(string folder)
        {
            string path = System.IO.Path.Combine(folder, SaveSlots.ThumbFile);
            if (!System.IO.File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
            try
            {
                if (tex.LoadImage(System.IO.File.ReadAllBytes(path)) && HasPictureContent(tex)) return tex;
            }
            catch (System.IO.IOException) { }
            catch (System.UnauthorizedAccessException) { }
            Destroy(tex);
            return null;
        }

        static bool HasPictureContent(Texture2D texture)
        {
            // Old captures sometimes contain only the camera's background.
            Color32 center = texture.GetPixel(texture.width / 2, texture.height / 2);
            var pixels = texture.GetPixels32();
            int remaining = pixels.Length / 100;
            foreach (Color32 pixel in pixels)
                if ((Mathf.Abs(pixel.r - center.r) > 16 || Mathf.Abs(pixel.g - center.g) > 16 ||
                     Mathf.Abs(pixel.b - center.b) > 16) && --remaining <= 0) return true;
            return false;
        }

        /// <summary>A new village's first save, a moment after it starts (the world's card has a
        /// picture from the start).</summary>
        IEnumerator FirstSave()
        {
            for (int i = 0; i < 90; i++) yield return null;
            Save("Vila fundada.");
        }

        /// <summary>The picture of a save: what the camera sees, without the interface.</summary>
        public static void TakePicture(string folder)
        {
            Camera cam = Instance != null ? Instance._camera : null;
            if (cam == null || string.IsNullOrEmpty(folder)) return;
            if (cam.targetTexture != null) WritePicture(folder, ReadPicture(cam.targetTexture));
            else RequestPicture(texture => WritePicture(folder, texture));
        }

        static void WritePicture(string folder, Texture2D texture)
        {
            if (texture == null) return;
            try { System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, SaveSlots.ThumbFile), texture.EncodeToPNG()); }
            catch (System.Exception e) { Debug.LogWarning($"Miniatura da vila: {e.Message}"); }
            finally { Destroy(texture); }
        }

        static Texture2D ReadPicture(RenderTexture source)
        {
            const int width = 384, height = 216;
            RenderTexture previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 0);
            Texture2D texture = null;
            try
            {
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                return texture;
            }
            catch (System.Exception e)
            {
                if (texture != null) Destroy(texture);
                Debug.LogWarning($"Miniatura da vila: {e.Message}");
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        readonly List<Action<Texture2D>> _pictures = new List<Action<Texture2D>>();
        RenderTexture _pictureFrame;
        bool _pictureArmed;
        int _pictureAttempts;
        bool _returningAfterPicture;

        internal static void RequestPicture(Action<Texture2D> ready)
        {
            if (Instance != null && Instance._camera != null) Instance._pictures.Add(ready);
        }

        void LateUpdate()
        {
            if (_pictures.Count == 0 || _pictureArmed || _camera == null || !_camera.isActiveAndEnabled) return;
            _pictureArmed = true;
            if (_camera.targetTexture == null)
            {
                // Let the normal presentation systems draw before copying the camera's pixels.
                _pictureFrame = RenderTexture.GetTemporary(Mathf.Max(1, _camera.pixelWidth), Mathf.Max(1, _camera.pixelHeight), 24);
                _camera.targetTexture = _pictureFrame;
            }
            RenderPipelineManager.endCameraRendering += FinishPictures;
        }

        void FinishPictures(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera) return;
            Texture2D picture = null;
            try
            {
                if (camera.targetTexture != null) picture = ReadPicture(camera.targetTexture);
            }
            finally { DisarmPicture(showFrame: true); }

            if (picture != null && !HasPictureContent(picture))
            {
                Destroy(picture);
                picture = null;
            }
            if (picture == null && ++_pictureAttempts < 4) return;
            _pictureAttempts = 0;
            var pending = _pictures.ToArray();
            _pictures.Clear();
            for (int i = 0; i < pending.Length; i++)
                pending[i](picture != null && i < pending.Length - 1 ? Instantiate(picture) : picture);
        }

        void DisarmPicture(bool showFrame)
        {
            RenderPipelineManager.endCameraRendering -= FinishPictures;
            _pictureArmed = false;
            if (_pictureFrame == null) return;
            if (_camera != null && _camera.targetTexture == _pictureFrame) _camera.targetTexture = null;
            try
            {
                if (showFrame) Graphics.Blit(_pictureFrame, (RenderTexture)null);
            }
            finally
            {
                RenderTexture.ReleaseTemporary(_pictureFrame);
                _pictureFrame = null;
            }
        }

        void OnDestroy() => DisarmPicture(showFrame: false);

        internal static void ReturnAfterPicture()
        {
            if (Instance == null) return;
            if (Instance._returningAfterPicture) return;
            Instance._returningAfterPicture = true;
            Instance.StartCoroutine(Instance.WaitForPictureAndLeave());
        }

        IEnumerator WaitForPictureAndLeave()
        {
            for (int frame = 0; frame < 8 && _pictures.Count > 0; frame++) yield return null;
            ReturnToMenu();
        }

        /// <summary>The village being played: its name (what "Salvar" saves it as).</summary>
        public static string CurrentName = "Vila";

        IEnumerator LoadGame(string folder)
        {
            _ui.ShowLoading("Abrindo a vila salva…");
            yield return null;
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            GameSave.ColonyDto dto;
            SaveInfo? info = SaveSlots.ReadMeta(folder);
            CurrentName = info.HasValue && !string.IsNullOrEmpty(info.Value.Village) ? info.Value.Village : System.IO.Path.GetFileName(folder);
            try
            {
                dto = GameSave.BeginLoad(em, folder);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Leitura da vila: {e.Message}");
                _ui.ShowLoading("Não foi possível abrir a vila", ReturnToMenu, "O arquivo pode estar danificado.");
                yield break;
            }
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
                config = q.GetSingleton<VoxelWorldConfig>();
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);
            KeepCameraInWorld(config);
            Banner = dto.banner.I;
            var map = new WorldGenMap(config.WorldSizeInColumns * config.SubchunkSize.xz, config.SubchunkSize.x);
            _ui.ShowWorldGen(map, "Abrindo a vila salva…");
            yield return PaintMap(map, ctx);
            _ui.SetWorldGenText("Arrumando a vila…", "");
            yield return LoadAround(em, config, ctx, map, Banner.xz);
            map.Dispose();
            try { GameSave.RestoreColony(em, dto); }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Restauração da vila: {e.Message}");
                _ui.ShowLoading("Não foi possível abrir a vila", ReturnToMenu, "O arquivo pode estar danificado.");
                yield break;
            }
            _rig.JumpTo(new Vector3(Banner.x, Banner.y, Banner.z));
            _rig.InputEnabled = true;
            Playing = true;
            _ui.ShowGame();
            ColonyLog.Post(em, "Bem-vindo de volta à vila.");
        }

        /// <summary>Entre um salvamento automático e o outro, em segundos REAIS (um dia de jogo a 1×): nem a
        /// velocidade o apressa, nem a pausa o segura.</summary>
        const double AutosaveSeconds = WorldTime.DayLength / WorldTime.DefaultCalendarRate;

        double _nextAutosave;

        void Update()
        {
            if (Choosing || Playing || _planting || Arrival != null) ReportView();
            if (_planting)
            {
                float age = (float)(Time.unscaledTimeAsDouble - _plantStarted);
                ColonyRenderSystem.DrawPlantingBanner(Banner, age);
                if (!_bannerImpact && age >= ColonyRenderSystem.PlantImpactAt)
                {
                    _bannerImpact = true;
                    Sounds.At("build", new Vector3(Banner.x + 0.5f, Banner.y, Banner.z + 0.5f), 0.55f);
                }
            }
            if (!Playing) return;
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            if (em.HasComponent<ColonyDefeat>(Colony.Ensure(em))) return; // a vila caiu: o último salvamento fica
            double now = Time.unscaledTimeAsDouble;
            if (_nextAutosave == 0) _nextAutosave = now + AutosaveSeconds;
            if (now < _nextAutosave) return;
            _nextAutosave = now + AutosaveSeconds;
            Save("Salvo automaticamente.", auto: true);
        }

        /// <summary>
        /// Leave the current village for the main menu: the ECS world (voxels, villagers, all of
        /// it) is thrown away and a fresh one created, then the scene reloads.
        /// </summary>
        public static void ReturnToMenu()
        {
            Playing = false;
            AutoStartSeed = null;
            ChooseBannerSeed = null;
            ResetWorld();
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        }

        /// <summary>Throw the ECS world away and create a fresh default one (no village in it).</summary>
        public static void ResetWorld()
        {
            Playing = false;
            Choosing = false;
            ViewSlice.Reset();
            BuildingView.Reset();
            ColonyRenderSystem.Selected = Entity.Null;
            World.DisposeAllWorlds();
            DefaultWorldInitialization.Initialize("Default World", false);
        }

        public static bool SaveAs(string name, bool replace = false)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            SaveInfo? existing = SaveSlots.FindName(SaveSlots.Root, name);
            if (existing.HasValue && !replace) return false;
            name = existing?.Village ?? name;
            return SaveVillage(name, $"Vila salva como “{name}”.", auto: false, previous: CurrentName);
        }

        public static bool Save(string message = "Vila salva.", bool auto = false) =>
            SaveVillage(CurrentName, message, auto);

        static bool SaveVillage(string name, string message, bool auto, string previous = null)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            if (em.HasComponent<ColonyDefeat>(Colony.Ensure(em))) return false;
            string folder;
            try
            {
                folder = auto ? SaveSlots.SaveAuto(em, SaveSlots.Root, name) : SaveSlots.Save(em, SaveSlots.Root, name, previous);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Gravação da vila: {e.Message}");
                ColonyLog.Post(em, "Não foi possível salvar a vila. Confira o espaço livre no disco.", MessageKind.Info, cue: MessageCue.Refused);
                return false;
            }
            if (previous != null) CurrentName = name;
            RequestPicture(texture => WritePicture(folder, texture));
            ColonyLog.Post(em, message);
            return true;
        }

        /// <summary>The automatic search for the village's spot (tests and demos: the player
        /// chooses their own), in parallel under Burst: see HomeSearch.</summary>
        public static int2 FindHomeNow(in VoxelWorldConfig config, in TerrainContext ctx) =>
            HomeSearch.Find(config.WorldSizeInColumns * config.SubchunkSize.xz, ctx);
    }
}
