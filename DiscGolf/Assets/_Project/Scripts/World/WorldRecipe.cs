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
    public partial class WorldRecipe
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
        [Tooltip("How much the fairways themselves rise and fall between tee and basket, m (tees and greens stay level). Clamped 0 to 2.5.")]
        public float FairwayRoll = 1.4f;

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

        [Header("Light and sky")]
        [Tooltip("Height of the sun above the horizon, degrees: about 30 is late afternoon, 45 bright midday. Clamped 25 to 55.")]
        public float SunElevation = 38f;
        [Tooltip("Compass direction the sunlight comes from in course space, degrees (0 = from +z). Below 0: chosen at generation so most tees and fairways are in sun.")]
        public float SunAzimuth = -1f;
        [Tooltip("0 = white midday light, 1 = golden. Tim wants only a little gold. Clamped 0 to 0.6.")]
        public float SunWarmth = 0.22f;
        [Tooltip("Sunlight strength. Clamped 1 to 2.2.")]
        public float SunIntensity = 1.65f;
        [Tooltip("How much of the sky the clouds cover, 0 to 0.8.")]
        public float CloudCover = 0.42f;
        [Tooltip("Depth of the sky blue, 0 = pale, 1 = deep. Clamped 0 to 1.")]
        public float SkyDepth = 0.6f;
        [Tooltip("How much distant land fades into haze, 0 to 1.")]
        public float Haze = 0.5f;
        [Tooltip("Shafts of sunlight between the redwoods, in the slot canyon and through the rock window, 0 to 1.")]
        public float SunRays = 0.6f;

        /// <summary>The light settings held to their safe ranges.</summary>
        public void ClampLight()
        {
            SunElevation = Mathf.Clamp(SunElevation, 25f, 55f);
            if (SunAzimuth >= 0f) SunAzimuth = Mathf.Repeat(SunAzimuth, 360f);
            SunWarmth = Mathf.Clamp(SunWarmth, 0f, 0.6f);
            SunIntensity = Mathf.Clamp(SunIntensity, 1f, 2.2f);
            CloudCover = Mathf.Clamp(CloudCover, 0f, 0.8f);
            SkyDepth = Mathf.Clamp01(SkyDepth);
            Haze = Mathf.Clamp01(Haze);
            SunRays = Mathf.Clamp01(SunRays);
        }

        [Header("Ground and rock")]
        [Tooltip("Dark water stains running down granite and sandstone walls, 0 to 1.")]
        public float RockStreaks = 0.6f;
        [Tooltip("Moss and lichen on the tops of rocks and ledges in shade and near water, 0 to 1.")]
        public float RockMoss = 0.45f;
        [Tooltip("Darker, damper ground along streams and pools, 0 to 1.")]
        public float GroundWetness = 0.6f;
        [Tooltip("Forest floor litter (needles, cones, twigs) and pebbles on paths and desert, 0 to 1.")]
        public float GroundLitter = 0.6f;

        /// <summary>The ground and rock settings held to their safe ranges.</summary>
        public void ClampGround()
        {
            RockStreaks = Mathf.Clamp01(RockStreaks);
            RockMoss = Mathf.Clamp01(RockMoss);
            GroundWetness = Mathf.Clamp01(GroundWetness);
            GroundLitter = Mathf.Clamp01(GroundLitter);
        }

        [Header("Plants")]
        [Tooltip("Height of the long grass beside the fairways, times normal. Clamped 0.6 to 1.6.")]
        public float GrassHeight = 1f;
        [Tooltip("How many wildflowers, in drifts off the fairways, 0 to 1.")]
        public float FlowerDensity = 0.8f;
        [Tooltip("How strongly gusts run across the grass in waves, 0 to 1 (trunks and limbs never move).")]
        public float WindWaves = 0.6f;

        /// <summary>The plant settings held to their safe ranges.</summary>
        public void ClampPlants()
        {
            GrassHeight = Mathf.Clamp(GrassHeight, 0.6f, 1.6f);
            FlowerDensity = Mathf.Clamp01(FlowerDensity);
            WindWaves = Mathf.Clamp01(WindWaves);
        }

        [Header("Water")]
        [Tooltip("How far you see into pools and streams: 0 murky, 1 glass clear.")]
        public float WaterClarity = 0.65f;
        [Tooltip("Colour of deep water: 0 deep blue, 1 green turquoise.")]
        public float WaterTint = 0.5f;
        [Tooltip("Foam where moving water meets the shore, 0 to 1.")]
        public float WaterFoam = 0.6f;
        [Tooltip("Strength of the rainbow in waterfall mist (it shows only with the sun behind you), 0 to 1.")]
        public float Rainbow = 0.7f;

        [Header("Life")]
        [Tooltip("How often animals appear: butterflies, a passing flock, a squirrel, a rabbit. 0 never, 1 often.")]
        public float Wildlife = 0.5f;
        [Tooltip("Pollen and seeds drifting in the air, 0 to 1.")]
        public float Pollen = 0.5f;

        /// <summary>The life settings held to their safe ranges.</summary>
        public void ClampLife() { Wildlife = Mathf.Clamp01(Wildlife); Pollen = Mathf.Clamp01(Pollen); }

        /// <summary>The water settings held to their safe ranges.</summary>
        public void ClampWater()
        {
            WaterClarity = Mathf.Clamp(WaterClarity, 0.1f, 1f);
            WaterTint = Mathf.Clamp01(WaterTint);
            WaterFoam = Mathf.Clamp01(WaterFoam);
            Rainbow = Mathf.Clamp01(Rainbow);
        }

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
            // Drawn last so the earlier choices stay what they were for every seed.
            w.SunElevation = F(32f, 44f);
            w.SunWarmth = F(0.12f, 0.3f);
            w.CloudCover = F(0.38f, 0.6f);
            w.SkyDepth = F(0.5f, 0.75f);
            w.RockStreaks = F(0.45f, 0.8f);
            w.RockMoss = F(0.3f, 0.6f);
            w.GrassHeight = F(0.85f, 1.25f);
            w.FlowerDensity = F(0.7f, 0.95f);
            w.WaterTint = F(0.3f, 0.75f);
            return w;
        }
    }
}
