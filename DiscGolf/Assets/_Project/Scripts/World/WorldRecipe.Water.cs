using UnityEngine;

namespace DiscGolf.World
{
    // Water, waterfall and sky look settings from the 30 Dec visual pass (DisxLook.Water.cs sets them).
    public partial class WorldRecipe
    {
        [Header("Water and sky look")]
        [Tooltip("How much the breeze ruffles pools and streams, 0 (a mirror) to 1. Still pools always stay calmer than running water.")]
        public float WaterRipples = 0.4f;
        [Tooltip("Patches of fine ripples (cat's paws) drifting across the water with the breeze, 0 to 1. Off on the Light tier.")]
        public float WaterGusts = 0.5f;
        [Tooltip("The moving net of sunlight on the bed of shallow water, 0 to 1.")]
        public float WaterCaustics = 0.6f;
        [Tooltip("How white and broken falling water turns as it drops, 0 (glassy) to 1 (all white water).")]
        public float WaterfallWhite = 0.7f;
        [Tooltip("Sky scattering: how much deeper the blue is a quarter turn from the sun than toward or away from it, 0 to 1.")]
        public float SkyScatter = 0.5f;
        [Tooltip("The whitish glow hugging the sun, stronger when the sun is lower, 0 to 1.")]
        public float SunGlow = 0.5f;
        [Tooltip("Size of the sun's disc, times the default (a little larger than the real sun so it reads in a headset). Clamped 0.6 to 1.6.")]
        public float SunSize = 1f;
        [Tooltip("Cloud shape: 0 soft wisps, 1 puffy cumulus with crisper edges and shaded middles.")]
        public float CloudBillow = 0.5f;

        /// <summary>The water and sky look settings held to their safe ranges.</summary>
        public void ClampWaterSky()
        {
            WaterRipples = Mathf.Clamp01(WaterRipples);
            WaterGusts = Mathf.Clamp01(WaterGusts);
            WaterCaustics = Mathf.Clamp01(WaterCaustics);
            WaterfallWhite = Mathf.Clamp01(WaterfallWhite);
            SkyScatter = Mathf.Clamp01(SkyScatter);
            SunGlow = Mathf.Clamp01(SunGlow);
            SunSize = Mathf.Clamp(SunSize, 0.6f, 1.6f);
            CloudBillow = Mathf.Clamp01(CloudBillow);
        }
    }
}
