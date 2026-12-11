using UnityEngine;
using UnityEngine.InputSystem;

namespace Hearth.Voxels.DebugTools
{
    /// <summary>Free-flying debug camera: WASD to move, Q/E down/up, Shift faster, hold the right
    /// mouse button to look around, scroll to change speed.</summary>
    public class DebugFlyCamera : MonoBehaviour
    {
        [SerializeField] float speed = 20f;
        [SerializeField] float fastMultiplier = 4f;
        [SerializeField] float lookSensitivity = 0.15f;

        float _yaw;
        float _pitch;

        void OnEnable()
        {
            Vector3 euler = transform.eulerAngles;
            _yaw = euler.y;
            _pitch = euler.x > 180f ? euler.x - 360f : euler.x;
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null)
                return;

            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw += delta.x * lookSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -89f, 89f);
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f)
                speed = Mathf.Clamp(speed * (scroll > 0f ? 1.2f : 1f / 1.2f), 1f, 500f);

            var move = Vector3.zero;
            if (keyboard.wKey.isPressed) move += transform.forward;
            if (keyboard.sKey.isPressed) move -= transform.forward;
            if (keyboard.dKey.isPressed) move += transform.right;
            if (keyboard.aKey.isPressed) move -= transform.right;
            if (keyboard.eKey.isPressed) move += Vector3.up;
            if (keyboard.qKey.isPressed) move -= Vector3.up;

            float currentSpeed = keyboard.leftShiftKey.isPressed ? speed * fastMultiplier : speed;
            transform.position += move.normalized * (currentSpeed * Time.unscaledDeltaTime);
        }
    }
}
