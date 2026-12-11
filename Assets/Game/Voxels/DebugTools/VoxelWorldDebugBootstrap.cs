using System;
using System.IO;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hearth.Voxels.DebugTools
{
    /// <summary>
    /// Temporary scene adapter for the voxel sandbox. Creates the voxel world in the default ECS
    /// world (from the debug save if there is one), loads a block of subchunks around a column,
    /// places the camera and adds the fly camera and edit tool to it. F5 saves. Holds no game state
    /// of its own; the real new-game flow replaces it later.
    /// </summary>
    public class VoxelWorldDebugBootstrap : MonoBehaviour
    {
        const string SaveFileName = "voxel-sandbox.sav";

        [SerializeField] long seed = 12345;
        [SerializeField] Vector2Int centerColumn = new Vector2Int(16, 16);
        [SerializeField, Min(0)] int columnRadius = 3;
        [Tooltip("Subchunk layers to load under the lowest surface of each column, for digging.")]
        [SerializeField, Min(0)] int layersBelowSurface = 1;
        [Tooltip("Restore the world from the debug save on start, if one exists.")]
        [SerializeField] bool loadSaveOnStart = true;
        [SerializeField] bool addCameraTools = true;
        [SerializeField] bool showHelp = true;
        [Tooltip("Speeds up construction and machines (not the water).")]
        [SerializeField, Min(0f)] float colonyTimeScale = 1f;

        string _status = "";

        public static string SavePath => Path.Combine(Application.persistentDataPath, SaveFileName);

        void Start()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null)
            {
                Debug.LogError("No default ECS world.");
                return;
            }
            EntityManager em = world.EntityManager;

            VoxelWorldConfig config = default;
            VoxelWorldSaveData save = null;
            if (loadSaveOnStart && File.Exists(SavePath))
            {
                try
                {
                    save = VoxelWorldSave.ReadFile(SavePath);
                }
                catch (Exception e) when (e is InvalidDataException || e is ArgumentException || e is EndOfStreamException)
                {
                    // Typically a save from an older generator version: start fresh instead of failing.
                    Debug.LogWarning($"[VoxelSandbox] Ignoring debug save ({e.Message}). Starting a new world; F5 overwrites it.");
                }
            }

            if (save != null)
            {
                VoxelWorldSave.Restore(em, save);
                config = save.Config;
                _status = $"Save carregado: {save.Edits.Count} edições";
            }
            else
            {
                config = VoxelWorldBootstrap.DefaultConfig((ulong)seed);
                VoxelWorldBootstrap.CreateWorld(em, config);
                _status = $"Mundo novo, seed {seed}";
            }

            // Starting stock for the construction and machine sandbox.
            Colony.SetStock(em, new ColonyStock { Plank = 400, Stone = 300, Log = 30, Grain = 30 });
            Colony.SetClock(em, new ColonyClock { TimeScale = colonyTimeScale });

            var center = new int2(centerColumn.x, centerColumn.y);
            int requested = VoxelWorldBootstrap.RequestLoadAroundSurface(em, config,
                center - columnRadius, center + columnRadius, layersBelowSurface);
            _status += $", {requested} subchunks";

            Camera cam = Camera.main;
            if (cam != null)
            {
                PlaceCamera(cam.transform, config, VoxelWorldBootstrap.TerrainContextOf(em));
                if (addCameraTools)
                {
                    if (!cam.TryGetComponent<DebugFlyCamera>(out _)) cam.gameObject.AddComponent<DebugFlyCamera>();
                    if (!cam.TryGetComponent<VoxelEditTool>(out _)) cam.gameObject.AddComponent<VoxelEditTool>();
                    if (!cam.TryGetComponent<ColonyDebugTool>(out _)) cam.gameObject.AddComponent<ColonyDebugTool>();
                }
            }
            Debug.Log($"[VoxelSandbox] {_status}. Save path: {SavePath}");
        }

        void PlaceCamera(Transform cam, VoxelWorldConfig config, in TerrainContext ctx)
        {
            int2 column = new int2(centerColumn.x, centerColumn.y) * config.SubchunkSize.xz + config.SubchunkSize.xz / 2;
            float surface = TerrainGenerator.SurfaceHeight(column.x, column.y, ctx);
            var target = new Vector3(column.x, surface, column.y);
            cam.position = target + new Vector3(-48f, 56f, -48f);
            cam.LookAt(target);
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.f5Key.wasPressedThisFrame)
                return;

            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            try
            {
                VoxelWorldSaveData save = VoxelWorldSave.Capture(world.EntityManager);
                VoxelWorldSave.WriteFile(SavePath, save);
                _status = $"Salvo: {save.Edits.Count} edições";
                Debug.Log($"[VoxelSandbox] Saved {save.Edits.Count} edits to {SavePath}");
            }
            catch (Exception e)
            {
                _status = "Falha ao salvar (ver Console)";
                Debug.LogException(e);
            }
        }

        [ContextMenu("Delete debug save")]
        void DeleteSave()
        {
            if (File.Exists(SavePath))
                File.Delete(SavePath);
            Debug.Log($"[VoxelSandbox] Deleted {SavePath}");
        }

        void OnGUI()
        {
            if (!showHelp)
                return;
            GUI.Label(new Rect(10, 10, 640, 110),
                "WASD mover · Q/E descer/subir · Shift rápido · botão direito girar\n" +
                "Clique esquerdo cavar · Ctrl+clique colocar pedra · Shift+clique água · F5 salvar\n" +
                _status);
        }
    }
}
