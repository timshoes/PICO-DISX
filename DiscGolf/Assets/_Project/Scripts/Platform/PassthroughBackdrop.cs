using System.Collections;
using DiscGolf.Core;
using UnityEngine;
#if ENABLE_PICO_OPENXR_SDK
using ByteDance.PICO.OpenXR;
#endif

namespace DiscGolf.Platform
{
    /// <summary>
    /// Shows the course over passthrough when the headset can, and over a styled outdoor backdrop
    /// (sky, distant hills, trees, fog) when it can't: the PICO Emulator in Unity, the Editor, or a
    /// headset where passthrough failed. The choice is made at runtime, and can be flipped by hand
    /// for testing.
    /// </summary>
    public class PassthroughBackdrop : MonoBehaviour
    {
        public enum Preference { Auto, Passthrough, Backdrop }

        public Preference Mode = Preference.Auto;
        public Camera TargetCamera;
        [Tooltip("Everything that makes up the styled backdrop; hidden while passthrough is on.")]
        public GameObject BackdropRoot;
        public Material SkyboxMaterial;
        public Color FogColor = new Color(0.72f, 0.82f, 0.88f);

        public bool PassthroughActive { get; private set; }
        public bool PassthroughRequested { get; private set; }
        public string PassthroughSupport { get; private set; } = "not checked";
        public string Status { get; private set; } = "starting";

        IEnumerator Start()
        {
            if (TargetCamera == null) TargetCamera = Camera.main;
            // Give the XR runtime a few frames to start its session before asking for passthrough.
            for (int i = 0; i < 30; i++) yield return null;
            Apply();
        }

        public void Cycle()
        {
            Mode = (Preference)(((int)Mode + 1) % 3);
            Apply();
        }

        public void Apply()
        {
            bool wantPassthrough = Mode != Preference.Backdrop;
            bool ok = false;
            string why = "";
            if (wantPassthrough) ok = TryEnablePassthrough(out why);
            else DisablePassthrough();

            if (Mode == Preference.Passthrough && !ok)
                why += " (forced: showing a clear background anyway)";
            bool clear = ok || Mode == Preference.Passthrough;
            ShowBackdrop(!clear);
            PassthroughActive = ok;
            Status = $"mode {Mode}: {(clear ? "passthrough (clear background)" : "styled backdrop")}" +
                     (string.IsNullOrEmpty(why) ? "" : $" - {why}");
            Debug.Log("[DISX] Passthrough: " + Status + " | support: " + PassthroughSupport);
        }

        bool TryEnablePassthrough(out string why)
        {
            PassthroughRequested = true;
            if (!XRRig.XRActive)
            {
                PassthroughSupport = "no XR runtime";
                why = "no XR runtime running (Editor or desktop)";
                return false;
            }
#if ENABLE_PICO_OPENXR_SDK && !UNITY_EDITOR
            bool extension = PassthroughFeature.isExtensionEnable;
            bool supported = false;
            try { supported = PassthroughFeature.IsPassthroughSupported(); }
            catch (System.Exception e) { why = "IsPassthroughSupported threw " + e.GetType().Name; }
            PassthroughSupport = $"extension {(extension ? "enabled" : "missing")}, IsPassthroughSupported={supported}, device '{SystemInfo.deviceModel}'";
            if (!extension || !supported)
            {
                why = "PICO runtime reports passthrough unavailable";
                return false;
            }
            PassthroughFeature.EnableVideoSeeThrough = true;
            why = "PICO video see-through enabled";
            return true;
#else
            // Quest passthrough needs Meta's OpenXR package (com.unity.xr.meta-openxr) and AR Foundation,
            // which are not in the project yet, so Quest builds use the backdrop for now.
            PassthroughSupport = "no passthrough provider in this build";
            why = "no passthrough provider for this platform yet";
            return false;
#endif
        }

        void DisablePassthrough()
        {
            PassthroughRequested = false;
#if ENABLE_PICO_OPENXR_SDK && !UNITY_EDITOR
            if (XRRig.XRActive && PassthroughFeature.isExtensionEnable) PassthroughFeature.EnableVideoSeeThrough = false;
#endif
        }

        void ShowBackdrop(bool show)
        {
            if (BackdropRoot != null) BackdropRoot.SetActive(show);
            if (TargetCamera != null)
            {
                if (show)
                {
                    TargetCamera.clearFlags = CameraClearFlags.Skybox;
                }
                else
                {
                    TargetCamera.clearFlags = CameraClearFlags.SolidColor;
                    TargetCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                }
            }
            RenderSettings.skybox = show ? SkyboxMaterial : null;
            RenderSettings.fog = show;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 260f;
        }
    }
}
