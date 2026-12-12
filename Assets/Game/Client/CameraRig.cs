using Hearth.Voxels;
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
        public float MinDistance = 6f, MaxDistance = 150f;
        public float MinPitch = 8f, MaxPitch = 88f;
        public bool InputEnabled = true;
        /// <summary>When set, the camera keeps the target (a villager) in view; moving it lets go.</summary>
        public System.Func<Vector3?> Follow;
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
            if (InputEnabled && k != null)
            {
                Vector2 move = Vector2.zero;
                if (k.wKey.isPressed || k.upArrowKey.isPressed) move.y += 1;
                if (k.sKey.isPressed || k.downArrowKey.isPressed) move.y -= 1;
                if (k.dKey.isPressed || k.rightArrowKey.isPressed) move.x += 1;
                if (k.aKey.isPressed || k.leftArrowKey.isPressed) move.x -= 1;
                float speed = Mathf.Max(Distance, 14f) * 0.9f * (k.leftShiftKey.isPressed ? 2.5f : 1f);
                Quaternion yaw = Quaternion.Euler(0, Yaw, 0);
                if (move != Vector2.zero) Follow = null;
                _targetFocus += yaw * new Vector3(move.x, 0, move.y) * speed * dt;
                if (k.qKey.isPressed) _targetYaw += 90f * dt;
                if (k.eKey.isPressed) _targetYaw -= 90f * dt;
                if (k.pageDownKey.wasPressedThisFrame) StepLayer(-1);
                if (k.pageUpKey.wasPressedThisFrame) StepLayer(+1);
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

            if (Follow != null)
            {
                Vector3? target = Follow();
                if (target.HasValue) _targetFocus = new Vector3(target.Value.x, _targetFocus.y, target.Value.z);
                else Follow = null;
            }

            if (Bounds is Rect b)
            {
                _targetFocus.x = Mathf.Clamp(_targetFocus.x, b.xMin, b.xMax);
                _targetFocus.z = Mathf.Clamp(_targetFocus.z, b.yMin, b.yMax);
            }

            // With a cut, the focus rests on the cut level; otherwise on the generated ground.
            if (ViewSlice.Active)
                _groundY = Mathf.Lerp(_groundY, ViewSlice.Level + 1f, 1f - Mathf.Exp(-dt * 8f));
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
        public void StepLayer(int direction)
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null || !TryGround(_targetFocus, out float ground)) return;
            int surface = Mathf.FloorToInt(ground) - 1; // top voxel of the ground
            if (!ViewSlice.Active)
            {
                // The first step down lifts off the grass and topsoil.
                if (direction < 0) ViewSlice.Set(world.EntityManager, surface - 2);
                return;
            }
            int level = ViewSlice.Level + direction;
            if (level > surface) ToSurface();
            else ViewSlice.Set(world.EntityManager, level);
        }

        public void ToSurface()
        {
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null) return;
            ViewSlice.Set(world.EntityManager, ViewSlice.Off);
        }

        /// <summary>How deep the cut is under the ground at the focus (0 when there is none).</summary>
        public int CutDepth()
        {
            if (!ViewSlice.Active || !TryGround(_targetFocus, out float ground)) return 0;
            return Mathf.FloorToInt(ground) - 1 - ViewSlice.Level;
        }

        static bool TryGround(Vector3 at, out float height)
        {
            height = 0f;
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null) return false;
            using var query = world.EntityManager.CreateEntityQuery(typeof(VoxelWorldConfig), typeof(WorldMapData));
            if (query.IsEmpty) return false;
            TerrainContext ctx = VoxelWorldBootstrap.TerrainContextOf(world.EntityManager);
            height = TerrainGenerator.SurfaceHeight((int)math.floor(at.x), (int)math.floor(at.z), ctx) + 1f;
            return true;
        }
    }
}
