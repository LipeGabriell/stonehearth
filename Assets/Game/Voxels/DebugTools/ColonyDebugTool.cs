using System.Text;
using Hearth.Voxels.Construction;
using Hearth.Voxels.Mechanics;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hearth.Voxels.DebugTools
{
    /// <summary>
    /// Debug construction and machines, aimed with the mouse: F6 plans a cottage on the ground
    /// under the cursor, F7 builds a water wheel with a spring over it, driving a sawmill and a
    /// mill through shafts and gearboxes, F8 adds logs and grain to the stock. Shows the stock,
    /// sites, networks and machines on screen.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class ColonyDebugTool : MonoBehaviour
    {
        [SerializeField] float maxDistance = 300f;
        [SerializeField] bool showPanel = true;

        Camera _camera;
        string _message = "";
        readonly StringBuilder _text = new StringBuilder();

        void Awake() => _camera = GetComponent<Camera>();

        void Update()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (world == null || keyboard == null || mouse == null)
                return;
            EntityManager em = world.EntityManager;

            if (keyboard.f8Key.wasPressedThisFrame)
            {
                Colony.AddToStock(em, Item.Log, 20);
                Colony.AddToStock(em, Item.Grain, 20);
                _message = "+20 toras, +20 grãos";
            }

            bool room = keyboard.f6Key.wasPressedThisFrame;
            bool machines = keyboard.f7Key.wasPressedThisFrame;
            if (!room && !machines)
                return;
            Ray ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
            if (!VoxelRaycast.Cast(em, ray.origin, ray.direction, maxDistance, out VoxelHit hit) || hit.Normal.y != 1)
            {
                _message = "Mire no chão (topo de um bloco).";
                return;
            }
            int3 ground = hit.Voxel + hit.Normal;
            if (room)
                PlanCottage(em, ground);
            else
                BuildWaterMill(em, ground);
        }

        void PlanCottage(EntityManager em, int3 p)
        {
            RoomSpec spec = RoomSpec.Cottage(p - new int3(4, 0, 3));
            PlanCheck check = ConstructionApi.SubmitRoom(em, spec, out Entity _);
            _message = check.Ok ? "Casa planejada." : "Planta recusada: " + check;
        }

        /// <summary>A wheel with a spring pouring over it; its axle runs through a gearbox, down a
        /// vertical shaft to a second gearbox that splits to a sawmill and a mill.</summary>
        void BuildWaterMill(EntityManager em, int3 p)
        {
            var errors = new StringBuilder();
            void Place(PartKind kind, int3 offset, byte orientation)
            {
                PlaceError error = MechanicsApi.TryPlace(em, kind, p + offset, orientation, out _);
                if (error != PlaceError.None)
                    errors.Append($"{PartCatalog.Name(kind)} em {p + offset}: {error}; ");
            }

            Place(PartKind.WaterWheel, new int3(0, 2, 0), 0);
            for (int x = 1; x <= 4; x++) Place(PartKind.Shaft, new int3(x, 2, 0), 0);
            Place(PartKind.Gearbox, new int3(5, 2, 0), 0);
            Place(PartKind.VerticalShaft, new int3(5, 1, 0), 0);
            Place(PartKind.Gearbox, new int3(5, 0, 0), 0);
            Place(PartKind.Shaft, new int3(6, 0, 0), 0);
            Place(PartKind.Sawmill, new int3(8, 0, 0), 0);
            Place(PartKind.Shaft, new int3(5, 0, -1), 6);
            Place(PartKind.Shaft, new int3(5, 0, -2), 6);
            Place(PartKind.Millstone, new int3(5, 0, -4), 6);

            using (var query = em.CreateEntityQuery(typeof(WaterState)))
            {
                if (!query.IsEmpty)
                    query.GetSingleton<WaterState>().Springs.Add(new WaterSpring { Voxel = p + new int3(0, 5, 0), RatePerStep = 16 });
            }
            _message = errors.Length == 0 ? "Roda d'água, serraria e moinho colocados." : "Problemas: " + errors;
        }

        void OnGUI()
        {
            if (!showPanel)
                return;
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null)
                return;
            EntityManager em = world.EntityManager;

            _text.Clear();
            _text.AppendLine("F6 casa · F7 roda d'água + serraria + moinho · F8 +toras/grãos");
            if (_message.Length > 0) _text.AppendLine(_message);
            _text.AppendLine("Estoque: " + Colony.Stock(em));

            using (var sites = em.CreateEntityQuery(typeof(ConstructionSite)))
            using (var all = sites.ToComponentDataArray<ConstructionSite>(Allocator.Temp))
            {
                for (int i = 0; i < all.Length; i++)
                    _text.AppendLine($"Obra {i + 1}: {all[i].Describe()}");
            }

            using (var stateQuery = em.CreateEntityQuery(typeof(MechanicsState)))
            {
                if (!stateQuery.IsEmpty)
                {
                    NativeList<NetworkInfo> networks = stateQuery.GetSingleton<MechanicsState>().Networks;
                    for (int n = 0; n < networks.Length; n++)
                    {
                        NetworkInfo info = networks[n];
                        if (info.Parts < 2) continue;
                        _text.AppendLine($"Rede {n + 1}: {info.Parts} peças · força {info.Supply:0.0} / pede {info.Demand:0.0} ({info.Satisfaction:P0})");
                    }
                }
            }
            using (var machines = em.CreateEntityQuery(typeof(Machine), typeof(MechanicalPart)))
            using (var states = machines.ToComponentDataArray<Machine>(Allocator.Temp))
            using (var parts = machines.ToComponentDataArray<MechanicalPart>(Allocator.Temp))
            {
                for (int i = 0; i < states.Length; i++)
                {
                    Machine m = states[i];
                    string status = m.Status switch
                    {
                        MachineStatus.NoInput => "sem insumo",
                        MachineStatus.Manual => "manual",
                        MachineStatus.PartlyPowered => "força parcial",
                        _ => "com força total",
                    };
                    _text.AppendLine($"{PartCatalog.Name(parts[i].Kind)}: {status} · {m.RatePerMinute:0}/min · feitos {m.Produced}");
                }
            }

            var style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 12 };
            GUI.Box(new Rect(10, Screen.height - 190, 560, 180), _text.ToString(), style);
        }
    }
}
