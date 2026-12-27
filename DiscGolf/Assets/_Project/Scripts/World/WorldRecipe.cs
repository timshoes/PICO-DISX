using System;
using UnityEngine;

namespace DiscGolf.World
{
    /// <summary>
    /// Everything the world generator needs to build a landscape, as a small set of numbers. The same
    /// seed and settings always give the same world. A person (or, later, an AI turning a spoken
    /// description into settings) changes the place by changing these values, not by picking assets.
    /// Distances are metres in course space: the first tee is at the origin and play runs toward +z.
    /// </summary>
    [Serializable]
    public class WorldRecipe
    {
        [Tooltip("Changes every random choice: same seed, same world.")]
        public int Seed = 1;

        [Header("Valley")]
        [Tooltip("Distance from the middle of the valley to the foot of each granite wall, m.")]
        public float ValleyHalfWidth = 300f;
        [Tooltip("Typical height of the valley walls, m.")]
        public float WallHeight = 380f;
        [Tooltip("Where the valley is closed by a dome at the far end, m.")]
        public float ValleyLength = 640f;
        [Tooltip("How much the meadows roll, m.")]
        public float Rolling = 7f;

        [Header("Water")]
        [Tooltip("Sideways position of the river from the middle of the valley, m (0 = no river).")]
        public float RiverOffset = 58f;
        public float RiverWidth = 10f;
        [Range(0, 4)] public int Waterfalls = 2;

        [Header("Desert")]
        [Tooltip("0 = no red rock, 1 = large mesas and canyons on the near left.")]
        [Range(0f, 1f)] public float Desert = 0.6f;
        [Range(0, 4)] public int Arches = 1;

        [Header("Life")]
        [Tooltip("0 = open meadow, 1 = dense forest.")]
        [Range(0f, 1f)] public float Forest = 0.55f;
        [Range(0, 120)] public int Boulders = 40;

        [Header("Look")]
        public Color GrassA = new Color(0.25f, 0.47f, 0.16f);
        public Color GrassB = new Color(0.47f, 0.58f, 0.21f);
        public Color Granite = new Color(0.62f, 0.60f, 0.55f);
        public Color Sandstone = new Color(0.72f, 0.40f, 0.22f);

        [Header("Play area")]
        [Tooltip("Half-width of the flat lane kept clear for the holes, m.")]
        public float LaneHalfWidth = 30f;
        [Tooltip("How far the clear lane runs from the tee, m.")]
        public float LaneLength = 100f;

        public static WorldRecipe Valley(int seed) => new WorldRecipe { Seed = seed };

        /// <summary>
        /// A different place from the same family: the valley's width and walls, the river, how much
        /// desert and forest, the number of arches and falls, and the colours all vary with the seed.
        /// </summary>
        public static WorldRecipe Varied(int seed)
        {
            var r = new System.Random(seed);
            float F(float a, float b) => a + (float)r.NextDouble() * (b - a);
            var w = new WorldRecipe { Seed = seed };
            w.ValleyHalfWidth = F(260f, 380f);
            w.WallHeight = F(300f, 460f);
            w.ValleyLength = F(560f, 720f);
            w.Rolling = F(4f, 11f);
            w.RiverOffset = (r.NextDouble() < 0.5 ? 1f : -1f) * F(50f, 90f);
            w.RiverWidth = F(8f, 14f);
            w.Waterfalls = 1 + r.Next(3);
            w.Desert = F(0.2f, 1f);
            w.Arches = 1 + r.Next(2);
            w.Forest = F(0.35f, 0.8f);
            w.Boulders = 25 + r.Next(40);
            w.GrassA = Color.Lerp(new Color(0.22f, 0.45f, 0.15f), new Color(0.30f, 0.46f, 0.14f), F(0f, 1f));
            w.GrassB = Color.Lerp(new Color(0.45f, 0.58f, 0.20f), new Color(0.55f, 0.56f, 0.22f), F(0f, 1f));
            w.Granite = Color.Lerp(new Color(0.60f, 0.59f, 0.55f), new Color(0.68f, 0.62f, 0.54f), F(0f, 1f));
            w.Sandstone = Color.Lerp(new Color(0.70f, 0.36f, 0.20f), new Color(0.78f, 0.48f, 0.28f), F(0f, 1f));
            return w;
        }
    }
}
