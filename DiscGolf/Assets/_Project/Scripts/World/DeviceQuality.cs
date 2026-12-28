using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DiscGolf.World
{
    /// <summary>
    /// Picks how much detail the headset can carry. Quest 3 and PICO 4 / 4 Ultra get the full
    /// world (finer ground, more trees, longer shadows, sharper image); Quest 2 and the PICO
    /// emulator get a lighter version of the same world. The world itself is the same everywhere.
    /// </summary>
    public static class DeviceQuality
    {
        public enum Tier { Light, Full }

        public static Tier Current
        {
            get
            {
                string model = (SystemInfo.deviceModel + " " + SystemInfo.deviceName + " " + SystemInfo.graphicsDeviceName).ToLowerInvariant();
                if (Application.isEditor) return Tier.Full;
                if (model.Contains("quest 3") || model.Contains("eureka") || model.Contains("panther")) return Tier.Full;   // Quest 3 / 3S
                if (model.Contains("pico 4") || model.Contains("a8150") || model.Contains("a9210") || model.Contains("sparrow")) return Tier.Full; // PICO 4 family
                if (model.Contains("adreno (tm) 740") || model.Contains("adreno (tm) 750")) return Tier.Full; // XR2 Gen 2 GPUs
                return Tier.Light;
            }
        }

        /// <summary>Sets ground resolution, tree count, shadow distance and render scale for this device.</summary>
        public static void Apply(WorldGenerator world)
        {
            var tier = Current;
            if (world != null)
            {
                world.CellSize = tier == Tier.Full ? 4f : 6f;
                world.MaxPines = tier == Tier.Full ? 1050 : 620;
                world.MaxGrassClumps = tier == Tier.Full ? 12000 : 6500;
                world.MaxUndergrowth = tier == Tier.Full ? 900 : 550;
                world.NearTreeDistance = tier == Tier.Full ? 80f : 60f;
            }
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = tier == Tier.Full ? 90f : 50f;
                urp.renderScale = tier == Tier.Full ? 1.2f : 1.0f;
                urp.msaaSampleCount = 4;
            }
            Debug.Log($"[DISX] Quality: {tier} for '{SystemInfo.deviceModel}' / '{SystemInfo.graphicsDeviceName}'");
        }
    }
}
