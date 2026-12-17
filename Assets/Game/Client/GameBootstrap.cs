using System.Collections;
using Hearth.Village;
using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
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
        public static GameBootstrap Instance { get; private set; }

        [SerializeField] int loadRadius = 4;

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
            if (s_reroll.HasValue)
            {
                // Another map, asked for while choosing the banner's spot: the same settlers, world and size.
                (long seed, System.Collections.Generic.List<ColonySetup.Candidate> settlers, int slot, WorldSize size, byte style) = s_reroll.Value;
                s_reroll = null;
                _slot = slot;
                _ui.ChosenWorldSize = size;
                _ui.ChosenStyle = style;
                StartCoroutine(NewGame(seed, settlers));
            }
            else if (AutoStartSeed.HasValue) StartCoroutine(NewGame(AutoStartSeed.Value, null));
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
            if (AutoStartSeed.HasValue || ChooseBannerSeed.HasValue) config.TerrainStyle = AutoStartStyle;
            VoxelWorldBootstrap.CreateWorld(em, config);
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

            // The whole map first: where the camera will start (which region), and a click
            // elsewhere moves there; the camp's spot is chosen on the ground afterwards.
            int2 worldSize = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int2 view = StartView(config, ctx);
            bool go = ChooseBannerSeed.HasValue, leave = false; // tests go straight to the banner
            map.ShowRegions(true);
            map.SetView(view);
            _ui.ShowWorldPreview(map, DescribeRegion(config, ctx, view),
                voxel =>
                {
                    view = StartView(config, ctx, math.clamp(voxel, 0, worldSize - 1));
                    map.SetView(view);
                    return DescribeRegion(config, ctx, view);
                },
                () => go = true, () => leave = true);
            while (!go && !leave)
            {
                map.Refresh();
                yield return null;
            }
            if (leave)
            {
                map.Dispose();
                ReturnToMenu();
                yield break;
            }
            map.ShowRegions(false);
            map.SetView(null);
            _ui.ShowWorldGen(map, "Preparando o vale…");
            _ui.SetWorldGenText("Preparando o vale…", "");
            yield return LoadAround(em, config, ctx, map, view, 2);
            map.Dispose();

            // The player takes the camera, holding the banner.
            _streamed.Clear();
            _rig.JumpTo(new Vector3(view.x, TerrainGenerator.SurfaceHeight(view.x, view.y, ctx) + 1, view.y));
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
            StartView(config, ctx, config.WorldSizeInColumns * config.SubchunkSize.xz / 2);

        /// <summary>The nearest open land to a spot (the world preview's click).</summary>
        static int2 StartView(in VoxelWorldConfig config, in TerrainContext ctx, int2 middle)
        {
            int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
            for (int r = 0; r <= 12; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 p = math.clamp(middle + new int2(dx, dz) * 16, 32, size - 33);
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

        /// <summary>Plant the banner here and start the colony around it (while choosing).</summary>
        public bool Plant(int3 feet)
        {
            if (!Choosing || !CanPlant(World.DefaultGameObjectInjectionWorld.EntityManager, feet, out _)) return false;
            Choosing = false;
            StartCoroutine(Settle(feet, glide: true));
            return true;
        }

        bool _planting;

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
            _planting = true;
            if (glide)
            {
                _ui.SetBannerStatus("Fincando o estandarte…");
                _rig.MoveTo(new Vector3(banner.x + 0.5f, banner.y, banner.z + 0.5f));
            }
            yield return LoadAround(em, config, ctx, null, banner.xz, loadRadius, minFrames: 0);
            ReleaseStreamed(config, banner.xz);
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
            Colony.SetClock(em, new ColonyClock { TimeScale = 1f });
            if (!glide) _rig.JumpTo(new Vector3(Banner.x, Banner.y, Banner.z));
            _rig.InputEnabled = true;
            Playing = true;
            _ui.ShowGame();
            // The cave mouths' first stretch shows from outside from now on (not while the spot is
            // chosen: nothing underground gives the land away before then).
            Exploration.SeeCaveMouths(em);
            // No tutorial panel to start with (the game shows no descriptive lines); Metas can show it.
            GuideState guides = Guides.Of(em);
            guides.TutorialDismissed = true;
            Guides.Set(em, guides);
            if (_slot >= 0) StartCoroutine(FirstSave()); // so the world is there, with its picture, from the start
            // As in Stonehearth: the new village is named as its banner goes in.
            if (glide) _ui.OpenVillage();
        }

        // ------------------------------------------------------------------ the valley around the camera

        /// <summary>Columns of chunks requested while the player looks around (they are unloaded
        /// again when the camera moves far away, and when the banner is planted).</summary>
        readonly System.Collections.Generic.HashSet<int2> _streamed = new System.Collections.Generic.HashSet<int2>();
        readonly System.Collections.Generic.List<int2> _far = new System.Collections.Generic.List<int2>();

        /// <summary>Load the chunks around where the camera looks, nearest first and a few a frame,
        /// and drop the ones it left well behind.</summary>
        void StreamAroundView()
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            VoxelWorldConfig config;
            using (var q = em.CreateEntityQuery(typeof(VoxelWorldConfig)))
            {
                if (q.IsEmpty) return;
                config = q.GetSingleton<VoxelWorldConfig>();
            }
            int2 width = config.SubchunkSize.xz;
            var focus = new int2((int)math.floor(_rig.Focus.x), (int)math.floor(_rig.Focus.z));
            int2 centre = VoxelMath.FloorDiv(new int3(focus.x, 0, focus.y), new int3(width.x, 1, width.y)).xz;

            int viewRadius = GameSettings.ViewRadius;
            int budget = 3;
            for (int r = 0; r <= viewRadius && budget > 0; r++)
            for (int dz = -r; dz <= r && budget > 0; dz++)
            for (int dx = -r; dx <= r && budget > 0; dx++)
            {
                if (math.max(math.abs(dx), math.abs(dz)) != r) continue;
                int2 c = centre + new int2(dx, dz);
                if (math.any(c < 0) || math.any(c >= config.WorldSizeInColumns) || !_streamed.Add(c)) continue;
                VoxelWorldBootstrap.RequestLoadAroundSurface(em, config, c, c, 1);
                budget--;
            }

            // Dropped once well behind the camera; while playing, never the village's own ground
            // nor where a villager is (their work may be out there).
            _far.Clear();
            foreach (int2 c in _streamed)
                if (math.cmax(math.abs(c - centre)) > viewRadius + 3) _far.Add(c);
            if (_far.Count > 0 && Playing) KeepNearVillage(em, config);
            foreach (int2 c in _far) Unload(em, config, c);
        }

        /// <summary>While playing, out of the columns about to be dropped: the village's
        /// surroundings and two columns round each villager stay (their work may be out there).</summary>
        void KeepNearVillage(EntityManager em, in VoxelWorldConfig config)
        {
            int2 size = config.SubchunkSize.xz;
            int2 home = (int2)Banner.xz / size;
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<VillagerBody>(), ComponentType.Exclude<Away>(), ComponentType.Exclude<Captive>());
            using var places = q.ToComponentDataArray<VillagerBody>(Unity.Collections.Allocator.Temp);
            for (int i = _far.Count - 1; i >= 0; i--)
            {
                int2 c = _far[i];
                bool keep = math.cmax(math.abs(c - home)) <= loadRadius;
                for (int v = 0; v < places.Length && !keep; v++)
                {
                    int2 at = new int2((int)math.floor(places[v].Position.x), (int)math.floor(places[v].Position.z)) / size;
                    keep = math.cmax(math.abs(c - at)) <= 2;
                }
                if (keep) _far.RemoveAt(i);
            }
        }

        /// <summary>Once the banner stands, keep only the village's surroundings loaded, as a saved
        /// game loads them.</summary>
        void ReleaseStreamed(in VoxelWorldConfig config, int2 banner)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            int2 centre = banner / config.SubchunkSize.xz;
            _far.Clear();
            foreach (int2 c in _streamed)
                if (math.cmax(math.abs(c - centre)) > loadRadius) _far.Add(c);
            foreach (int2 c in _far) Unload(em, config, c);
            _streamed.Clear();
        }

        void Unload(EntityManager em, in VoxelWorldConfig config, int2 column)
        {
            for (int y = config.MinY / config.SubchunkSize.y; y < config.MaxY / config.SubchunkSize.y; y++)
                VoxelWorldBootstrap.RequestUnload(em, new int3(column.x, y, column.y));
            _streamed.Remove(column);
        }

        /// <summary>Paint the whole map, a slice of time per frame, so it visibly grows from the middle.</summary>
        IEnumerator PaintMap(WorldGenMap map, TerrainContext ctx)
        {
            while (!map.Done)
            {
                map.PaintSome(ctx, 9f);
                _ui.SetWorldGenText(null, $"{map.Painted * 100 / map.ChunkCount}% do mapa");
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
                    _ui.SetWorldGenText(null, $"{done} de {loaded.Length} pedaços do vale prontos");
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
            SaveInfo? latest = SaveSlots.Latest(SaveSlots.Root);
            _ui.ShowMenu(latest.HasValue ? () => StartCoroutine(LoadGame(latest.Value.Folder)) : (System.Action)null,
                ShowWorlds, () => _ui.ShowSettings(ShowMainMenu), Application.Quit);
        }

        /// <summary>The four worlds: open one, make a new one in an empty one, or throw one away.</summary>
        void ShowWorlds()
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
                i => { SaveSlots.DeleteVillage(root, villages[i]); SaveSlots.SetSlot(root, i, ""); ShowWorlds(); },
                ShowMainMenu);
        }

        /// <summary>A save's picture (taken when it was saved), or none.</summary>
        static Texture2D LoadPicture(string folder)
        {
            string path = System.IO.Path.Combine(folder, SaveSlots.ThumbFile);
            if (!System.IO.File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
            tex.LoadImage(System.IO.File.ReadAllBytes(path));
            return tex;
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
            const int w = 384, h = 216;
            var rt = RenderTexture.GetTemporary(w, h, 24);
            RenderTexture previousTarget = cam.targetTexture, previousActive = RenderTexture.active;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, SaveSlots.ThumbFile), tex.EncodeToPNG());
                Destroy(tex);
            }
            catch (System.Exception e) { Debug.LogException(e); }
            finally
            {
                cam.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
            }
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
                Debug.LogException(e);
                _ui.ShowLoading("Não foi possível abrir o save (veja o Console).");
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
            GameSave.RestoreColony(em, dto);
            _rig.JumpTo(new Vector3(Banner.x, Banner.y, Banner.z));
            _rig.InputEnabled = true;
            Playing = true;
            _ui.ShowGame();
            ColonyLog.Post(em, "Bem-vindo de volta à vila.");
        }

        double _nextAutosave;

        void Update()
        {
            if (Choosing || Playing) StreamAroundView();
            if (_planting) ColonyRenderSystem.DrawBanner(Banner, Time.time);
            if (!Playing) return;
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            if (_nextAutosave == 0) _nextAutosave = now + WorldTime.DayLength;
            if (now < _nextAutosave) return;
            _nextAutosave = now + WorldTime.DayLength;
            Save("Salvo automaticamente.", auto: true);
        }

        /// <summary>
        /// Leave the current village for the main menu: the ECS world (voxels, villagers, all of
        /// it) is thrown away and a fresh one created, then the scene reloads.
        /// </summary>
        public static void ReturnToMenu()
        {
            Time.timeScale = 1f;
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

        /// <summary>Save the game under the village's name (or into the autosave's own folders),
        /// posting a line in the diary.</summary>
        /// <summary>Save under a new name, which the village keeps from now on.</summary>
        public static void SaveAs(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            SaveSlots.RenameInSlots(SaveSlots.Root, CurrentName, name.Trim()); // it stays in its world
            CurrentName = name.Trim();
            Save($"Vila salva como “{CurrentName}”.");
        }

        public static void Save(string message = "Vila salva.", bool auto = false)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            if (em.HasComponent<ColonyDefeat>(Colony.Ensure(em))) return;
            try
            {
                string folder = auto ? SaveSlots.SaveAuto(em, SaveSlots.Root, CurrentName) : SaveSlots.Save(em, SaveSlots.Root, CurrentName);
                TakePicture(folder);
                ColonyLog.Post(em, message);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                ColonyLog.Post(em, "Não foi possível salvar (veja o Console).");
            }
        }

        /// <summary>The automatic search for the village's spot (tests and demos: the player
        /// chooses their own), in parallel under Burst: see HomeSearch.</summary>
        public static int2 FindHomeNow(in VoxelWorldConfig config, in TerrainContext ctx) =>
            HomeSearch.Find(config.WorldSizeInColumns * config.SubchunkSize.xz, ctx);
    }
}
