using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>Game feel: how the throw, the chains and the landings feel and sound. Calm, not arcade.</summary>
    public partial class WorldRecipe
    {
        [Header("Feel")]
        [Tooltip("Controller vibration on picking up, releasing, the chains and a landing, 0 off to 1 firm. Clamped 0 to 1.")]
        public float Haptics = 0.6f;
        [Tooltip("Dust, grass, leaves and splashes where the disc hits something, 0 off to 1 full. Clamped 0 to 1.")]
        public float ImpactEffects = 1f;
        [Tooltip("Echo in enclosed places (the slot canyon, the redwood grove), 0 dry to 1 full. Clamped 0 to 1.")]
        public float Reverb = 0.7f;
        [Tooltip("Sounds behind rock are muffled, 0 off to 1 full. Clamped 0 to 1.")]
        public float Occlusion = 1f;
        [Tooltip("How far the nature sounds dip while a basket is celebrated, 0 none to 0.8. Clamped 0 to 0.8.")]
        public float CelebrationDuck = 0.45f;
        [Tooltip("How many birds call around the player. Clamped 0 to 12.")]
        public int Birds = 7;

        /// <summary>The feel settings held to their safe ranges.</summary>
        public void ClampFeel()
        {
            Haptics = Mathf.Clamp01(Haptics);
            ImpactEffects = Mathf.Clamp01(ImpactEffects);
            Reverb = Mathf.Clamp01(Reverb);
            Occlusion = Mathf.Clamp01(Occlusion);
            CelebrationDuck = Mathf.Clamp(CelebrationDuck, 0f, 0.8f);
            Birds = Mathf.Clamp(Birds, 0, 12);
        }
    }
}
