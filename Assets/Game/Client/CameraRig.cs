using Hearth.Voxels;
using Hearth.Voxels.Construction;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hearth.Client
{
    /// <summary>
    /// A free strategy camera that orbits a point: WASD or arrows pan, holding the right (or
    /// middle) mouse button and dragging turns and tilts it, Q/E turn, the wheel zooms.
    /// Page Down / Page Up (or Ctrl + wheel) cut the view into the ground one layer at a time,
    /// to look into caves and tunnels; Home goes back to the surface. On the surface the focus
    /// follows the height of the terrain; with a cut it sits on the cut level.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(-50)] // before the tools, which read the right-drag state
    public class CameraRig : MonoBehaviour
    {
        public Vector3 Focus;
        public float Yaw = 45f;
        public float Pitch = 52f;
        public float Distance = 46f;
        /// <summary>Zoomed all the way out the camera climbs into the clouds (Clouds.Base).</summary>
        public float MinDistance = 6f, MaxDistance = 200f;
        /// <summary>Down to almost level, to look across at the sky (the sun setting, the stars).</summary>
        public float MinPitch = 2f, MaxPitch = 88f;
        public bool InputEnabled = true;
        /// <summary>When set, the camera keeps the target (a villager) in view; moving it lets go.</summary>
        public System.Func<Vector3?> Follow;
        /// <summary>Bancada (cenas): a câmera fica na altura do foco pedido, em vez de descer à do gerador
        /// (que não conhece o cone do vulcão).</summary>
        public bool HoldHeight;
        /// <summary>When set, the focus stays inside this rectangle of the world (x and z).</summary>
        public Rect? Bounds;

        /// <summary>True while the right button is held and has moved: a drag, not a click.
        /// The tools read it so a right-drag to turn does not also cancel the current tool.</summary>
        public static bool RightDragging { get; private set; }
        /// <summary>The right button was released this frame after a drag.</summary>
        public static bool RightDragEnded { get; private set; }

        float _targetDistance;
        float _targetYaw;
        float _targetPitch;
        Vector3 _targetFocus;
        float _groundY;
        Vector2 _rightPressAt;
        bool _rightDragged;

        void Start()
        {
            _targetDistance = Distance;
            _targetYaw = Yaw;
            _targetPitch = Pitch;
            _targetFocus = Focus;
            _groundY = Focus.y;
        }

        /// <summary>Turn, tilt and zoom to a view (smoothly, like the player would).</summary>
        public void SetView(float yaw, float pitch, float distance)
        {
            _targetYaw = yaw;
            _targetPitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
            _targetDistance = Mathf.Clamp(distance, MinDistance, MaxDistance);
        }

        public void JumpTo(Vector3 focus)
        {
            Follow = null; // quem vai a um lugar para de seguir (senão a vista voltava para o seguido)
            Focus = _targetFocus = focus;
            _groundY = focus.y;
        }

        /// <summary>Glide over to a point (like panning there).</summary>
        public void MoveTo(Vector3 focus)
        {
            _targetFocus = focus;
            Follow = null;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Keyboard k = Keyboard.current;
            Mouse m = Mouse.current;
            RightDragEnded = false;
            if (InputEnabled && k != null && !Cozy.Typing)
            {
                Vector2 move = Vector2.zero;
                if (KeyBindings.Held(Hearth.Village.GameAction.CameraForward) || k.upArrowKey.isPressed) move.y += 1;
                if (KeyBindings.Held(Hearth.Village.GameAction.CameraBack) || k.downArrowKey.isPressed) move.y -= 1;
                if (KeyBindings.Held(Hearth.Village.GameAction.CameraRight) || k.rightArrowKey.isPressed) move.x += 1;
                if (KeyBindings.Held(Hearth.Village.GameAction.CameraLeft) || k.leftArrowKey.isPressed) move.x -= 1;
                float speed = Mathf.Max(Distance, 14f) * 0.9f * (k.leftShiftKey.isPressed ? 2.5f : 1f);
                Quaternion yaw = Quaternion.Euler(0, Yaw, 0);
                if (move != Vector2.zero) Follow = null;
                _targetFocus += yaw * new Vector3(move.x, 0, move.y) * speed * dt;
                if (KeyBindings.Held(Hearth.Village.GameAction.TurnLeft)) _targetYaw += 90f * dt;
                if (KeyBindings.Held(Hearth.Village.GameAction.TurnRight)) _targetYaw -= 90f * dt;
                bool shift = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
                if (k.pageDownKey.wasPressedThisFrame) StepLayer(-1, shift);
                if (k.pageUpKey.wasPressedThisFrame) StepLayer(+1, shift);
                if (k.homeKey.wasPressedThisFrame) ToSurface();
            }
            if (InputEnabled && m != null)
            {
                bool ctrl = k != null && (k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed);
                float scroll = m.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f && !GameUI.PointerOverUI)
                {
                    if (ctrl) StepLayer(scroll > 0 ? +1 : -1);
                    else _targetDistance = Mathf.Clamp(_targetDistance * (scroll > 0 ? 0.88f : 1.14f), MinDistance, MaxDistance);
                }

                // Right button: a drag turns and tilts the view; a click (no movement) is left to the tools.
                if (m.rightButton.wasPressedThisFrame)
                {
                    _rightPressAt = m.position.ReadValue();
                    _rightDragged = GameUI.PointerOverUI; // pressed on the interface: never a camera drag
                    if (_rightDragged) _rightPressAt = new Vector2(float.NaN, float.NaN);
                }
                bool rightHeld = m.rightButton.isPressed && !float.IsNaN(_rightPressAt.x);
                if (rightHeld && !_rightDragged && (m.position.ReadValue() - _rightPressAt).sqrMagnitude > 36f)
                    _rightDragged = true;
                if (m.rightButton.wasReleasedThisFrame)
                {
                    RightDragEnded = _rightDragged && !float.IsNaN(_rightPressAt.x);
                    _rightDragged = false;
                }
                RightDragging = rightHeld && _rightDragged;

                if (RightDragging || m.middleButton.isPressed)
                {
                    Vector2 d = m.delta.ReadValue();
                    _targetYaw += d.x * 0.25f;
                    _targetPitch = Mathf.Clamp(_targetPitch - d.y * 0.2f, MinPitch, MaxPitch);
                }
            }

            float? followHeight = null;
            if (Follow != null)
            {
                Vector3? target = Follow();
                if (target.HasValue)
                {
                    _targetFocus = new Vector3(target.Value.x, _targetFocus.y, target.Value.z);
                    followHeight = target.Value.y;
                }
                else Follow = null;
            }

            if (Bounds is Rect b)
            {
                _targetFocus.x = Mathf.Clamp(_targetFocus.x, b.xMin, b.xMax);
                _targetFocus.z = Mathf.Clamp(_targetFocus.z, b.yMin, b.yMax);
            }

            // With a cut, the focus rests on the cut level; otherwise on the generated ground.
            // Following someone under a cut (a miner below), the focus goes down with them.
            if (ViewSlice.Active && followHeight.HasValue)
                _groundY = Mathf.Lerp(_groundY, followHeight.Value, 1f - Mathf.Exp(-dt * 6f));
            else if (ViewSlice.Active)
                _groundY = Mathf.Lerp(_groundY, ViewSlice.Level + 1f, 1f - Mathf.Exp(-dt * 8f));
            // With a tool in hand the view keeps its height: going over a hill or a cliff while
            // marking or building, the camera does not rise and fall under the mouse.
            else if (ToolController.Instance != null && ToolController.Instance.Current != Tool.Select) { }
            else if (HoldHeight) { if (followHeight.HasValue) _groundY = followHeight.Value; }
            else if (TryGround(_targetFocus, out float ground))
                _groundY = Mathf.Lerp(_groundY, ground, 1f - Mathf.Exp(-dt * 4f));
            _targetFocus.y = _groundY;

            float k1 = 1f - Mathf.Exp(-dt * 10f);
            Focus = Vector3.Lerp(Focus, _targetFocus, k1);
            Yaw = Mathf.Lerp(Yaw, _targetYaw, k1);
            Pitch = Mathf.Lerp(Pitch, _targetPitch, k1);
            Distance = Mathf.Lerp(Distance, _targetDistance, k1);
            Quaternion rot = Quaternion.Euler(Pitch, Yaw, 0);
            transform.position = Focus - rot * Vector3.forward * Distance;
            transform.rotation = rot;
        }

        /// <summary>
        /// Move the cut one layer down (−1) or up (+1). The first step down starts just under the
        /// ground at the focus; going back up past the ground removes the cut.
        /// </summary>
        public void StepLayer(int direction) => StepLayer(direction, false);

        /// <summary>Cut the view a layer (or a whole floor) lower or higher: under the ground to look
        /// into caves and mines, above it to look into the floors of buildings.</summary>
        public void StepLayer(int direction, bool wholeFloor)
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null || !TryGround(_targetFocus, out float ground)) return;
            int surface = Mathf.FloorToInt(ground) - 1; // top voxel of the ground
            int next = ViewSlice.Step(ViewSlice.Level, surface, direction, wholeFloor, HighestBuilding(world.EntityManager));
            ViewSlice.Set(world.EntityManager, next);
        }

        /// <summary>Top of the tallest finished building (a site's highest voxel); int.MinValue if none.</summary>
        static int HighestBuilding(EntityManager em)
        {
            int top = int.MinValue;
            using var q = em.CreateEntityQuery(typeof(ConstructionSite), typeof(BuildTask));
            using var sites = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity site in sites)
            {
                ConstructionSite s = em.GetComponentData<ConstructionSite>(site);
                if (s.Mining || s.Status != SiteStatus.Complete) continue;
                foreach (BuildTask t in em.GetBuffer<BuildTask>(site, true))
                    if (t.Block != BlockIds.Air) top = math.max(top, t.Voxel.y);
            }
            return top;
        }

        public void ToSurface()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            ViewSlice.Set(world.EntityManager, ViewSlice.Off);
        }

        /// <summary>How deep the cut is under the ground at the focus: negative above the ground, 0
        /// when there is none.</summary>
        public int CutDepth()
        {
            if (!ViewSlice.Active || !TryGround(_targetFocus, out float ground)) return 0;
            return Mathf.FloorToInt(ground) - 1 - ViewSlice.Level;
        }

        /// <summary>The label of the cut at the focus (Térreo, 1º andar, Subsolo 3…).</summary>
        public string LayerName() =>
            TryGround(_targetFocus, out float ground) ? ViewSlice.Describe(ViewSlice.Level, Mathf.FloorToInt(ground) - 1) : "Superfície";

        static bool TryGround(Vector3 at, out float height)
        {
            height = 0f;
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null) return false;
            using var query = world.EntityManager.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (query.IsEmpty) return false;
            height = GroundHeight(world.EntityManager, (int2)math.floor(new float2(at.x, at.z))) + 1f;
            return true;
        }

        static int2 s_groundCell = new int2(int.MinValue);
        static int s_ground;
        static float s_groundAt;
        static ulong s_groundWorld;

        /// <summary>
        /// O topo do chão natural de uma coluna: o do mundo carregado (com o que foi cavado ou aterrado),
        /// o mais alto entre ela e quatro vizinhas para um poço não puxar a vista para dentro; sem nada
        /// carregado, o da coluna do gerador, que já tem o cone do vulcão, o maciço e o pântano.
        /// </summary>
        public static int GroundHeight(EntityManager em, int2 cell)
        {
            if (cell.Equals(s_groundCell) && Time.unscaledTime - s_groundAt < 0.25f && s_groundWorld == em.World.SequenceNumber && Time.unscaledTime >= s_groundAt) return s_ground;
            int made = TerrainGenerator.Column(cell.x, cell.y, VoxelWorldBootstrap.TerrainContextOf(em)).Surface;
            int best = int.MinValue;
            VoxelReader reader = VoxelReader.Create(em);
            for (int k = 0; k < 5; k++)
            {
                int2 c = cell + (k == 0 ? int2.zero : k == 1 ? new int2(2, 0) : k == 2 ? new int2(-2, 0) : k == 3 ? new int2(0, 2) : new int2(0, -2));
                for (int y = made + 24; y >= made - 40; y--)
                {
                    var v = new int3(c.x, y, c.y);
                    if (!reader.IsLoaded(v) || !Exploration.IsNaturalGround(reader.Block(v))) continue;
                    // Uma vizinha muito mais alta é a beira de um paredão, não o chão daqui.
                    if (k == 0 || y <= made + 4) best = math.max(best, y);
                    break;
                }
            }
            s_groundCell = cell;
            s_groundAt = Time.unscaledTime;
            s_groundWorld = em.World.SequenceNumber;
            s_ground = best == int.MinValue ? made : best;
            return s_ground;
        }
    }
}
