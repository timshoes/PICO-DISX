using UnityEngine;
using UnityEngine.InputSystem;

namespace DiscGolf.Core
{
    /// <summary>
    /// When no XR runtime is running (Editor play mode without a headset), stand the camera at eye
    /// height and let the right mouse button look around, so Caddie mode can be played with a mouse.
    /// Does nothing on a headset or in the emulator.
    /// </summary>
    public class DesktopRig : MonoBehaviour
    {
        public float EyeHeight = 1.6f;
        public float LookSpeed = 0.15f;

        float _yaw, _pitch;
        bool _placed;

        void Update()
        {
            if (XRRig.XRActive) { _placed = false; return; }
            if (!_placed)
            {
                transform.localPosition = new Vector3(0f, EyeHeight, 0f);
                _yaw = transform.eulerAngles.y;
                _pitch = 8f;
                _placed = true;
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 d = mouse.delta.ReadValue() * LookSpeed;
                _yaw += d.x;
                _pitch = Mathf.Clamp(_pitch - d.y, -80f, 80f);
            }
            transform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }
    }
}
