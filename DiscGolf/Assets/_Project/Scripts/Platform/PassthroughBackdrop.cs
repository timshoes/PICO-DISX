using System.Collections;
using DiscGolf.Core;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;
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
            // The PICO define is on for every Android build, and PICO's feature reports its extension
            // as enabled on Quest too (both use XR_FB_passthrough), so only take the PICO path when the
            // PICO runtime actually supports it; otherwise use AR Foundation (Meta).
            if (PassthroughFeature.isExtensionEnable && PicoSupported() && TryPicoPassthrough(out why)) return true;
#endif
#if !UNITY_EDITOR
            // Quest (and any other runtime with an AR Foundation camera provider): Unity's Meta
            // OpenXR package exposes passthrough as the AR camera.
            return TryArFoundationPassthrough(out why);
#else
            PassthroughSupport = "no passthrough in the Editor";
            why = "Editor";
            return false;
#endif
        }

        ARSession _session;
        ARCameraManager _cameraManager;

        bool TryArFoundationPassthrough(out string why)
        {
            var loader = XRGeneralSettings.Instance != null && XRGeneralSettings.Instance.Manager != null
                ? XRGeneralSettings.Instance.Manager.activeLoader : null;
            var camera = loader != null ? loader.GetLoadedSubsystem<XRCameraSubsystem>() : null;
            if (camera == null || TargetCamera == null)
            {
                PassthroughSupport = "no AR camera subsystem (Quest needs the Meta Quest: Camera (Passthrough) feature)";
                why = "no passthrough provider on this runtime";
                return false;
            }
            if (_session == null)
            {
                _session = FindAnyObjectByType<ARSession>();
                if (_session == null) _session = new GameObject("AR Session").AddComponent<ARSession>();
            }
            _session.enabled = true;
            if (_cameraManager == null)
            {
                _cameraManager = TargetCamera.GetComponent<ARCameraManager>();
                if (_cameraManager == null) _cameraManager = TargetCamera.gameObject.AddComponent<ARCameraManager>();
            }
            _cameraManager.enabled = true;
            PassthroughSupport = $"AR Foundation camera '{camera.subsystemDescriptor?.id}', device '{SystemInfo.deviceModel}'";
            why = "Meta passthrough on (AR camera)";
            return true;
        }

#if ENABLE_PICO_OPENXR_SDK && !UNITY_EDITOR
        static bool PicoSupported()
        {
            try { return PassthroughFeature.IsPassthroughSupported(); }
            catch (System.Exception) { return false; }
        }
#endif

#if ENABLE_PICO_OPENXR_SDK && !UNITY_EDITOR
        bool TryPicoPassthrough(out string why)
        {
            why = "";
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
        }
#endif

        void DisablePassthrough()
        {
            PassthroughRequested = false;
#if ENABLE_PICO_OPENXR_SDK && !UNITY_EDITOR
            if (XRRig.XRActive && PassthroughFeature.isExtensionEnable) PassthroughFeature.EnableVideoSeeThrough = false;
#endif
            if (_cameraManager != null) _cameraManager.enabled = false;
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
