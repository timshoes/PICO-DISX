using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>Light on the land: cloud shadows, light bounced off the land, sheen on stone, occlusion.</summary>
    public partial class WorldRecipe
    {
        [Header("Light on the land")]
        [Tooltip("How dark the drifting cloud shadows on the land are: 0 none, 0.6 deep. Clamped 0 to 0.6.")]
        public float CloudShadow = 0.35f;
        [Tooltip("How fast the clouds and their shadows drift, m/s. Clamped 0 to 8.")]
        public float CloudDrift = 2.5f;
        [Tooltip("Sunlight bounced off the land into the shade, in the colour of what it bounced off (warm red in the canyons). 0 to 1.")]
        public float BounceLight = 0.5f;
        [Tooltip("Sheen of the sun and sky on granite, sandstone and wet ground, 0 (matte) to 1. Off on the Light tier.")]
        public float StoneSheen = 1f;
        [Tooltip("How dark creases, joints and the feet of rocks stay in sunlight, 0 to 1.")]
        public float CreaseShade = 0.7f;

        /// <summary>The light-on-the-land settings held to their safe ranges.</summary>
        public void ClampLighting()
        {
            CloudShadow = Mathf.Clamp(CloudShadow, 0f, 0.6f);
            CloudDrift = Mathf.Clamp(CloudDrift, 0f, 8f);
            BounceLight = Mathf.Clamp01(BounceLight);
            StoneSheen = Mathf.Clamp01(StoneSheen);
            CreaseShade = Mathf.Clamp01(CreaseShade);
        }
    }
}
