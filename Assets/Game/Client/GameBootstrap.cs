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
    /// The game's entry point in the Game scene: shows the main menu, then generates the world,
    /// picks a good place for the first village (flat, dry, with trees nearby), loads the area
    /// around it, starts the colony and hands over to the interface.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        public static bool Playing;
        /// <summary>Tests: skip the menu and start at once with this seed.</summary>
        public static long? AutoStartSeed;

        [SerializeField] int loadRadius = 4;

        Camera _camera;
        CameraRig _rig;
        GameUI _ui;
        Light _sun;

        public int3 Banner { get; private set; }

        void Start()
        {
            Playing = false;
            ViewSlice.Reset();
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
            gameObject.AddComponent<Wildlife>().Camera = _camera;
            gameObject.AddComponent<VillageSounds>().Camera = _camera;
            if (_camera.GetComponent<AudioListener>() == null && FindAnyObjectByType<AudioListener>() == null)
                _camera.gameObject.AddComponent<AudioListener>();
            if (UniversalRenderPipeline.asset is UniversalRenderPipelineAsset urp) urp.shadowDistance = 160f;

            // UI Toolkit reads the mouse and keyboard through an EventSystem driven by the Input System.
            if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                var events = new GameObject("EventSystem");
                events.AddComponent<UnityEngine.EventSystems.EventSystem>();
                events.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            }

            _ui = gameObject.AddComponent<GameUI>();
            _ui.Build(_camera);
            if (AutoStartSeed.HasValue) StartCoroutine(NewGame(AutoStartSeed.Value, null));
            else
            {
                _ui.ShowMenu(Embark, GameSave.Exists() ? () => StartCoroutine(LoadGame()) : null);
                // A slow pan over a scenic view behind the menu would be nice; for now a still sky.
                dayNight.Apply(16.5f);
            }
        }

        uint _roll;

        /// <summary>Choose the first four villagers, then start (the notebook's opening).</summary>
        void Embark(long seed)
        {
            var candidates = ColonySetup.RollCandidates((uint)seed + _roll * 101u, 6);
            _ui.ShowEmbark(candidates,
                chosen => StartCoroutine(NewGame(seed, chosen)),
                () => { _roll++; Embark(seed); });
        }

        IEnumerator NewGame(long seed, System.Collections.Generic.List<ColonySetup.Candidate> settlers)
        {
            _ui.ShowLoading("Gerando o mundo…");
            yield return null;
            var world = World.DefaultGameObjectInjectionWorld;
            EntityManager em = world.EntityManager;
            VoxelWorldConfig config = VoxelWorldBootstrap.DefaultConfig((ulong)seed);
            VoxelWorldBootstrap.CreateWorld(em, config);
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(em);

            var map = new WorldGenMap(config.WorldSizeInColumns * config.SubchunkSize.xz, config.SubchunkSize.x);
            _ui.ShowWorldGen(map, "Erguendo montanhas e cavando rios…");
            yield return PaintMap(map, ctx);

            _ui.SetWorldGenText("Procurando um bom lugar para a vila…", "uma clareira plana, seca, com mata por perto");
            int2 home = default;
            yield return FindHome(config, ctx, map, h => home = h);
            int surface = TerrainGenerator.SurfaceHeight(home.x, home.y, ctx);
            Banner = new int3(home.x, surface + 1, home.y);

            _ui.SetWorldGenText("Preparando o vale…", "");
            yield return LoadAround(em, config, ctx, map, home);
            map.Dispose();

            ColonySetup.StartColony(em, Banner, (uint)seed, settlers: settlers);
            Colony.SetClock(em, new ColonyClock { TimeScale = 1f });
            _rig.JumpTo(new Vector3(Banner.x, Banner.y, Banner.z));
            _rig.InputEnabled = true;
            Playing = true;
            _ui.ShowGame();
            ColonyLog.Post(em, "Marque um estoque, árvores para cortar e um campo. Dê ferramentas aos aldeões pela ficha de cada um.");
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
        /// Ask for the chunks around the village spot and wait until each has its ground meshed,
        /// lighting them up on the map as they come in.
        /// </summary>
        IEnumerator LoadAround(EntityManager em, VoxelWorldConfig config, TerrainContext ctx, WorldGenMap map, int2 home)
        {
            int2 column = home / config.SubchunkSize.xz;
            int2 min = math.max(column - loadRadius, 0);
            int2 max = math.min(column + loadRadius, config.WorldSizeInColumns - 1);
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
                map.SetLoading(home, min, max, loaded);
                _ui.SetWorldGenText(null, $"{done} de {loaded.Length} pedaços do vale prontos");
                if (done == loaded.Length && frame >= 20) break;
                yield return null;
            }
            // A few more frames so trees, water and the last meshes settle before the villagers arrive.
            for (int i = 0; i < 10; i++) yield return null;
        }

        IEnumerator LoadGame()
        {
            _ui.ShowLoading("Abrindo a vila salva…");
            yield return null;
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            GameSave.ColonyDto dto;
            try
            {
                dto = GameSave.BeginLoad(em);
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
            if (!Playing) return;
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            double now = em.GetComponentData<WorldTime>(Colony.Ensure(em)).Seconds;
            if (_nextAutosave == 0) _nextAutosave = now + WorldTime.DayLength;
            if (now < _nextAutosave) return;
            _nextAutosave = now + WorldTime.DayLength;
            Save("Salvo automaticamente.");
        }

        /// <summary>
        /// Leave the current village for the main menu: the ECS world (voxels, villagers, all of
        /// it) is thrown away and a fresh one created, then the scene reloads.
        /// </summary>
        public static void ReturnToMenu()
        {
            Playing = false;
            AutoStartSeed = null;
            ResetWorld();
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        }

        /// <summary>Throw the ECS world away and create a fresh default one (no village in it).</summary>
        public static void ResetWorld()
        {
            Playing = false;
            ViewSlice.Reset();
            ColonyRenderSystem.Selected = Entity.Null;
            World.DisposeAllWorlds();
            DefaultWorldInitialization.Initialize("Default World", false);
        }

        /// <summary>Save the game, posting a line in the diary.</summary>
        public static void Save(string message = "Vila salva.")
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            try
            {
                GameSave.Save(em);
                ColonyLog.Post(em, message);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                ColonyLog.Post(em, "Não foi possível salvar (veja o Console).");
            }
        }

        /// <summary>
        /// Near the middle of the world, the dry, flat temperate spot with the most trees around
        /// (but not on it), away from cliffs. Runs over a few frames, showing on the map where it
        /// is looking and the best spot so far.
        /// </summary>
        static IEnumerator FindHome(VoxelWorldConfig config, TerrainContext ctx, WorldGenMap map, System.Action<int2> result)
        {
            int2 size = config.WorldSizeInColumns * config.SubchunkSize.xz;
            int2 middle = size / 2;
            int2 best = middle;
            bool found = false;
            float bestScore = float.MinValue;
            int looked = 0;
            for (int dz = -160; dz <= 160; dz += 16)
            for (int dx = -160; dx <= 160; dx += 16)
            {
                int2 p = middle + new int2(dx, dz);
                if (map != null && ++looked % 10 == 0)
                {
                    map.SetSearch(p, found ? best : (int2?)null);
                    yield return null;
                }
                if (!Score(p, middle, ctx, out float score)) continue;
                if (score > bestScore) { bestScore = score; best = p; found = true; }
            }
            if (map != null)
            {
                map.SetSearch(null, best);
                for (int i = 0; i < 20; i++) { map.Refresh(); yield return null; }
            }
            result(Nudge(best, ctx));
        }

        /// <summary>The same search, all at once (tests and tools).</summary>
        public static int2 FindHomeNow(in VoxelWorldConfig config, in TerrainContext ctx)
        {
            int2 home = default;
            IEnumerator e = FindHome(config, ctx, null, h => home = h);
            while (e.MoveNext()) { }
            return home;
        }

        static bool Score(int2 p, int2 middle, in TerrainContext ctx, out float score)
        {
            score = 0f;
            TerrainColumn c = TerrainGenerator.Column(p.x, p.y, ctx);
            if (c.HasWater || c.Rocky || c.Biome == Biome.Desert || c.Surface < WorldMap.SeaLevel + 2) return false;
            int flat = 0, trees = 0, close = 0;
            for (int sz = -12; sz <= 12; sz += 4)
            for (int sx = -12; sx <= 12; sx += 4)
            {
                TerrainColumn n = TerrainGenerator.Column(p.x + sx, p.y + sz, ctx);
                if (n.Surface == c.Surface && !n.HasWater) flat++;
            }
            if (flat < 40) return false; // at least most of the 7x7 samples flat
            // A clearing for the village with woods around it.
            for (int cz = -7; cz <= 7; cz++)
            for (int cx = -7; cx <= 7; cx++)
            {
                if (!Flora.TryTree(new int2(p.x / Flora.Grid + cx, p.y / Flora.Grid + cz), ctx, out _)) continue;
                if (math.max(math.abs(cx), math.abs(cz)) <= 3) close++;
                else trees++;
            }
            score = flat * 3f + math.min(trees, 25) - close * 4f - math.length((float2)(p - middle)) * 0.02f;
            return true;
        }

        /// <summary>Nudge onto a voxel without a tree or bush.</summary>
        static int2 Nudge(int2 best, in TerrainContext ctx)
        {
            for (int r = 0; r < 12; r++)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int2 q = best + new int2(dx, dz);
                if (!Flora.TryTree(q / Flora.Grid, ctx, out TreeSite t) || math.cmax(math.abs(t.Base.xz - q)) > Flora.CrownRadius + 2)
                    return q;
            }
            return best;
        }
    }
}
