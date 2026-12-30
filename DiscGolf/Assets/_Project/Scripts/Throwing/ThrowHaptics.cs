using UnityEngine.XR;

namespace DiscGolf.Throwing
{
    /// <summary>A short pulse in the throwing hand's controller: as the disc is taken, and as it leaves.</summary>
    public static class ThrowHaptics
    {
        public static void Pulse(bool rightHand, float amplitude, float seconds)
        {
            var device = InputDevices.GetDeviceAtXRNode(rightHand ? XRNode.RightHand : XRNode.LeftHand);
            if (device.isValid && device.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                device.SendHapticImpulse(0u, amplitude, seconds);
        }
    }
}
