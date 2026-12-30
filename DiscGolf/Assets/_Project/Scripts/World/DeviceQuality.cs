using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace DiscGolf.World
{
    /// <summary>
    /// Picks how much detail the headset can carry. The world itself is the same everywhere; the
    /// tiers change density, distance, shadows, render scale and foveation.
    ///   Ultra: PICO Space Pro (the hero version, 90 Hz, eye-tracked foveation).
    ///   Full:  Quest 3 / 3S and the PICO 4 family.
    ///   Light: Quest 2 and the PICO emulator, our everyday test devices.
    /// The Space Pro is recognised the way PICO's own SDK does it (PXR_PerformancePack): its product
    /// name starts with "swan", the device's code name (Project Swan). As a fallback any Adreno 8xx
    /// GPU counts as Ultra. Every launch logs the strings it decided from.
    /// </summary>
    public static class DeviceQuality
    {
        public enum Tier { Light, Full, Ultra }

        /// <summary>Set by tools (snapshots, tests) to render as a given headset would.</summary>
        public static Tier? Forced;

        /// <summary>The device strings the tier was chosen from (for the log and the readout).</summary>
        public static string DeviceDescription { get; private set; } = "";

        public static Tier Current
        {
            get
            {
                if (Forced.HasValue) return Forced.Value;
                if (Application.isEditor) return Tier.Full;
                return Detect(out _);
            }
        }

        static Tier Detect(out string why)
        {
            string product = PicoProductName();
            string model = SystemInfo.deviceModel ?? "", name = SystemInfo.deviceName ?? "", gpu = SystemInfo.graphicsDeviceName ?? "";
            DeviceDescription = $"model '{model}', name '{name}', product '{product}', GPU '{gpu}'";
            string all = (model + " " + name + " " + product + " " + gpu).ToLowerInvariant();
            string p = product.ToLowerInvariant();

            // The PICO emulator (and any Android emulator) stays Light: it proves things run, not speed.
            if (all.Contains("emulator") || all.Contains("ranchu") || all.Contains("goldfish") || all.Contains("sdk_gphone") ||
                all.Contains("swiftshader") || all.Contains("virgl") || all.Contains("gfxstream") ||
                // PICO emulator 6.3 reports the Space Pro's code name ("swan_oversea_x86_64") on a PC GPU.
                all.Contains("x86") || all.Contains("nvidia") || all.Contains("geforce") || all.Contains("radeon") || all.Contains("intel(r)"))
            { why = "emulator"; return Tier.Light; }
            if (p.StartsWith("swan") || all.Contains("space pro") || all.Contains(" swan")) { why = "PICO Space Pro"; return Tier.Ultra; }
            if (all.Contains("adreno (tm) 8")) { why = "Adreno 8xx GPU"; return Tier.Ultra; }
            if (all.Contains("quest 3") || all.Contains("eureka") || all.Contains("panther")) { why = "Quest 3 / 3S"; return Tier.Full; }
            if (all.Contains("pico 4") || all.Contains("a8150") || all.Contains("a9210") || all.Contains("sparrow")) { why = "PICO 4 family"; return Tier.Full; }
            if (all.Contains("adreno (tm) 740") || all.Contains("adreno (tm) 750")) { why = "XR2 Gen 2 GPU"; return Tier.Full; }
            why = "default";
            return Tier.Light;
        }

        static string PicoProductName()
        {
#if ENABLE_PICO_OPENXR_SDK && !UNITY_EDITOR
            try { return ByteDance.PICO.XR.PXR_Plugin.System.UPxr_GetProductName() ?? ""; }
            catch (System.Exception) { return ""; }   // the Quest build has no PICO runtime
#else
            return "";
#endif
        }

        /// <summary>Detail of the generated world for a tier. Plain numbers, so a recipe can cap them later.</summary>
        public static void ApplyWorld(WorldGenerator world, Tier tier)
        {
            if (world == null) return;
            world.CellSize = tier == Tier.Light ? 6f : 4f;
            world.MaxPines = tier == Tier.Ultra ? 1600 : tier == Tier.Full ? 1200 : 620;   // Tim asked for a denser forest; Light unchanged
            world.MaxGrassClumps = tier == Tier.Ultra ? 22000 : tier == Tier.Full ? 16000 : 8000;
            world.MaxUndergrowth = tier == Tier.Ultra ? 2400 : tier == Tier.Full ? 1800 : 900;
            world.CurvedGrass = tier != Tier.Light;
            world.LifeButterflies = tier == Tier.Ultra ? 8 : tier == Tier.Full ? 6 : 3;
            world.LifeBirds = tier == Tier.Light ? 6 : 9;
            world.LifePollen = tier == Tier.Ultra ? 70 : tier == Tier.Full ? 50 : 24;
            Shapes.ConiferDetail = tier == Tier.Light ? 0.6f : 1f;
            world.CliffStep = tier == Tier.Ultra ? 3f : tier == Tier.Full ? 4f : 7f;
            world.ReflectionSize = tier == Tier.Ultra ? 256 : tier == Tier.Full ? 128 : 64;
            world.GrassFieldRadius = tier == Tier.Ultra ? 18f : tier == Tier.Full ? 15f : 10f;
            world.GrassFieldBlades = tier == Tier.Ultra ? 72000 : tier == Tier.Full ? 48000 : 14000;
            world.NearTreeDistance = tier == Tier.Ultra ? 100f : tier == Tier.Full ? 80f : 60f;
        }

        public static float ShadowDistance(Tier tier) => tier == Tier.Ultra ? 110f : tier == Tier.Full ? 90f : 50f;
        /// <summary>Eye-buffer scale. The Space Pro value is PICO's recommendation with eye-tracked foveation.</summary>
        public static float RenderScale(Tier tier) => tier == Tier.Ultra ? 1.15f : tier == Tier.Full ? 1.2f : 1.0f;
        /// <summary>Foveation strength, 0 (off) to 1 (strongest).</summary>
        public static float Foveation(Tier tier) => tier == Tier.Ultra ? 0.66f : tier == Tier.Full ? 0.33f : 0.66f;
        /// <summary>
        /// Filtered (soft) sun-shadow edges where the GPU has room: soft edges also stop the stair-step
        /// shadow edges of swaying needles and grass from crawling. Light (Quest 2) stays hard. Takes
        /// effect only once the pipeline asset allows soft shadows and, on the headsets, once the world
        /// shaders compile the _SHADOWS_SOFT_LOW variant that URP uses on mobile XR.
        /// </summary>
        public static bool SoftShadows(Tier tier) => tier != Tier.Light;
        /// <summary>Share of the shadow distance over which shadows fade out, so they never end on a hard line.</summary>
        public static float ShadowFade(Tier tier) => tier == Tier.Light ? 0.25f : 0.2f;

        /// <summary>Sets the world detail and the rendering for this device.</summary>
        public static void Apply(WorldGenerator world)
        {
            Tier detected = Detect(out string why);   // always, so the log names the device
            var tier = Forced ?? (Application.isEditor ? Tier.Full : detected);
            ApplyWorld(world, tier);
            if (!Application.isEditor) ApplyRendering(tier);
            Debug.Log($"[DISX] Quality: {tier} ({(Forced.HasValue ? "forced" : Application.isEditor ? "editor" : why)}) for {DeviceDescription}");
        }

        /// <summary>Shadow distance, render scale, MSAA and foveation. Changes the pipeline asset, so tools restore it.</summary>
        public static void ApplyRendering(Tier tier)
        {
            s_FoveationOverride = null;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = ShadowDistance(tier);
                urp.renderScale = RenderScale(tier);
                urp.msaaSampleCount = 4;
                // Crisp, steady shadows near the player: a second cascade and a finer map where the GPU
                // has room (Quest 3, PICO 4, Space Pro). Two cascades on every tier: the pipeline asset has
                // two, and the build keeps only the shader variants for the asset's own count.
                urp.shadowCascadeCount = 2;
                urp.cascade2Split = tier == Tier.Ultra ? 0.2f : 0.25f;
                urp.mainLightShadowmapResolution = tier == Tier.Light ? 1024 : 2048;
                urp.cascadeBorder = ShadowFade(tier);
                var sun = RenderSettings.sun;
                if (sun != null && sun.shadows != LightShadows.None) sun.shadows = SoftShadows(tier) ? LightShadows.Soft : LightShadows.Hard;
                string test = Application.isEditor ? "" : ApplyTestOverrides(urp);
                bool soft = sun != null && sun.shadows == LightShadows.Soft && urp.supportsSoftShadows;
                Debug.Log($"[DISX] Render: {tier}: scale {urp.renderScale:0.00}, MSAA {urp.msaaSampleCount}x, HDR {(urp.supportsHDR ? "on" : "off")}, " +
                          $"shadows {urp.shadowDistance:0} m, {urp.mainLightShadowmapResolution} px, {urp.shadowCascadeCount} cascades, " +
                          $"{(soft ? "soft" : "hard")} edges, fade {urp.cascadeBorder * 100f:0}%{test}");
            }
            if (!Application.isEditor) ApplyFoveation(tier);
        }

        static float? s_FoveationOverride;

        /// <summary>
        /// Development builds only: a "disx_quality.txt" in the app's files folder (pushed with adb)
        /// overrides the tier's values, so settings can be compared on the headset without a rebuild.
        /// One "name=value" per line: renderScale, foveation, shadowDistance, shadowRes, softShadows (0 or 1).
        /// </summary>
        static string ApplyTestOverrides(UniversalRenderPipelineAsset urp)
        {
            if (!Debug.isDebugBuild) return "";
            string path = System.IO.Path.Combine(Application.persistentDataPath, "disx_quality.txt");
            if (!System.IO.File.Exists(path)) return "";
            var used = new System.Text.StringBuilder();
            try
            {
                foreach (var raw in System.IO.File.ReadAllLines(path))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw.Substring(0, eq).Trim().ToLowerInvariant();
                    if (!float.TryParse(raw.Substring(eq + 1).Trim(), System.Globalization.NumberStyles.Float,
                                        System.Globalization.CultureInfo.InvariantCulture, out float v)) continue;
                    switch (key)
                    {
                        case "renderscale": urp.renderScale = Mathf.Clamp(v, 0.7f, 1.5f); break;
                        case "foveation": s_FoveationOverride = Mathf.Clamp01(v); break;
                        case "shadowdistance": urp.shadowDistance = Mathf.Clamp(v, 10f, 150f); break;
                        case "shadowres": urp.mainLightShadowmapResolution = v >= 3000f ? 4096 : v >= 1500f ? 2048 : v >= 700f ? 1024 : 512; break;
                        case "softshadows":
                            var sun = RenderSettings.sun;
                            if (sun != null && sun.shadows != LightShadows.None) sun.shadows = v > 0.5f ? LightShadows.Soft : LightShadows.Hard;
                            break;
                        default: continue;
                    }
                    used.Append(' ').Append(key).Append('=').Append(v.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            catch (System.Exception e) { return " (test overrides failed: " + e.GetType().Name + ")"; }
            return used.Length > 0 ? "; TEST OVERRIDES from disx_quality.txt:" + used : "";
        }

        static readonly List<XRDisplaySubsystem> s_Displays = new List<XRDisplaySubsystem>();

        /// <summary>
        /// Foveated rendering: sharp where you look (or in the middle of the lens), cheaper toward
        /// the edges. Quest uses Unity's OpenXR foveation (SRP foveation API); PICO uses its own
        /// OpenXR foveation feature, eye-tracked where the headset supports it.
        /// </summary>
        public static void ApplyFoveation(Tier tier)
        {
            s_FoveationTier = tier;
            if (!AnyDisplayRunning())
            {
                // The world can be built before the headset display has started, and foveation set
                // then is lost. Try again each frame for about 15 s, then apply whatever is there.
                if (!s_FoveationWaiting) { s_FoveationWaiting = true; s_FoveationWait = 0; Application.onBeforeRender += FoveationWhenReady; }
                return;
            }
            ApplyFoveationNow(tier);
        }

        static Tier s_FoveationTier;
        static bool s_FoveationWaiting;
        static int s_FoveationWait;

        static bool AnyDisplayRunning()
        {
            SubsystemManager.GetSubsystems(s_Displays);
            foreach (var d in s_Displays) if (d.running) return true;
            return false;
        }

        static void FoveationWhenReady()
        {
            if (!AnyDisplayRunning() && ++s_FoveationWait < 1000) return;
            Application.onBeforeRender -= FoveationWhenReady;
            s_FoveationWaiting = false;
            ApplyFoveationNow(s_FoveationTier);
        }

        static void ApplyFoveationNow(Tier tier)
        {
            float level = s_FoveationOverride ?? Foveation(tier);
            string how = "none";
            SubsystemManager.GetSubsystems(s_Displays);
            foreach (var d in s_Displays)
            {
                if (!d.running) continue;
                d.foveatedRenderingFlags = tier == Tier.Ultra ? XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed : XRDisplaySubsystem.FoveatedRenderingFlags.None;
                d.foveatedRenderingLevel = level;
                how = $"display subsystem level {level:0.00}";
            }
#if ENABLE_PICO_OPENXR_SDK && !UNITY_EDITOR
            try
            {
                // Only in the PICO build: on Quest Unity's own feature enables the same extension, and
                // PICO's call then has no session to talk to (XR_ERROR_HANDLE_INVALID).
                var picoFeature = UnityEngine.XR.OpenXR.OpenXRSettings.Instance != null
                    ? UnityEngine.XR.OpenXR.OpenXRSettings.Instance.GetFeature<ByteDance.PICO.OpenXR.FoveationFeature>() : null;
                if (picoFeature != null && picoFeature.enabled && ByteDance.PICO.OpenXR.FoveationFeature.isExtensionEnable)
                {
                    var picoLevel = level >= 0.6f ? ByteDance.PICO.OpenXR.FoveationFeature.FoveatedRenderingLevel.Medium : ByteDance.PICO.OpenXR.FoveationFeature.FoveatedRenderingLevel.Low;
                    bool eye = tier == Tier.Ultra && ByteDance.PICO.OpenXR.FoveationFeature.supportsFoveationEyeTracked;
                    if (eye)
                    {
                        // The SDK sets this from the project settings at session start; the call is
                        // internal to it, so reach it by name.
                        var m = typeof(ByteDance.PICO.OpenXR.FoveationFeature).GetMethod("PICO_setFoveationEyeTracked",
                            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                        m?.Invoke(null, new object[] { true });
                    }
                    ByteDance.PICO.OpenXR.FoveationFeature.foveatedRenderingLevel = picoLevel;
                    how += $"; PICO {(eye ? "eye-tracked" : "fixed")} {picoLevel}";
                }
            }
            catch (System.Exception e) { how += " (PICO foveation failed: " + e.GetType().Name + ")"; }
#endif
            Debug.Log($"[DISX] Foveation: {tier}: {how}");
        }
    }
}
