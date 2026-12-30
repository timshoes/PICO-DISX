using UnityEngine;

namespace DiscGolf.World
{
    // Look of the trees, shrubs, ferns and grass (30 Dec pass). Shader settings only: they change how
    // the plants are lit and move, never where they grow, so play is untouched.
    public partial class WorldRecipe
    {
        [Header("Foliage look")]
        [Tooltip("Sun shining through needles, leaves and grass when looking toward the sun, 0 = none, 1 = strong. Clamped 0 to 1.")]
        public float LeafGlow = 0.6f;
        [Tooltip("How much darker the inside and underside of a tree crown is than its sunlit outside, 0 = flat, 1 = deep. Clamped 0 to 1.")]
        public float CrownDepth = 0.6f;
        [Tooltip("Soft shine on grass blades in the sun, 0 = matt, 1 = glossy. Clamped 0 to 1.")]
        public float GrassSheen = 0.4f;
        [Tooltip("How far grass bends away from the player's feet and a resting disc, 0 = not at all, 1 = flattened. Clamped 0 to 1.")]
        public float GrassBend = 0.7f;

        public void ClampFoliage()
        {
            LeafGlow = Mathf.Clamp01(LeafGlow);
            CrownDepth = Mathf.Clamp01(CrownDepth);
            GrassSheen = Mathf.Clamp01(GrassSheen);
            GrassBend = Mathf.Clamp01(GrassBend);
        }
    }
}
