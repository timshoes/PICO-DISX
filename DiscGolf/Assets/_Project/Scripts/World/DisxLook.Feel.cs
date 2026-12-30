using UnityEngine;

namespace DiscGolf.World
{
    public static partial class DisxLook
    {
        /// <summary>The feel settings in use (clamped), for the audio, effects and vibration.</summary>
        public static float FeelHaptics { get; private set; } = 0.6f;
        public static float FeelImpacts { get; private set; } = 1f;

        static partial void Feel(WorldRecipe r)
        {
            r.ClampFeel();
            FeelHaptics = r.Haptics;
            FeelImpacts = r.ImpactEffects;
        }
    }

    /// <summary>
    /// Controller vibration through the XR input devices (OpenXR maps it to PICO and Quest
    /// controllers). Safe everywhere: with no headset, in the editor, or with bare hands it does
    /// nothing, because only a valid device that says it can rumble is ever asked to.
    /// </summary>
    public static class DisxHaptics
    {
        /// <summary>Set false while the player throws with bare hands (a controller on the table should not buzz).</summary>
        public static bool ControllersInUse = true;

        /// <summary>One soft pulse on the throwing hand (or the other one). Amplitude 0..1, seconds.</summary>
        public static void Pulse(bool rightHand, float amplitude, float seconds)
        {
            float a = Mathf.Clamp01(amplitude * DisxLook.FeelHaptics);
            if (!ControllersInUse || a < 0.01f || seconds <= 0f) return;
            var node = rightHand ? UnityEngine.XR.XRNode.RightHand : UnityEngine.XR.XRNode.LeftHand;
            var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid) return;
            if (!device.TryGetHapticCapabilities(out var caps) || !caps.supportsImpulse) return;
            device.SendHapticImpulse(0u, a, seconds);
        }
    }
}
